using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 십자 투영 테트리스 1:1 대전 화면. 웹 프로토타입(vs/index.html)의 규칙을 그대로 옮겼다.
// 씬에는 카메라와 이 컴포넌트만 두면 된다. 우물 · 2D 판 · HUD 는 실행할 때 만든다.
// 로그인하지 않고 이 씬을 바로 실행하면 서버 없이 혼자 하는 연습 모드가 된다.
// 월드의 NPC 에게 말을 걸면 BotMatch 가 켜진 채로 들어와 CPU 와 붙는다 (서버 없이 이 클라이언트 안에서만).
public class TetrisGame : MonoBehaviour
{
    // NPC 가 씬을 넘기기 직전에 켠다. Start 에서 읽고 바로 끈다
    public static bool BotMatch;

    // ---- 규칙 (서버 GameRule.h 와 같아야 한다) ----
    public const int W = 9, D = 9, H = 15, A0 = 3, A1 = 5, GREY = 9;
    private const float YAW = 0.55f;
    private const float LOCK_DELAY = 0.5f;
    private const int MAX_LOCK_RESETS = 15;
    private const float START_COUNTDOWN = 3f;
    private const float BACK_TO_WORLD_SEC = 4f;
    private const int BOARD_CELL = 36, OPP_CELL = 14, PREVIEW_CELL = 12;
    private const string WORLD_SCENE = "World", LOBBY_SCENE = "Login";
    // 상대 우물은 내 카메라에 안 잡히는 먼 곳에 만들고, 상대 카메라로만 찍는다
    private static readonly Vector3 OPP_ORIGIN = new Vector3(0f, 0f, -300f);

    private static readonly string[] NAMES = { "I", "O", "T", "L", "S", "삼각대", "나선 A", "나선 B" };
    // cells[1] 이 회전 중심. 블록 번호(PieceType) 0~7 은 서버와 같은 순서
    private static readonly Vector3Int[][] SH =
    {
        new[] { V(-1, 0, 0), V(0, 0, 0), V(1, 0, 0), V(2, 0, 0) },
        new[] { V(0, 1, 0), V(0, 0, 0), V(1, 0, 0), V(1, 1, 0) },
        new[] { V(-1, 0, 0), V(0, 0, 0), V(1, 0, 0), V(0, 1, 0) },
        new[] { V(-1, 0, 0), V(0, 0, 0), V(1, 0, 0), V(1, 1, 0) },
        new[] { V(-1, 0, 0), V(0, 0, 0), V(0, 1, 0), V(1, 1, 0) },
        new[] { V(1, 0, 0), V(0, 0, 0), V(0, 1, 0), V(0, 0, 1) },
        new[] { V(-1, 0, 0), V(0, 0, 0), V(0, 0, 1), V(0, 1, 1) },
        new[] { V(0, 0, -1), V(0, 0, 0), V(1, 0, 0), V(1, 1, 0) },
    };
    private static readonly Color32[] COL = { C(0x4cc9f0), C(0xffb703), C(0x9b5de5), C(0xff8c42), C(0x3ddc97), C(0xff4d6d), C(0xfee440), C(0xf15bb5), C(0x6b7398) };
    private static readonly Color32 CYAN = C(0x4cc9f0), MAGENTA = C(0xf15bb5), YELLOW = C(0xffd166), BG = C(0x0b1020), BOARD_BG = C(0x0f1634);
    private static readonly Color32 INK = C(0xe8ecff), DIM = C(0x8a94c7), RED = C(0xff4d6d), PANEL = new Color32(16, 22, 48, 220);
    // 기둥 번호 0~44 : z 바깥, x 안쪽으로 + 모양 칸에만 번호. 서버 GameRule::ColumnIndex 와 같은 순서
    private static readonly Vector2Int[] COLUMNS = BuildColumns();

    private static Vector3Int V(int x, int y, int z) { return new Vector3Int(x, y, z); }
    private static Color32 C(int h) { return new Color32((byte)(h >> 16), (byte)(h >> 8), (byte)h, 255); }

    private struct Line { public int y; public bool a, b; }
    private class Piece { public int i; public Vector3Int[] cells; public Vector3Int pos; }
    private enum State { Countdown, Play, WaitResult, Over }

    // ---- 게임 상태 ----
    private bool online, bot;
    private State state;
    private int[,,] grid = new int[H, D, W];
    private int[,,] oppGrid = new int[H, D, W];
    private Piece cur;
    private readonly List<int> queue = new List<int>();
    private readonly List<int> bag = new List<int>();
    private System.Random bagRng;
    private readonly System.Random garbageRng = new System.Random();
    private int holdI = -1;
    private bool canHold = true;
    private long score;
    private int lines;
    private float acc, lockT, stateTime, backTime = -1f;
    private int resets, lowY, view;
    private float targetA = YAW, camA = YAW;
    private int myPending, oppPending, sent;
    private long oppScore;
    // CPU 상대 : 같은 시드의 자기 블록 가방, 놓을 자리 고르기 · 쓰레기 기둥용 난수, 다음 수까지 남은 시간
    private readonly List<int> cpuBag = new List<int>();
    private System.Random cpuBagRng;
    private readonly System.Random cpuRng = new System.Random();
    private float cpuT, elapsed;
    private readonly List<int> flashRows = new List<int>();
    private float flashUntil;
    private readonly HashSet<int> freshGarbage = new HashSet<int>();
    private readonly Dictionary<Key, float> held = new Dictionary<Key, float>();
    private bool lockedDirty = true, pieceDirty = true, oppDirty = true;

    // ---- 화면 ----
    private Camera cam, oppCam;
    private Transform myRoot, oppRoot;
    private CubePool lockedPool, activePool, ghostPool, oppPool;
    private readonly List<Transform> falling = new List<Transform>();
    private readonly List<float> fallTargets = new List<float>();
    private float fallStart;
    private Mesh cubeMesh;
    private Shader litShader, unlitShader;
    private readonly Dictionary<int, Material> mats = new Dictionary<int, Material>();
    private readonly Dictionary<int, Material> ghostMats = new Dictionary<int, Material>();
    private Font font;
    private Board2D boardA, boardB, oppA, oppB, holdBoard;
    private Board2D[] nextBoards;
    private RawImage holdImage;
    private Text scoreText, meText, oppText, msgText, countText, overlayTitle, overlayText;
    private GameObject overlay;
    private RectTransform gaugeFill;
    private float msgUntil;
    private int lastCountSound = -1; // 소리 : 시작 카운트다운 숫자가 바뀔 때만 울리려고

    private readonly int[] projTmp = new int[9];

    // ======================================================================== 시작 · 끝

    private void OnEnable()
    {
        RoomState.GameEnded += OnGameEnded;
        Client.TCP.OnDisconnect += OnDisconnected;
    }

    private void OnDisable()
    {
        RoomState.GameEnded -= OnGameEnded;
        Client.TCP.OnDisconnect -= OnDisconnected;
    }

    private void Start()
    {
        SelfCheck();
        Application.runInBackground = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        bot = BotMatch;
        BotMatch = false;
        online = !bot && GameSession.IsLoggedIn && RoomState.InRoom;
        if (online && !RoomState.IsPlaying)
        {
            // 씬이 바뀌는 사이에 게임이 이미 끝났다 (상대가 바로 나감 등). 결과는 월드에서 보여 준다
            SceneManager.LoadScene(WORLD_SCENE);
            return;
        }

        BuildWorld();
        BuildUI();
        StartGame(online ? RoomState.Seed : (uint)Random.Range(1, int.MaxValue));
    }

