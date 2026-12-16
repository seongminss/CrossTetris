using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class WorldRoom : MonoBehaviour
{
    private const float READY_RESEND_SEC = 0.5f;
    private const float MOVE_SEND_SEC = 0.1f;
    private const float MOVE_SEND_MIN_DIST = 0.02f;
    private const float MOVE_SEND_MIN_ANGLE = 1f;
    private const float REMOTE_FOLLOW_SPEED = 12f;
    private const float REMOTE_SNAP_DIST = 5f;

    private static readonly Color PAD_EMPTY = new Color(0.2f, 0.25f, 0.34f);
    private static readonly Color PAD_WAIT = new Color(1f, 0.77f, 0.42f);
    private static readonly Color PAD_READY = new Color(0.31f, 0.89f, 0.82f);

    [SerializeField] private Transform player;
    [SerializeField] private Collider[] pads = new Collider[2];
    [SerializeField] private TextMesh[] padLabels = new TextMesh[2];
    [SerializeField] private TextMesh tableText;
    [SerializeField] private Text roomTitleText;
    [SerializeField] private string tetrisSceneName = "Tetris";
    [SerializeField] private string lobbySceneName = "Login";
    [SerializeField] private Vector3[] spawnPoints = { new Vector3(-2.5f, 1.05f, -1f), new Vector3(2.5f, 1.05f, -1f) };
    [SerializeField] private Color remoteColor = new Color(0.95f, 0.4f, 0.35f);

    private Renderer[] padRenderers;
    private float nextReadySendTime;
    private float nextMoveSendTime;
    private Vector3 lastSentPosition = new Vector3(float.NaN, 0f, 0f);
    private float lastSentRotY;
    private readonly Dictionary<long, GameObject> remotes = new Dictionary<long, GameObject>();
    private bool wasChatTyping;
    private int lastSoundPad = -1; // 소리 : 내가 발판에 올라선 순간만 울리려고

    private void OnEnable()
    {
        RoomState.Changed += Refresh;
        RoomState.GameStarted += OnGameStarted;
    }

    private void OnDisable()
    {
        RoomState.Changed -= Refresh;
        RoomState.GameStarted -= OnGameStarted;
    }

    private void Start()
    {
        if (!GameSession.IsLoggedIn)
        {
            return;
        }
        if (!RoomState.InRoom)
        {
            SceneManager.LoadScene(lobbySceneName);
            return;
        }

        padRenderers = new Renderer[pads.Length];
        for (int i = 0; i < pads.Length; i++)
        {
            padRenderers[i] = pads[i] != null ? pads[i].GetComponent<Renderer>() : null;
        }
        if (roomTitleText != null)
        {
            roomTitleText.text = "[" + (GameSession.RoomNumber + 1) + "번방] " + GameSession.RoomTitle;
        }
        MoveToSpawnPoint();
        RoomState.NeedSendPosition = true;
        Refresh();
    }

    private void Update()
    {
        if (!RoomState.InRoom)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !wasChatTyping && !ChatUI.IsTyping)
        {
            LeaveRoom();
            return;
        }

        UpdateReady();
        int padNow = RoomState.IsPlaying ? -1 : PadIndexAt(player != null ? player.position : Vector3.zero, player != null);
        if (padNow >= 0 && padNow != lastSoundPad) GameAudio.PlayPad();
        lastSoundPad = padNow;
        SendMove();
        UpdateRemotes();
        RefreshPads();
        if (RoomState.CountdownEndTime > 0f)
        {
            RefreshTable();
        }
        FaceCamera(tableText);
        foreach (TextMesh label in padLabels)
        {
            FaceCamera(label);
        }
    }

    private void UpdateReady()
    {
        RoomPlayer me = RoomState.Find(GameSession.UserUUID);
        if (me == null || RoomState.IsPlaying || Time.unscaledTime < nextReadySendTime)
        {
            return;
        }

        // 방에는 두 명만 들어오므로 발판에 주인이 없다. 아무 발판이나 혼자 밟고 있으면 준비.
        // 두 사람이 같은 발판에 올라가 있으면 둘 다 준비가 아니다 (발판 두 개가 모두 채워져야 시작).
        int myPad = PadIndexAt(player != null ? player.position : Vector3.zero, player != null);
        bool onPad = myPad >= 0 && !IsOtherOnPad(myPad);
        if (onPad != me.IsReady)
        {
            nextReadySendTime = Time.unscaledTime + READY_RESEND_SEC;
            Client.TCP.SendPacket2(E_PACKET.GAME_READY_REQUEST, new P_GameReadyRequest { isReady = (byte)(onPad ? 1 : 0) });
        }
    }

    private void LateUpdate()
    {
        wasChatTyping = ChatUI.IsTyping;
    }

    private void MoveToSpawnPoint()
    {
        int slot = RoomState.SlotOf(GameSession.UserUUID);
        if (player == null || slot < 0 || slot >= spawnPoints.Length)
        {
            return;
        }
        CharacterController controller = player.GetComponent<CharacterController>();
        if (controller != null)
        {
            controller.enabled = false;
        }
        player.position = spawnPoints[slot];
        if (controller != null)
        {
            controller.enabled = true;
        }
    }

    private void SendMove()
    {
        if (player == null || RoomState.IsPlaying || Time.unscaledTime < nextMoveSendTime || !Client.TCP.IsConnected)
        {
            return;
        }

        Vector3 position = player.position;
        float rotY = player.eulerAngles.y;
        bool moved = float.IsNaN(lastSentPosition.x)
            || (position - lastSentPosition).sqrMagnitude > MOVE_SEND_MIN_DIST * MOVE_SEND_MIN_DIST
            || Mathf.Abs(Mathf.DeltaAngle(rotY, lastSentRotY)) > MOVE_SEND_MIN_ANGLE;
        if (!moved && !RoomState.NeedSendPosition)
        {
            return;
        }

        RoomState.NeedSendPosition = false;
        nextMoveSendTime = Time.unscaledTime + MOVE_SEND_SEC;
        lastSentPosition = position;
        lastSentRotY = rotY;
        Client.TCP.SendPacket2(E_PACKET.PLAYER_MOVE_REQUEST, new P_PlayerMoveRequest
        {
            posX = position.x,
            posY = position.y,
            posZ = position.z,
            rotY = rotY,
        });
    }

    private void UpdateRemotes()
    {
        List<long> gone = null;
        foreach (long uuid in remotes.Keys)
        {
            if (RoomState.Find(uuid) == null)
            {
                (gone ??= new List<long>()).Add(uuid);
            }
        }
        if (gone != null)
        {
            foreach (long uuid in gone)
            {
                Destroy(remotes[uuid]);
                remotes.Remove(uuid);
            }
        }

        foreach (RoomPlayer p in RoomState.Players)
        {
            if (p.UUID == GameSession.UserUUID)
            {
                continue;
            }

            GameObject remote;
            if (!remotes.TryGetValue(p.UUID, out remote))
            {
                remote = CreateRemote(p);
                remotes[p.UUID] = remote;
            }
            if (remote == null)
            {
                continue;
            }

            if (!p.HasPosition)
            {
                remote.SetActive(false);
                continue;
            }

            Transform t = remote.transform;
            Quaternion targetRot = Quaternion.Euler(0f, p.RotY, 0f);
            if (!remote.activeSelf || (t.position - p.Position).sqrMagnitude > REMOTE_SNAP_DIST * REMOTE_SNAP_DIST)
            {
                remote.SetActive(true);
                t.SetPositionAndRotation(p.Position, targetRot);
                continue;
            }
            float k = 1f - Mathf.Exp(-REMOTE_FOLLOW_SPEED * Time.deltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, p.Position, k), Quaternion.Slerp(t.rotation, targetRot, k));
        }
    }

    private GameObject CreateRemote(RoomPlayer p)
    {
        if (player == null)
        {
            return null;
        }

        GameObject remote = Instantiate(player.gameObject);
        remote.name = "Remote_" + p.Nickname;
        remote.tag = "Untagged";
        PlayerController controller = remote.GetComponent<PlayerController>();
        if (controller != null)
        {
            DestroyImmediate(controller);
        }
        CharacterController body = remote.GetComponent<CharacterController>();
        if (body != null)
        {
            DestroyImmediate(body);
        }

        Renderer bodyRenderer = remote.GetComponent<Renderer>();
        if (bodyRenderer != null)
        {
            Material material = bodyRenderer.material;
            material.color = remoteColor;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", remoteColor);
            }
        }

        // 눈사람이면 목도리 색으로 남과 나를 가른다
        SnowmanLook look = remote.GetComponent<SnowmanLook>();
        if (look != null)
        {
            look.SetScarfColor(remoteColor);
        }

        NameTag nameTag = remote.GetComponentInChildren<NameTag>(true);
        if (nameTag != null)
        {
            nameTag.FixedName = p.Nickname;
            TextMesh text = nameTag.GetComponent<TextMesh>();
            if (text != null)
            {
                text.text = p.Nickname;
            }
        }

        remote.SetActive(false);
        return remote;
    }

    // 위치가 어느 발판 위인지. 아무 발판도 아니면 -1
    private int PadIndexAt(Vector3 p, bool valid)
    {
        if (!valid)
        {
            return -1;
        }
        for (int i = 0; i < pads.Length; i++)
        {
            if (pads[i] == null)
            {
                continue;
            }
            Bounds b = pads[i].bounds;
            if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z
                && p.y >= b.min.y - 0.5f && p.y <= b.max.y + 2.5f)
            {
                return i;
            }
        }
        return -1;
    }

    private int PadIndexOf(RoomPlayer p)
    {
        if (p.UUID == GameSession.UserUUID)
        {
            return PadIndexAt(player != null ? player.position : Vector3.zero, player != null);
        }
        return PadIndexAt(p.Position, p.HasPosition);
    }

    private bool IsOtherOnPad(int pad)
    {
        foreach (RoomPlayer p in RoomState.Players)
        {
            if (p.UUID != GameSession.UserUUID && PadIndexOf(p) == pad)
            {
                return true;
            }
        }
        return false;
    }

    private void Refresh()
    {
        RefreshPads();
        RefreshTable();
    }

    // 발판 색과 이름표는 지금 누가 그 위에 서 있는지로 정한다 (위치가 계속 바뀌므로 매 프레임 갱신)
    private void RefreshPads()
    {
        for (int i = 0; i < pads.Length; i++)
        {
            RoomPlayer first = null;
            int count = 0;
            foreach (RoomPlayer p in RoomState.Players)
            {
                if (PadIndexOf(p) == i)
                {
                    first ??= p;
                    count++;
                }
            }

            Color color = count == 0 ? PAD_EMPTY : (count == 1 && first.IsReady ? PAD_READY : PAD_WAIT);
            string label;
            if (count == 0)
            {
                label = "빈 발판";
            }
            else if (count > 1)
            {
                label = "한 발판에 한 명씩!";
            }
            else
            {
                string me = first.UUID == GameSession.UserUUID ? " (나)" : "";
                label = first.Nickname + me + "\n" + (first.IsReady ? "준비 완료" : "준비 중...");
            }

            if (padRenderers != null && i < padRenderers.Length && padRenderers[i] != null)
            {
                Material material = padRenderers[i].material;
                if (material.color != color)
                {
                    material.color = color;
                    if (material.HasProperty("_BaseColor"))
                    {
                        material.SetColor("_BaseColor", color);
                    }
                    // 누가 올라서면 발판이 스스로 빛난다
                    if (material.HasProperty("_EmissionColor"))
                    {
                        material.EnableKeyword("_EMISSION");
                        material.SetColor("_EmissionColor", count == 0 ? Color.black : color * 1.4f);
                    }
                }
            }
            if (i < padLabels.Length && padLabels[i] != null && padLabels[i].text != label)
            {
                padLabels[i].text = label;
            }
        }
    }

    private void RefreshTable()
    {
        if (tableText == null)
        {
            return;
        }

        if (RoomState.CountdownEndTime > 0f)
        {
            int left = Mathf.CeilToInt(RoomState.CountdownEndTime - Time.unscaledTime);
            tableText.text = left > 0 ? left.ToString() : "시작!";
            tableText.characterSize = 0.25f;
            return;
        }

        tableText.characterSize = 0.08f;
        if (RoomState.IsPlaying)
        {
            tableText.text = Application.CanStreamedLevelBeLoaded(tetrisSceneName) ? "게임 중" : "게임 시작!\n(테트리스 씬 없음)";
        }
        else if (RoomState.Message.Length > 0)
        {
            tableText.text = RoomState.Message;
        }
        else if (RoomState.Players.Count < 2)
        {
            tableText.text = "상대를 기다리는 중...";
        }
        else
        {
            tableText.text = "두 사람 모두\n발판에 올라서세요";
        }
    }

    private void OnGameStarted()
    {
        if (Application.CanStreamedLevelBeLoaded(tetrisSceneName))
        {
            SceneManager.LoadScene(tetrisSceneName);
            return;
        }
        Debug.LogWarning("[CrossTetris] '" + tetrisSceneName + "' 씬이 Build Settings 에 없어서 이동하지 못했습니다. 시드 " + RoomState.Seed + ", 상대 " + RoomState.OpponentNickname);
    }

    private void LeaveRoom()
    {
        RoomState.Leave();
        SceneManager.LoadScene(lobbySceneName);
    }

    private static void FaceCamera(TextMesh text)
    {
        Camera cam = Camera.main;
        if (text == null || cam == null)
        {
            return;
        }
        Vector3 dir = text.transform.position - cam.transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f)
        {
            text.transform.rotation = Quaternion.LookRotation(dir);
        }
    }
}
