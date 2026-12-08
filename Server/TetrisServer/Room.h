#pragma once
#include <vector>
#include <string>
#include <random>
#include <algorithm>
#include <functional>

#include "UserManager.h"
#include "Packet.h"
#include "GameRule.h"


// ID 칸(33바이트)에 복사한다. 끝(\0)까지만 복사하고 나머지는 0 으로 둔다.
inline void CopyUserID(char* dest_, const std::string& src_)
{
	CopyFixedString(dest_, MAX_USER_ID_LEN + 1, src_.c_str());
}

// 닉네임 칸(37바이트)에 복사한다.
inline void CopyNickname(char* dest_, const std::string& src_)
{
	CopyFixedString(dest_, MAX_NICKNAME_LEN + 1, src_.c_str());
}


// 1:1 대전 방. 수업 Room 에 '방 제목' 과 '게임 상태' 를 더했다.
// 누가 방을 만들면 열리고(제목이 생김), 마지막 사람이 나가면 닫힌다(제목이 지워짐).
// 게임 화면(블록 이동·줄 판정)은 각 클라이언트가 계산하고, 방은 아래만 맡는다.
//   - 두 사람이 준비하면 5초 카운트다운 뒤 같은 시드로 게임 시작
//   - 블록 고정 결과를 상대에게 전달
//   - 공격량 계산, 상쇄, 받을 쓰레기 블록 수(게이지) 관리
//   - 승패 판정과 결과 저장 요청
class Room
{
public:
	enum class STATE
	{
		WAITING = 0,	// 사람을 기다리거나 준비를 기다림
		COUNTDOWN = 1,	// 둘 다 준비함. 5초 뒤 시작 (준비 취소·퇴장하면 WAITING 으로)
		PLAYING = 2,	// 게임 중
	};

	Room() = default;
	~Room() = default;

	void Init(const INT32 roomNum_, const INT32 maxUserCount_)
	{
		mRoomNum = roomNum_;
		mMaxUserCount = maxUserCount_;
	}

	INT32 GetRoomNumber() const { return mRoomNum; }
	INT32 GetMaxUserCount() const { return mMaxUserCount; }
	INT32 GetCurrentUserCount() const { return (INT32)mPlayers.size(); }
	STATE GetState() const { return mState; }

	// 누가 만들어서 사람이 있는 방
	bool IsOpen() const { return mPlayers.empty() == false; }
	const std::string& GetTitle() const { return mTitle; }

	// 빈 방을 열고 만든 사람을 첫 번째로 넣는다
	UINT16 Open(const char* title_, User* host_)
	{
		if (IsOpen())
		{
			return (UINT16)ERROR_CODE::ENTER_ROOM_NO_EMPTY_ROOM;
		}

		mTitle = title_;
		mState = STATE::WAITING;
		return EnterUser(host_);
	}

	// 방 목록에 넣을 정보
	void FillRoomInfo(ROOM_INFO& info_) const
	{
		info_.RoomNumber = mRoomNum;
		CopyFixedString(info_.Title, sizeof(info_.Title), mTitle.c_str());
		CopyNickname(info_.HostNickname, mPlayers.empty() ? "" : mPlayers[0].pUser->GetNickname());
		info_.UserCount = (UINT8)mPlayers.size();
		info_.MaxUserCount = (UINT8)mMaxUserCount;
		info_.State = (UINT8)mState;
	}


	//------------------------------------------------------------ 입장 · 퇴장
	UINT16 EnterUser(User* user_)
	{
		if (mTitle.empty())
		{
			return (UINT16)ERROR_CODE::ROOM_INVALID_INDEX;
		}

		if (mState == STATE::PLAYING)
		{
			return (UINT16)ERROR_CODE::GAME_ALREADY_PLAYING;
		}

		if (GetCurrentUserCount() >= mMaxUserCount)
		{
			return (UINT16)ERROR_CODE::ENTER_ROOM_FULL_USER;
		}

		PlayerSlot slot;
		slot.pUser = user_;
		mPlayers.push_back(slot);

		user_->EnterRoom(mRoomNum);
		return (UINT16)ERROR_CODE::NONE;
	}

