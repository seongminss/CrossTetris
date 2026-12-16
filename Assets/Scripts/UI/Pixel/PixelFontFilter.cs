using UnityEngine;

// 도트 폰트가 뭉개지지 않게 글자 텍스처를 Point 필터로 둔다 (글자가 추가돼 텍스처가 다시 만들어질 때마다 다시 적용)
public class PixelFontFilter : MonoBehaviour
{
    [SerializeField] private Font[] fonts;

    private void OnEnable()
    {
        Font.textureRebuilt += OnRebuilt;
        ApplyAll();
    }

    private void OnDisable()
    {
        Font.textureRebuilt -= OnRebuilt;
    }

    private void Start()
    {
        ApplyAll();
    }

    private void OnRebuilt(Font font)
    {
        Apply(font);
    }

    private void ApplyAll()
    {
        if (fonts == null)
        {
            return;
        }
        foreach (Font font in fonts)
        {
            Apply(font);
        }
    }

    private static void Apply(Font font)
    {
        if (font != null && font.material != null && font.material.mainTexture != null)
        {
            font.material.mainTexture.filterMode = FilterMode.Point;
        }
    }
}
