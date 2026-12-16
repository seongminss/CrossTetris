using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class PopupUI : MonoBehaviour
{
    [SerializeField] private GameObject root;
    [SerializeField] private Text titleText;
    [SerializeField] private Text messageText;
    [SerializeField] private Button confirmButton;
    [SerializeField] private Button cancelButton;

    private Action onConfirm;
    private Action onCancel;

    public bool IsOpen
    {
        get { return root != null && root.activeSelf; }
    }

    // 취소 버튼이 보이는 '확인 / 취소' 팝업인가. 이때 ESC 는 취소로 동작한다
    public bool HasCancel
    {
        get { return cancelButton != null && cancelButton.gameObject.activeSelf; }
    }

    private void Awake()
    {
        confirmButton.onClick.AddListener(Confirm);
        if (cancelButton != null)
        {
            cancelButton.onClick.AddListener(Cancel);
        }
        root.SetActive(false);
    }

    // 확인 버튼만 있는 알림
    public void Show(string title, string message, Action confirmAction = null)
    {
        Open(title, message, confirmAction, null, false);
    }

    // 확인 · 취소 버튼이 있는 물음
    public void ShowConfirm(string title, string message, Action confirmAction, Action cancelAction = null)
    {
        Open(title, message, confirmAction, cancelAction, true);
    }

    private void Open(string title, string message, Action confirmAction, Action cancelAction, bool withCancel)
    {
        titleText.text = title;
        messageText.text = message;
        onConfirm = confirmAction;
        onCancel = cancelAction;
        if (cancelButton != null)
        {
            cancelButton.gameObject.SetActive(withCancel);
        }
        root.SetActive(true);
        root.transform.SetAsLastSibling();
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    public void Confirm()
    {
        if (!IsOpen)
        {
            return;
        }
        Action action = onConfirm;
        Close();
        action?.Invoke();
    }

    public void Cancel()
    {
        if (!IsOpen)
        {
            return;
        }
        Action action = onCancel;
        Close();
        action?.Invoke();
    }

    // Enter = 확인, ESC = 취소 (취소 버튼이 없으면 확인)
    public void HandleKeys(bool enter, bool escape)
    {
        if (enter)
        {
            Confirm();
        }
        else if (escape)
        {
            if (HasCancel)
            {
                Cancel();
            }
            else
            {
                Confirm();
            }
        }
    }

    private void Close()
    {
        root.SetActive(false);
        onConfirm = null;
        onCancel = null;
    }
}