	// 입장 응답을 보낸 뒤에 부른다.
	// 먼저 있던 유저 정보를 들어온 유저에게 보내고, 들어온 유저를 방 전원(본인 포함)에게 알린다.
	void NotifyUserEnter(User* user_)
	{
		for (auto& slot : mPlayers)
		{
			if (slot.pUser == user_)
			{
				continue;
			}

			ROOM_USER_INFO_NOTIFY_PACKET infoNotify;
			infoNotify.UserUUID = slot.pUser->GetNetConnIdx();
			CopyNickname(infoNotify.Nickname, slot.pUser->GetNickname());
			infoNotify.IsReady = slot.IsReady ? 1 : 0;
			SendPacketFunc(user_->GetNetConnIdx(), sizeof(infoNotify), (char*)&infoNotify);
		}

		ROOM_NEW_USER_NOTIFY_PACKET newUserNotify;
		newUserNotify.UserUUID = user_->GetNetConnIdx();
		CopyNickname(newUserNotify.Nickname, user_->GetNickname());
		SendToAllUser(sizeof(newUserNotify), (char*)&newUserNotify, user_->GetNetConnIdx(), false);
	}

	// 게임 중에 나가면 남은 사람이 이긴다.
	void LeaveUser(User* leaveUser_)
	{
		auto slotIndex = FindSlotIndex(leaveUser_);
		if (slotIndex < 0)
		{
			return;
		}

		if (mState == STATE::PLAYING)
		{
			EndGame(GetOpponentIndex(slotIndex), GAME_END_REASON::LEAVE);
		}
		else if (mState == STATE::COUNTDOWN)
		{
			CancelCountdown();
		}

		ROOM_LEAVE_USER_NOTIFY_PACKET leaveNotify;
		leaveNotify.UserUUID = leaveUser_->GetNetConnIdx();
		CopyNickname(leaveNotify.Nickname, leaveUser_->GetNickname());

		// [수업 Ver.6 버그 수정] 목록에서 지우면 인원 수도 함께 줄어든다 (인원 = mPlayers.size())
		mPlayers.erase(mPlayers.begin() + slotIndex);
		leaveUser_->LeaveRoom();

		SendToAllUser(sizeof(leaveNotify), (char*)&leaveNotify, leaveUser_->GetNetConnIdx(), true);

		// 마지막 사람이 나가면 방을 닫는다
		if (mPlayers.empty())
		{
			printf("[Room %d] 방 닫힘 (%s)\n", mRoomNum, mTitle.c_str());
			mTitle.clear();
			mState = STATE::WAITING;
		}
	}


	//------------------------------------------------------------ 준비 · 시작
	UINT16 SetReady(User* user_, bool isReady_)
	{
		if (mState == STATE::PLAYING)
		{
			return (UINT16)ERROR_CODE::GAME_ALREADY_PLAYING;
		}

		auto slotIndex = FindSlotIndex(user_);
		if (slotIndex < 0)
		{
			return (UINT16)ERROR_CODE::GAME_INVALID_USER_STATUS;
		}

		mPlayers[slotIndex].IsReady = isReady_;

		// 카운트다운 중에 준비를 취소하면 시작을 멈춘다 (클라이언트는 READY_NOTIFY(0) 으로 알게 된다)
		if (mState == STATE::COUNTDOWN && isReady_ == false)
		{
			CancelCountdown();
		}
		return (UINT16)ERROR_CODE::NONE;
	}

	// 준비 응답을 보낸 뒤에 부른다
	void NotifyReady(User* user_)
	{
		auto slotIndex = FindSlotIndex(user_);
		if (slotIndex < 0)
		{
			return;
		}

		GAME_READY_NOTIFY_PACKET readyNotify;
		readyNotify.UserUUID = user_->GetNetConnIdx();
		readyNotify.IsReady = mPlayers[slotIndex].IsReady ? 1 : 0;
		SendToAllUser(sizeof(readyNotify), (char*)&readyNotify, user_->GetNetConnIdx(), false);
	}

