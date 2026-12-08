#pragma once

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "ErrorCode.h"
#include "Packet.h"

// Redis 스레드와 로직 스레드가 주고받는 작업. (수업 Ver.6 과 같은 구조)
// 응답(RESPONSE_*) 번호는 로직 스레드의 함수 테이블에 패킷처럼 등록된다.
enum class RedisTaskID : UINT16
{
	INVALID = 0,

	REQUEST_LOGIN = 1001,
	RESPONSE_LOGIN = 1002,

	REQUEST_REGISTER = 1007,
	RESPONSE_REGISTER = 1008,

	REQUEST_SAVE_RESULT = 1003,	// 응답 없음

	REQUEST_RECORD = 1005,
	RESPONSE_RECORD = 1006,
};


struct RedisTask
{
	UINT32 UserIndex = 0;
	RedisTaskID TaskID = RedisTaskID::INVALID;
	UINT16 DataSize = 0;
	char* pData = nullptr;

	void Release()
	{
		if (pData != nullptr)
		{
			delete[] pData;
			pData = nullptr;
		}
	}
};


#pragma pack(push,1)

struct RedisLoginReq
{
	char UserID[MAX_USER_ID_LEN + 1] = { 0, };
	char UserPW[MAX_USER_PW_LEN + 1] = { 0, };
};

struct RedisLoginRes
{
	char UserID[MAX_USER_ID_LEN + 1] = { 0, };
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };
	UINT16 Result = (UINT16)ERROR_CODE::NONE;
	UINT32 Win = 0;
	UINT32 Lose = 0;
};

struct RedisRegisterReq
{
	char UserID[MAX_USER_ID_LEN + 1] = { 0, };
	char UserPW[MAX_USER_PW_LEN + 1] = { 0, };
	char Nickname[MAX_NICKNAME_LEN + 1] = { 0, };
};

struct RedisRegisterRes
{
	UINT16 Result = (UINT16)ERROR_CODE::NONE;
};

struct RedisSaveResultReq
{
	char WinnerID[MAX_USER_ID_LEN + 1] = { 0, };
	char LoserID[MAX_USER_ID_LEN + 1] = { 0, };
	UINT32 WinnerScore = 0;
	UINT32 LoserScore = 0;
};

struct RedisRecordReq
{
	char UserID[MAX_USER_ID_LEN + 1] = { 0, };
};

struct RedisRecordRes
{
	UINT16 Result = (UINT16)ERROR_CODE::NONE;
	UINT32 Win = 0;
	UINT32 Lose = 0;
	UINT32 BestScore = 0;
};

#pragma pack(pop) //위에 설정된 패킹설정이 사라짐
