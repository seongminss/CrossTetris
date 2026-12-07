using UnityEngine;

[RequireComponent(typeof(TextMesh))]
public class NameTag : MonoBehaviour
{
    public string FixedName;

    private TextMesh textMesh;

    private void Awake()
    {
        textMesh = GetComponent<TextMesh>();
    }

    private void Start()
    {
        if (!string.IsNullOrEmpty(FixedName))
        {
            textMesh.text = FixedName;
            return;
        }
        textMesh.text = string.IsNullOrEmpty(GameSession.Nickname) ? GameSession.UserID : GameSession.Nickname;
    }

    private void LateUpdate()
    {
        Camera camera = Camera.main;
        if (camera != null)
        {
            transform.rotation = camera.transform.rotation;
        }
    }
}