	// 방이 꽉 차고 모두 준비했으면 카운트다운을 시작한다. 준비 응답을 보낸 뒤에 부른다.
	void TryStartCountdown()
	{
		if (mState != STATE::WAITING || GetCurrentUserCount() < mMaxUserCount)
		{
			return;
		}

		for (auto& slot : mPlayers)
		{
			if (slot.IsReady == false)
			{
				return;
			}
		}

		mState = STATE::COUNTDOWN;
		mStartTick = GetTickCount64() + GAME_START_DELAY_SEC * 1000;
		printf("[Room %d] 둘 다 준비. %d초 뒤 시작\n", mRoomNum, GAME_START_DELAY_SEC);

		GAME_COUNTDOWN_NOTIFY_PACKET countdownNotify;
		countdownNotify.Seconds = (UINT8)GAME_START_DELAY_SEC;
		SendToAllUser(sizeof(countdownNotify), (char*)&countdownNotify, -1, false);
	}

	// 로직 스레드가 계속 부른다. 카운트다운이 끝났으면 게임을 시작한다.
	void Update(UINT64 nowTick_)
	{
		if (mState == STATE::COUNTDOWN && nowTick_ >= mStartTick)
		{
			StartGame();
		}
	}


	//------------------------------------------------------------ 게임 진행
	// 블록 고정 검사. 통과하면 NONE 을 돌려준다. (응답을 먼저 보내고 ApplyPieceLock 을 부른다)
	UINT16 CheckPieceLock(User* user_, const PIECE_LOCK_REQUEST_PACKET& req_)
	{
		if (mState != STATE::PLAYING)
		{
			return (UINT16)ERROR_CODE::GAME_NOT_PLAYING;
		}

		auto myIndex = FindSlotIndex(user_);
		if (myIndex < 0)
		{
			return (UINT16)ERROR_CODE::GAME_INVALID_USER_STATUS;
		}

		// 1) 블록 검사 : 종류, 칸 위치, 지운 층 수
		if (req_.PieceType >= GameRule::PIECE_TYPE_COUNT)
		{
			return (UINT16)ERROR_CODE::GAME_INVALID_PIECE;
		}

		for (int i = 0; i < MAX_PIECE_CELLS; ++i)
		{
			if (GameRule::IsValidCell(req_.Cells[i]) == false)
			{
				return (UINT16)ERROR_CODE::GAME_INVALID_PIECE;
			}
		}

		int clearCount = req_.ClearSingle + req_.ClearDouble;
		if (clearCount > GameRule::WELL_HEIGHT + GameRule::SPAWN_MARGIN)
		{
			return (UINT16)ERROR_CODE::GAME_INVALID_PIECE;
		}

		// 2) 쓰레기 검사 : 줄을 지운 고정에서는 떨어지지 않고, 한 번에 최대 30개
		if (req_.GarbageCount > MAX_GARBAGE_DROP || (clearCount > 0 && req_.GarbageCount > 0))
		{
			return (UINT16)ERROR_CODE::GAME_INVALID_GARBAGE;
		}

		for (int i = 0; i < req_.GarbageCount; ++i)
		{
			if (req_.GarbageColumns[i] >= GameRule::COLUMN_COUNT)
			{
				return (UINT16)ERROR_CODE::GAME_INVALID_GARBAGE;
			}
		}

		return (UINT16)ERROR_CODE::NONE;
	}

