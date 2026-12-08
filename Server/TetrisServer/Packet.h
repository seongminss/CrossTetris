#pragma once

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <cstring>

// 고정 길이 문자열 칸에 복사한다. 끝(\0)까지 복사하고 남은 칸은 모두 0 으로 채운다.
// (strncpy_s 는 Debug 빌드에서 남은 칸을 0xFE 로 채워서, 클라이언트에 쓰레기 바이트가 전송된다)
inline void CopyFixedString(char* dest_, size_t destSize_, const char* src_)
{
	size_t length = strnlen(src_, destSize_ - 1);
	memcpy(dest_, src_, length);
	memset(dest_ + length, 0, destSize_ - length);
}

// 로직 스레드가 처리할 패킷 하나 (수업 코드와 같음)
struct PacketInfo
{
	UINT32 ClientIndex = 0;
	UINT16 PacketId = 0;
	UINT16 DataSize = 0;
	char* pDataPtr = nullptr;
};


// 패킷 번호. 클라이언트(Unity)의 E_PACKET 과 숫자가 반드시 같아야 한다.
// 번호는 모두 직접 적는다. (자동 번호는 중간에 하나만 끼워도 양쪽이 어긋난다)
enum class PACKET_ID : UINT16
{
	//SYSTEM (서버 내부용. 클라이언트는 쓰지 않는다)
	SYS_USER_CONNECT = 11,
	SYS_USER_DISCONNECT = 12,
	SYS_END = 30,

	//DB
	DB_END = 199,

	// 로그인
	LOGIN_REQUEST = 201,
	LOGIN_RESPONSE = 202,

	// 회원가입
	REGISTER_REQUEST = 203,
	REGISTER_RESPONSE = 204,

	// 방 입장 (방 목록에서 고른 방)
	ROOM_ENTER_REQUEST = 206,
	ROOM_ENTER_RESPONSE = 207,
	ROOM_NEW_USER_NOTIFY = 208,	// 들어온 유저를 방 전원(본인 포함)에게
	ROOM_USER_INFO_NOTIFY = 209,	// 방에 먼저 있던 유저를 들어온 유저에게

	// 방 만들기 · 방 목록
	ROOM_CREATE_REQUEST = 210,
	ROOM_CREATE_RESPONSE = 211,	// 성공하면 만든 사람은 바로 그 방에 들어가 있다
	ROOM_LIST_REQUEST = 212,
	ROOM_LIST_RESPONSE = 213,

	// 방 퇴장
	ROOM_LEAVE_REQUEST = 215,	// 응답 없음. 보낸 뒤 바로 로비로
	ROOM_LEAVE_USER_NOTIFY = 217,

	// 채팅 (로그인한 모든 사람에게)
	CHAT_REQUEST = 221,			// 응답 없음. 보낸 사람에게도 CHAT_NOTIFY 가 온다
	CHAT_NOTIFY = 223,

	// 게임 준비 · 시작
	GAME_READY_REQUEST = 231,	// 응답 없음. 성공하면 GAME_READY_NOTIFY 가 본인에게도 온다
	GAME_READY_NOTIFY = 233,
	GAME_START_NOTIFY = 234,
	GAME_COUNTDOWN_NOTIFY = 235,	// 둘 다 준비함. Seconds 초 뒤 GAME_START_NOTIFY

	// 게임 진행
	PIECE_LOCK_REQUEST = 241,	// 내 블록이 고정됨. 응답 없음
	PIECE_LOCK_NOTIFY = 243,		// 상대 블록이 고정됨
	GARBAGE_GAUGE_UPDATE = 244,	// 받을 쓰레기 블록 수가 바뀜

	// 게임 종료
	GAME_OVER_REQUEST = 251,	// 내가 꼭대기를 넘음
	GAME_END_NOTIFY = 253,			// 승패 결과

	// 전적 (Redis)
	RECORD_REQUEST = 261,
	RECORD_RESPONSE = 262,
	USER_LIST_REQUEST = 263,	// 접속 중인 유저 목록 (닉네임 · 방 · 전적)
	USER_LIST_RESPONSE = 264,

	// 월드(방)에서 캐릭터 이동. 수업 GameServer04 의 PLAYER_MOVEMENT → UPDATE_PLAYER_MOVEMENT 와 같은 흐름
	PLAYER_MOVE_REQUEST = 271,	// 내 위치 · 방향. 응답 없음
	PLAYER_MOVE_UPDATE = 273,		// 같은 방 상대의 위치 · 방향
};


#pragma pack(push,1)

// 헤더 5바이트 : 길이(2) + 번호(2) + 속성(1). 수업 GameServer04 와 같은 방식으로
// 생성자에서 길이와 번호를 채운다. 그래서 패킷을 만들 때 길이·번호를 따로 적지 않아도 된다.
struct PACKET_HEADER
{
	const UINT16 PacketLength;
	const UINT16 PacketId;
	const UINT8 Type = 0;	// 압축·암호화 여부 등 (지금은 항상 0)

