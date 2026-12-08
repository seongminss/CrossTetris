#pragma once
#include <string>
#include <mutex>

#include "Packet.h"

// 접속 하나 = User 하나. 접속 번호(clientIndex)가 곧 UserUUID 다. (수업 Ver.6 User 와 같은 구조)
class User
{
	static const UINT32 PACKET_DATA_BUFFER_SIZE = 8096;
	static const UINT32 MAX_PACKET_SIZE = 1024;	// 이 서버에서 가장 큰 패킷보다 넉넉하게

public:
	enum class DOMAIN_STATE
	{
		NONE = 0,	// 접속만 함
		LOGIN = 1,	// 로그인함 (로비)
		ROOM = 2	// 방에 있음
	};


	User() = default;
	~User() = default;

	void Init(const INT32 index)
	{
		mIndex = index;
		mPakcetDataBuffer = new char[PACKET_DATA_BUFFER_SIZE];
		mProcessBuffer = new char[MAX_PACKET_SIZE];
	}

	// 로그인·방 상태만 지운다. 받기 버퍼는 ResetPacketBuffer 가 따로 지운다.
	void Clear()
	{
		mRoomIndex = -1;
		mUserID = "";
		mNickname = "";
		mWin = 0;
		mLose = 0;
		mCurDomainState = DOMAIN_STATE::NONE;
		mIsLoginRequested = false;
	}

	// Redis 에 로그인 확인을 맡긴 상태. 결과가 오기 전에 접속이 끊기면 Clear 로 false 가 되어
	// 늦게 도착한 결과를 버릴 수 있다. 같은 연결에서 로그인 요청을 두 번 보내는 것도 막는다.
	void SetLoginRequested(bool value_) { mIsLoginRequested = value_; }
	bool IsLoginRequested() const { return mIsLoginRequested; }

	void SetLogin(const char* userID_, const char* nickname_)
	{
		mCurDomainState = DOMAIN_STATE::LOGIN;
		mUserID = userID_;
		mNickname = nickname_;
	}

	void EnterRoom(INT32 roomIndex_)
	{
		mRoomIndex = roomIndex_;
		mCurDomainState = DOMAIN_STATE::ROOM;
	}

	// [수업 Ver.6 버그 수정] 나갈 때 방 번호도 지운다. (지우지 않으면 나간 방의 알림을 계속 받는다)
	void LeaveRoom()
	{
		mRoomIndex = -1;
		mCurDomainState = DOMAIN_STATE::LOGIN;
	}

	INT32 GetCurrentRoom() const { return mRoomIndex; }

	// 전적 (로그인할 때 Redis 에서 읽고, 게임이 끝나면 여기서도 같이 올린다)
	void SetRecord(UINT32 win_, UINT32 lose_) { mWin = win_; mLose = lose_; }
	void AddWin() { ++mWin; }
	void AddLose() { ++mLose; }
	UINT32 GetWin() const { return mWin; }
	UINT32 GetLose() const { return mLose; }

	INT32 GetNetConnIdx() const { return mIndex; }

	std::string GetUserId() const { return mUserID; }

	std::string GetNickname() const { return mNickname; }

	DOMAIN_STATE GetDomainState() const { return mCurDomainState; }


	// [수업 코드의 TODO 해결] SetPacketData 는 IOCP Worker 스레드, GetPacket 은 로직 스레드가 부른다.
	// 같은 버퍼를 두 스레드가 만지므로 락을 건다.
	void ResetPacketBuffer()
	{
		std::lock_guard<std::mutex> guard(mPacketLock);
		mPakcetDataBufferWPos = 0;
		mPakcetDataBufferRPos = 0;
	}

	void SetPacketData(const UINT32 dataSize_, char* pData_)
	{
		std::lock_guard<std::mutex> guard(mPacketLock);

		if ((mPakcetDataBufferWPos + dataSize_) >= PACKET_DATA_BUFFER_SIZE)
		{
			auto remainDataSize = mPakcetDataBufferWPos - mPakcetDataBufferRPos;

			if (remainDataSize > 0)
			{
				MoveMemory(&mPakcetDataBuffer[0], &mPakcetDataBuffer[mPakcetDataBufferRPos], remainDataSize);
				mPakcetDataBufferWPos = remainDataSize;
			}
			else
			{
				mPakcetDataBufferWPos = 0;
			}

			mPakcetDataBufferRPos = 0;
		}

		if ((mPakcetDataBufferWPos + dataSize_) >= PACKET_DATA_BUFFER_SIZE)
		{
			// 처리 못 한 데이터가 버퍼를 넘친다 : 잘못된 클라이언트. 버퍼를 비운다.
			printf("[User] 받기 버퍼 넘침. Index(%d)\n", mIndex);
			mPakcetDataBufferWPos = 0;
			mPakcetDataBufferRPos = 0;
			return;
		}

		CopyMemory(&mPakcetDataBuffer[mPakcetDataBufferWPos], pData_, dataSize_);
		mPakcetDataBufferWPos += dataSize_;
	}

	// 완성된 패킷이 있으면 하나 꺼낸다. 없으면 PacketId 가 0 인 PacketInfo 를 돌려준다.
	// 꺼낸 패킷은 mProcessBuffer 로 복사한다. (원본 위치는 Worker 가 다음 데이터를 받으며 옮길 수 있다)
	PacketInfo GetPacket()
	{
		std::lock_guard<std::mutex> guard(mPacketLock);

		UINT32 remainByte = mPakcetDataBufferWPos - mPakcetDataBufferRPos;

		if (remainByte < PACKET_HEADER_LENGTH)
		{
			return PacketInfo();
		}

		auto pHeader = (PACKET_HEADER*)&mPakcetDataBuffer[mPakcetDataBufferRPos];

		if (pHeader->PacketLength < PACKET_HEADER_LENGTH || pHeader->PacketLength > MAX_PACKET_SIZE)
		{
			// 길이가 말이 안 되는 패킷 : 이후 데이터는 해석할 수 없으므로 버린다.
			printf("[User] 잘못된 패킷 길이(%d). Index(%d)\n", pHeader->PacketLength, mIndex);
			mPakcetDataBufferWPos = 0;
			mPakcetDataBufferRPos = 0;
			return PacketInfo();
		}

		if (pHeader->PacketLength > remainByte)
		{
			return PacketInfo();
		}

		PacketInfo packetInfo;
		packetInfo.PacketId = pHeader->PacketId;
		packetInfo.DataSize = pHeader->PacketLength;

		CopyMemory(mProcessBuffer, &mPakcetDataBuffer[mPakcetDataBufferRPos], pHeader->PacketLength);
		packetInfo.pDataPtr = mProcessBuffer;

		mPakcetDataBufferRPos += pHeader->PacketLength;

		return packetInfo;
	}


private:
	INT32 mIndex = -1;

	INT32 mRoomIndex = -1;

	std::string mUserID;
	std::string mNickname;
	UINT32 mWin = 0;
	UINT32 mLose = 0;

	DOMAIN_STATE mCurDomainState = DOMAIN_STATE::NONE;
	bool mIsLoginRequested = false;

	std::mutex mPacketLock;
	UINT32 mPakcetDataBufferWPos = 0;
	UINT32 mPakcetDataBufferRPos = 0;
	char* mPakcetDataBuffer = nullptr;
	char* mProcessBuffer = nullptr;	// 로직 스레드만 쓴다
};
