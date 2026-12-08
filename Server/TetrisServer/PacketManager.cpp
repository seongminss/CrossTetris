#include <utility>
#include <cstring>
#include <cmath>


#include "UserManager.h"
#include "RoomManager.h"
#include "PacketManager.h"
#include "RedisManager.h"


void PacketManager::Init(const UINT32 maxClient_)
{
	mRecvFuntionDictionary = std::unordered_map<int, PROCESS_RECV_PACKET_FUNCTION>();

	// 시스템
	mRecvFuntionDictionary[(int)PACKET_ID::SYS_USER_CONNECT] = &PacketManager::ProcessUserConnect;
	mRecvFuntionDictionary[(int)PACKET_ID::SYS_USER_DISCONNECT] = &PacketManager::ProcessUserDisConnect;

	// 로그인
	mRecvFuntionDictionary[(int)PACKET_ID::LOGIN_REQUEST] = &PacketManager::ProcessLogin;
	mRecvFuntionDictionary[(int)RedisTaskID::RESPONSE_LOGIN] = &PacketManager::ProcessLoginDBResult;
	mRecvFuntionDictionary[(int)PACKET_ID::REGISTER_REQUEST] = &PacketManager::ProcessRegister;
	mRecvFuntionDictionary[(int)RedisTaskID::RESPONSE_REGISTER] = &PacketManager::ProcessRegisterDBResult;

	// 방
	mRecvFuntionDictionary[(int)PACKET_ID::ROOM_ENTER_REQUEST] = &PacketManager::ProcessEnterRoom;
	mRecvFuntionDictionary[(int)PACKET_ID::ROOM_LEAVE_REQUEST] = &PacketManager::ProcessLeaveRoom;
	mRecvFuntionDictionary[(int)PACKET_ID::ROOM_CREATE_REQUEST] = &PacketManager::ProcessCreateRoom;
	mRecvFuntionDictionary[(int)PACKET_ID::ROOM_LIST_REQUEST] = &PacketManager::ProcessRoomList;

	// 게임
	mRecvFuntionDictionary[(int)PACKET_ID::CHAT_REQUEST] = &PacketManager::ProcessChat;
	mRecvFuntionDictionary[(int)PACKET_ID::GAME_READY_REQUEST] = &PacketManager::ProcessGameReady;
	mRecvFuntionDictionary[(int)PACKET_ID::PLAYER_MOVE_REQUEST] = &PacketManager::ProcessPlayerMove;
	mRecvFuntionDictionary[(int)PACKET_ID::PIECE_LOCK_REQUEST] = &PacketManager::ProcessPieceLock;
	mRecvFuntionDictionary[(int)PACKET_ID::GAME_OVER_REQUEST] = &PacketManager::ProcessGameOver;

	// 전적
	mRecvFuntionDictionary[(int)PACKET_ID::RECORD_REQUEST] = &PacketManager::ProcessRecord;
	mRecvFuntionDictionary[(int)RedisTaskID::RESPONSE_RECORD] = &PacketManager::ProcessRecordDBResult;
	mRecvFuntionDictionary[(int)PACKET_ID::USER_LIST_REQUEST] = &PacketManager::ProcessUserList;

	CreateCompent(maxClient_);

	mRedisMgr = new RedisManager;
}

void PacketManager::CreateCompent(const UINT32 maxClient_)
{
	mUserManager = new UserManager;
	mUserManager->Init(maxClient_);

	// 1:1 대전이므로 방 정원은 2명. 방은 접속 가능 인원의 절반이면 모두 들어갈 수 있다.
	INT32 startRoomNummber = 0;
	INT32 maxRoomCount = (INT32)(maxClient_ / 2);
	INT32 maxRoomUserCount = 2;
	mRoomManager = new RoomManager;
	mRoomManager->SendPacketFunc = SendPacketFunc;
	mRoomManager->GameResultFunc = [this](const std::string& winnerID_, const std::string& loserID_, UINT32 winnerScore_, UINT32 loserScore_)
	{
		RequestSaveGameResult(winnerID_, loserID_, winnerScore_, loserScore_);
	};
	mRoomManager->Init(startRoomNummber, maxRoomCount, maxRoomUserCount);
}

bool PacketManager::Run()
{
	if (mRedisMgr->Run("127.0.0.1", 6379) == false)
	{
		return false;
	}

	mIsRunProcessThread = true;
	mProcessThread = std::thread([this]() { ProcessPacket(); });

	return true;
}

void PacketManager::End()
{
	mRedisMgr->End();

	mIsRunProcessThread = false;

	if (mProcessThread.joinable())
	{
		mProcessThread.join();
	}
}