	// 검사를 통과한 블록 고정을 반영한다. 상대에게 전달하고, 공격·상쇄·게이지를 처리한다.
	void ApplyPieceLock(User* user_, const PIECE_LOCK_REQUEST_PACKET& req_)
	{
		auto myIndex = FindSlotIndex(user_);
		auto opponentIndex = GetOpponentIndex(myIndex);
		auto& me = mPlayers[myIndex];
		auto& opponent = mPlayers[opponentIndex];

		auto myPendingBefore = me.PendingBlocks;
		auto opponentPendingBefore = opponent.PendingBlocks;

		// 3) 떨어뜨린 쓰레기만큼 받을 양을 줄인다
		//    (게이지 통지가 늦게 도착해 클라이언트가 조금 더 떨어뜨렸어도 0 아래로 내려가지 않게 한다)
		me.PendingBlocks -= (std::min)((UINT16)req_.GarbageCount, me.PendingBlocks);

		// 4) 공격 : 먼저 내가 받을 양을 상쇄하고, 남은 만큼 상대 게이지에 쌓는다
		int attack = GameRule::CalcAttack(req_.ClearSingle, req_.ClearDouble, req_.ChainCount);
		int attackBlocks = attack * GameRule::GARBAGE_BLOCKS_PER_ATTACK;

		int offset = (std::min)(attackBlocks, (int)me.PendingBlocks);
		me.PendingBlocks -= (UINT16)offset;
		attackBlocks -= offset;
		opponent.PendingBlocks = (UINT16)(std::min)((int)opponent.PendingBlocks + attackBlocks, MAX_PENDING_BLOCKS);

		me.Score = req_.Score;

		// 5) 상대에게 내 블록 고정 결과를 그대로 전달 (상대 화면 갱신용)
		PIECE_LOCK_NOTIFY_PACKET lockNotify;
		lockNotify.UserUUID = user_->GetNetConnIdx();
		lockNotify.PieceType = req_.PieceType;
		CopyMemory(lockNotify.Cells, req_.Cells, sizeof(lockNotify.Cells));
		lockNotify.ClearSingle = req_.ClearSingle;
		lockNotify.ClearDouble = req_.ClearDouble;
		lockNotify.ChainCount = req_.ChainCount;
		lockNotify.GarbageCount = req_.GarbageCount;
		CopyMemory(lockNotify.GarbageColumns, req_.GarbageColumns, sizeof(lockNotify.GarbageColumns));
		lockNotify.Score = req_.Score;
		lockNotify.Lines = req_.Lines;
		lockNotify.Level = req_.Level;
		lockNotify.AttackSent = (UINT16)attack;
		SendPacketFunc(opponent.pUser->GetNetConnIdx(), sizeof(lockNotify), (char*)&lockNotify);

		// 6) 게이지가 바뀐 사람만 두 사람 모두에게 알린다
		if (me.PendingBlocks != myPendingBefore)
		{
			NotifyGarbageGauge(me);
		}
		if (opponent.PendingBlocks != opponentPendingBefore)
		{
			NotifyGarbageGauge(opponent);
		}
	}

	// 꼭대기를 넘은 사람이 보낸다. 먼저 도착한 쪽이 진다.
	UINT16 OnGameOver(User* user_, UINT32 score_)
	{
		if (mState != STATE::PLAYING)
		{
			return (UINT16)ERROR_CODE::GAME_NOT_PLAYING;
		}

		auto myIndex = FindSlotIndex(user_);
		if (myIndex < 0)
		{
			return (UINT16)ERROR_CODE::GAME_INVALID_USER_STATUS;
		}

		mPlayers[myIndex].Score = score_;
		EndGame(GetOpponentIndex(myIndex), GAME_END_REASON::TOP_OUT);
		return (UINT16)ERROR_CODE::NONE;
	}


	void SendToAllUser(const UINT16 dataSize_, char* data_, const INT32 passUserIndex_, bool exceptMe_)
	{
		for (auto& slot : mPlayers)
		{
			if (slot.pUser == nullptr)
			{
				continue;
			}

			if (exceptMe_ && slot.pUser->GetNetConnIdx() == passUserIndex_)
			{
				continue;
			}

			SendPacketFunc((UINT32)slot.pUser->GetNetConnIdx(), (UINT32)dataSize_, data_);
		}
	}


	std::function<void(UINT32, UINT32, char*)> SendPacketFunc;

	// 게임이 끝나면 부른다 : (이긴 ID, 진 ID, 이긴 쪽 점수, 진 쪽 점수) → PacketManager 가 Redis 에 저장 요청
	std::function<void(const std::string&, const std::string&, UINT32, UINT32)> GameResultFunc;


private:
	static const int MAX_PENDING_BLOCKS = 600;	// 게이지 상한 (UINT16 넘침 방지)
	static const int GAME_START_DELAY_SEC = 5;	// 둘 다 준비하고 게임이 시작되기까지

