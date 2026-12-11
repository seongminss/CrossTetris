#pragma once

#include "RedisTaskDefine.h"
#include "ErrorCode.h"
#include "MySQLConn.h"

#include "../thirdparty/CRedisConn.h"
#include <vector>
#include <deque>
#include <thread>
#include <mutex>
#include <string>
#include <random>
#include <cstdlib>

// 저장소 역할 나누기
//   MySQL : 원본. 회원 · 로그인 기록 · 게임 전적은 전부 여기에 남는다.
//   Redis : 캐시. 자주 읽는 전적(승 · 패 · 최고 점수)만 잠깐 올려 둔다. 지워져도 MySQL 에서 다시 읽으면 된다.
//
// MySQL 테이블 (서버가 시작할 때 없으면 만든다. 전체 스크립트는 문서\DB_스키마.sql)
//   member       m_no, user_id, password(SHA-256), salt, nickname, created_at
//   member_stat  m_no, win, lose, best_score        ← 전적 집계 (게임이 끝날 때 game_record 와 한 트랜잭션으로 갱신)
//   login_log    l_no, m_no, login_time
//   game_record  g_no, m_no1, m_no2, is_npc, winner_no, score1, score2, played_at
//
// Redis 키
//   tetris:record:<UserID>   해시  win, lose, best   (유효 시간 RECORD_CACHE_SEC)
namespace RedisKey
{
	const std::string RECORD_PREFIX = "tetris:record:";
	const int RECORD_CACHE_SEC = 600;
}

// 로직 스레드가 PushTask 로 요청을 넣으면 DB 스레드가 처리하고 결과를 응답 큐에 넣는다.
// 로직 스레드는 TakeResponseTask 로 꺼내 패킷처럼 처리한다. (수업 Ver.6 과 같은 구조. 이름만 Redis 로 남아 있다)
class RedisManager
{
public:
	RedisManager() = default;
	~RedisManager() = default;

	// 연결이 하나씩뿐이므로 DB 스레드도 하나만 쓴다. (여러 스레드가 연결 하나를 같이 쓰면 안 된다)
	bool Run(std::string ip_, UINT16 port_)
	{
		MySQLConfig config;
		std::string configPath = MySQLConfig::DefaultPath();
		if (config.Load(configPath) == false)
		{
			printf("[MySQL] %s 가 없어 기본값(127.0.0.1:3306, root, 비밀번호 없음)으로 접속합니다\n", configPath.c_str());
		}

		if (mDB.Connect(config) == false || CreateTables() == false)
		{
			printf("MySQL 접속 실패\n");
			return false;
		}
		printf("MySQL 접속 성공 (%s:%d / %s)\n", config.Host.c_str(), config.Port, config.Database.c_str());

		if (Connect(ip_, port_) == false)
		{
			printf("Redis 접속 실패\n");
			return false;
		}

		mIsTaskRun = true;
		mTaskThread = std::thread([this]() { TaskProcessThread(); });

		printf("DB 스레드 동작 중...\n");
		return true;
	}

	void End()
	{
		mIsTaskRun = false;

		if (mTaskThread.joinable())
		{
			mTaskThread.join();
		}
	}

	void PushTask(RedisTask task_)
	{
		std::lock_guard<std::mutex> guard(mReqLock);
		mRequestTask.push_back(task_);
	}

	RedisTask TakeResponseTask()
	{
		std::lock_guard<std::mutex> guard(mResLock);

		if (mResponseTask.empty())
		{
			return RedisTask();
		}

		auto task = mResponseTask.front();
		mResponseTask.pop_front();

		return task;
	}


private:
	bool Connect(std::string ip_, UINT16 port_)
	{
		if (mConn.connect(ip_, port_) == false)
		{
			std::cout << "connect error " << mConn.getErrorStr() << std::endl;
			return false;
		}

		std::cout << "connect success !!!" << std::endl;
		return true;
	}