void PacketManager::ClearConnectionInfo(INT32 clientIndex_)
{
	auto pReqUser = mUserManager->GetUserByConnIdx(clientIndex_);

	// 게임 중이었다면 Room::LeaveUser 안에서 상대의 승리로 끝난다
	if (pReqUser->GetDomainState() == User::DOMAIN_STATE::ROOM)
	{
		auto roomNum = pReqUser->GetCurrentRoom();
		mRoomManager->LeaveUser(roomNum, pReqUser);
	}

	mUserManager->DeleteUserInfo(pReqUser);
}

void PacketManager::ReceivePacketData(const UINT32 clientIndex_, const UINT32 size_, char* pData_)
{
	auto pUser = mUserManager->GetUserByConnIdx(clientIndex_);
	pUser->SetPacketData(size_, pData_);

	EnqueuePacketData(clientIndex_);
}

void PacketManager::ResetUserPacketBuffer(const UINT32 clientIndex_)
{
	auto pUser = mUserManager->GetUserByConnIdx(clientIndex_);
	pUser->ResetPacketBuffer();
}

void PacketManager::EnqueuePacketData(const UINT32 clientIndex_)
{
	std::lock_guard<std::mutex> guard(mLock);
	mInComingPacketUserIndex.push_back(clientIndex_);
}

PacketInfo PacketManager::DequePacketData()
{
	UINT32 userIndex = 0;

	{
		std::lock_guard<std::mutex> guard(mLock);
		if (mInComingPacketUserIndex.empty())
		{
			return PacketInfo();
		}

		userIndex = mInComingPacketUserIndex.front();
		mInComingPacketUserIndex.pop_front();
	}

	auto pUser = mUserManager->GetUserByConnIdx(userIndex);
	auto packetData = pUser->GetPacket();
	packetData.ClientIndex = userIndex;

	// [수업 코드 수정] 한 번 받은 데이터에 패킷이 두 개 이상 붙어 올 수 있다. (블록 고정 + 게임 오버 등)
	// 수업 코드는 받을 때마다 한 개만 꺼내서 나머지가 다음 수신까지 묶여 있었다.
	// 패킷을 하나 꺼냈으면 이 유저를 큐 뒤에 다시 넣어, 남은 패킷이 없을 때까지 계속 꺼낸다.
	if (packetData.DataSize != 0)
	{
		EnqueuePacketData(userIndex);
	}

	return packetData;
}

void PacketManager::PushSystemPacket(PacketInfo packet_)
{
	std::lock_guard<std::mutex> guard(mLock);
	mSystemPacketQueue.push_back(packet_);
}

PacketInfo PacketManager::DequeSystemPacketData()
{
	std::lock_guard<std::mutex> guard(mLock);
	if (mSystemPacketQueue.empty())
	{
		return PacketInfo();
	}

	auto packetData = mSystemPacketQueue.front();
	mSystemPacketQueue.pop_front();

	return packetData;
}


// 클라이언트가 보낼 수 있는 번호인가.
// [수업 코드 수정] 클라이언트가 시스템(11, 12)이나 DB 응답(1002 등) 번호를 보내면 서버 내부 함수가 불렸다.
static bool IsClientPacketId(UINT16 packetId_)
{
	return packetId_ > (UINT16)PACKET_ID::DB_END && packetId_ < (UINT16)RedisTaskID::REQUEST_LOGIN;
}

void PacketManager::ProcessPacket()
{
	// 디버거의 "스레드" 창에 이름이 보이도록 한다.
	SetThreadDescription(GetCurrentThread(), L"ProcessPacket (Logic)");

	while (mIsRunProcessThread)
	{
		bool isIdle = true;

		// 1) 접속 · 종료를 먼저 모두 처리한다. 끊긴 유저의 정리가 그 자리를 이어받은 새 유저의 패킷보다 앞서야 한다.
		while (true)
		{
			auto packetData = DequeSystemPacketData();
			if (packetData.PacketId == 0)
			{
				break;
			}

			isIdle = false;
			ProcessRecvPacket(packetData.ClientIndex, packetData.PacketId, packetData.DataSize, packetData.pDataPtr);
		}

		// 2) 클라이언트 패킷
		if (auto packetData = DequePacketData(); packetData.DataSize != 0)
		{
			isIdle = false;

			if (IsClientPacketId(packetData.PacketId))
			{
				ProcessRecvPacket(packetData.ClientIndex, packetData.PacketId, packetData.DataSize, packetData.pDataPtr);
			}
		}

		// 3) 방 카운트다운 확인 (둘 다 준비하고 5초가 지났으면 게임 시작)
		mRoomManager->Update();

		// 4) Redis 응답도 패킷처럼 처리한다
		if (auto task = mRedisMgr->TakeResponseTask(); task.TaskID != RedisTaskID::INVALID)
		{
			isIdle = false;
			ProcessRecvPacket(task.UserIndex, (UINT16)task.TaskID, task.DataSize, task.pData);
			task.Release();
		}

		if (isIdle)
		{
			std::this_thread::sleep_for(std::chrono::milliseconds(1));
		}
	}
}