	PACKET_HEADER(UINT16 packetLength_, PACKET_ID packetId_, UINT8 type_ = 0)
		: PacketLength{ packetLength_ }, PacketId{ (UINT16)packetId_ }, Type{ type_ }
	{
	}
};
const UINT32 PACKET_HEADER_LENGTH = sizeof(PACKET_HEADER);

const int MAX_USER_ID_LEN = 32;
const int MAX_USER_PW_LEN = 32;
const int MAX_NICKNAME_LEN = 36;	// UTF-8 바이트 수 (한글 12글자 = 36바이트)

// 회원가입 규칙
const int MIN_USER_ID_LEN = 4;		// ID : 영문 · 숫자 4~16 글자
const int MAX_USER_ID_INPUT_LEN = 16;
const int MIN_USER_PW_LEN = 4;		// 비밀번호 : 공백 없이 4~16 글자
const int MAX_USER_PW_INPUT_LEN = 16;
const int MAX_NICKNAME_CHARS = 12;	// 닉네임 : 한글 · 영문 · 숫자 1~12 글자

const int MAX_CHAT_MSG_SIZE = 256;

const int MAX_ROOM_TITLE_LEN = 60;		// UTF-8 바이트 수 (한글 20글자 = 60바이트)
const int MAX_ROOM_TITLE_CHARS = 20;	// 방 제목 : 1~20 글자
const int MAX_USER_LIST = 32;			// 유저 목록 응답에 담는 최대 인원 (서버 정원)
const int MAX_ROOM_LIST = 16;			// 방 목록 응답에 담는 최대 방 수 (서버의 방 개수)	// UTF-8 바이트 수 (끝의 \0 제외)

const int MAX_PIECE_CELLS = 4;		// 블록 8종 모두 4칸
const int MAX_GARBAGE_DROP = 30;	// 한 번에 떨어지는 쓰레기 블록 최대 수


//----------------------------------------------------------------- 로그인
struct LOGIN_REQUEST_PACKET : public PACKET_HEADER
{
	char UserID[MAX_USER_ID_LEN + 1] = { 0, };
	char UserPW[MAX_USER_PW_LEN + 1] = { 0, };

	LOGIN_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::LOGIN_REQUEST) {}
};

struct LOGIN_RESPONSE_PACKET : public PACKET_HEADER
{
	UINT16 Result = 0;
	INT64 UserUUID = -1;	// 성공하면 내 번호. 이후 NOTIFY 에서 '나'를 구분할 때 쓴다
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };	// UTF-8. 성공했을 때만

	LOGIN_RESPONSE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::LOGIN_RESPONSE) {}
};


//----------------------------------------------------------------- 회원가입
struct REGISTER_REQUEST_PACKET : public PACKET_HEADER
{
	char UserID[MAX_USER_ID_LEN + 1] = { 0, };
	char UserPW[MAX_USER_PW_LEN + 1] = { 0, };
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };	// UTF-8

	REGISTER_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::REGISTER_REQUEST) {}
};

struct REGISTER_RESPONSE_PACKET : public PACKET_HEADER
{
	UINT16 Result = 0;

	REGISTER_RESPONSE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::REGISTER_RESPONSE) {}
};


//----------------------------------------------------------------- 방 입장
struct ROOM_ENTER_REQUEST_PACKET : public PACKET_HEADER
{
	INT32 RoomNumber = -1;	// 방 목록에서 고른 방 번호

	ROOM_ENTER_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_ENTER_REQUEST) {}
};

struct ROOM_ENTER_RESPONSE_PACKET : public PACKET_HEADER
{
	INT16 Result = 0;
	INT32 RoomNumber = -1;
	char Title[MAX_ROOM_TITLE_LEN + 1] = { 0, };	// UTF-8

	ROOM_ENTER_RESPONSE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_ENTER_RESPONSE) {}
};

struct ROOM_NEW_USER_NOTIFY_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };

	ROOM_NEW_USER_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_NEW_USER_NOTIFY) {}
};

struct ROOM_USER_INFO_NOTIFY_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };
	UINT8 IsReady = 0;

	ROOM_USER_INFO_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_USER_INFO_NOTIFY) {}
};


//----------------------------------------------------------------- 방 만들기 · 방 목록
struct ROOM_CREATE_REQUEST_PACKET : public PACKET_HEADER
{
	char Title[MAX_ROOM_TITLE_LEN + 1] = { 0, };	// UTF-8, 1~20 글자

	ROOM_CREATE_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_CREATE_REQUEST) {}
};

struct ROOM_CREATE_RESPONSE_PACKET : public PACKET_HEADER
{
	INT16 Result = 0;
	INT32 RoomNumber = -1;
	char Title[MAX_ROOM_TITLE_LEN + 1] = { 0, };