    private void StartGame(uint seed)
    {
        bagRng = new System.Random((int)seed);
        cpuBagRng = new System.Random((int)seed);
        cpuBag.Clear();
        cpuT = elapsed = 0f;
        bag.Clear();
        queue.Clear();
        grid = new int[H, D, W];
        oppGrid = new int[H, D, W];
        cur = null;
        holdI = -1;
        canHold = true;
        score = lines = 0;
        myPending = oppPending = sent = 0;
        oppScore = 0;
        held.Clear();
        Fill();
        DrawPreviews();
        overlay.SetActive(false);
        state = State.Countdown;
        stateTime = Time.time;
        lockedDirty = pieceDirty = oppDirty = true;
        RefreshHud();
    }

    private void OnGameEnded(bool isWin)
    {
        if (bot) return;
        state = State.Over;
        cur = null;
        pieceDirty = true;
        ShowOverlay(isWin ? "승리!" : "패배", RoomState.Message + "\n잠시 후 방으로 돌아가요");
        backTime = Time.time + BACK_TO_WORLD_SEC;
    }

    private void OnDisconnected()
    {
        GameSession.Clear();
        SceneManager.LoadScene(LOBBY_SCENE);
    }

    private void Leave()
    {
        if (bot)
        {
            SceneManager.LoadScene(WORLD_SCENE); // 봇전은 방에 있는 채로 했으니 방으로 돌아간다
            return;
        }
        if (online)
        {
            RoomState.Leave(); // 게임 중에 나가면 서버가 상대 승리로 처리한다
        }
        SceneManager.LoadScene(LOBBY_SCENE);
    }

    private void GameOver()
    {
        cur = null;
        pieceDirty = true;
        if (bot)
        {
            EndBotMatch(false);
            return;
        }
        if (!online)
        {
            state = State.Over;
            ShowOverlay("연습 끝", "점수 " + score.ToString("N0") + "\nEnter 로 다시 하기 · ESC 나가기");
            return;
        }
        state = State.WaitResult;
        Client.TCP.SendPacket2(E_PACKET.GAME_OVER_REQUEST, new P_GameOverRequest { score = (uint)score });
        Say("꼭대기를 넘었어요");
    }

    // ======================================================================== 매 프레임

    private void Update()
    {
        if (overlay == null)
        {
            return;
        }
        float dt = Mathf.Min(0.1f, Time.deltaTime);
        ReceivePackets();

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            Leave();
            return;
        }

        if (state == State.Countdown)
        {
            float left = START_COUNTDOWN - (Time.time - stateTime);
            countText.text = left > 0f ? Mathf.CeilToInt(left).ToString() : "";
            int shown = left > 0f ? Mathf.CeilToInt(left) : 0;
            if (shown > 0 && shown != lastCountSound) GameAudio.PlayTick();
            lastCountSound = shown;
            if (left <= 0f)
            {
                state = State.Play;
                lastCountSound = -1;
                GameAudio.PlayGo();
                Say("시작!");
                Spawn(-1);
            }
        }
        else if (state == State.Play && kb != null)
        {
            HandleInput(kb, dt);
            if (bot && state == State.Play)
            {
                elapsed += dt;
                cpuT += dt;
                if (cpuT >= Mathf.Max(0.45f, 1.5f - elapsed / 90f)) { cpuT = 0f; CpuStep(); } // 90초에 걸쳐 빨라진다
            }
            if (cur != null)
            {
                acc += dt;
                if (acc >= Speed())
                {
                    acc = 0f;
                    TryMove(V(0, -1, 0));
                }
                if (cur != null)
                {
                    if (cur.pos.y < lowY) { lowY = cur.pos.y; resets = 0; }
                    if (Grounded()) { lockT += dt; if (lockT >= LOCK_DELAY) Lock(); }
                    else lockT = 0f;
                }
            }
        }
        else if (state == State.Over && !online && kb != null && kb.enterKey.wasPressedThisFrame)
        {
            StartGame((uint)Random.Range(1, int.MaxValue));
        }

        if (backTime > 0f && Time.time >= backTime)
        {
            backTime = -1f;
            SceneManager.LoadScene(WORLD_SCENE);
            return;
        }

        // 카메라 : 시점 전환 때 부드럽게 돈다
        camA += (targetA - camA) * Mathf.Min(1f, dt * 9f);
        float r = 38f * Mathf.Max(1f, 0.95f / cam.aspect);
        cam.transform.position = new Vector3(r * Mathf.Sin(camA), H / 2f + r * 0.36f, -r * Mathf.Cos(camA));
        cam.transform.LookAt(new Vector3(0f, H / 2f - 0.6f, 0f));