	bool CreateTables()
	{
		const char* statements[] =
		{
			"CREATE TABLE IF NOT EXISTS member ("
			"  m_no INT UNSIGNED NOT NULL AUTO_INCREMENT,"
			"  user_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,"
			"  password CHAR(64) CHARACTER SET ascii NOT NULL,"
			"  salt CHAR(16) CHARACTER SET ascii NOT NULL,"
			"  nickname VARCHAR(36) NOT NULL,"
			"  created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,"
			"  PRIMARY KEY (m_no),"
			"  UNIQUE KEY uq_member_user_id (user_id),"
			"  UNIQUE KEY uq_member_nickname (nickname)"
			") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

			"CREATE TABLE IF NOT EXISTS member_stat ("
			"  m_no INT UNSIGNED NOT NULL,"
			"  win INT UNSIGNED NOT NULL DEFAULT 0,"
			"  lose INT UNSIGNED NOT NULL DEFAULT 0,"
			"  best_score INT UNSIGNED NOT NULL DEFAULT 0,"
			"  PRIMARY KEY (m_no),"
			"  CONSTRAINT fk_stat_member FOREIGN KEY (m_no) REFERENCES member (m_no) ON DELETE CASCADE"
			") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

			"CREATE TABLE IF NOT EXISTS login_log ("
			"  l_no BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,"
			"  m_no INT UNSIGNED NOT NULL,"
			"  login_time DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,"
			"  PRIMARY KEY (l_no),"
			"  KEY ix_login_member (m_no, login_time),"
			"  CONSTRAINT fk_login_member FOREIGN KEY (m_no) REFERENCES member (m_no) ON DELETE CASCADE"
			") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

			"CREATE TABLE IF NOT EXISTS game_record ("
			"  g_no BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,"
			"  m_no1 INT UNSIGNED NOT NULL,"
			"  m_no2 INT UNSIGNED NULL,"				// NPC 와 한 판이면 NULL
			"  is_npc TINYINT(1) NOT NULL DEFAULT 0,"
			"  winner_no INT UNSIGNED NULL,"			// 이긴 회원. NPC 가 이겼으면 NULL
			"  score1 INT UNSIGNED NOT NULL DEFAULT 0,"
			"  score2 INT UNSIGNED NOT NULL DEFAULT 0,"
			"  played_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,"
			"  PRIMARY KEY (g_no),"
			"  KEY ix_game_m1 (m_no1, played_at),"
			"  KEY ix_game_m2 (m_no2, played_at),"
			"  CONSTRAINT fk_game_m1 FOREIGN KEY (m_no1) REFERENCES member (m_no) ON DELETE CASCADE,"
			"  CONSTRAINT fk_game_m2 FOREIGN KEY (m_no2) REFERENCES member (m_no) ON DELETE CASCADE"
			") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

			// 전적 + 승률 보기 (승률은 저장하지 않고 승 · 패에서 계산한다)
			"CREATE OR REPLACE VIEW v_member_record AS "
			"SELECT m.m_no, m.user_id, m.nickname, s.win, s.lose, s.best_score,"
			"       IF(s.win + s.lose = 0, 0, ROUND(s.win * 100 / (s.win + s.lose), 2)) AS win_rate "
			"FROM member m JOIN member_stat s ON s.m_no = m.m_no",
		};

		for (const char* sql : statements)
		{
			if (mDB.Execute(sql) == false)
			{
				printf("[MySQL] 테이블 준비 실패 : %s\n", mDB.LastError());
				return false;
			}
		}
		return true;
	}

	void TaskProcessThread()
	{
		// 디버거의 "스레드" 창에 이름이 보이도록 한다.
		SetThreadDescription(GetCurrentThread(), L"DB");

		printf("DB 스레드 시작...\n");

		while (mIsTaskRun)
		{
			bool isIdle = true;

			if (auto task = TakeRequestTask(); task.TaskID != RedisTaskID::INVALID)
			{
				isIdle = false;

				switch (task.TaskID)
				{
				case RedisTaskID::REQUEST_LOGIN:
					ProcessLogin(task);
					break;
				case RedisTaskID::REQUEST_REGISTER:
					ProcessRegister(task);
					break;
				case RedisTaskID::REQUEST_SAVE_RESULT:
					ProcessSaveResult(task);
					break;
				case RedisTaskID::REQUEST_RECORD:
					ProcessRecord(task);
					break;
				default:
					break;
				}

				task.Release();
			}

			if (isIdle)
			{
				std::this_thread::sleep_for(std::chrono::milliseconds(1));
			}
		}

		printf("DB 스레드 종료\n");
	}