void PacketManager::ProcessRecvPacket(const UINT32 clientIndex_, const UINT16 packetId_, const UINT16 packetSize_, char* pPacket_)
{
	auto iter = mRecvFuntionDictionary.find(packetId_);
	if (iter != mRecvFuntionDictionary.end())
	{
		(this->*(iter->second))(clientIndex_, packetSize_, pPacket_);
	}
	else
	{
		printf("[ProcessRecvPacket] 등록되지 않은 패킷 번호(%d). clientIndex(%d)\n", packetId_, clientIndex_);
	}
}

User* PacketManager::GetRoomUser(UINT32 clientIndex_)
{
	auto pUser = mUserManager->GetUserByConnIdx(clientIndex_);
	if (pUser == nullptr || pUser->GetDomainState() != User::DOMAIN_STATE::ROOM)
	{
		return nullptr;
	}

	if (mRoomManager->GetRoomByNumber(pUser->GetCurrentRoom()) == nullptr)
	{
		return nullptr;
	}

	return pUser;
}


//==================================================================== 접속
void PacketManager::ProcessUserConnect(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);
	UNREFERENCED_PARAMETER(pPacket_);

	// 상태 정리는 끊길 때(ClearConnectionInfo) 이미 했다.
	// 여기서 다시 지우면, 접속 직후 바로 온 로그인 패킷의 처리 결과를 지울 수 있다.
	printf("[ProcessUserConnect] clientIndex: %d\n", clientIndex_);
}

void PacketManager::ProcessUserDisConnect(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);
	UNREFERENCED_PARAMETER(pPacket_);

	printf("[ProcessUserDisConnect] clientIndex: %d\n", clientIndex_);
	ClearConnectionInfo(clientIndex_);
}


//==================================================================== 로그인
void PacketManager::ProcessLogin(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(LOGIN_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pLoginReqPacket = reinterpret_cast<LOGIN_REQUEST_PACKET*>(pPacket_);
	pLoginReqPacket->UserID[MAX_USER_ID_LEN] = '\0';	// 끝에 \0 이 없는 문자열이 와도 안전하게
	pLoginReqPacket->UserPW[MAX_USER_PW_LEN] = '\0';

	auto pUserID = pLoginReqPacket->UserID;
	printf("requested user id = %s\n", pUserID);

	auto pUser = mUserManager->GetUserByConnIdx(clientIndex_);

	LOGIN_RESPONSE_PACKET loginResPacket;

	// 이미 로그인했거나 로그인 확인 중인 연결
	if (pUser->GetDomainState() != User::DOMAIN_STATE::NONE || pUser->IsLoginRequested())
	{
		loginResPacket.Result = (UINT16)ERROR_CODE::LOGIN_USER_ALREADY;
		SendPacketFunc(clientIndex_, sizeof(loginResPacket), (char*)&loginResPacket);
		return;
	}

	if (IsValidUserID(pUserID) == false)
	{
		loginResPacket.Result = (UINT16)ERROR_CODE::LOGIN_USER_INVALID_PW;
		SendPacketFunc(clientIndex_, sizeof(loginResPacket), (char*)&loginResPacket);
		return;
	}

	if (mUserManager->GetCurrentUserCnt() >= mUserManager->GetMaxUserCnt())
	{
		//접속자수가 최대수를 차지해서 접속불가
		loginResPacket.Result = (UINT16)ERROR_CODE::LOGIN_USER_USED_ALL_OBJ;
		SendPacketFunc(clientIndex_, sizeof(loginResPacket), (char*)&loginResPacket);
		return;
	}

	//여기에서 이미 접속된 유저인지 확인하고, 접속된 유저라면 실패한다.
	if (mUserManager->FindUserIndexByID(pUserID) != -1)
	{
		loginResPacket.Result = (UINT16)ERROR_CODE::LOGIN_USER_ALREADY;
		SendPacketFunc(clientIndex_, sizeof(loginResPacket), (char*)&loginResPacket);
		return;
	}

	// 비밀번호 확인은 Redis 스레드에 맡기고 바로 다음 패킷으로 넘어간다
	RedisLoginReq dbReq;
	CopyMemory(dbReq.UserID, pLoginReqPacket->UserID, sizeof(dbReq.UserID));
	CopyMemory(dbReq.UserPW, pLoginReqPacket->UserPW, sizeof(dbReq.UserPW));

	RedisTask task;
	task.UserIndex = clientIndex_;
	task.TaskID = RedisTaskID::REQUEST_LOGIN;
	task.DataSize = sizeof(RedisLoginReq);
	task.pData = new char[task.DataSize];
	CopyMemory(task.pData, (char*)&dbReq, task.DataSize);
	mRedisMgr->PushTask(task);

	pUser->SetLoginRequested(true);
	printf("Login To Redis user id = %s\n", pUserID);
}

void PacketManager::ProcessLoginDBResult(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);
	printf("ProcessLoginDBResult. UserIndex: %d\n", clientIndex_);

	auto pBody = (RedisLoginRes*)pPacket_;
	auto pUser = mUserManager->GetUserByConnIdx(clientIndex_);

	// 결과가 오기 전에 접속이 끊겼으면 버린다
	if (pUser->IsLoginRequested() == false)
	{
		return;
	}
	pUser->SetLoginRequested(false);

	LOGIN_RESPONSE_PACKET loginResPacket;
	loginResPacket.Result = pBody->Result;

	if (pBody->Result == (UINT16)ERROR_CODE::NONE)
	{
		// 로그인 완료 : ID 등록 + 상태 LOGIN. 확인하는 동안 같은 ID 가 먼저 로그인했으면 실패.
		pBody->Nickname[MAX_NICKNAME_LEN] = '\0';
		loginResPacket.Result = (UINT16)mUserManager->AddUser(pBody->UserID, pBody->Nickname, clientIndex_);
	}

	if (loginResPacket.Result == (UINT16)ERROR_CODE::NONE)
	{
		pUser->SetRecord(pBody->Win, pBody->Lose);
		loginResPacket.UserUUID = clientIndex_;
		CopyFixedString(loginResPacket.Nickname, sizeof(loginResPacket.Nickname), pBody->Nickname);
	}

	SendPacketFunc(clientIndex_, sizeof(loginResPacket), (char*)&loginResPacket);
}


