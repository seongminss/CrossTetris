using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 버튼을 누르면 글자가 살짝 내려가고, 못 누르는 상태면 글자가 흐려진다
[RequireComponent(typeof(Button))]
public class PixelButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private RectTransform label;
    [SerializeField] private float pressOffset = 2f;
    [SerializeField] private Color disabledColor = new Color(0.36f, 0.42f, 0.54f);

    private Button button;
    private Graphic labelGraphic;
    private Color normalColor;
    private Vector2 basePosition;
    private bool down, inside, wasInteractable = true;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (label != null)
        {
            basePosition = label.anchoredPosition;
            labelGraphic = label.GetComponent<Graphic>();
            if (labelGraphic != null)
            {
                normalColor = labelGraphic.color;
            }
        }
    }

    private void OnEnable()
    {
        wasInteractable = true;
        RefreshColor();
    }

    private void OnDisable()
    {
        down = inside = false;
        Apply();
    }

    private void LateUpdate()
    {
        RefreshColor();
    }

    private void RefreshColor()
    {
        if (button == null || labelGraphic == null || button.interactable == wasInteractable)
        {
            return;
        }
        wasInteractable = button.interactable;
        labelGraphic.color = wasInteractable ? normalColor : disabledColor;
    }

    public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { down = true; inside = true; Apply(); } }
    public void OnPointerUp(PointerEventData e) { down = false; Apply(); }
    public void OnPointerEnter(PointerEventData e) { inside = true; Apply(); }
    public void OnPointerExit(PointerEventData e) { inside = false; Apply(); }

    private void Apply()
    {
        if (label == null)
        {
            return;
        }
        bool pressed = down && inside && button != null && button.interactable;
        label.anchoredPosition = basePosition + (pressed ? new Vector2(0f, -pressOffset) : Vector2.zero);
    }
}