	// 비밀번호는 그대로 저장하지 않는다 : SHA2(salt + 비밀번호). 비교도 MySQL 이 한다.
	void ProcessLogin(RedisTask& task_)
	{
		auto pRequest = (RedisLoginReq*)task_.pData;

		RedisLoginRes bodyData;
		bodyData.Result = (UINT16)ERROR_CODE::LOGIN_USER_INVALID_PW;
		CopyMemory(bodyData.UserID, pRequest->UserID, sizeof(bodyData.UserID));

		std::string id = mDB.Escape(pRequest->UserID);
		std::string pw = mDB.Escape(pRequest->UserPW);

		MySQLConn::Rows rows;
		if (mDB.Query("SELECT m_no, nickname FROM member WHERE user_id = '" + id + "' AND password = SHA2(CONCAT(salt, '" + pw + "'), 256)", rows) == false)
		{
			printf("[MySQL] 로그인 조회 실패 : %s\n", mDB.LastError());
			bodyData.Result = (UINT16)ERROR_CODE::DB_FAIL;
		}
		else if (rows.empty() == false)
		{
			bodyData.Result = (UINT16)ERROR_CODE::NONE;
			CopyFixedString(bodyData.Nickname, sizeof(bodyData.Nickname), rows[0][1].c_str());

			// 로그인 기록
			if (mDB.Execute("INSERT INTO login_log (m_no) VALUES (" + rows[0][0] + ")") == false)
			{
				printf("[MySQL] 로그인 기록 실패 : %s\n", mDB.LastError());
			}

			UINT32 best = 0;
			ReadRecord(pRequest->UserID, bodyData.Win, bodyData.Lose, best);
		}

		PushResponse(task_.UserIndex, RedisTaskID::RESPONSE_LOGIN, (char*)&bodyData, sizeof(bodyData));
	}

	// ID · 닉네임 중복은 UNIQUE 키가 막는다. (확인과 저장이 한 번에 일어나서 동시에 가입해도 안전)
	// 닉네임 열은 대소문자를 구분하지 않는 정렬이라 영문 대소문자만 다른 닉네임도 같은 것으로 본다.
	void ProcessRegister(RedisTask& task_)
	{
		auto pRequest = (RedisRegisterReq*)task_.pData;

		RedisRegisterRes bodyData;
		bodyData.Result = (UINT16)ERROR_CODE::DB_FAIL;

		std::string id = mDB.Escape(pRequest->UserID);
		std::string pw = mDB.Escape(pRequest->UserPW);
		std::string nickname = mDB.Escape(pRequest->Nickname);
		std::string salt = MakeSalt();

		if (mDB.Execute("START TRANSACTION"))
		{
			bool ok = mDB.Execute("INSERT INTO member (user_id, password, salt, nickname) VALUES ('" + id + "', SHA2(CONCAT('" + salt + "', '" + pw + "'), 256), '" + salt + "', '" + nickname + "')");
			if (ok)
			{
				ok = mDB.Execute("INSERT INTO member_stat (m_no) VALUES (" + std::to_string(mDB.LastInsertId()) + ")");
			}

			if (ok && mDB.Execute("COMMIT"))
			{
				bodyData.Result = (UINT16)ERROR_CODE::NONE;
			}
			else
			{
				// 어느 UNIQUE 키에 걸렸는지는 오류 문구의 키 이름으로 가린다
				if (mDB.LastErrno() == MySQLConn::ERR_DUPLICATE)
				{
					bool isNickname = strstr(mDB.LastError(), "uq_member_nickname") != nullptr;
					bodyData.Result = (UINT16)(isNickname ? ERROR_CODE::REGISTER_NICKNAME_ALREADY : ERROR_CODE::REGISTER_ID_ALREADY);
				}
				else
				{
					printf("[MySQL] 회원가입 실패 : %s\n", mDB.LastError());
				}
				mDB.Execute("ROLLBACK");
			}
		}

		PushResponse(task_.UserIndex, RedisTaskID::RESPONSE_REGISTER, (char*)&bodyData, sizeof(bodyData));
	}

