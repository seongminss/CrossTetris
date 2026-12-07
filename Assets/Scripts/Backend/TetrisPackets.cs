using System;
using System.Runtime.InteropServices;
using System.Text;

// 십자 투영 테트리스 서버(TetrisServer) 와 주고받는 패킷 정의.
// 수업 Scripts06 의 Backend 폴더 대신 이 Backend 폴더를 통째로 넣는다. (수업 Packets.cs, UnsafeCode.cs 는 넣지 말 것)
// 서버의 Packet.h 와 번호·필드 순서·크기가 1바이트도 틀리면 안 된다.
// 모든 구조체는 Pack = 1 (서버의 #pragma pack(push, 1) 과 같게). Size 는 헤더 5바이트를 뺀 본문 크기.

public enum E_PACKET
{
    LOGIN_REQUEST = 201,
    LOGIN_RESPONSE = 202,

    REGISTER_REQUEST = 203,
    REGISTER_RESPONSE = 204,

    ROOM_ENTER_REQUEST = 206,
    ROOM_ENTER_RESPONSE = 207,
    ROOM_NEW_USER_NOTIFY = 208,
    ROOM_USER_INFO_NOTIFY = 209,

    ROOM_CREATE_REQUEST = 210,
    ROOM_CREATE_RESPONSE = 211,    // 성공하면 만든 사람은 바로 그 방에 들어가 있다
    ROOM_LIST_REQUEST = 212,       // 본문 없음 → SendEmpty
    ROOM_LIST_RESPONSE = 213,

    ROOM_LEAVE_REQUEST = 215,      // 응답 없음. 보낸 뒤 바로 로비로
    ROOM_LEAVE_USER_NOTIFY = 217,

    CHAT_REQUEST = 221,            // 응답 없음. 보낸 사람에게도 CHAT_NOTIFY 가 온다
    CHAT_NOTIFY = 223,

    GAME_READY_REQUEST = 231,      // 응답 없음. 성공하면 GAME_READY_NOTIFY 가 나에게도 온다
    GAME_READY_NOTIFY = 233,
    GAME_START_NOTIFY = 234,
    GAME_COUNTDOWN_NOTIFY = 235,

    PIECE_LOCK_REQUEST = 241,      // 응답 없음. 공격량은 클라이언트가 직접 계산
    PIECE_LOCK_NOTIFY = 243,
    GARBAGE_GAUGE_UPDATE = 244,

    GAME_OVER_REQUEST = 251,
    GAME_END_NOTIFY = 253,

    RECORD_REQUEST = 261,
    RECORD_RESPONSE = 262,
    USER_LIST_REQUEST = 263,
    USER_LIST_RESPONSE = 264,

    PLAYER_MOVE_REQUEST = 271,
    PLAYER_MOVE_UPDATE = 273,
}

public enum E_ERROR_CODE : ushort
{
    NONE = 0,

    LOGIN_USER_ALREADY = 31,
    LOGIN_USER_USED_ALL_OBJ = 32,
    LOGIN_USER_INVALID_PW = 33,
    LOGIN_REQUIRED = 34,

    REGISTER_ID_ALREADY = 35,
    REGISTER_INVALID_INPUT = 36,
    REGISTER_NICKNAME_ALREADY = 37,

    ENTER_ROOM_INVALID_USER_STATUS = 52,
    ENTER_ROOM_FULL_USER = 54,
    ENTER_ROOM_NO_EMPTY_ROOM = 55,
    ROOM_CREATE_INVALID_TITLE = 56,

    ROOM_INVALID_INDEX = 61,
    LEAVE_ROOM_INVALID_ROOM_INDEX = 71,

    GAME_INVALID_USER_STATUS = 91,
    GAME_ALREADY_PLAYING = 92,
    GAME_NOT_PLAYING = 93,
    GAME_INVALID_PIECE = 94,
    GAME_INVALID_GARBAGE = 95,

    DB_FAIL = 101,
}

public enum E_GAME_END_REASON : byte
{
    TOP_OUT = 0,
    LEAVE = 1,
}

public static class TetrisPacketConst
{
    public const int MAX_ROOM_TITLE_LEN = 60;
    public const int MAX_ROOM_TITLE_CHARS = 20;
    public const int MAX_ROOM_LIST = 16;
    public const int MAX_USER_LIST = 32;
    public const int MAX_PIECE_CELLS = 4;
    public const int MAX_GARBAGE_DROP = 30;
    public const int GAME_START_DELAY_SEC = 5;
    public const int GARBAGE_BLOCKS_PER_ATTACK = 6;
    public const int MAX_CHAT_MSG_SIZE = 256;
    public const int MAX_NICKNAME_LEN = 36;
    public const int MAX_NICKNAME_CHARS = 12;
    public const int MIN_USER_ID_LEN = 4;
    public const int MAX_USER_ID_INPUT_LEN = 16;
    public const int MIN_USER_PW_LEN = 4;
    public const int MAX_USER_PW_INPUT_LEN = 16;
    public const int MAX_USER_PW_LEN = 32;
}

//------------------------------------------------------------ 로그인
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 66)]
struct P_LoginReq
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)]
    public string userID;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)]
    public string userPW;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 47)]
struct P_LoginRes
{
    public ushort result;
    public long userUUID;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] nickname;
}

//------------------------------------------------------------ 회원가입
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 103)]
struct P_RegisterReq
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)]
    public string userID;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)]
    public string userPW;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] nickname;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 2)]