//==================================================================== 회원가입
// ID 는 영문 · 숫자만 4~16 글자. (':' 같은 글자를 막아서 tetris:record:... 같은 키와 겹치지 않게 한다)
bool PacketManager::IsValidUserID(const char* userID_)
{
	auto length = strnlen(userID_, MAX_USER_ID_LEN + 1);
	if (length < MIN_USER_ID_LEN || length > MAX_USER_ID_INPUT_LEN)
	{
		return false;
	}

	for (size_t i = 0; i < length; ++i)
	{
		char c = userID_[i];
		bool isAlnum = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
		if (isAlnum == false)
		{
			return false;
		}
	}
	return true;
}

// 비밀번호는 4~16 글자, 공백 · 제어 문자 없이
bool PacketManager::IsValidUserPW(const char* userPW_)
{
	auto length = strnlen(userPW_, MAX_USER_PW_LEN + 1);
	if (length < MIN_USER_PW_LEN || length > MAX_USER_PW_INPUT_LEN)
	{
		return false;
	}

	for (size_t i = 0; i < length; ++i)
	{
		auto c = (unsigned char)userPW_[i];
		if (c <= ' ' || c >= 0x7F)
		{
			return false;
		}
	}
	return true;
}

// 닉네임은 한글(가~힣) · 영문 · 숫자만 1~12 글자. 한글은 UTF-8 로 3바이트
bool PacketManager::IsValidNickname(const char* nickname_)
{
	auto length = strnlen(nickname_, MAX_NICKNAME_LEN + 1);
	if (length > MAX_NICKNAME_LEN)
	{
		return false;
	}

	int charCount = 0;
	size_t i = 0;
	while (i < length)
	{
		auto c = (unsigned char)nickname_[i];
		if (c < 0x80)
		{
			bool isAlnum = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
			if (isAlnum == false)
			{
				return false;
			}
			i += 1;
		}
		else
		{
			if ((c & 0xF0) != 0xE0 || i + 2 >= length)
			{
				return false;
			}
			auto c1 = (unsigned char)nickname_[i + 1];
			auto c2 = (unsigned char)nickname_[i + 2];
			if ((c1 & 0xC0) != 0x80 || (c2 & 0xC0) != 0x80)
			{
				return false;
			}
			UINT32 codePoint = ((c & 0x0F) << 12) | ((c1 & 0x3F) << 6) | (c2 & 0x3F);
			if (codePoint < 0xAC00 || codePoint > 0xD7A3)
			{
				return false;
			}
			i += 3;
		}
		++charCount;
	}

	return charCount >= 1 && charCount <= MAX_NICKNAME_CHARS;
}

