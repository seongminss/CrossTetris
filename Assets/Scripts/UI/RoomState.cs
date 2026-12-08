using System;
using System.Collections.Generic;
using UnityEngine;

public class RoomPlayer
{
    public long UUID;
    public string Nickname;
    public bool IsReady;
    public bool HasPosition;
    public Vector3 Position;
    public float RotY;
}

public class RoomState : IPacketReceiver
{
    private static readonly RoomState instance = new RoomState();
    private bool isListening;

    public static readonly List<RoomPlayer> Players = new List<RoomPlayer>();
    public static bool IsPlaying { get; private set; }
    public static float CountdownEndTime { get; private set; } = -1f;
    public static string Message { get; private set; } = "";
    public static bool NeedSendPosition;

    public static uint Seed { get; private set; }
    public static long OpponentUUID { get; private set; }
    public static string OpponentNickname { get; private set; } = "";

    // 게임 중 패킷(블록 고정 · 게이지)은 씬이 바뀌는 사이에도 잃지 않게 여기 쌓아 두고 TetrisGame 이 꺼내 쓴다
    public static readonly Queue<Packet> GamePackets = new Queue<Packet>();

    public static event Action Changed;
    public static event Action GameStarted;
    public static event Action<bool> GameEnded;

    public static bool InRoom
    {
        get { return instance.isListening; }
    }

    public static void Join(int roomNumber, string title)
    {
        Reset();
        GameSession.RoomNumber = roomNumber;
        GameSession.RoomTitle = title;
        instance.isListening = true;
        Client.TCP.AddPacketReceiver(instance);
    }

    public static void Leave()
    {
        if (instance.isListening && Client.TCP.IsConnected)
        {
            Client.TCP.SendEmpty(E_PACKET.ROOM_LEAVE_REQUEST);
        }
        Reset();
    }

    public static void Reset()
    {
        if (instance.isListening)
        {
            instance.isListening = false;
            Client.TCP.RemovePacketReceiver(instance);
        }
        Players.Clear();
        GamePackets.Clear();
        IsPlaying = false;
        CountdownEndTime = -1f;
        Message = "";
        NeedSendPosition = true;
        Seed = 0;
        OpponentUUID = 0;
        OpponentNickname = "";
        GameSession.RoomNumber = -1;
        GameSession.RoomTitle = "";
    }

    public static RoomPlayer Find(long uuid)
    {
        return Players.Find(p => p.UUID == uuid);
    }

    public static int SlotOf(long uuid)
    {
        return Players.FindIndex(p => p.UUID == uuid);
    }

    public void OnPacketReceived(Packet packet)
    {
        switch ((E_PACKET)packet.pbase.packet_id)
        {
            case E_PACKET.PIECE_LOCK_NOTIFY:
            case E_PACKET.GARBAGE_GAUGE_UPDATE:
                if (IsPlaying)
                {
                    GamePackets.Enqueue(packet);
                }
                return;
            case E_PACKET.PLAYER_MOVE_UPDATE:
            {
                P_PlayerMoveUpdate notify = UnsafeCode.ByteArrayToStructure<P_PlayerMoveUpdate>(packet.data);
                RoomPlayer mover = Find(notify.userUUID);
                if (mover != null)
                {
                    mover.Position = new Vector3(notify.posX, notify.posY, notify.posZ);
                    mover.RotY = notify.rotY;
                    mover.HasPosition = true;
                }
                return;
            }
            case E_PACKET.ROOM_NEW_USER_NOTIFY:
            {
                P_RoomNewUserNotify notify = UnsafeCode.ByteArrayToStructure<P_RoomNewUserNotify>(packet.data);
                AddPlayer(notify.userUUID, ChatText.Decode(notify.nickname), false);
                break;
            }
            case E_PACKET.ROOM_USER_INFO_NOTIFY:
            {
                P_RoomUserInfoNotify notify = UnsafeCode.ByteArrayToStructure<P_RoomUserInfoNotify>(packet.data);
                AddPlayer(notify.userUUID, ChatText.Decode(notify.nickname), notify.isReady != 0);
                break;
            }
            case E_PACKET.ROOM_LEAVE_USER_NOTIFY:
            {
                P_RoomLeaveUserNotify notify = UnsafeCode.ByteArrayToStructure<P_RoomLeaveUserNotify>(packet.data);
                Players.RemoveAll(p => p.UUID == notify.userUUID);
                CountdownEndTime = -1f;
                if (!IsPlaying)
                {
                    Message = ChatText.Decode(notify.nickname) + "님이 나갔습니다";
                }
                break;
            }
            case E_PACKET.GAME_READY_NOTIFY:
            {
                P_GameReadyNotify notify = UnsafeCode.ByteArrayToStructure<P_GameReadyNotify>(packet.data);
                RoomPlayer player = Find(notify.userUUID);
                if (player != null)
                {
                    player.IsReady = notify.isReady != 0;
                }
                if (notify.isReady == 0)
                {
                    CountdownEndTime = -1f;
                }
                Message = "";
                break;
            }
            case E_PACKET.GAME_COUNTDOWN_NOTIFY:
            {
                P_GameCountdownNotify notify = UnsafeCode.ByteArrayToStructure<P_GameCountdownNotify>(packet.data);
                CountdownEndTime = Time.unscaledTime + notify.seconds;
                break;
            }
            case E_PACKET.GAME_START_NOTIFY:
            {
                P_GameStartNotify notify = UnsafeCode.ByteArrayToStructure<P_GameStartNotify>(packet.data);
                IsPlaying = true;
                GamePackets.Clear();
                CountdownEndTime = -1f;
                Seed = notify.seed;
                OpponentUUID = notify.opponentUUID;
                OpponentNickname = ChatText.Decode(notify.opponentNickname);
                foreach (RoomPlayer p in Players)
                {
                    p.IsReady = false;
                }
                GameStarted?.Invoke();
                break;
            }
            case E_PACKET.GAME_END_NOTIFY:
            {
                P_GameEndNotify notify = UnsafeCode.ByteArrayToStructure<P_GameEndNotify>(packet.data);
                IsPlaying = false;
                bool isWin = notify.winnerUUID == GameSession.UserUUID;
                bool byLeave = notify.reason == (byte)E_GAME_END_REASON.LEAVE;
                Message = isWin ? (byLeave ? "상대가 나가서 승리했습니다!" : "승리했습니다!") : "패배했습니다";
                foreach (RoomPlayer p in Players)
                {
                    p.IsReady = false;
                }
                GameEnded?.Invoke(isWin);
                break;
            }
            default:
                return;
        }
        Changed?.Invoke();
    }

    private static void AddPlayer(long uuid, string nickname, bool isReady)
    {
        RoomPlayer player = Find(uuid);
        if (player == null)
        {
            player = new RoomPlayer { UUID = uuid };
            Players.Add(player);
        }
        player.Nickname = nickname;
        player.IsReady = isReady;
        if (uuid != GameSession.UserUUID)
        {
            Message = "";
            NeedSendPosition = true;
        }
    }
}
