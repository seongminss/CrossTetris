using UnityEngine;

// 모닥불 : 불빛 세기와 위치를 조금씩 흔들어 일렁이게 한다. 불꽃 · 불티 입자는 에디터에서 만들어 붙여 둔다
public class Campfire : MonoBehaviour
{
    [SerializeField] private Light fireLight;
    [SerializeField] private float baseIntensity = 6f;
    [SerializeField] private float flicker = 0.35f;     // 세기의 몇 배까지 흔들지
    [SerializeField] private float speed = 7f;

    private Vector3 lightHome;
    private float seed;

    private void Start()
    {
        seed = Random.value * 100f;
        if (fireLight != null)
        {
            lightHome = fireLight.transform.localPosition;
        }
    }

    private void Update()
    {
        if (fireLight == null)
        {
            return;
        }
        float t = Time.time * speed + seed;
        // 느린 일렁임 + 빠른 떨림
        float n = Mathf.PerlinNoise(t * 0.35f, 0.5f) * 0.7f + Mathf.PerlinNoise(t, 3.7f) * 0.3f;
        fireLight.intensity = baseIntensity * (1f + (n - 0.5f) * 2f * flicker);
        fireLight.transform.localPosition = lightHome + new Vector3(
            (Mathf.PerlinNoise(t * 0.5f, 9f) - 0.5f) * 0.12f,
            (Mathf.PerlinNoise(t * 0.5f, 13f) - 0.5f) * 0.08f,
            (Mathf.PerlinNoise(t * 0.5f, 17f) - 0.5f) * 0.12f);
    }
}