void PacketManager::ProcessRegister(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(REGISTER_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pRegisterReqPacket = reinterpret_cast<REGISTER_REQUEST_PACKET*>(pPacket_);
	pRegisterReqPacket->UserID[MAX_USER_ID_LEN] = '\0';
	pRegisterReqPacket->UserPW[MAX_USER_PW_LEN] = '\0';
	pRegisterReqPacket->Nickname[MAX_NICKNAME_LEN] = '\0';

	REGISTER_RESPONSE_PACKET registerResPacket;

	if (IsValidUserID(pRegisterReqPacket->UserID) == false ||
		IsValidUserPW(pRegisterReqPacket->UserPW) == false ||
		IsValidNickname(pRegisterReqPacket->Nickname) == false)
	{
		registerResPacket.Result = (UINT16)ERROR_CODE::REGISTER_INVALID_INPUT;
		SendPacketFunc(clientIndex_, sizeof(registerResPacket), (char*)&registerResPacket);
		return;
	}

	// 실제 저장은 Redis 스레드가 한다
	RedisRegisterReq dbReq;
	CopyFixedString(dbReq.UserID, sizeof(dbReq.UserID), pRegisterReqPacket->UserID);
	CopyFixedString(dbReq.UserPW, sizeof(dbReq.UserPW), pRegisterReqPacket->UserPW);
	CopyFixedString(dbReq.Nickname, sizeof(dbReq.Nickname), pRegisterReqPacket->Nickname);

	RedisTask task;
	task.UserIndex = clientIndex_;
	task.TaskID = RedisTaskID::REQUEST_REGISTER;
	task.DataSize = sizeof(RedisRegisterReq);
	task.pData = new char[task.DataSize];
	CopyMemory(task.pData, (char*)&dbReq, task.DataSize);
	mRedisMgr->PushTask(task);

	printf("Register To Redis user id = %s\n", pRegisterReqPacket->UserID);
}

void PacketManager::ProcessRegisterDBResult(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);

	auto pBody = (RedisRegisterRes*)pPacket_;
	printf("ProcessRegisterDBResult. UserIndex: %d, Result: %d\n", clientIndex_, pBody->Result);

	REGISTER_RESPONSE_PACKET registerResPacket;
	registerResPacket.Result = pBody->Result;
	SendPacketFunc(clientIndex_, sizeof(registerResPacket), (char*)&registerResPacket);
}


