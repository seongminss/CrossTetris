using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LoginUI : MonoBehaviour, IPacketReceiver
{
    private const string LOGIN_ERROR_TITLE = "로그인 에러";
    private const string REGISTER_ERROR_TITLE = "회원가입 에러";

    [Header("로그인")]
    [SerializeField] private GameObject loginPanel;
    [SerializeField] private InputField ipInput;
    [SerializeField] private InputField idInput;
    [SerializeField] private InputField pwInput;
    [SerializeField] private Button loginButton;
    [SerializeField] private Button openRegisterButton;

    [Header("회원가입")]
    [SerializeField] private GameObject registerPanel;
    [SerializeField] private InputField regIdInput;
    [SerializeField] private InputField regPwInput;
    [SerializeField] private InputField regPwConfirmInput;
    [SerializeField] private InputField regNicknameInput;
    [SerializeField] private Button registerButton;
    [SerializeField] private Button cancelRegisterButton;

    [Header("공통")]
    [SerializeField] private PopupUI popup;
    [SerializeField] private GameObject roomLobby;

    private bool waitingResponse;
    private string requestedID = "";
    private int ignoreKeysFrame = -1;

    private void Awake()
    {
        Application.runInBackground = true;
    }

    private void OnEnable()
    {
        Client.TCP.AddPacketReceiver(this);
        Client.TCP.OnDisconnect += OnDisconnected;
        RoomLobbyUI.LoggedOut += OnLoggedOut;
    }

    private void OnDisable()
    {
        Client.TCP.RemovePacketReceiver(this);
        Client.TCP.OnDisconnect -= OnDisconnected;
        RoomLobbyUI.LoggedOut -= OnLoggedOut;
        RestoreIme();
    }

    // 아이디 · 비밀번호 · IP 칸은 영문만 받는다.
    // InputField 는 포커스를 받을 때 IME 를 켜 버려서, 한글 모드로 치면 글자가 조합됐다가 검사에 걸려 지워진다.
    // 그래서 이 칸들에 포커스가 있는 동안은 IME 를 꺼서 한/영 상태와 상관없이 영문이 입력되게 한다.
    private bool imeForcedOff;

    private void LateUpdate()
    {
        bool asciiField = !roomLobby.activeSelf && IsAsciiFieldFocused();
        if (asciiField)
        {
            UnityEngine.Input.imeCompositionMode = IMECompositionMode.Off;
            imeForcedOff = true;
        }
        else
        {
            RestoreIme();
        }
    }

    private bool IsAsciiFieldFocused()
    {
        return (ipInput != null && ipInput.isFocused)
            || idInput.isFocused || pwInput.isFocused
            || regIdInput.isFocused || regPwInput.isFocused || regPwConfirmInput.isFocused;
    }

    private void RestoreIme()
    {
        if (imeForcedOff)
        {
            UnityEngine.Input.imeCompositionMode = IMECompositionMode.Auto;
            imeForcedOff = false;
        }
    }

    private void Start()
    {
        if (ipInput != null && string.IsNullOrEmpty(ipInput.text))
        {
            ipInput.text = GameSession.ServerIP;
        }

        idInput.onValidateInput = ValidateIDChar;
        regIdInput.onValidateInput = ValidateIDChar;
        idInput.characterLimit = TetrisPacketConst.MAX_USER_ID_INPUT_LEN;
        regIdInput.characterLimit = TetrisPacketConst.MAX_USER_ID_INPUT_LEN;
        pwInput.characterLimit = TetrisPacketConst.MAX_USER_PW_LEN;
        regPwInput.characterLimit = TetrisPacketConst.MAX_USER_PW_INPUT_LEN;
        regPwConfirmInput.characterLimit = TetrisPacketConst.MAX_USER_PW_INPUT_LEN;
        regNicknameInput.characterLimit = TetrisPacketConst.MAX_NICKNAME_CHARS;

        loginButton.onClick.AddListener(OnClickLogin);
        openRegisterButton.onClick.AddListener(() => ShowRegister(true));
        registerButton.onClick.AddListener(OnClickRegister);
        cancelRegisterButton.onClick.AddListener(() => ShowRegister(false));

        ShowRegister(false);
        if (GameSession.IsLoggedIn)
        {
            ShowLobby();
        }
    }

    private void ShowLobby()
    {
        loginPanel.SetActive(false);
        registerPanel.SetActive(false);
        roomLobby.SetActive(true);
    }

    private static char ValidateIDChar(string text, int index, char c)
    {
        bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        return ok ? c : '\0';
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        // 대기실에서 Enter / ESC 로 로그아웃한 그 프레임의 키가 로그인 창에 다시 먹지 않게
        if (roomLobby.activeSelf || Time.frameCount == ignoreKeysFrame)
        {
            return;
        }

        bool enter = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;

        if (popup.IsOpen)
        {
            if (enter || keyboard.escapeKey.wasPressedThisFrame)
            {
                popup.Confirm();
            }
            return;
        }

        if (keyboard.tabKey.wasPressedThisFrame)
        {
            MoveFocus(keyboard.shiftKey.isPressed ? -1 : 1);
        }
        else if (enter)
        {
            if (registerPanel.activeSelf)
            {
                OnClickRegister();
            }
            else
            {
                OnClickLogin();
            }
        }
        else if (keyboard.escapeKey.wasPressedThisFrame && registerPanel.activeSelf)
        {
            ShowRegister(false);
        }
    }

    private InputField[] CurrentFields()
    {
        if (registerPanel.activeSelf)
        {
            return new[] { regIdInput, regPwInput, regPwConfirmInput, regNicknameInput };
        }
        return ipInput != null
            ? new[] { ipInput, idInput, pwInput }
            : new[] { idInput, pwInput };
    }

    private void MoveFocus(int direction)
    {
        InputField[] fields = CurrentFields();

        int current = -1;
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        for (int i = 0; i < fields.Length; i++)
        {
            if (fields[i].isFocused || fields[i].gameObject == selected)
            {
                current = i;
                break;
            }
        }

        int next = current < 0 ? 0 : (current + direction + fields.Length) % fields.Length;
        Focus(fields[next]);
    }

    private static void Focus(InputField target)
    {
        if (target == null || !target.interactable || !target.gameObject.activeInHierarchy)
        {
            return;
        }
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(target.gameObject);
        }
        target.ActivateInputField();
        target.Select();
    }

    private void ShowRegister(bool show)
    {
        if (waitingResponse)
        {
            return;
        }
        registerPanel.SetActive(show);
        loginPanel.SetActive(!show);

        if (show)
        {
            regIdInput.text = "";
            regPwInput.text = "";
            regPwConfirmInput.text = "";
            regNicknameInput.text = "";
            Focus(regIdInput);
        }
        else
        {
            Focus(idInput.text.Length == 0 ? idInput : pwInput);
        }
    }

    private bool EnsureConnected(string errorTitle)
    {
        string ip = ipInput != null ? ipInput.text.Trim() : GameSession.ServerIP;
        if (ip.Length == 0)
        {
            ip = Client.DEFAULT_IP;
        }

        if (Client.TCP.IsConnected && ip != GameSession.ServerIP)
        {
            Client.Close();
        }
        if (!Client.TCP.IsConnected)
        {
            if (!Client.Start(ip))
            {
                ShowPopup(errorTitle, "서버에 연결할 수 없습니다.\n서버 IP와 서버 실행 여부를 확인하세요.");
                return false;
            }
            GameSession.ServerIP = ip;
        }
        return true;
    }

    public void OnClickLogin()
    {
        if (waitingResponse || popup.IsOpen)
        {
            return;
        }

        string id = idInput.text.Trim();
        string pw = pwInput.text;
        if (id.Length == 0 || pw.Length == 0)
        {
            ShowPopup(LOGIN_ERROR_TITLE, "아이디와 비밀번호를 입력하세요.", id.Length == 0 ? idInput : pwInput);
            return;
        }

        if (!EnsureConnected(LOGIN_ERROR_TITLE))
        {
            return;
        }

        requestedID = id;
        SetWaiting(true);
        Client.TCP.SendPacket2(E_PACKET.LOGIN_REQUEST, new P_LoginReq { userID = id, userPW = pw });
    }

    private static bool IsValidNickname(string nickname)
    {
        if (nickname.Length < 1 || nickname.Length > TetrisPacketConst.MAX_NICKNAME_CHARS)
        {
            return false;
        }
        foreach (char c in nickname)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || (c >= '\uAC00' && c <= '\uD7A3');
            if (!ok)
            {
                return false;
            }
        }
        return true;
    }

    public void OnClickRegister()
    {
        if (waitingResponse || popup.IsOpen)
        {
            return;
        }

        string id = regIdInput.text.Trim();
        string pw = regPwInput.text;
        string nickname = regNicknameInput.text.Trim();

        if (id.Length < TetrisPacketConst.MIN_USER_ID_LEN || id.Length > TetrisPacketConst.MAX_USER_ID_INPUT_LEN)
        {
            ShowPopup(REGISTER_ERROR_TITLE, "아이디는 영문, 숫자 4~16자 이내로 입력해주세요.", regIdInput);
            return;
        }
        if (pw.Length < TetrisPacketConst.MIN_USER_PW_LEN || pw.Length > TetrisPacketConst.MAX_USER_PW_INPUT_LEN || pw.Contains(" "))
        {
            ShowPopup(REGISTER_ERROR_TITLE, "비밀번호는 공백없이 4~16자 이내로 입력해주세요.", regPwInput);
            return;
        }
        foreach (char c in pw)
        {
            if (c <= ' ' || c >= 0x7F)
            {
                ShowPopup(REGISTER_ERROR_TITLE, "비밀번호는 영문, 숫자, 특수문자만 쓸 수 있습니다.", regPwInput);
                return;
            }
        }
        if (pw != regPwConfirmInput.text)
        {
            ShowPopup(REGISTER_ERROR_TITLE, "비밀번호가 일치하지 않습니다.\n비밀번호를 확인해주세요.", regPwConfirmInput);
            return;
        }
        if (!IsValidNickname(nickname))
        {
            ShowPopup(REGISTER_ERROR_TITLE, "닉네임은 한글, 영문, 숫자 1~12자 이내로 입력해주세요.", regNicknameInput);
            return;
        }

        if (!EnsureConnected(REGISTER_ERROR_TITLE))
        {
            return;
        }

        requestedID = id;
        SetWaiting(true);
        Client.TCP.SendPacket2(E_PACKET.REGISTER_REQUEST, new P_RegisterReq
        {
            userID = id,
            userPW = pw,
            nickname = ChatText.Encode(nickname, TetrisPacketConst.MAX_NICKNAME_LEN),
        });
    }

    public void OnPacketReceived(Packet packet)
    {
        switch ((E_PACKET)packet.pbase.packet_id)
        {
            case E_PACKET.LOGIN_RESPONSE:
                OnLoginResponse(UnsafeCode.ByteArrayToStructure<P_LoginRes>(packet.data));
                break;
            case E_PACKET.REGISTER_RESPONSE:
                OnRegisterResponse(UnsafeCode.ByteArrayToStructure<P_RegisterRes>(packet.data));
                break;
        }
    }

    private void OnLoginResponse(P_LoginRes res)
    {
        SetWaiting(false);

        if (res.result != (ushort)E_ERROR_CODE.NONE)
        {
            ShowPopup(LOGIN_ERROR_TITLE, GetLoginErrorMessage(res.result), pwInput);
            pwInput.text = "";
            return;
        }

        string nickname = ChatText.Decode(res.nickname);
        GameSession.UserID = requestedID;
        GameSession.Nickname = nickname.Length > 0 ? nickname : requestedID;
        GameSession.UserUUID = res.userUUID;
        SetInteractable(false);

        popup.Show("로그인 성공", GameSession.Nickname + "님 환영합니다", ShowLobby);
    }

    private void OnRegisterResponse(P_RegisterRes res)
    {
        SetWaiting(false);

        if (res.result != (ushort)E_ERROR_CODE.NONE)
        {
            InputField focus = res.result == (ushort)E_ERROR_CODE.REGISTER_ID_ALREADY ? regIdInput
                : res.result == (ushort)E_ERROR_CODE.REGISTER_NICKNAME_ALREADY ? regNicknameInput : null;
            ShowPopup(REGISTER_ERROR_TITLE, GetRegisterErrorMessage(res.result), focus);
            return;
        }

        string id = requestedID;
        popup.Show("회원가입 성공", "가입이 완료되었습니다", () =>
        {
            ShowRegister(false);
            idInput.text = id;
            pwInput.text = "";
            Focus(pwInput);
        });
    }

    // 대기실에서 로그아웃 : 로그인 창으로 돌아가 아이디는 채워 두고 비밀번호 칸에 포커스
    private void OnLoggedOut(string userID)
    {
        ignoreKeysFrame = Time.frameCount;
        SetWaiting(false);
        roomLobby.SetActive(false);
        ShowRegister(false);
        idInput.text = userID;
        pwInput.text = "";
        Focus(userID.Length == 0 ? idInput : pwInput);
    }

    private void OnDisconnected()
    {
        bool wasWaiting = waitingResponse;
        SetWaiting(false);
        if (roomLobby.activeSelf)
        {
            GameSession.Clear();
            roomLobby.SetActive(false);
            ShowRegister(false);
            popup.Show(LOGIN_ERROR_TITLE, "서버와 연결이 끊어졌습니다.", () => Focus(idInput));
            return;
        }
        if (wasWaiting || !popup.IsOpen)
        {
            ShowPopup(LOGIN_ERROR_TITLE, "서버와 연결이 끊어졌습니다.");
        }
    }

    private static string GetLoginErrorMessage(ushort result)
    {
        switch ((E_ERROR_CODE)result)
        {
            case E_ERROR_CODE.LOGIN_USER_INVALID_PW: return "아이디 혹은 비밀번호가 일치하지 않습니다.";
            case E_ERROR_CODE.LOGIN_USER_ALREADY: return "이미 접속 중인 아이디입니다.";
            case E_ERROR_CODE.LOGIN_USER_USED_ALL_OBJ: return "서버 정원이 가득 찼습니다.";
            default: return "로그인에 실패했습니다. (코드 " + result + ")";
        }
    }

    private static string GetRegisterErrorMessage(ushort result)
    {
        switch ((E_ERROR_CODE)result)
        {
            case E_ERROR_CODE.REGISTER_ID_ALREADY: return "이미 사용 중인 아이디입니다.";
            case E_ERROR_CODE.REGISTER_NICKNAME_ALREADY: return "이미 사용 중인 닉네임입니다.";
            case E_ERROR_CODE.REGISTER_INVALID_INPUT: return "아이디, 비밀번호, 닉네임 형식이 올바르지 않습니다.";
            default: return "회원가입에 실패했습니다. (코드 " + result + ")";
        }
    }

    private void ShowPopup(string title, string message, InputField focusAfter = null)
    {
        popup.Show(title, message, () => Focus(focusAfter));
    }

    private void SetWaiting(bool waiting)
    {
        waitingResponse = waiting;
        SetInteractable(!waiting);
    }

    private void SetInteractable(bool value)
    {
        foreach (Selectable s in new Selectable[] { loginButton, openRegisterButton, idInput, pwInput, ipInput,
                     registerButton, cancelRegisterButton, regIdInput, regPwInput, regPwConfirmInput, regNicknameInput })
        {
            if (s != null)
            {
                s.interactable = value;
            }
        }
    }
}