	ROOM_CREATE_RESPONSE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_CREATE_RESPONSE) {}
};

struct ROOM_LIST_REQUEST_PACKET : public PACKET_HEADER
{
	ROOM_LIST_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_LIST_REQUEST) {}
};

// 방 목록의 방 하나
struct ROOM_INFO
{
	INT32 RoomNumber = -1;
	char Title[MAX_ROOM_TITLE_LEN + 1] = { 0, };
	char HostNickname[MAX_NICKNAME_LEN + 1] = { 0, };	// 방장 (먼저 들어와 있는 사람)
	UINT8 UserCount = 0;
	UINT8 MaxUserCount = 0;
	UINT8 State = 0;	// 0 대기, 1 시작 카운트다운, 2 게임 중
};

struct USER_INFO
{
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };
	INT32 RoomNumber = -1;	// -1 = 대기실(방 목록 화면)
	UINT32 Win = 0;
	UINT32 Lose = 0;
};

struct USER_LIST_REQUEST_PACKET : public PACKET_HEADER
{
	USER_LIST_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::USER_LIST_REQUEST) {}
};

struct USER_LIST_RESPONSE_PACKET : public PACKET_HEADER
{
	UINT8 UserCount = 0;	// Users 의 앞에서 UserCount 개만 유효
	USER_INFO Users[MAX_USER_LIST];

	USER_LIST_RESPONSE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::USER_LIST_RESPONSE) {}
};

struct ROOM_LIST_RESPONSE_PACKET : public PACKET_HEADER
{
	UINT8 RoomCount = 0;	// Rooms 의 앞에서 RoomCount 개만 유효
	ROOM_INFO Rooms[MAX_ROOM_LIST];

	ROOM_LIST_RESPONSE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_LIST_RESPONSE) {}
};


//----------------------------------------------------------------- 방 퇴장
struct ROOM_LEAVE_REQUEST_PACKET : public PACKET_HEADER
{
	ROOM_LEAVE_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_LEAVE_REQUEST) {}
};

struct ROOM_LEAVE_USER_NOTIFY_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };

	ROOM_LEAVE_USER_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::ROOM_LEAVE_USER_NOTIFY) {}
};


//----------------------------------------------------------------- 채팅
struct CHAT_REQUEST_PACKET : public PACKET_HEADER
{
	char Message[MAX_CHAT_MSG_SIZE + 1] = { 0, };	// UTF-8

	CHAT_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::CHAT_REQUEST) {}
};

struct CHAT_NOTIFY_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };	// 보낸 사람 닉네임 (UTF-8)
	char Message[MAX_CHAT_MSG_SIZE + 1] = { 0, };

	CHAT_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::CHAT_NOTIFY) {}
};


//----------------------------------------------------------------- 게임 준비 · 시작
//----------------------------------------------------------------- 월드 이동
struct PLAYER_MOVE_REQUEST_PACKET : public PACKET_HEADER
{
	float PosX = 0.f;
	float PosY = 0.f;
	float PosZ = 0.f;
	float RotY = 0.f;	// 바라보는 방향 (Y축 회전, 도)

	PLAYER_MOVE_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::PLAYER_MOVE_REQUEST) {}
};

struct PLAYER_MOVE_UPDATE_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	float PosX = 0.f;
	float PosY = 0.f;
	float PosZ = 0.f;
	float RotY = 0.f;

	PLAYER_MOVE_UPDATE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::PLAYER_MOVE_UPDATE) {}
};

struct GAME_READY_REQUEST_PACKET : public PACKET_HEADER
{
	UINT8 IsReady = 1;	// 1 = 준비, 0 = 준비 취소

	GAME_READY_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::GAME_READY_REQUEST) {}
};

struct GAME_READY_NOTIFY_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	UINT8 IsReady = 0;

	GAME_READY_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::GAME_READY_NOTIFY) {}
};

// 두 명이 모두 준비하면 각자에게 보낸다. 받는 사람마다 Opponent 가 다르다.
struct GAME_START_NOTIFY_PACKET : public PACKET_HEADER
{
	UINT32 Seed = 0;	// 블록 순서 시드. 두 사람이 같은 값을 받는다
	INT64 OpponentUUID = -1;
	char OpponentNickname[MAX_NICKNAME_LEN + 1] = { 0, };

	GAME_START_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::GAME_START_NOTIFY) {}
};

// 두 명이 모두 준비하면 방 전원에게 보낸다. Seconds 초 뒤 GAME_START_NOTIFY 가 온다.
// 그 사이 누가 준비를 취소(GAME_READY_NOTIFY IsReady=0)하거나 나가면(ROOM_LEAVE_USER_NOTIFY) 시작하지 않는다.
struct GAME_COUNTDOWN_NOTIFY_PACKET : public PACKET_HEADER
{
	UINT8 Seconds = 5;