//==================================================================== 방
void PacketManager::ProcessEnterRoom(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(ROOM_ENTER_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pRoomEnterReqPacket = reinterpret_cast<ROOM_ENTER_REQUEST_PACKET*>(pPacket_);
	auto pReqUser = mUserManager->GetUserByConnIdx(clientIndex_);

	ROOM_ENTER_RESPONSE_PACKET roomEnterResPacket;

	// [수업 Ver.6 버그 수정] 로그인 상태(로비)에서만 입장할 수 있다. 이미 방에 있으면 실패.
	if (pReqUser->GetDomainState() != User::DOMAIN_STATE::LOGIN)
	{
		roomEnterResPacket.Result = (INT16)ERROR_CODE::ENTER_ROOM_INVALID_USER_STATUS;
		SendPacketFunc(clientIndex_, sizeof(roomEnterResPacket), (char*)&roomEnterResPacket);
		return;
	}

	INT32 roomNumber = pRoomEnterReqPacket->RoomNumber;
	roomEnterResPacket.Result = mRoomManager->EnterUser(roomNumber, pReqUser);
	if (roomEnterResPacket.Result == (INT16)ERROR_CODE::NONE)
	{
		auto pRoom = mRoomManager->GetRoomByNumber(roomNumber);
		roomEnterResPacket.RoomNumber = roomNumber;
		CopyFixedString(roomEnterResPacket.Title, sizeof(roomEnterResPacket.Title), pRoom->GetTitle().c_str());
	}
	SendPacketFunc(clientIndex_, sizeof(roomEnterResPacket), (char*)&roomEnterResPacket);

	if (roomEnterResPacket.Result != (INT16)ERROR_CODE::NONE)
	{
		return;
	}

	printf("[ProcessEnterRoom] %s → Room %d\n", pReqUser->GetUserId().c_str(), roomNumber);

	// 응답 뒤에 방 안 유저 정보를 주고받는다
	mRoomManager->GetRoomByNumber(roomNumber)->NotifyUserEnter(pReqUser);
}

// 방 제목은 1~20 글자 (UTF-8), 제어 문자 없이. 앞뒤 공백은 클라이언트가 지워서 보낸다.
bool PacketManager::IsValidRoomTitle(const char* title_)
{
	auto length = strnlen(title_, MAX_ROOM_TITLE_LEN + 1);
	if (length < 1 || length > MAX_ROOM_TITLE_LEN)
	{
		return false;
	}

	int charCount = 0;
	for (size_t i = 0; i < length; ++i)
	{
		auto c = (unsigned char)title_[i];
		if (c < ' ' || c == 0x7F)
		{
			return false;
		}
		if ((c & 0xC0) != 0x80)	// UTF-8 글자의 첫 바이트만 센다
		{
			++charCount;
		}
	}
	return charCount <= MAX_ROOM_TITLE_CHARS;
}

void PacketManager::ProcessCreateRoom(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(ROOM_CREATE_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pCreateReqPacket = reinterpret_cast<ROOM_CREATE_REQUEST_PACKET*>(pPacket_);
	pCreateReqPacket->Title[MAX_ROOM_TITLE_LEN] = '\0';
	auto pReqUser = mUserManager->GetUserByConnIdx(clientIndex_);

	ROOM_CREATE_RESPONSE_PACKET createResPacket;

	if (pReqUser->GetDomainState() != User::DOMAIN_STATE::LOGIN)
	{
		createResPacket.Result = (INT16)ERROR_CODE::ENTER_ROOM_INVALID_USER_STATUS;
	}
	else if (IsValidRoomTitle(pCreateReqPacket->Title) == false)
	{
		createResPacket.Result = (INT16)ERROR_CODE::ROOM_CREATE_INVALID_TITLE;
	}
	else
	{
		INT32 roomNumber = -1;
		createResPacket.Result = (INT16)mRoomManager->CreateRoom(pCreateReqPacket->Title, pReqUser, roomNumber);
		createResPacket.RoomNumber = roomNumber;
		if (createResPacket.Result == (INT16)ERROR_CODE::NONE)
		{
			CopyFixedString(createResPacket.Title, sizeof(createResPacket.Title), pCreateReqPacket->Title);
		}
	}

	SendPacketFunc(clientIndex_, sizeof(createResPacket), (char*)&createResPacket);

	if (createResPacket.Result != (INT16)ERROR_CODE::NONE)
	{
		return;
	}

	printf("[ProcessCreateRoom] %s → Room %d\n", pReqUser->GetUserId().c_str(), createResPacket.RoomNumber);

	// 만든 사람에게도 ROOM_NEW_USER_NOTIFY(본인) 를 보낸다. 입장할 때와 같은 순서
	mRoomManager->GetRoomByNumber(createResPacket.RoomNumber)->NotifyUserEnter(pReqUser);
}

void PacketManager::ProcessRoomList(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);
	UNREFERENCED_PARAMETER(pPacket_);

	// 로그인한 사람만 (로그인 전에는 무시)
	auto pReqUser = mUserManager->GetUserByConnIdx(clientIndex_);
	if (pReqUser->GetDomainState() == User::DOMAIN_STATE::NONE)
	{
		return;
	}

	ROOM_LIST_RESPONSE_PACKET listResPacket;
	mRoomManager->FillRoomList(listResPacket);
	SendPacketFunc(clientIndex_, sizeof(listResPacket), (char*)&listResPacket);
}

// 접속 중인 유저 목록 : 닉네임, 있는 방(-1 = 대기실), 승 · 패
void PacketManager::ProcessUserList(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);
	UNREFERENCED_PARAMETER(pPacket_);

	auto pReqUser = mUserManager->GetUserByConnIdx(clientIndex_);
	if (pReqUser->GetDomainState() == User::DOMAIN_STATE::NONE)
	{
		return;
	}

	USER_LIST_RESPONSE_PACKET listResPacket;
	mUserManager->ForEachLoginUser([&](User* pUser) {
		if (listResPacket.UserCount >= MAX_USER_LIST)
		{
			return;
		}
		auto& info = listResPacket.Users[listResPacket.UserCount++];
		CopyFixedString(info.Nickname, sizeof(info.Nickname), pUser->GetNickname().c_str());
		info.RoomNumber = pUser->GetDomainState() == User::DOMAIN_STATE::ROOM ? pUser->GetCurrentRoom() : -1;
		info.Win = pUser->GetWin();
		info.Lose = pUser->GetLose();
	});
	SendPacketFunc(clientIndex_, sizeof(listResPacket), (char*)&listResPacket);
}

