#pragma once

// 결과 코드. 클라이언트에 보내는 RESPONSE 의 Result 값이다.
// 71, 91~95 는 응답이 없는 요청에서 나오므로 서버 콘솔 로그에만 찍힌다.
// 클라이언트(C#)의 ERROR_CODE 와 번호가 같아야 한다.
enum class ERROR_CODE : unsigned short
{
	NONE = 0,

	USER_MGR_INVALID_USER_INDEX = 11,
	USER_MGR_INVALID_USER_UNIQUEID = 12,

	LOGIN_USER_ALREADY = 31,		// 이미 접속 중인 ID 이거나, 이미 로그인한 연결
	LOGIN_USER_USED_ALL_OBJ = 32,	// 서버 정원 초과
	LOGIN_USER_INVALID_PW = 33,		// 없는 ID 이거나 비밀번호가 틀림
	LOGIN_REQUIRED = 34,			// 로그인해야 쓸 수 있는 요청

	REGISTER_ID_ALREADY = 35,		// 이미 있는 ID
	REGISTER_INVALID_INPUT = 36,	// ID · 비밀번호 · 닉네임 형식이 맞지 않음
	REGISTER_NICKNAME_ALREADY = 37,	// 이미 있는 닉네임

	ENTER_ROOM_NOT_FINDE_USER = 51,
	ENTER_ROOM_INVALID_USER_STATUS = 52,	// 로그인 안 했거나 이미 방에 있음
	ENTER_ROOM_NOT_USED_STATUS = 53,
	ENTER_ROOM_FULL_USER = 54,				// 방에 2명이 다 참
	ENTER_ROOM_NO_EMPTY_ROOM = 55,			// 방을 더 만들 수 없음 (방이 모두 사용 중)
	ROOM_CREATE_INVALID_TITLE = 56,			// 방 제목이 비었거나 20글자를 넘음

	ROOM_INVALID_INDEX = 61,				// 없는 방 (목록을 받은 뒤 방이 없어짐)

	LEAVE_ROOM_INVALID_ROOM_INDEX = 71,		// 방에 있지 않음

	GAME_INVALID_USER_STATUS = 91,	// 방에 있지 않음
	GAME_ALREADY_PLAYING = 92,		// 게임 중에는 할 수 없는 요청
	GAME_NOT_PLAYING = 93,			// 게임 중이 아님
	GAME_INVALID_PIECE = 94,		// 블록 정보가 규칙에 맞지 않음
	GAME_INVALID_GARBAGE = 95,		// 쓰레기 블록 정보가 규칙에 맞지 않음

	DB_FAIL = 101,					// DB(MySQL · Redis) 처리 실패
};