	GAME_COUNTDOWN_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::GAME_COUNTDOWN_NOTIFY) {}
};


//----------------------------------------------------------------- 게임 진행
// 우물 안의 한 칸. X: 0~8 (A면 가로), Y: 0~ (바닥이 0), Z: 0~8 (B면 깊이)
struct BLOCK_CELL
{
	INT8 X = 0;
	INT8 Y = 0;
	INT8 Z = 0;
};

// 블록이 고정될 때마다 보낸다. 고정 → 줄 지우기 → 쓰레기 블록 낙하까지 끝난 결과를 담는다.
struct PIECE_LOCK_REQUEST_PACKET : public PACKET_HEADER
{
	UINT8 PieceType = 0;					// 블록 종류 0~7
	BLOCK_CELL Cells[MAX_PIECE_CELLS];		// 고정된 칸 4개 (우물 좌표)
	UINT8 ClearSingle = 0;					// 이번에 지운 층 중 '한 면만' 꽉 찬 층 수
	UINT8 ClearDouble = 0;					// 이번에 지운 층 중 '두 면 동시' 꽉 찬 층 수
	UINT8 ChainCount = 0;					// 연쇄 횟수 (첫 삭제 뒤 또 지워진 횟수)
	UINT8 GarbageCount = 0;					// 이번에 떨어뜨린 쓰레기 블록 수 (줄을 못 지웠을 때만)
	UINT8 GarbageColumns[MAX_GARBAGE_DROP] = { 0, };	// 떨어진 기둥 번호 0~44 (GarbageCount 개만 유효)
	UINT32 Score = 0;						// 표시용 현재 점수
	UINT16 Lines = 0;						// 표시용 누적 지운 층
	UINT8 Level = 1;						// 표시용 레벨

	PIECE_LOCK_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::PIECE_LOCK_REQUEST) {}
};

// 상대가 보낸 PIECE_LOCK_REQUEST 내용을 그대로 담아 전달한다. 받은 쪽은 상대 화면을 똑같이 다시 그린다.
struct PIECE_LOCK_NOTIFY_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	UINT8 PieceType = 0;
	BLOCK_CELL Cells[MAX_PIECE_CELLS];
	UINT8 ClearSingle = 0;
	UINT8 ClearDouble = 0;
	UINT8 ChainCount = 0;
	UINT8 GarbageCount = 0;
	UINT8 GarbageColumns[MAX_GARBAGE_DROP] = { 0, };
	UINT32 Score = 0;
	UINT16 Lines = 0;
	UINT8 Level = 1;
	UINT16 AttackSent = 0;

	PIECE_LOCK_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::PIECE_LOCK_NOTIFY) {}
};

// 어떤 플레이어가 앞으로 받을 쓰레기 블록 수. 바뀔 때마다 두 사람 모두에게 보낸다.
struct GARBAGE_GAUGE_UPDATE_PACKET : public PACKET_HEADER
{
	INT64 UserUUID = -1;
	UINT16 PendingBlocks = 0;	// 블록 개수 (공격 1 = 6개). 빨간 게이지 = PendingBlocks / 6

	GARBAGE_GAUGE_UPDATE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::GARBAGE_GAUGE_UPDATE) {}
};


//----------------------------------------------------------------- 게임 종료
struct GAME_OVER_REQUEST_PACKET : public PACKET_HEADER
{
	UINT32 Score = 0;	// 마지막 점수 (최고 점수 기록용)

	GAME_OVER_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::GAME_OVER_REQUEST) {}
};

enum class GAME_END_REASON : UINT8
{
	TOP_OUT = 0,	// 상대가 꼭대기를 넘음
	LEAVE = 1,		// 상대가 나가거나 접속이 끊김
};

struct GAME_END_NOTIFY_PACKET : public PACKET_HEADER
{
	INT64 WinnerUUID = -1;
	char WinnerNickname[MAX_NICKNAME_LEN + 1] = { 0, };
	UINT8 Reason = 0;	// GAME_END_REASON

	GAME_END_NOTIFY_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::GAME_END_NOTIFY) {}
};


//----------------------------------------------------------------- 전적
struct RECORD_REQUEST_PACKET : public PACKET_HEADER
{
	RECORD_REQUEST_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::RECORD_REQUEST) {}
};

struct RECORD_RESPONSE_PACKET : public PACKET_HEADER
{
	INT16 Result = 0;
	UINT32 Win = 0;
	UINT32 Lose = 0;
	UINT32 BestScore = 0;

	RECORD_RESPONSE_PACKET() : PACKET_HEADER(sizeof(*this), PACKET_ID::RECORD_RESPONSE) {}
};

#pragma pack(pop) //위에 설정된 패킹설정이 사라짐