void PacketManager::ProcessLeaveRoom(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);
	UNREFERENCED_PARAMETER(pPacket_);

	auto pReqUser = GetRoomUser(clientIndex_);
	if (pReqUser == nullptr)
	{
		return;
	}

	// 응답은 보내지 않는다. 게임 중에 나가면 상대가 이긴다 (Room::LeaveUser)
	mRoomManager->LeaveUser(pReqUser->GetCurrentRoom(), pReqUser);
}


//==================================================================== 채팅
void PacketManager::ProcessChat(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(CHAT_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pReqUser = mUserManager->GetUserByConnIdx(clientIndex_);
	if (pReqUser == nullptr || pReqUser->GetDomainState() == User::DOMAIN_STATE::NONE)
	{
		return;
	}

	auto pChatReqPacket = reinterpret_cast<CHAT_REQUEST_PACKET*>(pPacket_);
	pChatReqPacket->Message[MAX_CHAT_MSG_SIZE] = '\0';
	if (pChatReqPacket->Message[0] == '\0')
	{
		return;
	}

	// 응답은 보내지 않는다. 보낸 사람을 포함해 로그인한 모든 사람에게 CHAT_NOTIFY
	CHAT_NOTIFY_PACKET chatNotifyPacket;
	chatNotifyPacket.UserUUID = clientIndex_;
	CopyFixedString(chatNotifyPacket.Nickname, sizeof(chatNotifyPacket.Nickname), pReqUser->GetNickname().c_str());
	CopyFixedString(chatNotifyPacket.Message, sizeof(chatNotifyPacket.Message), pChatReqPacket->Message);

	mUserManager->ForEachLoginUser([&](User* pUser) {
		SendPacketFunc(pUser->GetNetConnIdx(), sizeof(chatNotifyPacket), (char*)&chatNotifyPacket);
	});
}


//==================================================================== 게임
void PacketManager::ProcessGameReady(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(GAME_READY_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pReadyReqPacket = reinterpret_cast<GAME_READY_REQUEST_PACKET*>(pPacket_);

	auto pReqUser = GetRoomUser(clientIndex_);
	if (pReqUser == nullptr)
	{
		return;
	}

	auto pRoom = mRoomManager->GetRoomByNumber(pReqUser->GetCurrentRoom());
	auto result = pRoom->SetReady(pReqUser, pReadyReqPacket->IsReady != 0);
	if (result != (UINT16)ERROR_CODE::NONE)
	{
		printf("[ProcessGameReady] 거절. clientIndex(%d) Result(%d)\n", clientIndex_, result);
		return;
	}

	// 응답은 보내지 않는다. 준비 통지(본인 포함) → (두 사람이 모두 준비했으면) GAME_COUNTDOWN_NOTIFY. GAME_START_NOTIFY 는 5초 뒤 Room::Update 에서
	pRoom->NotifyReady(pReqUser);
	pRoom->TryStartCountdown();
}

void PacketManager::ProcessPlayerMove(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(PLAYER_MOVE_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pMoveReqPacket = reinterpret_cast<PLAYER_MOVE_REQUEST_PACKET*>(pPacket_);
	if (!std::isfinite(pMoveReqPacket->PosX) || !std::isfinite(pMoveReqPacket->PosY) ||
		!std::isfinite(pMoveReqPacket->PosZ) || !std::isfinite(pMoveReqPacket->RotY))
	{
		return;
	}

	auto pReqUser = GetRoomUser(clientIndex_);
	if (pReqUser == nullptr)
	{
		return;
	}

	auto pRoom = mRoomManager->GetRoomByNumber(pReqUser->GetCurrentRoom());
	if (pRoom->GetState() == Room::STATE::PLAYING)
	{
		return;
	}

	// 응답은 보내지 않는다. 같은 방의 다른 사람에게만 그대로 전달
	PLAYER_MOVE_UPDATE_PACKET moveUpdate;
	moveUpdate.UserUUID = pReqUser->GetNetConnIdx();
	moveUpdate.PosX = pMoveReqPacket->PosX;
	moveUpdate.PosY = pMoveReqPacket->PosY;
	moveUpdate.PosZ = pMoveReqPacket->PosZ;
	moveUpdate.RotY = pMoveReqPacket->RotY;
	pRoom->SendToAllUser(sizeof(moveUpdate), (char*)&moveUpdate, clientIndex_, true);
}

void PacketManager::ProcessPieceLock(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(PIECE_LOCK_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pLockReqPacket = reinterpret_cast<PIECE_LOCK_REQUEST_PACKET*>(pPacket_);

	auto pReqUser = GetRoomUser(clientIndex_);
	if (pReqUser == nullptr)
	{
		return;
	}

	auto pRoom = mRoomManager->GetRoomByNumber(pReqUser->GetCurrentRoom());

	// 응답은 보내지 않는다. 잘못된 값이면 서버 콘솔에만 찍고 무시한다
	auto result = pRoom->CheckPieceLock(pReqUser, *pLockReqPacket);
	if (result != (UINT16)ERROR_CODE::NONE)
	{
		printf("[ProcessPieceLock] 거절. clientIndex(%d) Result(%d)\n", clientIndex_, result);
		return;
	}

	pRoom->ApplyPieceLock(pReqUser, *pLockReqPacket);
}

void PacketManager::ProcessGameOver(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	if (sizeof(GAME_OVER_REQUEST_PACKET) != packetSize_)
	{
		return;
	}

	auto pGameOverReqPacket = reinterpret_cast<GAME_OVER_REQUEST_PACKET*>(pPacket_);

	auto pReqUser = GetRoomUser(clientIndex_);
	if (pReqUser == nullptr)
	{
		return;
	}

	// 성공하면 Room 이 GAME_END_NOTIFY 를 두 사람에게 보낸다.
	// 거의 동시에 둘 다 꼭대기를 넘으면 먼저 도착한 쪽이 지고, 나중 요청은 GAME_NOT_PLAYING 으로 무시된다.
	auto pRoom = mRoomManager->GetRoomByNumber(pReqUser->GetCurrentRoom());
	auto result = pRoom->OnGameOver(pReqUser, pGameOverReqPacket->Score);
	if (result != (UINT16)ERROR_CODE::NONE)
	{
		printf("[ProcessGameOver] 무시. clientIndex(%d) Result(%d)\n", clientIndex_, result);
	}
}

void PacketManager::RequestSaveGameResult(const std::string& winnerID_, const std::string& loserID_, UINT32 winnerScore_, UINT32 loserScore_)
{
	// 접속 중인 사람의 전적(유저 목록에 보이는 값)도 같이 올린다
	mUserManager->ForEachLoginUser([&](User* pUser) {
		if (pUser->GetUserId() == winnerID_) pUser->AddWin();
		else if (pUser->GetUserId() == loserID_) pUser->AddLose();
	});

	RedisSaveResultReq dbReq;
	CopyUserID(dbReq.WinnerID, winnerID_);
	CopyUserID(dbReq.LoserID, loserID_);
	dbReq.WinnerScore = winnerScore_;
	dbReq.LoserScore = loserScore_;

	RedisTask task;
	task.UserIndex = 0;
	task.TaskID = RedisTaskID::REQUEST_SAVE_RESULT;
	task.DataSize = sizeof(RedisSaveResultReq);
	task.pData = new char[task.DataSize];
	CopyMemory(task.pData, (char*)&dbReq, task.DataSize);
	mRedisMgr->PushTask(task);
}


//==================================================================== 전적
void PacketManager::ProcessRecord(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);
	UNREFERENCED_PARAMETER(pPacket_);

	auto pReqUser = mUserManager->GetUserByConnIdx(clientIndex_);
	if (pReqUser->GetDomainState() == User::DOMAIN_STATE::NONE)
	{
		RECORD_RESPONSE_PACKET recordResPacket;
		recordResPacket.Result = (INT16)ERROR_CODE::LOGIN_REQUIRED;
		SendPacketFunc(clientIndex_, sizeof(recordResPacket), (char*)&recordResPacket);
		return;
	}

	RedisRecordReq dbReq;
	CopyUserID(dbReq.UserID, pReqUser->GetUserId());

	RedisTask task;
	task.UserIndex = clientIndex_;
	task.TaskID = RedisTaskID::REQUEST_RECORD;
	task.DataSize = sizeof(RedisRecordReq);
	task.pData = new char[task.DataSize];
	CopyMemory(task.pData, (char*)&dbReq, task.DataSize);
	mRedisMgr->PushTask(task);
}

void PacketManager::ProcessRecordDBResult(UINT32 clientIndex_, UINT16 packetSize_, char* pPacket_)
{
	UNREFERENCED_PARAMETER(packetSize_);

	// 결과가 오기 전에 접속이 끊겼으면 버린다
	if (mUserManager->GetUserByConnIdx(clientIndex_)->GetDomainState() == User::DOMAIN_STATE::NONE)
	{
		return;
	}

	auto pBody = (RedisRecordRes*)pPacket_;

	RECORD_RESPONSE_PACKET recordResPacket;
	recordResPacket.Result = pBody->Result;
	recordResPacket.Win = pBody->Win;
	recordResPacket.Lose = pBody->Lose;
	recordResPacket.BestScore = pBody->BestScore;
	SendPacketFunc(clientIndex_, sizeof(recordResPacket), (char*)&recordResPacket);
}