	static std::string MakeSalt()
	{
		static const char HEX[] = "0123456789abcdef";
		std::random_device device;
		std::string salt;
		for (int i = 0; i < 16; ++i)
		{
			salt += HEX[device() % 16];
		}
		return salt;
	}

	// 한 판의 기록(game_record)과 집계(member_stat)를 한 트랜잭션으로 저장한다. 하나라도 실패하면 전부 되돌린다.
	// ID 가 비어 있는 쪽은 NPC 다. NPC 와 한 판은 기록은 남기되 승 · 패 집계에는 넣지 않는다. (최고 점수만 갱신)
	void ProcessSaveResult(RedisTask& task_)
	{
		auto pRequest = (RedisSaveResultReq*)task_.pData;

		bool winnerIsNpc = pRequest->WinnerID[0] == '\0';
		bool loserIsNpc = pRequest->LoserID[0] == '\0';
		if (winnerIsNpc && loserIsNpc)
		{
			return;
		}

		std::string winner = mDB.Escape(pRequest->WinnerID);
		std::string loser = mDB.Escape(pRequest->LoserID);
		std::string winnerScore = std::to_string(pRequest->WinnerScore);
		std::string loserScore = std::to_string(pRequest->LoserScore);

		bool ok = mDB.Execute("START TRANSACTION");
		if (ok && (winnerIsNpc || loserIsNpc))
		{
			const std::string& human = winnerIsNpc ? loser : winner;
			const std::string& humanScore = winnerIsNpc ? loserScore : winnerScore;
			const std::string& npcScore = winnerIsNpc ? winnerScore : loserScore;

			ok = mDB.Execute("INSERT INTO game_record (m_no1, m_no2, is_npc, winner_no, score1, score2) "
				"SELECT m_no, NULL, 1, " + std::string(winnerIsNpc ? "NULL" : "m_no") + ", " + humanScore + ", " + npcScore +
				" FROM member WHERE user_id = '" + human + "'") && mDB.AffectedRows() == 1;
			ok = ok && UpdateStat(human, "", humanScore);
		}
		else if (ok)
		{
			ok = mDB.Execute("INSERT INTO game_record (m_no1, m_no2, is_npc, winner_no, score1, score2) "
				"SELECT w.m_no, l.m_no, 0, w.m_no, " + winnerScore + ", " + loserScore +
				" FROM member w, member l WHERE w.user_id = '" + winner + "' AND l.user_id = '" + loser + "'") && mDB.AffectedRows() == 1;
			ok = ok && UpdateStat(winner, "s.win = s.win + 1, ", winnerScore);
			ok = ok && UpdateStat(loser, "s.lose = s.lose + 1, ", loserScore);
		}

		if (ok && mDB.Execute("COMMIT"))
		{
			printf("[MySQL] 결과 저장. 승(%s) 패(%s)\n", winnerIsNpc ? "NPC" : pRequest->WinnerID, loserIsNpc ? "NPC" : pRequest->LoserID);
		}
		else
		{
			printf("[MySQL] 결과 저장 실패 : %s\n", mDB.LastError());
			mDB.Execute("ROLLBACK");
		}

		// 캐시는 지워 둔다. 다음에 읽을 때 MySQL 값으로 다시 채워진다.
		if (winnerIsNpc == false) RunCommand("DEL %s", (RedisKey::RECORD_PREFIX + pRequest->WinnerID).c_str());
		if (loserIsNpc == false) RunCommand("DEL %s", (RedisKey::RECORD_PREFIX + pRequest->LoserID).c_str());
	}

	bool UpdateStat(const std::string& escapedID_, const char* countSql_, const std::string& score_)
	{
		return mDB.Execute("UPDATE member_stat s JOIN member m ON m.m_no = s.m_no SET " + std::string(countSql_) +
			"s.best_score = GREATEST(s.best_score, " + score_ + ") WHERE m.user_id = '" + escapedID_ + "'");
	}

	void ProcessRecord(RedisTask& task_)
	{
		auto pRequest = (RedisRecordReq*)task_.pData;

		RedisRecordRes bodyData;
		if (ReadRecord(pRequest->UserID, bodyData.Win, bodyData.Lose, bodyData.BestScore) == false)
		{
			bodyData.Result = (UINT16)ERROR_CODE::DB_FAIL;
		}

		PushResponse(task_.UserIndex, RedisTaskID::RESPONSE_RECORD, (char*)&bodyData, sizeof(bodyData));
	}

