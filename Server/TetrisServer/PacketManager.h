#pragma once

#include "Packet.h"

#include <unordered_map>
#include <deque>
#include <functional>
#include <thread>
#include <mutex>
#include <string>


class User;
class UserManager;
class RoomManager;
class RedisManager;

// 받은 패킷을 큐에 모아 로직 스레드 하나에서 순서대로 처리한다. (수업 Ver.6 / GameServer04 와 같은 구조)
class PacketManager {
public:
	PacketManager() = default;
	~PacketManager() = default;

	void Init(const UINT32 maxClient_);

	bool Run();

	void End();

	// IOCP Worker 스레드에서 부른다
	void ReceivePacketData(const UINT32 clientIndex_, const UINT32 size_, char* pData_);

	void ResetUserPacketBuffer(const UINT32 clientIndex_);

	void PushSystemPacket(PacketInfo packet_);

	std::function<void(UINT32, UINT32, char*)> SendPacketFunc;


private:
	void CreateCompent(const UINT32 maxClient_);

	void ClearConnectionInfo(INT32 clientIndex_);

	void EnqueuePacketData(const UINT32 clientIndex_);
	PacketInfo DequePacketData();

	PacketInfo DequeSystemPacketData();


	void ProcessPacket();

	void ProcessRecvPacket(const UINT32 clientIndex_, const UINT16 packetId_, const UINT16 packetSize_, char* pPacket_);

	// 접속
	void ProcessUserConnect(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessUserDisConnect(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);

	// 로그인 (Redis)
	void ProcessLogin(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessLoginDBResult(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessRegister(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessRegisterDBResult(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);

	static bool IsValidUserID(const char* userID_);
	static bool IsValidUserPW(const char* userPW_);
	static bool IsValidNickname(const char* nickname_);

	// 방
	void ProcessEnterRoom(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessLeaveRoom(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessCreateRoom(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessRoomList(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	static bool IsValidRoomTitle(const char* title_);

	// 채팅
	void ProcessChat(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);

	// 게임
	void ProcessGameReady(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessPlayerMove(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessUserList(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessPieceLock(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessGameOver(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);

	// 전적 (Redis)
	void ProcessRecord(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);
	void ProcessRecordDBResult(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_);

	// 게임이 끝나면 Room 이 부른다
	void RequestSaveGameResult(const std::string& winnerID_, const std::string& loserID_, UINT32 winnerScore_, UINT32 loserScore_);

	// 방에 있는 유저와 그 방을 찾는다. 방에 없으면 nullptr
	User* GetRoomUser(UINT32 clientIndex_);


	typedef void(PacketManager::* PROCESS_RECV_PACKET_FUNCTION)(UINT32, UINT16, char*);
	std::unordered_map<int, PROCESS_RECV_PACKET_FUNCTION> mRecvFuntionDictionary;

	UserManager* mUserManager = nullptr;
	RoomManager* mRoomManager = nullptr;
	RedisManager* mRedisMgr = nullptr;


	bool mIsRunProcessThread = false;

	std::thread mProcessThread;

	std::mutex mLock;

	std::deque<UINT32> mInComingPacketUserIndex;

	std::deque<PacketInfo> mSystemPacketQueue;
};
