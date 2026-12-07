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

    private Action onConfirm;

    public bool IsOpen
    {
        get { return root != null && root.activeSelf; }
    }

    private void Awake()
    {
        confirmButton.onClick.AddListener(Confirm);
        root.SetActive(false);
    }

    public void Show(string title, string message, Action confirmAction = null)
    {
        titleText.text = title;
        messageText.text = message;
        onConfirm = confirmAction;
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
        root.SetActive(false);
        Action action = onConfirm;
        onConfirm = null;
        action?.Invoke();
    }
}