struct P_RegisterRes
{
    public ushort result;
}

//------------------------------------------------------------ 방
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 4)]
struct P_RoomEnterRequest
{
    public int roomNumber;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 67)]
struct P_RoomEnterResponse
{
    public short result;
    public int roomNumber;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 61)]
    public byte[] title;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 45)]
struct P_RoomNewUserNotify
{
    public long userUUID;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] nickname;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 46)]
struct P_RoomUserInfoNotify
{
    public long userUUID;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] nickname;
    public byte isReady;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 45)]
struct P_RoomLeaveUserNotify
{
    public long userUUID;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] nickname;
}

//------------------------------------------------------------ 방 만들기 · 방 목록
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 61)]
struct P_RoomCreateRequest
{
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 61)]
    public byte[] title;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 67)]
struct P_RoomCreateResponse
{
    public short result;
    public int roomNumber;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 61)]
    public byte[] title;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 105)]
public struct P_RoomInfo
{
    public int roomNumber;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 61)]
    public byte[] title;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] hostNickname;
    public byte userCount;
    public byte maxUserCount;
    public byte state;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 1681)]
struct P_RoomListResponse
{
    public byte roomCount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
    public P_RoomInfo[] rooms;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 49)]
public struct P_UserInfo
{
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] nickname;
    public int roomNumber;
    public uint win;
    public uint lose;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 1569)]
struct P_UserListResponse
{
    public byte userCount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
    public P_UserInfo[] users;
}

//------------------------------------------------------------ 채팅
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 257)]
struct P_ChatRequest
{
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 257)]
    public byte[] message;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 302)]
struct P_ChatNotify
{
    public long userUUID;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] nickname;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 257)]
    public byte[] message;
}

// 채팅 글과 닉네임은 한글이 깨지지 않도록 UTF-8 바이트로 주고받는다.
public static class ChatText
{
    public static byte[] Encode(string text)
    {
        return Encode(text, TetrisPacketConst.MAX_CHAT_MSG_SIZE);
    }

    // maxBytes 를 넘으면 글자 중간이 잘리지 않게 앞에서 자른다. 배열은 끝의 \0 까지 maxBytes + 1 칸
    public static byte[] Encode(string text, int maxBytes)
    {
        byte[] result = new byte[maxBytes + 1];
        if (string.IsNullOrEmpty(text))
        {
            return result;
        }
        Encoder encoder = Encoding.UTF8.GetEncoder();
        char[] chars = text.ToCharArray();
        encoder.Convert(chars, 0, chars.Length, result, 0, maxBytes, true, out _, out _, out _);
        return result;
    }

    public static int ByteCount(string text)
    {
        return string.IsNullOrEmpty(text) ? 0 : Encoding.UTF8.GetByteCount(text);
    }

    public static string Decode(byte[] bytes)
    {
        if (bytes == null)
        {
            return "";
        }
        int length = Array.IndexOf(bytes, (byte)0);
        if (length < 0)
        {
            length = bytes.Length;
        }
        return Encoding.UTF8.GetString(bytes, 0, length);
    }
}

//------------------------------------------------------------ 준비·시작
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 1)]
struct P_GameReadyRequest
{
    public byte isReady;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 16)]
struct P_PlayerMoveRequest
{
    public float posX;
    public float posY;
    public float posZ;
    public float rotY;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 24)]
struct P_PlayerMoveUpdate
{
    public long userUUID;
    public float posX;
    public float posY;
    public float posZ;
    public float rotY;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 9)]
struct P_GameReadyNotify
{
    public long userUUID;
    public byte isReady;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 49)]
struct P_GameStartNotify
{
    public uint seed;
    public long opponentUUID;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] opponentNickname;
}

// 둘 다 준비하면 방 전원에게 온다. seconds 초 뒤 GAME_START_NOTIFY.
// 그 사이 GAME_READY_NOTIFY(isReady=0) 또는 ROOM_LEAVE_USER_NOTIFY 가 오면 취소된 것.
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 1)]
struct P_GameCountdownNotify
{
    public byte seconds;
}

//------------------------------------------------------------ 게임 진행
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 3)]
public struct P_BlockCell
{
    public sbyte x;
    public sbyte y;
    public sbyte z;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 54)]
struct P_PieceLockRequest
{
    public byte pieceType;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public P_BlockCell[] cells;
    public byte clearSingle;
    public byte clearDouble;
    public byte chainCount;
    public byte garbageCount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 30)]
    public byte[] garbageColumns;
    public uint score;
    public ushort lines;
    public byte level;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 64)]
struct P_PieceLockNotify
{
    public long userUUID;
    public byte pieceType;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public P_BlockCell[] cells;
    public byte clearSingle;
    public byte clearDouble;
    public byte chainCount;
    public byte garbageCount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 30)]
    public byte[] garbageColumns;
    public uint score;
    public ushort lines;
    public byte level;
    public ushort attackSent;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 10)]
struct P_GarbageGaugeUpdate
{
    public long userUUID;
    public ushort pendingBlocks;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 4)]
struct P_GameOverRequest
{
    public uint score;
}

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 46)]
struct P_GameEndNotify
{
    public long winnerUUID;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 37)]
    public byte[] winnerNickname;
    public byte reason;
}

//------------------------------------------------------------ 전적
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 14)]
struct P_RecordResponse
{
    public short result;
    public uint win;
    public uint lose;
    public uint bestScore;
}
