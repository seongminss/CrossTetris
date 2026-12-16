using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class RoomLobbyUI : MonoBehaviour, IPacketReceiver
{
    private const float AUTO_REFRESH_SEC = 1f;
    private const float DOUBLE_CLICK_SEC = 0.4f;
    private const string CREATE_ERROR_TITLE = "방 만들기 실패";
    private const string ENTER_ERROR_TITLE = "방 입장 실패";

    private static readonly Color ROW_COLOR = new Color32(0x14, 0x1D, 0x30, 0xFF);
    private static readonly Color ROW_SELECTED_COLOR = new Color32(0x1C, 0x5F, 0x66, 0xFF);

    [Header("방 목록")]
    [SerializeField] private RectTransform listContent;
    [SerializeField] private GameObject rowTemplate;
    [SerializeField] private Text emptyText;
    [SerializeField] private Button openCreateButton;
    [SerializeField] private Button enterButton;
    [SerializeField] private Button logoutButton;

    [Header("접속 중인 유저")]
    [SerializeField] private RectTransform userListContent;
    [SerializeField] private GameObject userRowTemplate;
    [SerializeField] private int userMinRows = 7;

    [Header("방 만들기")]
    [SerializeField] private GameObject createPanel;
    [SerializeField] private InputField titleInput;
    [SerializeField] private Button createButton;
    [SerializeField] private Button cancelCreateButton;

    [Header("공통")]
    [SerializeField] private PopupUI popup;
    [SerializeField] private string roomSceneName = "World";

    private readonly Dictionary<int, GameObject> rows = new Dictionary<int, GameObject>();
    private readonly List<GameObject> userRows = new List<GameObject>();
    private readonly Dictionary<int, bool> canEnter = new Dictionary<int, bool>();
    private int selectedRoom = -1;
    private int lastClickRoom = -1;
    private float lastClickTime;
    private float nextRefreshTime;
    private bool waitingResponse;

    public static bool IsOpen { get; private set; }

    // 로그아웃을 확인했을 때. 인자 = 방금까지 로그인했던 아이디 (로그인 창에 다시 채워 준다)
    public static event Action<string> LoggedOut;

    private void OnEnable()
    {
        IsOpen = true;
        Client.TCP.AddPacketReceiver(this);
        waitingResponse = false;
        selectedRoom = -1;
        if (createPanel != null)
        {
            createPanel.SetActive(false);
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RequestList();
    }

    private void OnDisable()
    {
        Client.TCP.RemovePacketReceiver(this);
        IsOpen = false;
    }

    private void Start()
    {
        rowTemplate.SetActive(false);
        userRowTemplate.SetActive(false);
        titleInput.characterLimit = TetrisPacketConst.MAX_ROOM_TITLE_CHARS;

        openCreateButton.onClick.AddListener(() => ShowCreate(true));
        enterButton.onClick.AddListener(EnterSelected);
        createButton.onClick.AddListener(OnClickCreate);
        cancelCreateButton.onClick.AddListener(() => ShowCreate(false));
        if (logoutButton != null)
        {
            logoutButton.onClick.AddListener(AskLogout);
        }

        UpdateEnterButton();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        bool enter = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;

        if (popup.IsOpen)
        {
            popup.HandleKeys(enter, keyboard.escapeKey.wasPressedThisFrame);
            return;
        }

        if (createPanel.activeSelf)
        {
            if (enter)
            {
                OnClickCreate();
            }
            else if (keyboard.escapeKey.wasPressedThisFrame)
            {
                ShowCreate(false);
            }
            return;
        }

        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            AskLogout();
            return;
        }

        if (enter)
        {
            EnterSelected();
        }

        if (Time.unscaledTime >= nextRefreshTime)
        {
            RequestList();
        }
    }

    private void AskLogout()
    {
        if (waitingResponse || popup.IsOpen)
        {
            return;
        }
        ShowCreate(false);
        popup.ShowConfirm("로그아웃", "로그아웃 하시겠습니까?", Logout);
    }

    // 서버에는 따로 알리지 않는다. 연결을 끊으면 서버가 접속 종료로 처리해 유저를 정리한다
    private void Logout()
    {
        string userID = GameSession.UserID;
        Client.Close();
        GameSession.Clear();
        LoggedOut?.Invoke(userID);
    }

    private void ShowCreate(bool show)
    {
        createPanel.SetActive(show);
        if (show)
        {
            createPanel.transform.SetAsLastSibling();
            titleInput.text = GameSession.Nickname + "님의 방";
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(titleInput.gameObject);
            }
            titleInput.ActivateInputField();
            titleInput.Select();
        }
        else if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    private void RequestList()
    {
        nextRefreshTime = Time.unscaledTime + AUTO_REFRESH_SEC;
        if (Client.TCP.IsConnected)
        {
            Client.TCP.SendEmpty(E_PACKET.ROOM_LIST_REQUEST);
            Client.TCP.SendEmpty(E_PACKET.USER_LIST_REQUEST);
        }
    }

    private void OnClickCreate()
    {
        if (waitingResponse || popup.IsOpen)
        {
            return;
        }

        string title = titleInput.text.Trim();
        if (title.Length < 1 || title.Length > TetrisPacketConst.MAX_ROOM_TITLE_CHARS)
        {
            popup.Show(CREATE_ERROR_TITLE, "방 제목은 1~20자 이내로 입력해주세요.", FocusTitle);
            return;
        }

        waitingResponse = true;
        Client.TCP.SendPacket2(E_PACKET.ROOM_CREATE_REQUEST, new P_RoomCreateRequest
        {
            title = ChatText.Encode(title, TetrisPacketConst.MAX_ROOM_TITLE_LEN),
        });
    }

    private void FocusTitle()
    {
        titleInput.ActivateInputField();
        titleInput.Select();
    }

    private void OnClickRow(int roomNumber)
    {
        bool doubleClick = roomNumber == lastClickRoom && Time.unscaledTime - lastClickTime <= DOUBLE_CLICK_SEC;
        lastClickRoom = roomNumber;
        lastClickTime = Time.unscaledTime;

        Select(roomNumber);
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
        if (doubleClick)
        {
            lastClickRoom = -1;
            EnterSelected();
        }
    }

    private void Select(int roomNumber)
    {
        selectedRoom = roomNumber;
        foreach (KeyValuePair<int, GameObject> pair in rows)
        {
            pair.Value.GetComponent<Image>().color = pair.Key == selectedRoom ? ROW_SELECTED_COLOR : ROW_COLOR;
        }
        UpdateEnterButton();
    }

    private void UpdateEnterButton()
    {
        bool ok;
        enterButton.interactable = canEnter.TryGetValue(selectedRoom, out ok) && ok;
    }

    private void EnterSelected()
    {
        if (waitingResponse || popup.IsOpen)
        {
            return;
        }
        if (!rows.ContainsKey(selectedRoom))
        {
            popup.Show(ENTER_ERROR_TITLE, "입장할 방을 선택해주세요.");
            return;
        }
        if (!canEnter[selectedRoom])
        {
            popup.Show(ENTER_ERROR_TITLE, "지금은 들어갈 수 없는 방입니다.");
            return;
        }
        waitingResponse = true;
        Client.TCP.SendPacket2(E_PACKET.ROOM_ENTER_REQUEST, new P_RoomEnterRequest { roomNumber = selectedRoom });
    }

    public void OnPacketReceived(Packet packet)
    {
        switch ((E_PACKET)packet.pbase.packet_id)
        {
            case E_PACKET.ROOM_LIST_RESPONSE:
                ShowList(UnsafeCode.ByteArrayToStructure<P_RoomListResponse>(packet.data));
                break;
            case E_PACKET.USER_LIST_RESPONSE:
                ShowUsers(UnsafeCode.ByteArrayToStructure<P_UserListResponse>(packet.data));
                break;
            case E_PACKET.ROOM_CREATE_RESPONSE:
            {
                P_RoomCreateResponse res = UnsafeCode.ByteArrayToStructure<P_RoomCreateResponse>(packet.data);
                OnRoomJoined(res.result, res.roomNumber, res.title, CREATE_ERROR_TITLE);
                break;
            }
            case E_PACKET.ROOM_ENTER_RESPONSE:
            {
                P_RoomEnterResponse res = UnsafeCode.ByteArrayToStructure<P_RoomEnterResponse>(packet.data);
                OnRoomJoined(res.result, res.roomNumber, res.title, ENTER_ERROR_TITLE);
                break;
            }
        }
    }

    private void OnRoomJoined(short result, int roomNumber, byte[] title, string errorTitle)
    {
        waitingResponse = false;

        if (result != (short)E_ERROR_CODE.NONE)
        {
            popup.Show(errorTitle, GetErrorMessage((ushort)result), RequestList);
            return;
        }

        RoomState.Join(roomNumber, ChatText.Decode(title));
        SceneManager.LoadScene(roomSceneName);
    }

    private void ShowList(P_RoomListResponse res)
    {
        foreach (GameObject row in rows.Values)
        {
            Destroy(row);
        }
        rows.Clear();
        canEnter.Clear();

        int count = Mathf.Min(res.roomCount, res.rooms != null ? res.rooms.Length : 0);
        emptyText.gameObject.SetActive(count == 0);

        for (int i = 0; i < count; i++)
        {
            P_RoomInfo info = res.rooms[i];
            int roomNumber = info.roomNumber;
            GameObject row = Instantiate(rowTemplate, listContent);
            row.name = "Room" + roomNumber;
            row.SetActive(true);

            Text label = row.transform.Find("Label").GetComponent<Text>();
            label.text = string.Format("<color=#7F8CA8>[{0}번방]</color>  {1}   <color=#7F8CA8>방장 {2}</color>",
                info.roomNumber + 1, Escape(ChatText.Decode(info.title)), Escape(ChatText.Decode(info.hostNickname)));
            Text state = row.transform.Find("State").GetComponent<Text>();
            state.text = string.Format("{0}/{1}   {2}", info.userCount, info.maxUserCount, GetStateText(info.state));

            row.GetComponent<Button>().onClick.AddListener(() => OnClickRow(roomNumber));

            rows[roomNumber] = row;
            canEnter[roomNumber] = info.userCount < info.maxUserCount && info.state == 0;
        }

        Select(rows.ContainsKey(selectedRoom) ? selectedRoom : -1);
    }

    private void ShowUsers(P_UserListResponse res)
    {
        foreach (GameObject row in userRows)
        {
            Destroy(row);
        }
        userRows.Clear();

        int count = Mathf.Min(res.userCount, res.users != null ? res.users.Length : 0);
        int rowCount = Mathf.Max(count, userMinRows);
        for (int i = 0; i < rowCount; i++)
        {
            string nicknameCell = "";
            string recordCell = "";
            if (i < count)
            {
                P_UserInfo info = res.users[i];
                string nickname = ChatText.Decode(info.nickname);
                string place = info.roomNumber >= 0 ? (info.roomNumber + 1) + "번방" : "대기실";
                uint total = info.win + info.lose;
                float rate = total > 0 ? info.win * 100f / total : 0f;
                nicknameCell = Escape(nickname) + "[" + place + "]";
                recordCell = string.Format("{0}승{1}패 승률 {2}%", info.win, info.lose, rate.ToString("00.00"));
                if (nickname == GameSession.Nickname)
                {
                    nicknameCell = "<color=#4FE3D0>" + nicknameCell + "</color>";
                    recordCell = "<color=#4FE3D0>" + recordCell + "</color>";
                }
            }

            GameObject row = Instantiate(userRowTemplate, userListContent);
            row.name = "User" + (i + 1);
            row.SetActive(true);
            SetCell(row, "No", (i + 1).ToString());
            SetCell(row, "Nickname", nicknameCell);
            SetCell(row, "Record", recordCell);
            userRows.Add(row);
        }
    }

    private static void SetCell(GameObject row, string cell, string text)
    {
        row.transform.Find(cell + "/Label").GetComponent<Text>().text = text;
    }

    private static string GetStateText(byte state)
    {
        switch (state)
        {
            case 1: return "<color=#FFC46B>시작 중</color>";
            case 2: return "<color=#FF7A5C>게임 중</color>";
            default: return "<color=#4FE3D0>대기</color>";
        }
    }

    private static string GetErrorMessage(ushort result)
    {
        switch ((E_ERROR_CODE)result)
        {
            case E_ERROR_CODE.ROOM_CREATE_INVALID_TITLE: return "방 제목은 1~20자 이내로 입력해주세요.";
            case E_ERROR_CODE.ENTER_ROOM_NO_EMPTY_ROOM: return "방을 더 만들 수 없습니다.\n잠시 후 다시 시도해주세요.";
            case E_ERROR_CODE.ENTER_ROOM_INVALID_USER_STATUS: return "이미 방에 들어가 있습니다.";
            case E_ERROR_CODE.ENTER_ROOM_FULL_USER: return "방이 가득 찼습니다.";
            case E_ERROR_CODE.GAME_ALREADY_PLAYING: return "이미 게임이 시작된 방입니다.";
            case E_ERROR_CODE.ROOM_INVALID_INDEX: return "없어진 방입니다.";
            default: return "실패했습니다. (코드 " + result + ")";
        }
    }

    private static string Escape(string text)
    {
        return text.Replace("<", "<​");
    }
}
