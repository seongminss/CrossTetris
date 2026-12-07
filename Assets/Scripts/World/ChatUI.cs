using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class ChatUI : MonoBehaviour, IPacketReceiver
{
    [SerializeField] private InputField chatInput;
    [SerializeField] private Text chatLog;
    [SerializeField, Min(1)] private int maxLines = 12;

    private readonly Queue<string> lines = new Queue<string>();
    private int openedFrame;
    private bool isSubmitting;

    public static bool IsTyping { get; private set; }

    private void OnEnable()
    {
        Client.TCP.AddPacketReceiver(this);
    }

    private void OnDisable()
    {
        Client.TCP.RemovePacketReceiver(this);
        IsTyping = false;
    }

    private void Start()
    {
        chatInput.text = "";
        chatInput.DeactivateInputField();
        AddLine("<color=#9fd3ff>월드에 입장했습니다. Enter 로 채팅을 입력하세요.</color>");
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || isSubmitting || RoomLobbyUI.IsOpen)
        {
            return;
        }

        bool isEnter = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
        if (!IsTyping)
        {
            if (isEnter)
            {
                Open();
            }
            return;
        }

        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            Close(true);
        }
        else if (isEnter)
        {
            StartCoroutine(SubmitNextFrame());
        }
        else if (!chatInput.isFocused && Time.frameCount > openedFrame + 1)
        {
            Close(false);
        }
    }

    private void Open()
    {
        IsTyping = true;
        openedFrame = Time.frameCount;
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(chatInput.gameObject);
        }
        chatInput.ActivateInputField();
        chatInput.Select();
    }

    private IEnumerator SubmitNextFrame()
    {
        isSubmitting = true;
        yield return null;

        string text = chatInput.text.Trim();
        if (text.Length > 0)
        {
            if (Client.TCP.IsConnected)
            {
                Client.TCP.SendPacket2(E_PACKET.CHAT_REQUEST, new P_ChatRequest { message = ChatText.Encode(text) });
            }
            else
            {
                AddLine("<color=#ff8080>서버와 연결되어 있지 않습니다.</color>");
            }
        }
        Close(true);
        isSubmitting = false;
    }

    private void Close(bool clearText)
    {
        if (clearText)
        {
            chatInput.text = "";
        }
        chatInput.DeactivateInputField();
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == chatInput.gameObject)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
        IsTyping = false;
    }

    public void OnPacketReceived(Packet packet)
    {
        if ((E_PACKET)packet.pbase.packet_id != E_PACKET.CHAT_NOTIFY)
        {
            return;
        }

        P_ChatNotify notify = UnsafeCode.ByteArrayToStructure<P_ChatNotify>(packet.data);
        string message = EscapeRichText(ChatText.Decode(notify.message));
        string name = EscapeRichText(ChatText.Decode(notify.nickname));
        string color = notify.userUUID == GameSession.UserUUID ? "#ffe08a" : "#ffffff";
        AddLine("<color=" + color + "><b>" + name + "</b></color> : " + message);
    }

    public void AddLine(string line)
    {
        lines.Enqueue(line);
        while (lines.Count > maxLines)
        {
            lines.Dequeue();
        }
        chatLog.text = string.Join("\n", lines);
    }

    private static string EscapeRichText(string text)
    {
        return text.Replace("<", "<\u200B");
    }
}
