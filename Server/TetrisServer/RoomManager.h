#pragma once
#include "Room.h"

// 방 목록 관리 (수업 RoomManager 에 방 만들기 · 방 목록을 더했다)
class RoomManager
{
public:
	RoomManager() = default;
	~RoomManager() = default;

	void Init(const INT32 beginRoomNumber_, const INT32 maxRoomCount_, const INT32 maxRoomUserCount_)
	{
		mBeginRoomNumber = beginRoomNumber_;
		mMaxRoomCount = maxRoomCount_;
		mEndRoomNumber = beginRoomNumber_ + maxRoomCount_;

		mRoomList = std::vector<Room*>(maxRoomCount_);

		for (auto i = 0; i < maxRoomCount_; i++)
		{
			mRoomList[i] = new Room();
			mRoomList[i]->SendPacketFunc = SendPacketFunc;
			mRoomList[i]->GameResultFunc = GameResultFunc;
			mRoomList[i]->Init((i + beginRoomNumber_), maxRoomUserCount_);
		}
	}

	UINT GetMaxRoomCount() { return mMaxRoomCount; }

	// 방 목록에서 고른 방에 들어간다. 닫힌 방이면 ROOM_INVALID_INDEX
	UINT16 EnterUser(INT32 roomNumber_, User* user_)
	{
		auto pRoom = GetRoomByNumber(roomNumber_);
		if (pRoom == nullptr)
		{
			return (UINT16)ERROR_CODE::ROOM_INVALID_INDEX;
		}
		return pRoom->EnterUser(user_);
	}

	// 닫혀 있는 방 하나를 열고 만든 사람을 넣는다. 만든 방 번호를 createdRoomNumber_ 에 담는다.
	UINT16 CreateRoom(const char* title_, User* host_, INT32& createdRoomNumber_)
	{
		createdRoomNumber_ = -1;

		for (auto pRoom : mRoomList)
		{
			if (pRoom->IsOpen() == false)
			{
				auto result = pRoom->Open(title_, host_);
				if (result == (UINT16)ERROR_CODE::NONE)
				{
					createdRoomNumber_ = pRoom->GetRoomNumber();
				}
				return result;
			}
		}
		return (UINT16)ERROR_CODE::ENTER_ROOM_NO_EMPTY_ROOM;
	}

	// 열려 있는 방만 담는다 (방 번호 순)
	void FillRoomList(ROOM_LIST_RESPONSE_PACKET& packet_)
	{
		packet_.RoomCount = 0;
		for (auto pRoom : mRoomList)
		{
			if (pRoom->IsOpen() && packet_.RoomCount < MAX_ROOM_LIST)
			{
				pRoom->FillRoomInfo(packet_.Rooms[packet_.RoomCount]);
				++packet_.RoomCount;
			}
		}
	}

	INT16 LeaveUser(INT32 roomNumber_, User* user_)
	{
		auto pRoom = GetRoomByNumber(roomNumber_);
		if (pRoom == nullptr)
		{
			return (INT16)ERROR_CODE::ROOM_INVALID_INDEX;
		}

		pRoom->LeaveUser(user_);
		return (INT16)ERROR_CODE::NONE;
	}

	// 로직 스레드가 매 반복마다 부른다 (카운트다운 확인)
	void Update()
	{
		auto nowTick = GetTickCount64();
		for (auto pRoom : mRoomList)
		{
			pRoom->Update(nowTick);
		}
	}

	Room* GetRoomByNumber(INT32 number_)
	{
		if (number_ < mBeginRoomNumber || number_ >= mEndRoomNumber)
		{
			return nullptr;
		}

		auto index = (number_ - mBeginRoomNumber);
		return mRoomList[index];
	}


	std::function<void(UINT32, UINT16, char*)> SendPacketFunc;
	std::function<void(const std::string&, const std::string&, UINT32, UINT32)> GameResultFunc;


private:
	std::vector<Room*> mRoomList;
	INT32 mBeginRoomNumber = 0;
	INT32 mEndRoomNumber = 0;
	INT32 mMaxRoomCount = 0;
};