	struct PlayerSlot
	{
		User* pUser = nullptr;
		bool IsReady = false;
		UINT16 PendingBlocks = 0;	// 앞으로 받을 쓰레기 블록 수
		UINT32 Score = 0;			// 마지막으로 보고받은 점수
	};

	int FindSlotIndex(User* user_) const
	{
		for (int i = 0; i < (int)mPlayers.size(); ++i)
		{
			if (mPlayers[i].pUser == user_)
			{
				return i;
			}
		}
		return -1;
	}

	// 2인 방이므로 상대는 0 ↔ 1
	int GetOpponentIndex(int slotIndex_) const
	{
		return (slotIndex_ == 0) ? 1 : 0;
	}

	void CancelCountdown()
	{
		mState = STATE::WAITING;
		printf("[Room %d] 카운트다운 취소\n", mRoomNum);
	}

	void StartGame()
	{
		mState = STATE::PLAYING;

		UINT32 seed = mRandom();
		printf("[Room %d] 게임 시작. seed(%u)\n", mRoomNum, seed);

		for (auto& slot : mPlayers)
		{
			slot.IsReady = false;
			slot.PendingBlocks = 0;
			slot.Score = 0;
		}

		for (int i = 0; i < (int)mPlayers.size(); ++i)
		{
			auto pOpponent = mPlayers[GetOpponentIndex(i)].pUser;

			GAME_START_NOTIFY_PACKET startNotify;
			startNotify.Seed = seed;
			startNotify.OpponentUUID = pOpponent->GetNetConnIdx();
			CopyNickname(startNotify.OpponentNickname, pOpponent->GetNickname());
			SendPacketFunc(mPlayers[i].pUser->GetNetConnIdx(), sizeof(startNotify), (char*)&startNotify);
		}
	}

	void EndGame(int winnerIndex_, GAME_END_REASON reason_)
	{
		auto& winner = mPlayers[winnerIndex_];
		auto& loser = mPlayers[GetOpponentIndex(winnerIndex_)];

		printf("[Room %d] 게임 종료. 승자(%s) 패자(%s) 이유(%d)\n", mRoomNum,
			winner.pUser->GetUserId().c_str(), loser.pUser->GetUserId().c_str(), (int)reason_);

		GAME_END_NOTIFY_PACKET endNotify;
		endNotify.WinnerUUID = winner.pUser->GetNetConnIdx();
		CopyNickname(endNotify.WinnerNickname, winner.pUser->GetNickname());
		endNotify.Reason = (UINT8)reason_;

		// 나간(끊긴) 사람에게는 보내지 않는다
		bool exceptLoser = (reason_ == GAME_END_REASON::LEAVE);
		SendToAllUser(sizeof(endNotify), (char*)&endNotify, loser.pUser->GetNetConnIdx(), exceptLoser);

		if (GameResultFunc)
		{
			GameResultFunc(winner.pUser->GetUserId(), loser.pUser->GetUserId(), winner.Score, loser.Score);
		}

		mState = STATE::WAITING;
		for (auto& slot : mPlayers)
		{
			slot.IsReady = false;
			slot.PendingBlocks = 0;
		}
	}

	void NotifyGarbageGauge(const PlayerSlot& slot_)
	{
		GARBAGE_GAUGE_UPDATE_PACKET gaugeUpdate;
		gaugeUpdate.UserUUID = slot_.pUser->GetNetConnIdx();
		gaugeUpdate.PendingBlocks = slot_.PendingBlocks;
		SendToAllUser(sizeof(gaugeUpdate), (char*)&gaugeUpdate, 0, false);
	}


	INT32 mRoomNum = -1;
	INT32 mMaxUserCount = 0;
	std::string mTitle;	// 비어 있으면 닫힌 방

	STATE mState = STATE::WAITING;
	UINT64 mStartTick = 0;	// 카운트다운이 끝나는 시각 (GetTickCount64 기준)
	std::vector<PlayerSlot> mPlayers;

	std::mt19937 mRandom{ std::random_device{}() };
};
