using UnityEngine;

// 2등신 눈사람 모양. 목도리 색을 바꿀 수 있고, 걸으면 좌우로 뒤뚱거린다 (보이는 모델만 흔들고 몸통 위치는 그대로)
public class SnowmanLook : MonoBehaviour
{
    private static readonly int BASE_COLOR = Shader.PropertyToID("_BaseColor");
    private static readonly int COLOR = Shader.PropertyToID("_Color");

    [SerializeField] private Transform model;
    [SerializeField] private Renderer[] scarf;
    [SerializeField] private float waddleAngle = 7f;
    [SerializeField] private float waddleSpeed = 11f;
    [SerializeField] private float bobHeight = 0.05f;

    private Vector3 lastPosition, modelHome;
    private float phase, amount;

    private void Start()
    {
        lastPosition = transform.position;
        if (model != null)
        {
            modelHome = model.localPosition;
        }
    }

    public void SetScarfColor(Color color)
    {
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        foreach (Renderer r in scarf)
        {
            if (r == null)
            {
                continue;
            }
            r.GetPropertyBlock(block);
            block.SetColor(BASE_COLOR, color);
            block.SetColor(COLOR, color);
            r.SetPropertyBlock(block);
        }
    }

    private void LateUpdate()
    {
        if (model == null)
        {
            return;
        }
        float dt = Time.deltaTime;
        Vector3 delta = transform.position - lastPosition;
        delta.y = 0f;
        lastPosition = transform.position;
        float moveSpeed = dt > 0f ? delta.magnitude / dt : 0f;

        // 움직일 때만 서서히 흔들림이 커지고, 멈추면 가라앉는다
        amount = Mathf.MoveTowards(amount, moveSpeed > 0.3f ? 1f : 0f, dt * 4f);
        phase += dt * waddleSpeed * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(moveSpeed / 6f));
        float roll = Mathf.Sin(phase) * waddleAngle * amount;
        float bob = Mathf.Abs(Mathf.Sin(phase)) * bobHeight * amount;
        model.localRotation = Quaternion.Euler(0f, 0f, roll);
        model.localPosition = modelHome + new Vector3(0f, bob, 0f);
    }
}
