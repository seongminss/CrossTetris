#pragma once

#include "RedisTaskDefine.h"
#include "ErrorCode.h"

#include "../thirdparty/CRedisConn.h"
#include <vector>
#include <deque>
#include <thread>
#include <mutex>
#include <string>
#include <cstdlib>

// Redis 키 설계
//   <UserID>                 문자열  비밀번호          (수업과 같음 : set test1 1234)
//   tetris:record:<UserID>   해시    win, lose, best   (전적)
namespace RedisKey
{
	const std::string RECORD_PREFIX = "tetris:record:";
}

// 로직 스레드가 PushTask 로 요청을 넣으면 Redis 스레드가 처리하고 결과를 응답 큐에 넣는다.
// 로직 스레드는 TakeResponseTask 로 꺼내 패킷처럼 처리한다. (수업 Ver.6 과 같은 구조)
class RedisManager
{
public:
	RedisManager() = default;
	~RedisManager() = default;

	// 연결이 하나뿐이므로 Redis 스레드도 하나만 쓴다. (여러 스레드가 연결 하나를 같이 쓰면 안 된다)
	bool Run(std::string ip_, UINT16 port_)
	{
		if (Connect(ip_, port_) == false)
		{
			printf("Redis 접속 실패\n");
			return false;
		}

		mIsTaskRun = true;
		mTaskThread = std::thread([this]() { TaskProcessThread(); });

		printf("Redis 동작 중...\n");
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

	void TaskProcessThread()
	{
		// 디버거의 "스레드" 창에 이름이 보이도록 한다.
		SetThreadDescription(GetCurrentThread(), L"Redis");

		printf("Redis 스레드 시작...\n");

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

		printf("Redis 스레드 종료\n");
	}

	// GET <ID> 값과 비밀번호 비교
	void ProcessLogin(RedisTask& task_)
	{
		auto pRequest = (RedisLoginReq*)task_.pData;

		RedisLoginRes bodyData;
		bodyData.Result = (UINT16)ERROR_CODE::LOGIN_USER_INVALID_PW;
		CopyMemory(bodyData.UserID, pRequest->UserID, sizeof(bodyData.UserID));

		std::string value;
		if (mConn.get(pRequest->UserID, value))
		{
			// [수업 Ver.6 버그 수정] 비교하기 전에 NONE 을 넣지 않는다. 비밀번호가 같을 때만 성공.
			if (value.compare(pRequest->UserPW) == 0)
			{
				bodyData.Result = (UINT16)ERROR_CODE::NONE;

				// 닉네임이 없는 옛 계정은 ID 를 닉네임으로 쓴다
				std::string nickname;
				if (mConn.get(NicknameKey(pRequest->UserID), nickname) == false || nickname.empty())
				{
					nickname = pRequest->UserID;
				}
				CopyFixedString(bodyData.Nickname, sizeof(bodyData.Nickname), nickname.c_str());

				UINT32 best = 0;
				ReadRecord(pRequest->UserID, bodyData.Win, bodyData.Lose, best);
			}
		}

		PushResponse(task_.UserIndex, RedisTaskID::RESPONSE_LOGIN, (char*)&bodyData, sizeof(bodyData));
	}

	// SET ... NX : 없을 때만 저장한다 (확인과 저장이 한 번에 일어나서 동시에 가입해도 안전)
	// 1) 닉네임 주인 자리를 먼저 잡고  2) ID 를 만든다. ID 가 이미 있으면 잡았던 닉네임을 돌려놓는다.
	void ProcessRegister(RedisTask& task_)
	{
		auto pRequest = (RedisRegisterReq*)task_.pData;

		RedisRegisterRes bodyData;
		bodyData.Result = (UINT16)SetIfNotExists(NicknameOwnerKey(pRequest->Nickname).c_str(), pRequest->UserID, ERROR_CODE::REGISTER_NICKNAME_ALREADY);

		if (bodyData.Result == (UINT16)ERROR_CODE::NONE)
		{
			bodyData.Result = (UINT16)SetIfNotExists(pRequest->UserID, pRequest->UserPW, ERROR_CODE::REGISTER_ID_ALREADY);
			if (bodyData.Result == (UINT16)ERROR_CODE::NONE)
			{
				RunCommand("SET %s %s", NicknameKey(pRequest->UserID).c_str(), pRequest->Nickname);
			}
			else
			{
				RunCommand("DEL %s", NicknameOwnerKey(pRequest->Nickname).c_str());
			}
		}

		PushResponse(task_.UserIndex, RedisTaskID::RESPONSE_REGISTER, (char*)&bodyData, sizeof(bodyData));
	}

	ERROR_CODE SetIfNotExists(const char* key_, const char* value_, ERROR_CODE existsError_)
	{
		ERROR_CODE result = ERROR_CODE::DB_FAIL;

		auto reply = (redisReply*)mConn.redisCmd("SET %s %s NX", key_, value_);
		if (reply != nullptr)
		{
			if (reply->type == REDIS_REPLY_STATUS)
			{
				result = ERROR_CODE::NONE;
			}
			else if (reply->type == REDIS_REPLY_NIL)
			{
				result = existsError_;
			}
			freeReplyObject(reply);
		}
		return result;
	}

	// 영문 닉네임은 대소문자를 구분하지 않고 같은 닉네임으로 본다
	static std::string NicknameOwnerKey(const char* nickname_)
	{
		std::string key = "tetris:nickowner:";
		for (const char* p = nickname_; *p != '\0'; ++p)
		{
			char c = *p;
			key += (c >= 'A' && c <= 'Z') ? (char)(c - 'A' + 'a') : c;
		}
		return key;
	}

	static std::string NicknameKey(const char* userID_)
	{
		return std::string("tetris:nick:") + userID_;
	}

	// 승 · 패 · 최고 점수 저장
	void ProcessSaveResult(RedisTask& task_)
	{
		auto pRequest = (RedisSaveResultReq*)task_.pData;

		std::string winnerKey = RedisKey::RECORD_PREFIX + pRequest->WinnerID;
		std::string loserKey = RedisKey::RECORD_PREFIX + pRequest->LoserID;

		RunCommand("HINCRBY %s win 1", winnerKey.c_str());
		RunCommand("HINCRBY %s lose 1", loserKey.c_str());
		UpdateBestScore(winnerKey, pRequest->WinnerScore);
		UpdateBestScore(loserKey, pRequest->LoserScore);

		printf("[Redis] 결과 저장. 승(%s) 패(%s)\n", pRequest->WinnerID, pRequest->LoserID);
	}

	// HGETALL tetris:record:<ID>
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

	// 결과는 [필드, 값, 필드, 값, ...]. 한 판도 안 했으면 빈 배열 → 0승 0패
	bool ReadRecord(const char* userID_, UINT32& win_, UINT32& lose_, UINT32& best_)
	{
		std::string key = RedisKey::RECORD_PREFIX + userID_;
		auto reply = (redisReply*)mConn.redisCmd("HGETALL %s", key.c_str());

		bool ok = reply != nullptr && reply->type == REDIS_REPLY_ARRAY;
		if (ok)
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
		return ok;
	}

	void UpdateBestScore(const std::string& key_, UINT32 score_)
	{
		std::string value;
		UINT32 best = 0;
		if (mConn.hget(key_, "best", value))
		{
			best = (UINT32)strtoul(value.c_str(), nullptr, 10);
		}

		if (score_ > best)
		{
			RunCommand("HSET %s best %u", key_.c_str(), score_);
		}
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


	RedisCpp::CRedisConn mConn;

	bool mIsTaskRun = false;
	std::thread mTaskThread;

	std::mutex mReqLock;
	std::deque<RedisTask> mRequestTask;

	std::mutex mResLock;
	std::deque<RedisTask> mResponseTask;
};
