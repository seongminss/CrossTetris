using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

// 눈 오는 밤 도시 배경 : 건물 겹마다 다른 속도로 천천히 흐르고(시차), 그 위로 네모난 픽셀 눈이 흩날리며 내린다
public class PixelBackground : MonoBehaviour
{
    private const float BASE_ASPECT = 16f / 9f;
    private const float PIXEL = 4f;                     // 배경 1픽셀 = 4유닛. 눈송이도 이 단위로 끊어서 움직인다

    [SerializeField] private RawImage[] layers;
    [SerializeField] private float[] speeds;            // 초당 화면 몇 장 분량을 흐르는지
    [FormerlySerializedAs("rainLayer")]
    [SerializeField] private RectTransform snowLayer;
    [SerializeField] private int snowCount = 150;
    [SerializeField] private Color snowColor = new Color(0.86f, 0.92f, 1f, 0.85f);
    [SerializeField] private float wind = -14f;         // 왼쪽으로 살짝 날린다 (유닛/초)

    private float[] offsets;
    private RectTransform[] flakes;
    private Vector2[] flakePos;
    private float[] fallSpeed, swayAmp, swayFreq, swayPhase;
    private Vector2 size = new Vector2(1920f, 1080f);

    private void Start()
    {
        offsets = new float[layers.Length];
        ReadSize();

        flakes = new RectTransform[snowCount];
        flakePos = new Vector2[snowCount];
        fallSpeed = new float[snowCount];
        swayAmp = new float[snowCount];
        swayFreq = new float[snowCount];
        swayPhase = new float[snowCount];
        for (int i = 0; i < snowCount; i++)
        {
            GameObject go = new GameObject("Flake", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(snowLayer, false);
            RectTransform rect = (RectTransform)go.transform;
            float depth = Random.value;                 // 0 먼 눈(작고 흐리고 느림), 1 가까운 눈
            int cells = depth < 0.55f ? 1 : (depth < 0.88f ? 2 : 3);
            rect.sizeDelta = new Vector2(cells * PIXEL, cells * PIXEL);
            Image image = go.GetComponent<Image>();
            Color color = snowColor;
            color.a *= Mathf.Lerp(0.35f, 1f, depth);
            image.color = color;
            image.raycastTarget = false;
            flakes[i] = rect;
            fallSpeed[i] = Mathf.Lerp(28f, 120f, depth);
            swayAmp[i] = Mathf.Lerp(6f, 26f, Random.value);
            swayFreq[i] = Random.Range(0.4f, 1.1f);
            swayPhase[i] = Random.value * Mathf.PI * 2f;
            flakePos[i] = new Vector2(Random.Range(-0.6f, 0.6f) * size.x, Random.Range(-0.5f, 0.5f) * size.y);
        }
    }

    private void ReadSize()
    {
        Vector2 now = ((RectTransform)transform).rect.size;
        if (now.x > 1f && now.y > 1f)
        {
            size = now;
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float time = Time.unscaledTime;
        ReadSize();

        // 화면 비율이 달라도 픽셀이 찌그러지지 않게 가로로 보이는 범위만 바꾼다
        float width = (size.x / size.y) / BASE_ASPECT;
        for (int i = 0; i < layers.Length; i++)
        {
            float speed = speeds != null && i < speeds.Length ? speeds[i] : 0f;
            offsets[i] = Mathf.Repeat(offsets[i] + speed * dt, 1f);
            // 배경 1픽셀(1/480) 단위로 끊어서 움직인다
            float snapped = Mathf.Floor(offsets[i] * 480f) / 480f;
            layers[i].uvRect = new Rect(snapped, 0f, width, 1f);
        }

        float halfH = size.y * 0.5f, halfW = size.x * 0.6f;
        for (int i = 0; i < flakes.Length; i++)
        {
            Vector2 p = flakePos[i];
            p.y -= fallSpeed[i] * dt;
            p.x += wind * (fallSpeed[i] / 120f) * dt;
            if (p.y < -halfH - 20f)
            {
                p.y = halfH + Random.Range(10f, 120f);
                p.x = Random.Range(-halfW, halfW);
            }
            if (p.x < -halfW)
            {
                p.x += halfW * 2f;
            }
            flakePos[i] = p;

            // 좌우로 흔들리며 내리고, 화면엔 배경 픽셀 격자에 맞춰 찍는다
            float x = p.x + Mathf.Sin(time * swayFreq[i] + swayPhase[i]) * swayAmp[i];
            flakes[i].anchoredPosition = new Vector2(Mathf.Round(x / PIXEL) * PIXEL, Mathf.Round(p.y / PIXEL) * PIXEL);
        }
    }
}