	// 전적 읽기 : 캐시(Redis)에 있으면 그것을 쓰고, 없으면 MySQL 에서 읽어 캐시에 올린다.
	bool ReadRecord(const char* userID_, UINT32& win_, UINT32& lose_, UINT32& best_)
	{
		std::string key = RedisKey::RECORD_PREFIX + userID_;
		if (ReadRecordCache(key, win_, lose_, best_))
		{
			return true;
		}

		MySQLConn::Rows rows;
		if (mDB.Query("SELECT s.win, s.lose, s.best_score FROM member_stat s JOIN member m ON m.m_no = s.m_no "
			"WHERE m.user_id = '" + mDB.Escape(userID_) + "'", rows) == false)
		{
			printf("[MySQL] 전적 조회 실패 : %s\n", mDB.LastError());
			return false;
		}

		if (rows.empty() == false)
		{
			win_ = (UINT32)strtoul(rows[0][0].c_str(), nullptr, 10);
			lose_ = (UINT32)strtoul(rows[0][1].c_str(), nullptr, 10);
			best_ = (UINT32)strtoul(rows[0][2].c_str(), nullptr, 10);
		}

		RunCommand("HSET %s win %u lose %u best %u", key.c_str(), win_, lose_, best_);
		RunCommand("EXPIRE %s %d", key.c_str(), RedisKey::RECORD_CACHE_SEC);
		return true;
	}

	// HGETALL 결과는 [필드, 값, 필드, 값, ...]. 키가 없으면 빈 배열 → 캐시에 없음
	bool ReadRecordCache(const std::string& key_, UINT32& win_, UINT32& lose_, UINT32& best_)
	{
		auto reply = (redisReply*)mConn.redisCmd("HGETALL %s", key_.c_str());

		bool hit = reply != nullptr && reply->type == REDIS_REPLY_ARRAY && reply->elements >= 2;
		if (hit)
		{
			for (size_t i = 0; i + 1 < reply->elements; i += 2)
			{
				std::string field = reply->element[i]->str;
				UINT32 value = (UINT32)strtoul(reply->element[i + 1]->str, nullptr, 10);

				if (field == "win") win_ = value;
				else if (field == "lose") lose_ = value;
				else if (field == "best") best_ = value;
			}
		}

		if (reply != nullptr)
		{
			freeReplyObject(reply);
		}
		return hit;
	}

	// 결과 값이 필요 없는 명령. 실패하면 로그만 남긴다.
	template<typename... Args>
	void RunCommand(const char* format_, Args... args_)
	{
		auto reply = (redisReply*)mConn.redisCmd(format_, args_...);
		if (reply == nullptr || reply->type == REDIS_REPLY_ERROR)
		{
			printf("[Redis] 명령 실패 : %s\n", format_);
		}

		if (reply != nullptr)
		{
			freeReplyObject(reply);
		}
	}

	RedisTask TakeRequestTask()
	{
		std::lock_guard<std::mutex> guard(mReqLock);

		if (mRequestTask.empty())
		{
			return RedisTask();
		}

		auto task = mRequestTask.front();
		mRequestTask.pop_front();

		return task;
	}

	void PushResponse(UINT32 userIndex_, RedisTaskID taskID_, char* pBody_, UINT16 bodySize_)
	{
		RedisTask resTask;
		resTask.UserIndex = userIndex_;
		resTask.TaskID = taskID_;
		resTask.DataSize = bodySize_;
		resTask.pData = new char[bodySize_];
		CopyMemory(resTask.pData, pBody_, bodySize_);

		std::lock_guard<std::mutex> guard(mResLock);
		mResponseTask.push_back(resTask);
	}


	MySQLConn mDB;				// 원본
	RedisCpp::CRedisConn mConn;	// 캐시

	bool mIsTaskRun = false;
	std::thread mTaskThread;

	std::mutex mReqLock;
	std::deque<RedisTask> mRequestTask;

	std::mutex mResLock;
	std::deque<RedisTask> mResponseTask;
};