        AnimateGarbage();
        if (msgUntil > 0f && Time.time > msgUntil) { msgText.text = ""; msgUntil = 0f; }
        if (flashRows.Count > 0 && Time.time > flashUntil) { flashRows.Clear(); pieceDirty = true; }
    }

    private void LateUpdate()
    {
        if (overlay == null)
        {
            return;
        }
        if (lockedDirty) { RebuildLocked(); lockedDirty = false; pieceDirty = true; }
        if (pieceDirty) { RebuildPiece(); DrawBoard(boardA, 0, grid, true); DrawBoard(boardB, 1, grid, true); pieceDirty = false; }
        if (oppDirty) { RebuildOpp(); DrawBoard(oppA, 0, oppGrid, false); DrawBoard(oppB, 1, oppGrid, false); oppDirty = false; }
    }

    // ======================================================================== 입력

    // 누르고 있으면 반복되는 키 : [반복 전 대기, 반복 간격] (초)
    private static readonly Dictionary<Key, Vector2> REP = new Dictionary<Key, Vector2>
    {
        { Key.LeftArrow, new Vector2(0.17f, 0.05f) }, { Key.RightArrow, new Vector2(0.17f, 0.05f) },
        { Key.W, new Vector2(0.17f, 0.05f) }, { Key.S, new Vector2(0.17f, 0.05f) }, { Key.DownArrow, new Vector2(0f, 0.03f) },
    };

    public static int Reps(float t, float das, float arr) { return t < das ? 0 : Mathf.FloorToInt((t - das) / arr + 1e-4f) + 1; }

    private void HandleInput(Keyboard kb, float dt)
    {
        foreach (KeyValuePair<Key, Vector2> rep in REP)
        {
            if (kb[rep.Key].wasPressedThisFrame) { held[rep.Key] = 0f; Act(rep.Key); continue; }
            if (!kb[rep.Key].isPressed) { held.Remove(rep.Key); continue; }
            if (!held.TryGetValue(rep.Key, out float t)) continue;
            int n = Reps(t + dt, rep.Value.x, rep.Value.y) - Reps(t, rep.Value.x, rep.Value.y);
            held[rep.Key] = t + dt;
            for (int i = 0; i < Mathf.Min(n, 9) && cur != null; i++) Act(rep.Key);
        }
        Key[] once = { Key.UpArrow, Key.X, Key.Z, Key.LeftCtrl, Key.RightCtrl, Key.A, Key.D, Key.Q, Key.E, Key.C, Key.LeftShift, Key.RightShift, Key.Space };
        foreach (Key k in once)
        {
            if (kb[k].wasPressedThisFrame && state == State.Play) Act(k);
        }
    }

    private void Act(Key k)
    {
        switch (k)
        {
            case Key.LeftArrow: Move(-1, 0); break;
            case Key.RightArrow: Move(1, 0); break;
            case Key.W: Move(0, 1); break;
            case Key.S: Move(0, -1); break;
            case Key.DownArrow: if (cur != null && TryMove(V(0, -1, 0))) { score++; acc = 0f; RefreshHud(); } break;
            case Key.UpArrow: case Key.X: Rot(Fwd()); break;
            case Key.Z: case Key.LeftCtrl: case Key.RightCtrl: Rot(-Fwd()); break;
            case Key.A: Rot(V(0, 1, 0)); break;
            case Key.D: Rot(Right()); break;
            case Key.Q: case Key.E: TurnView(); break;
            case Key.C: case Key.LeftShift: case Key.RightShift: Hold(); break;
            case Key.Space: HardDrop(); break;
        }
    }

    // 화면 안쪽 방향(격자 좌표). 시점에 따라 x 축 또는 z 축
    private Vector3Int Fwd()
    {
        float s = Mathf.Sin(targetA), c = Mathf.Cos(targetA);
        return Mathf.Abs(s) > Mathf.Abs(c) ? V(-(int)Mathf.Sign(s), 0, 0) : V(0, 0, -(int)Mathf.Sign(c));
    }

    private Vector3Int Right() { Vector3Int f = Fwd(); return V(-f.z, 0, f.x); }

    private void Move(int r, int f)
    {
        if (cur == null) return;
        Vector3Int R = Right(), F = Fwd();
        TryMove(R * r + F * f);
    }

    private bool TryMove(Vector3Int d)
    {
        Vector3Int p = cur.pos + d;
        if (!Fits(grid, cur.cells, p)) return false;
        cur.pos = p;
        Touch();
        pieceDirty = true;
        return true;
    }

    private void Rot(Vector3Int axis)
    {
        if (cur == null) return;
        Vector3Int[] nc = Turn(cur.cells, axis);
        Vector3Int R = Right(), F = Fwd();
        Vector3Int[] kicks = { V(0, 0, 0), R, -R, R * 2, -R * 2, F, -F, V(0, 1, 0) };
        foreach (Vector3Int k in kicks)
        {
            if (Fits(grid, nc, cur.pos + k))
            {
                cur.cells = nc;
                cur.pos += k;
                Touch();
                pieceDirty = true;
                return;
            }
        }
    }

    private void TurnView()
    {
        view ^= 1;
        targetA = YAW + view * Mathf.PI / 2f;
        boardLabelA.color = view == 0 ? (Color)INK : (Color)DIM;
        boardLabelB.color = view == 1 ? (Color)INK : (Color)DIM;
    }

    private void Hold()
    {
        if (cur == null || !canHold) return;
        int h = holdI;
        holdI = cur.i;
        canHold = false;
        Spawn(h);
    }

    private void HardDrop()
    {
        if (cur == null) return;
        int d = DropDist();
        cur.pos.y -= d;
        score += d * 2;
        Lock();
    }

    // 바닥에서 움직이거나 돌리면 고정 타이머를 다시 잰다. 새로 내려간 높이마다 최대 15번
    private void Touch() { if (Grounded() && resets < MAX_LOCK_RESETS) { lockT = 0f; resets++; } }
    private bool Grounded() { return !Fits(grid, cur.cells, cur.pos + V(0, -1, 0)); }
    private int DropDist() { int d = 0; while (Fits(grid, cur.cells, cur.pos + V(0, -d - 1, 0))) d++; return d; }
    private int Level() { return 1 + lines / 8; }
    private float Speed() { return Mathf.Max(0.1f, 0.9f - (Level() - 1) * 0.08f); }

    // ======================================================================== 블록 흐름

    private static int Take(List<int> bag, System.Random rng)
    {
        if (bag.Count == 0)
        {
            for (int i = 0; i < SH.Length; i++) bag.Add(i);
            for (int i = bag.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = bag[i]; bag[i] = bag[j]; bag[j] = t; }
        }
        int v = bag[bag.Count - 1];
        bag.RemoveAt(bag.Count - 1);
        return v;
    }

    private void Fill() { while (queue.Count < 4) queue.Add(Take(bag, bagRng)); }

    private void Spawn(int i)
    {
        if (i < 0) { Fill(); i = queue[0]; queue.RemoveAt(0); Fill(); }
        Vector3Int[] cells = (Vector3Int[])SH[i].Clone();
        if (view == 1) cells = Turn(cells, V(0, 1, 0)); // 지금 보는 방향으로 나온다
        int maxY = 0;
        foreach (Vector3Int c in cells) maxY = Mathf.Max(maxY, c.y);
        cur = new Piece { i = i, cells = cells, pos = V((W - 1) / 2, H - 1 - maxY, (D - 1) / 2) };
        lockT = 0f;
        resets = 0;
        lowY = cur.pos.y;
        acc = 0f;
        DrawPreviews();
        pieceDirty = true;
        if (!Fits(grid, cur.cells, cur.pos)) GameOver();
    }

    private void Lock()
    {
        Vector3Int[] placed = new Vector3Int[4];
        for (int k = 0; k < 4; k++)
        {
            Vector3Int p = cur.cells[k] + cur.pos;
            if (p.y >= H) { GameOver(); return; }
            placed[k] = p;
        }
        int pieceType = cur.i;
        foreach (Vector3Int p in placed) grid[p.y, p.z, p.x] = pieceType + 1;

        flashRows.Clear();
        int chain = ClearAll(ref grid, out int single, out int dbl, out long gain, flashRows);
        List<byte> dropped = new List<byte>();
        if (chain > 0)
        {
            flashUntil = Time.time + 0.22f;
            score += gain * Level();
            lines += single + dbl;
            int atk = AttackOf(single, dbl, chain);
            int off = Mathf.Min(atk * TetrisPacketConst.GARBAGE_BLOCKS_PER_ATTACK, myPending);
            int send = atk * TetrisPacketConst.GARBAGE_BLOCKS_PER_ATTACK - off;
            sent += send;
            myPending -= off; // 서버 게이지가 오면 그 값으로 다시 맞춘다
            if (bot) oppPending += send;
            List<string> parts = new List<string>();
            if (dbl > 0) parts.Add("양면 " + dbl + "층!");
            if (single > 0) parts.Add("한 면 " + single + "줄");
            if (chain > 1) parts.Add(chain + " 연쇄");
            if (send > 0) parts.Add("블록 " + send + "개 공격");
            Say(string.Join(" · ", parts));
        }
        else if (myPending > 0)
        {
            // 줄을 못 지운 고정 : 받을 쓰레기를 최대 30개, 무작위 기둥에 떨어뜨린다
            int n = Mathf.Min(myPending, TetrisPacketConst.MAX_GARBAGE_DROP);
            freshGarbage.Clear();
            for (int k = 0; k < n; k++)
            {
                int col = garbageRng.Next(COLUMNS.Length);
                dropped.Add((byte)col);
                int y = DropAt(grid, col);
                if (y >= 0) freshGarbage.Add(Key3(COLUMNS[col].x, y, COLUMNS[col].y));
            }
            myPending -= n;
            Say("쓰레기 블록 " + n + "개!");
        }

        SendLock(pieceType, placed, single, dbl, chain, dropped);
        GameAudio.PlayLock();
        lockedDirty = true;
        acc = 0f;
        canHold = true;
        RefreshHud();
        Spawn(-1);
    }

    // 공격량 (층 단위). 한 면 1, 양면 3, 연쇄가 이어질 때마다 +1
    public static int AttackOf(int single, int dbl, int chain) { return chain == 0 ? 0 : single + dbl * 3 + (chain - 1); }

    private void SendLock(int pieceType, Vector3Int[] cells, int single, int dbl, int chain, List<byte> dropped)
    {
        if (!online) return;
        P_PieceLockRequest req = new P_PieceLockRequest
        {
            pieceType = (byte)pieceType,
            cells = new P_BlockCell[TetrisPacketConst.MAX_PIECE_CELLS],
            clearSingle = (byte)single,
            clearDouble = (byte)dbl,
            // 서버 공격 = 한 면×1 + 양면×3 + ChainCount. 첫 번째 지우기는 연쇄가 아니므로 chain - 1 을 보낸다
            chainCount = (byte)Mathf.Max(0, chain - 1),
            garbageCount = (byte)dropped.Count,
            garbageColumns = new byte[TetrisPacketConst.MAX_GARBAGE_DROP],
            score = (uint)System.Math.Min(score, uint.MaxValue),
            lines = (ushort)Mathf.Min(lines, ushort.MaxValue),
            level = (byte)Mathf.Min(Level(), 255),
        };
        for (int k = 0; k < cells.Length; k++) req.cells[k] = new P_BlockCell { x = (sbyte)cells[k].x, y = (sbyte)cells[k].y, z = (sbyte)cells[k].z };
        dropped.CopyTo(req.garbageColumns);
        Client.TCP.SendPacket2(E_PACKET.PIECE_LOCK_REQUEST, req);
    }

    // ======================================================================== 서버에서 온 것

    private void ReceivePackets()
    {
        while (RoomState.GamePackets.Count > 0)
        {
            Packet packet = RoomState.GamePackets.Dequeue();
            switch ((E_PACKET)packet.pbase.packet_id)
            {
                case E_PACKET.PIECE_LOCK_NOTIFY:
                    ApplyOpponentLock(UnsafeCode.ByteArrayToStructure<P_PieceLockNotify>(packet.data));
                    break;
                case E_PACKET.GARBAGE_GAUGE_UPDATE:
                {
                    P_GarbageGaugeUpdate n = UnsafeCode.ByteArrayToStructure<P_GarbageGaugeUpdate>(packet.data);
                    if (n.userUUID == GameSession.UserUUID)
                    {
                        if (n.pendingBlocks > myPending && state == State.Play) { Say("받을 블록 +" + (n.pendingBlocks - myPending)); GameAudio.PlayGarbage(); }
                        myPending = n.pendingBlocks;
                    }
                    else
                    {
                        oppPending = n.pendingBlocks;
                    }
                    RefreshHud();
                    break;
                }
            }
        }
    }

    // 상대가 보낸 고정을 내 화면의 상대 우물에 똑같이 적용한다 (같은 규칙이라 결과가 같다)
    private void ApplyOpponentLock(P_PieceLockNotify n)
    {
        for (int k = 0; k < n.cells.Length; k++)
        {
            P_BlockCell c = n.cells[k];
            if (c.y >= 0 && c.y < H && Inside(c.x, c.z)) oppGrid[c.y, c.z, c.x] = n.pieceType + 1;
        }
        ClearAll(ref oppGrid, out _, out _, out _, null);
        for (int k = 0; k < n.garbageCount && k < n.garbageColumns.Length; k++)
        {
            if (n.garbageColumns[k] < COLUMNS.Length) DropAt(oppGrid, n.garbageColumns[k]);
        }
        oppScore = n.score;
        oppDirty = true;
        RefreshHud();
    }

    // ======================================================================== CPU 봇 (웹 프로토타입 cpuPick 과 같은 방식)

    // 블록마다 서로 다른 모든 방향. 최소 모서리가 0 이 되게 옮겨 둔다
    private static readonly Vector3Int[][][] ORI = BuildOrientations();

    private static Vector3Int[][][] BuildOrientations()
    {
        Vector3Int[][][] all = new Vector3Int[SH.Length][][];
        for (int i = 0; i < SH.Length; i++)
        {
            Dictionary<string, Vector3Int[]> seen = new Dictionary<string, Vector3Int[]>();
            Stack<Vector3Int[]> todo = new Stack<Vector3Int[]>();
            todo.Push(SH[i]);
            while (todo.Count > 0)
            {
                Vector3Int[] o = todo.Pop();
                Vector3Int mn = o[0];
                foreach (Vector3Int v in o) mn = Vector3Int.Min(mn, v);
                Vector3Int[] n = new Vector3Int[o.Length];
                for (int k = 0; k < o.Length; k++) n[k] = o[k] - mn;
                List<string> keys = new List<string>();
                foreach (Vector3Int v in n) keys.Add(v.x + "," + v.y + "," + v.z);
                keys.Sort();
                string key = string.Join("|", keys);
                if (seen.ContainsKey(key)) continue;
                seen[key] = n;
                todo.Push(Turn(n, V(1, 0, 0)));
                todo.Push(Turn(n, V(0, 1, 0)));
                todo.Push(Turn(n, V(0, 0, 1)));
            }
            all[i] = new List<Vector3Int[]>(seen.Values).ToArray();
        }
        return all;
    }

    // 모든 방향 · 모든 기둥에 떨궈 보고 점수가 가장 높은 자리. 양면 지우기 > 한 면 지우기 > 낮고 구멍 없는 더미. 놓을 곳이 없으면 false
    private static bool CpuPick(int[,,] g, int i, System.Random rng, out Vector3Int[] bestO, out Vector3Int bestP)
    {
        bestO = null;
        bestP = default;
        double best = double.MinValue;
        foreach (Vector3Int[] o in ORI[i])
        {
            int hy = 0;
            foreach (Vector3Int v in o) hy = Mathf.Max(hy, v.y);
            for (int x = 0; x < W; x++)
                for (int z = 0; z < D; z++)
                {
                    Vector3Int p = V(x, H - 1 - hy, z);
                    if (!Fits(g, o, p)) continue;
                    while (Fits(g, o, p + V(0, -1, 0))) p.y--;
                    int[,,] c = (int[,,])g.Clone();
                    foreach (Vector3Int v in o) c[v.y + p.y, v.z + p.z, v.x + p.x] = i + 1;
                    List<Line> f = FindLines(c);
                    int k = f.FindAll(l => l.a && l.b).Count;
                    c = Collapse(c, f);
                    int sum = 0, max = 0, holes = 0;
                    foreach (Vector2Int col in COLUMNS)
                    {
                        int h = 0;
                        for (int y = H - 1; y >= 0; y--) if (c[y, col.y, col.x] != 0) { h = y + 1; break; }
                        sum += h;
                        max = Mathf.Max(max, h);
                        for (int y = 0; y < h; y++) if (c[y, col.y, col.x] == 0) holes++;
                    }
                    double sc = k * 9 + (f.Count - k) * 1.2 - holes * 0.6 - sum * 0.03 - max * 0.35 + rng.NextDouble() * 0.3;
                    if (sc > best) { best = sc; bestO = o; bestP = p; }
                }
        }
        return bestO != null;
    }

    // CPU 가 블록 하나를 놓는다. 내 Lock 과 같은 규칙 : 지우면 공격(받을 블록 먼저 상쇄), 못 지우면 받을 블록을 떨어뜨림
    private void CpuStep()
    {
        int i = Take(cpuBag, cpuBagRng);
        if (!CpuPick(oppGrid, i, cpuRng, out Vector3Int[] o, out Vector3Int p))
        {
            EndBotMatch(true);
            return;
        }
        foreach (Vector3Int v in o) oppGrid[v.y + p.y, v.z + p.z, v.x + p.x] = i + 1;
        int chain = ClearAll(ref oppGrid, out int single, out int dbl, out long gain, null);
        if (chain > 0)
        {
            oppScore += gain;
            int atk = AttackOf(single, dbl, chain) * TetrisPacketConst.GARBAGE_BLOCKS_PER_ATTACK;
            int off = Mathf.Min(atk, oppPending);
            oppPending -= off;
            if (atk - off > 0)
            {
                myPending += atk - off;
                Say("CPU 공격 · 받을 블록 +" + (atk - off));
                GameAudio.PlayGarbage();
            }
        }
        else if (oppPending > 0)
        {
            int n = Mathf.Min(oppPending, TetrisPacketConst.MAX_GARBAGE_DROP);
            for (int k = 0; k < n; k++) DropAt(oppGrid, cpuRng.Next(COLUMNS.Length));
            oppPending -= n;
        }
        oppDirty = true;
        RefreshHud();
    }

    private void EndBotMatch(bool isWin)
    {
        GameAudio.PlayResult(isWin);
        state = State.Over;
        cur = null;
        pieceDirty = true;
        ShowOverlay(isWin ? "승리!" : "패배", (isWin ? "CPU 우물이 꼭대기를 넘었어요" : "꼭대기를 넘었어요") + "\n보낸 블록 " + sent + " · 점수 " + score.ToString("N0") + "\n잠시 후 방으로 돌아가요");
        backTime = Time.time + BACK_TO_WORLD_SEC;
    }

    // ======================================================================== 규칙 (순수 함수)

    private static Vector2Int[] BuildColumns()
    {
        List<Vector2Int> list = new List<Vector2Int>();
        for (int z = 0; z < D; z++)
            for (int x = 0; x < W; x++)
                if (Inside(x, z)) list.Add(new Vector2Int(x, z));
        return list.ToArray();
    }

    // 위에서 보면 + 모양 : A판은 x 로 길고, B판은 z 로 길다. 가운데 3x3 은 같이 쓴다
    public static bool Inside(int x, int z) { return x >= 0 && x < W && z >= 0 && z < D && ((z >= A0 && z <= A1) || (x >= A0 && x <= A1)); }

    private static int At(int[,,] g, int x, int y, int z) { return !Inside(x, z) || y < 0 ? 1 : y >= H ? 0 : g[y, z, x]; }

    private static bool Fits(int[,,] g, Vector3Int[] cells, Vector3Int p)
    {
        foreach (Vector3Int c in cells) { Vector3Int q = c + p; if (At(g, q.x, q.y, q.z) != 0) return false; }
        return true;
    }

    // 단위 축 a 둘레로 90° 회전 (로드리게스 : v' = a(a·v) + a×v)
    private static Vector3Int[] Turn(Vector3Int[] cells, Vector3Int a)
    {
        Vector3Int p = cells[1];
        Vector3Int[] r = new Vector3Int[cells.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            Vector3Int v = cells[i] - p;
            int d = a.x * v.x + a.y * v.y + a.z * v.z;
            Vector3Int cr = V(a.y * v.z - a.z * v.y, a.z * v.x - a.x * v.z, a.x * v.y - a.y * v.x);
            r[i] = p + a * d + cr;
        }
        return r;
    }

    // 2D 판 한 줄. A : 앞(+z)에서 본 모습, 칸 = x. B : 옆(+x)에서 본 모습, 칸 = D-1-z. 보는 쪽에 가장 가까운 블록 색
    private static void Proj(int[,,] g, int b, int y, int[] o)
    {
        if (b == 0)
            for (int x = 0; x < W; x++) { int v = 0; for (int z = D - 1; z >= 0 && v == 0; z--) v = g[y, z, x]; o[x] = v; }
        else
            for (int u = 0; u < D; u++) { int z = D - 1 - u, v = 0; for (int x = W - 1; x >= 0 && v == 0; x--) v = g[y, z, x]; o[u] = v; }
    }

    private static int Col2d(int b, Vector3Int p) { return b == 1 ? D - 1 - p.z : p.x; }

    private static List<Line> FindLines(int[,,] g)
    {
        List<Line> f = new List<Line>();
        int[] o = new int[9];
        for (int y = 0; y < H; y++)
        {
            Proj(g, 0, y, o); bool a = System.Array.IndexOf(o, 0) < 0;
            Proj(g, 1, y, o); bool b = System.Array.IndexOf(o, 0) < 0;
            if (a || b) f.Add(new Line { y = y, a = a, b = b });
        }
        return f;
    }

    private static int[,,] Collapse(int[,,] g, List<Line> f)
    {
        int[,,] n = new int[H, D, W];
        int dst = 0;
        for (int y = 0; y < H; y++)
        {
            if (f.Exists(l => l.y == y)) continue;
            for (int z = 0; z < D; z++) for (int x = 0; x < W; x++) n[dst, z, x] = g[y, z, x];
            dst++;
        }
        return n;
    }

    // 어느 한 면이라도 꽉 찬 층을 지우고, 내려앉아 또 차면 연쇄. 돌려주는 값 = 연쇄 단계 수 (0 = 못 지움)
    private static int ClearAll(ref int[,,] g, out int single, out int dbl, out long gain, List<int> flashYs)
    {
        int chain = 0;
        single = dbl = 0;
        gain = 0;
        for (;;)
        {
            List<Line> f = FindLines(g);
            if (f.Count == 0) break;
            chain++;
            int k = f.FindAll(l => l.a && l.b).Count;
            dbl += k;
            single += f.Count - k;
            if (chain == 1 && flashYs != null) foreach (Line l in f) flashYs.Add(l.y);
            gain += (k * 500L + (f.Count - k) * 50L) * f.Count * chain; // 한 면 층당 50, 양면 층당 500
            g = Collapse(g, f);
        }
        return chain;
    }

    // 기둥 col 맨 위에 쓰레기 블록 하나. 꽉 찬 기둥이면 사라진다 (-1)
    private static int DropAt(int[,,] g, int col)
    {
        Vector2Int c = COLUMNS[col];
        int y = H;
        while (y > 0 && g[y - 1, c.y, c.x] == 0) y--;
        if (y >= H) return -1;
        g[y, c.y, c.x] = GREY;
        return y;
    }

    private static int Key3(int x, int y, int z) { return (y * D + z) * W + x; }

    private static void SelfCheck()
    {
        Vector3Int[] c = SH[6], r = c;
        for (int i = 0; i < 4; i++) r = Turn(r, V(1, 0, 0));
        for (int i = 0; i < 4; i++) Debug.Assert(r[i] == c[i], "rot x4");
        Debug.Assert(COLUMNS.Length == 45 && COLUMNS[13] == new Vector2Int(4, 3) && COLUMNS[44] == new Vector2Int(5, 8), "column index = server");
        int[,,] g = new int[H, D, W];
        for (int i = 0; i < W; i++) if (Inside(i, i)) g[0, i, i] = 1;
        for (int x = 0; x < W; x++) g[1, A0, x] = 1;
        for (int z = 0; z < D; z++) g[2, z, A0] = 1;
        int[] o = new int[9];
        Proj(g, 1, 2, o);
        Debug.Assert(System.Array.IndexOf(o, 0) < 0, "proj B full");
        List<Line> f = FindLines(g);
        Debug.Assert(f.Count == 2 && f[0].y == 1 && f[0].a && !f[0].b && f[1].y == 2 && !f[1].a && f[1].b, "shadow lines");
        int chain = ClearAll(ref g, out int s, out int d, out _, null);
        Debug.Assert(chain == 1 && s == 2 && d == 0 && AttackOf(s, d, chain) == 2 && AttackOf(1, 0, 2) == 2 && AttackOf(0, 1, 1) == 3, "attack");
        int y0 = DropAt(g, 13), y1 = DropAt(g, 13);
        Debug.Assert(y1 == y0 + 1 && g[y0, 3, 4] == GREY, "garbage stacks");
        Debug.Assert(ORI[0].Length == 3 && ORI[1].Length == 3, "orientations");
        Debug.Assert(CpuPick(new int[H, D, W], 0, new System.Random(1), out Vector3Int[] po, out Vector3Int pp) && pp.y == 0 && po.Length == 4, "cpu pick lands on floor");
        Debug.Assert(Reps(0.1f, 0.17f, 0.05f) == 0 && Reps(0.17f, 0.17f, 0.05f) == 1 && Reps(0.27f, 0.17f, 0.05f) == 3, "das");
    }

    // ======================================================================== 3D

    private void BuildWorld()
    {
        litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        GameObject prim = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cubeMesh = prim.GetComponent<MeshFilter>().sharedMesh;
        Destroy(prim);

        cam = Camera.main;
        if (cam == null) cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = BG;
        cam.fieldOfView = 38f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 200f;

        if (FindAnyObjectByType<Light>() == null)
        {
            Light sun = new GameObject("Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.65f);

        myRoot = new GameObject("MyWell").transform;
        oppRoot = new GameObject("OpponentWell").transform;
        oppRoot.position = OPP_ORIGIN;
        BuildWellLines(myRoot);
        BuildWellLines(oppRoot);
        lockedPool = new CubePool(myRoot, cubeMesh);
        activePool = new CubePool(myRoot, cubeMesh);
        ghostPool = new CubePool(myRoot, cubeMesh);
        oppPool = new CubePool(oppRoot, cubeMesh);

        // 상대 우물 카메라 : 대각선에서 A면과 B면이 다 보이게
        oppCam = new GameObject("OpponentCamera").AddComponent<Camera>();
        oppCam.clearFlags = CameraClearFlags.SolidColor;
        oppCam.backgroundColor = new Color32(14, 20, 44, 255);
        oppCam.fieldOfView = 30f;
        oppCam.farClipPlane = 120f;
        oppCam.targetTexture = new RenderTexture(360, 468, 16);
        float a = YAW + Mathf.PI / 4f, d = 27f;
        oppCam.transform.position = OPP_ORIGIN + new Vector3(d * Mathf.Sin(a), H / 2f + d * 0.42f, -d * Mathf.Cos(a));
        oppCam.transform.LookAt(OPP_ORIGIN + new Vector3(0f, H / 2f - 1f, 0f));
    }

    // 격자 (x, y, z) → 월드 좌표. z 를 뒤집어서 웹 프로토타입(오른손 좌표계)과 같은 모습이 되게 한다
    private static Vector3 WPos(int x, float y, int z) { return new Vector3(x - (W - 1) / 2f, y + 0.5f, -(z - (D - 1) / 2f)); }

    // + 모양 우물 테두리와 바닥 격자. A판 하늘색, B판 분홍색
    private void BuildWellLines(Transform root)
    {
        List<Vector3> v = new List<Vector3>();
        List<Color> c = new List<Color>();
        void Seg(Vector3 p, Vector3 q, Color col) { v.Add(p); v.Add(q); c.Add(col); c.Add(col); }
        void Slab(float hx, float hz, Color32 col32)
        {
            Color edge = col32; edge.a = 0.6f;
            Color floor = col32; floor.a = 0.35f;
            for (int i = 0; i <= hx * 2; i++) Seg(new Vector3(i - hx, 0, -hz), new Vector3(i - hx, 0, hz), floor);
            for (int k = 0; k <= hz * 2; k++) Seg(new Vector3(-hx, 0, k - hz), new Vector3(hx, 0, k - hz), floor);
            float[] xs = { -hx, hx }, zs = { -hz, hz };
            foreach (float x in xs) foreach (float z in zs) Seg(new Vector3(x, 0, z), new Vector3(x, H, z), edge);
            foreach (float y in new float[] { 0, H })
            {
                Seg(new Vector3(-hx, y, -hz), new Vector3(hx, y, -hz), edge); Seg(new Vector3(-hx, y, hz), new Vector3(hx, y, hz), edge);
                Seg(new Vector3(-hx, y, -hz), new Vector3(-hx, y, hz), edge); Seg(new Vector3(hx, y, -hz), new Vector3(hx, y, hz), edge);
            }
        }
        Slab(W / 2f, 1.5f, CYAN);
        Slab(1.5f, D / 2f, MAGENTA);

        Mesh mesh = new Mesh();
        mesh.SetVertices(v);
        mesh.SetColors(c);
        int[] idx = new int[v.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        mesh.SetIndices(idx, MeshTopology.Lines, 0);
        GameObject go = new GameObject("WellLines");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default"));
    }

    private Material Mat(int colorIndex)
    {
        if (!mats.TryGetValue(colorIndex, out Material m))
        {
            m = new Material(litShader) { color = COL[colorIndex] };
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
            mats[colorIndex] = m;
        }
        return m;
    }

    private Material GhostMat(int colorIndex)
    {
        if (!ghostMats.TryGetValue(colorIndex, out Material m))
        {
            Color col = COL[colorIndex];
            col.a = 0.22f;
            m = new Material(unlitShader) { color = col };
            // URP Unlit 을 반투명으로
            m.SetFloat("_Surface", 1f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            ghostMats[colorIndex] = m;
        }
        return m;
    }

    private void RebuildLocked()
    {
        falling.Clear();
        fallTargets.Clear();
        lockedPool.Begin();
        for (int y = 0; y < H; y++)
            for (int z = 0; z < D; z++)
                for (int x = 0; x < W; x++)
                {
                    int v = grid[y, z, x];
                    if (v == 0) continue;
                    Transform t = lockedPool.Add(WPos(x, y, z), Mat(v - 1), 0.94f);
                    if (freshGarbage.Contains(Key3(x, y, z)))
                    {
                        falling.Add(t);
                        fallTargets.Add(t.localPosition.y);
                    }
                }
        lockedPool.End();
        freshGarbage.Clear();
        fallStart = Time.time;
        AnimateGarbage();
    }

    // 새로 떨어진 쓰레기 블록은 우물 위에서 시간차를 두고 떨어진다
    private void AnimateGarbage()
    {
        for (int i = 0; i < falling.Count; i++)
        {
            float k = Mathf.Clamp01((Time.time - fallStart - (i % 7) * 0.05f) / 0.4f);
            Vector3 p = falling[i].localPosition;
            p.y = fallTargets[i] + (1f - k * k) * (H + 2f - fallTargets[i]);
            falling[i].localPosition = p;
        }
        if (falling.Count > 0 && Time.time - fallStart > 0.8f) { falling.Clear(); fallTargets.Clear(); }
    }

    private void RebuildPiece()
    {
        activePool.Begin();
        ghostPool.Begin();
        if (cur != null)
        {
            int d = DropDist();
            foreach (Vector3Int c in cur.cells)
            {
                Vector3Int p = c + cur.pos;
                activePool.Add(WPos(p.x, p.y, p.z), Mat(cur.i), 0.94f);
                if (d > 0) ghostPool.Add(WPos(p.x, p.y - d, p.z), GhostMat(cur.i), 0.94f);
            }
        }
        activePool.End();
        ghostPool.End();
    }

    private void RebuildOpp()
    {
        oppPool.Begin();
        for (int y = 0; y < H; y++)
            for (int z = 0; z < D; z++)
                for (int x = 0; x < W; x++)
                    if (oppGrid[y, z, x] != 0) oppPool.Add(WPos(x, y, z), Mat(oppGrid[y, z, x] - 1), 0.94f);
        oppPool.End();
    }

    // 큐브를 지우고 다시 만드는 대신 재사용한다
    private class CubePool
    {
        private readonly Transform root;
        private readonly Mesh mesh;
        private readonly List<MeshRenderer> items = new List<MeshRenderer>();
        private int used;

        public CubePool(Transform root, Mesh mesh) { this.root = root; this.mesh = mesh; }
        public void Begin() { used = 0; }

        public Transform Add(Vector3 pos, Material m, float size)
        {
            MeshRenderer r;
            if (used < items.Count) r = items[used];
            else
            {
                GameObject go = new GameObject("Cube");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                items.Add(r);
            }
            used++;
            r.gameObject.SetActive(true);
            r.transform.localPosition = pos;
            r.transform.localScale = Vector3.one * size;
            r.sharedMaterial = m;
            return r.transform;
        }

        public void End() { for (int i = used; i < items.Count; i++) items[i].gameObject.SetActive(false); }
    }

    // ======================================================================== 2D 판

    private class Board2D
    {
        public readonly int cols, rows, cp;
        public readonly Texture2D tex;
        private readonly Color32[] buf;
        private readonly int tw, th;

        public Board2D(int cols, int rows, int cp)
        {
            this.cols = cols; this.rows = rows; this.cp = cp;
            tw = cols * cp; th = rows * cp;
            buf = new Color32[tw * th];
            tex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        }

        public void Clear(Color32 c) { for (int i = 0; i < buf.Length; i++) buf[i] = c; }

        public void Rect(int x0, int y0, int w, int h, Color32 c, float alpha = 1f)
        {
            int x1 = Mathf.Min(tw, x0 + w), y1 = Mathf.Min(th, y0 + h);
            for (int y = Mathf.Max(0, y0); y < y1; y++)
                for (int x = Mathf.Max(0, x0); x < x1; x++)
                {
                    int i = y * tw + x;
                    buf[i] = alpha >= 1f ? c : (Color32)Color.Lerp(buf[i], c, alpha * c.a / 255f);
                }
        }

        public void Outline(int x0, int y0, int w, int h, int t, Color32 c)
        {
            Rect(x0, y0, w, t, c); Rect(x0, y0 + h - t, w, t, c); Rect(x0, y0, t, h, c); Rect(x0 + w - t, y0, t, h, c);
        }

        // 테두리가 보이게 위는 밝게, 아래는 어둡게 한 칸
        public void Tile(int u, int y, Color32 c)
        {
            int px = u * cp, py = y * cp, e = Mathf.Max(2, Mathf.RoundToInt(cp * 0.14f));
            Rect(px + 1, py + 1, cp - 2, cp - 2, c);
            Rect(px + 1, py + cp - 1 - e, cp - 2, e, Color.white, 0.28f);
            Rect(px + 1, py + 1, cp - 2, e, Color.black, 0.28f);
        }

        public void Apply() { tex.SetPixels32(buf); tex.Apply(false); }
    }

    private void DrawBoard(Board2D bd, int b, int[,,] g, bool mine)
    {
        int cp = bd.cp;
        bd.Clear(BOARD_BG);
        bd.Rect(A0 * cp, 0, (A1 - A0 + 1) * cp, H * cp, b == 1 ? CYAN : MAGENTA, 0.13f); // 두 판이 같이 쓰는 가운데 기둥
        Color32 gridLine = new Color32(143, 180, 255, 255);
        for (int i = 1; i < bd.cols; i++) bd.Rect(i * cp, 0, 1, H * cp, gridLine, 0.12f);
        for (int j = 1; j < H; j++) bd.Rect(0, j * cp, bd.cols * cp, 1, gridLine, 0.12f);
        for (int y = 0; y < H; y++)
        {
            Proj(g, b, y, projTmp);
            int n = 0;
            for (int u = 0; u < bd.cols; u++) if (projTmp[u] != 0) n++;
            if (mine && n == bd.cols - 1) bd.Rect(0, y * cp, bd.cols * cp, cp, YELLOW, 0.22f); // 한 칸만 남은 줄
            for (int u = 0; u < bd.cols; u++) if (projTmp[u] != 0) bd.Tile(u, y, COL[projTmp[u] - 1]);
        }
        if (mine)
        {
            foreach (int y in flashRows) bd.Rect(0, y * cp, bd.cols * cp, cp, Color.white, 0.75f);
            if (cur != null)
            {
                int d = DropDist();
                foreach (Vector3Int c in cur.cells)
                {
                    Vector3Int p = c + cur.pos;
                    int u = Col2d(b, p);
                    if (d > 0) bd.Outline(u * cp + 3, (p.y - d) * cp + 3, cp - 6, cp - 6, 2, COL[cur.i]);
                    if (p.y < H) { bd.Tile(u, p.y, COL[cur.i]); bd.Outline(u * cp + 2, p.y * cp + 2, cp - 4, cp - 4, 2, Color.white); }
                }
            }
        }
        bd.Apply();
    }

    // 홀드 · 다음 블록 : 앞에서 본 모양
    private void DrawPreviews()
    {
        DrawPreview(holdBoard, holdI);
        for (int k = 0; k < nextBoards.Length; k++) DrawPreview(nextBoards[k], k < queue.Count ? queue[k] : -1);
        holdImage.color = canHold ? Color.white : new Color(1f, 1f, 1f, 0.35f);
    }

    private void DrawPreview(Board2D bd, int piece)
    {
        bd.Clear(new Color32(0, 0, 0, 0));
        if (piece >= 0)
        {
            int minX = 9, minY = 9, maxX = -9, maxY = -9;
            foreach (Vector3Int c in SH[piece]) { minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x); minY = Mathf.Min(minY, c.y); maxY = Mathf.Max(maxY, c.y); }
            int ox = (bd.cols - (maxX - minX + 1)) / 2 - minX, oy = (bd.rows - (maxY - minY + 1)) / 2 - minY;
            foreach (Vector3Int c in SH[piece]) bd.Tile(c.x + ox, c.y + oy, COL[piece]);
        }
        bd.Apply();
    }

    // ======================================================================== HUD

    private Text boardLabelA, boardLabelB;

    private void BuildUI()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        GameObject canvasObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        Transform root = canvasObject.transform;

        Vector2 top = new Vector2(0.5f, 1f), topLeft = new Vector2(0f, 1f), topRight = new Vector2(1f, 1f);
        Vector2 left = new Vector2(0f, 0.5f), right = new Vector2(1f, 0.5f), center = new Vector2(0.5f, 0.5f), bottom = new Vector2(0.5f, 0f);

        // 위쪽 점수줄 : 홀드 · 점수 · 다음
        Transform hud = Panel(root, "HUD", top, new Vector2(0f, -12f), new Vector2(900f, 96f), PANEL).transform;
        Label(hud, "홀드 C", 20, TextAnchor.MiddleLeft, DIM, left, new Vector2(18f, 0f), new Vector2(70f, 30f));
        holdBoard = new Board2D(5, 3, PREVIEW_CELL);
        holdImage = Raw(hud, holdBoard.tex, left, new Vector2(90f, 0f), new Vector2(80f, 48f));
        scoreText = Label(hud, "", 20, TextAnchor.MiddleCenter, INK, center, Vector2.zero, new Vector2(220f, 40f));
        Label(hud, "다음", 20, TextAnchor.MiddleRight, DIM, right, new Vector2(-18f, 0f), new Vector2(60f, 30f));
        nextBoards = new Board2D[3];
        for (int k = 0; k < 3; k++)
        {
            nextBoards[k] = new Board2D(5, 3, PREVIEW_CELL);
            Raw(hud, nextBoards[k].tex, right, new Vector2(-76f - (2 - k) * 84f, 0f), new Vector2(80f, 48f));
        }

        // 왼쪽 위 : 나
        Transform me = Panel(root, "Me", topLeft, new Vector2(12f, -12f), new Vector2(300f, 96f), PANEL).transform;
        meText = Label(me, "", 22, TextAnchor.MiddleLeft, INK, left, new Vector2(16f, 0f), new Vector2(270f, 80f));

        // 오른쪽 위 : 상대 화면 (3D 우물 + A면 · B면)
        Image oppPanel = Panel(root, "Opponent", topRight, new Vector2(-12f, -12f), new Vector2(480f, 300f), PANEL);
        oppPanel.color = new Color32(16, 22, 48, 230);
        Transform opp = oppPanel.transform;
        oppText = Label(opp, "", 18, TextAnchor.MiddleLeft, INK, topLeft, new Vector2(14f, -8f), new Vector2(450f, 30f));
        Raw(opp, oppCam.targetTexture, new Vector2(0f, 0f), new Vector2(12f, 12f), new Vector2(180f, 234f));
        oppA = new Board2D(9, H, OPP_CELL);
        oppB = new Board2D(9, H, OPP_CELL);
        Raw(opp, oppA.tex, new Vector2(0f, 0f), new Vector2(204f, 12f), new Vector2(126f, 210f));
        Raw(opp, oppB.tex, new Vector2(0f, 0f), new Vector2(342f, 12f), new Vector2(126f, 210f));
        Label(opp, "A면", 18, TextAnchor.MiddleCenter, CYAN, new Vector2(0f, 0f), new Vector2(204f, 226f), new Vector2(126f, 24f));
        Label(opp, "B면", 18, TextAnchor.MiddleCenter, MAGENTA, new Vector2(0f, 0f), new Vector2(342f, 226f), new Vector2(126f, 24f));

        // 양옆 : 내 A면 · B면 2D 판, A면 왼쪽에 받을 블록 게이지
        boardA = new Board2D(9, H, BOARD_CELL);
        boardB = new Board2D(9, H, BOARD_CELL);
        Vector2 boardSize = new Vector2(9 * BOARD_CELL, H * BOARD_CELL);
        Raw(root, boardA.tex, left, new Vector2(72f, -130f), boardSize);
        Raw(root, boardB.tex, right, new Vector2(-40f, -130f), boardSize);
        boardLabelA = Label(root, "A면 정면", 26, TextAnchor.MiddleCenter, INK, left, new Vector2(72f, boardSize.y / 2f - 106f), new Vector2(boardSize.x, 36f));
        boardLabelB = Label(root, "B면 옆면", 26, TextAnchor.MiddleCenter, DIM, right, new Vector2(-40f, boardSize.y / 2f - 106f), new Vector2(boardSize.x, 36f));
        Image gaugeBack = Panel(root, "Gauge", left, new Vector2(46f, -130f), new Vector2(14f, boardSize.y), new Color32(255, 255, 255, 20));
        gaugeFill = Panel(gaugeBack.transform, "Fill", new Vector2(0.5f, 0f), Vector2.zero, new Vector2(14f, 0f), RED).rectTransform;

        msgText = Label(root, "", 48, TextAnchor.MiddleCenter, YELLOW, center, new Vector2(0f, 250f), new Vector2(1100f, 70f));
        countText = Label(root, "", 180, TextAnchor.MiddleCenter, YELLOW, center, Vector2.zero, new Vector2(400f, 240f));
        Label(root, "←→ 이동 · ↓ 내리기 · ↑/X 회전 · Z 반대 회전 · W/S 깊이 · A/D 다른 축 회전 · Q/E 시점 · C 홀드 · Space 떨구기 · ESC 나가기",
            18, TextAnchor.MiddleCenter, DIM, bottom, new Vector2(0f, 12f), new Vector2(1700f, 30f));

        Image dim = Panel(root, "Overlay", center, Vector2.zero, Vector2.zero, new Color32(5, 8, 20, 170));
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        overlay = dim.gameObject;
        overlayTitle = Label(overlay.transform, "", 96, TextAnchor.MiddleCenter, YELLOW, center, new Vector2(0f, 60f), new Vector2(900f, 130f));
        overlayText = Label(overlay.transform, "", 30, TextAnchor.MiddleCenter, INK, center, new Vector2(0f, -60f), new Vector2(900f, 100f));
    }

    private void ShowOverlay(string title, string text)
    {
        overlay.SetActive(true);
        overlayTitle.text = title;
        overlayText.text = text;
        msgText.text = "";
    }

    private void Say(string text) { msgText.text = text; msgUntil = Time.time + 1.2f; }

    private void RefreshHud()
    {
        scoreText.text = "점수 " + score.ToString("N0") + "    줄 " + lines + "    레벨 " + Level();
        string myName = online || bot ? GameSession.Nickname : "연습";
        meText.text = "<b>나</b>  " + myName + "\n보낸 블록 " + sent + " · 받을 블록 <color=#ff4d6d>" + myPending + "</color>";
        oppText.text = online
            ? "<b>상대</b>  " + RoomState.OpponentNickname + "   받을 블록 " + oppPending + " · 점수 " + oppScore.ToString("N0")
            : bot ? "<b>상대</b>  CPU 봇   받을 블록 " + oppPending + " · 점수 " + oppScore.ToString("N0")
            : "<b>상대</b>  없음 (연습 모드)";
        float h = Mathf.Min(1f, myPending / (float)TetrisPacketConst.MAX_GARBAGE_DROP) * H * BOARD_CELL;
        gaugeFill.sizeDelta = new Vector2(14f, h);
    }

    private static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        RectTransform rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    private static Image Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color32 color)
    {
        Image image = Box(parent, name, anchor, pos, size).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private Text Label(Transform parent, string text, int size, TextAnchor align, Color32 color, Vector2 anchor, Vector2 pos, Vector2 boxSize)
    {
        Text label = Box(parent, "Text", anchor, pos, boxSize).gameObject.AddComponent<Text>();
        label.font = font;
        label.text = text;
        label.fontSize = size;
        label.alignment = align;
        label.color = color;
        label.supportRichText = true;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        return label;
    }

    private static RawImage Raw(Transform parent, Texture tex, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        RawImage image = Box(parent, "Image", anchor, pos, size).gameObject.AddComponent<RawImage>();
        image.texture = tex;
        image.raycastTarget = false;
        return image;
    }
}
