using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// 도트(픽셀) 그림을 코드로 그려서 Assets/Art/Pixel 에 PNG 로 만든다.
// 분위기 : 비 오는 밤의 도시. 어두운 남색 바탕에 청록 한 가지만 강조색으로 쓴다.
// 배경은 1픽셀 = 4유닛 (480x270), UI 테두리는 1픽셀 = 2유닛 (글자와 같은 굵기)
public static class PixelArt
{
    public const string DIR = "Assets/Art/Pixel";
    public const string FONT_PATH = "Assets/Fonts/Galmuri11.ttf";
    public const string FONT_BOLD_PATH = "Assets/Fonts/Galmuri11-Bold.ttf";
    public const float UI_PPU = 50f;    // 100 / 50 = 1픽셀이 2유닛
    public const float BG_PPU = 25f;    // 1픽셀이 4유닛
    public const int BG_W = 480, BG_H = 270;

    //------------------------------------------------------------ 팔레트
    public static readonly Color32 INK = C(0x05, 0x07, 0x0D);
    public static readonly Color32 NIGHT = C(0x0A, 0x0E, 0x19);
    public static readonly Color32 FILL = new Color32(0x0C, 0x12, 0x1F, 0xF4);   // 창 바탕
    public static readonly Color32 FILL_2 = C(0x14, 0x1D, 0x30);                  // 버튼 · 표 머리
    public static readonly Color32 WELL = C(0x07, 0x0B, 0x15);                    // 입력칸 · 목록 안쪽
    public static readonly Color32 LINE = C(0x2B, 0x3A, 0x56);
    public static readonly Color32 LINE_HI = C(0x4A, 0x60, 0x88);
    public static readonly Color32 CREAM = C(0xE9, 0xED, 0xF3);
    public static readonly Color32 DIM = C(0x7F, 0x8C, 0xA8);
    public static readonly Color32 ACCENT = C(0x4F, 0xE3, 0xD0);
    public static readonly Color32 ACCENT_DARK = C(0x1C, 0x5F, 0x66);
    public static readonly Color32 WARM = C(0xFF, 0x7A, 0x5C);
    public static readonly Color32 GOLD = C(0xFF, 0xC4, 0x6B);
    public static readonly Color32 SNOW = C(0xD6, 0xE2, 0xF2);                    // 달빛 받은 눈

    private static readonly Color32 CLEAR = new Color32(0, 0, 0, 0);

    private static Color32 C(byte r, byte g, byte b) { return new Color32(r, g, b, 255); }
    private static Color32 Mix(Color32 a, Color32 b, float t) { return Color32.Lerp(a, b, t); }

    public static Sprite S(string name) { return AssetDatabase.LoadAssetAtPath<Sprite>(DIR + "/" + name + ".png"); }
    public static Texture2D T(string name) { return AssetDatabase.LoadAssetAtPath<Texture2D>(DIR + "/" + name + ".png"); }
    public static Font Font { get { return AssetDatabase.LoadAssetAtPath<Font>(FONT_PATH); } }
    public static Font FontBold { get { return AssetDatabase.LoadAssetAtPath<Font>(FONT_BOLD_PATH); } }

    [MenuItem("CrossTetris/도트 그림 다시 만들기")]
    public static void Generate()
    {
        Directory.CreateDirectory(DIR);
        SetupFont(FONT_PATH);
        SetupFont(FONT_BOLD_PATH);

        // 예전 그림 정리
        foreach (string old in new[] { "header", "btn_yellow_n", "btn_yellow_h", "btn_yellow_p", "btn_cyan_n", "btn_cyan_h", "btn_cyan_p",
                     "btn_gray_n", "btn_gray_h", "btn_gray_p", "btn_red_n", "btn_red_h", "btn_red_p", "block", "checker", "scanline" })
        {
            string path = DIR + "/" + old + ".png";
            if (File.Exists(path))
            {
                File.Delete(path);
                File.Delete(path + ".meta");
            }
        }

        //---------------------------------------------- UI (1픽셀 = 2유닛)
        Vector4 b6 = new Vector4(6, 6, 6, 6), b4 = new Vector4(4, 4, 4, 4), b2 = new Vector4(2, 2, 2, 2);
        // 창 : 모서리를 깎고, 네 귀퉁이에만 청록 꺾쇠
        Save("panel", Frame(16, 16, 3, LINE, FILL, ACCENT, 6, CLEAR), b6, UI_PPU);
        Save("shadow", Frame(16, 16, 3, INK, INK, INK, 0, CLEAR), b6, UI_PPU);

        // 주 버튼 : 청록으로 채움. 아래 2픽셀만 살짝 어둡게
        Save("btn_main_n", Frame(12, 12, 2, ACCENT, ACCENT, ACCENT, 0, Mix(ACCENT, INK, 0.35f)), b4, UI_PPU);
        Save("btn_main_h", Frame(12, 12, 2, Mix(ACCENT, CREAM, 0.55f), Mix(ACCENT, CREAM, 0.55f), ACCENT, 0, Mix(ACCENT, INK, 0.2f)), b4, UI_PPU);
        Save("btn_main_p", Frame(12, 12, 2, Mix(ACCENT, INK, 0.25f), Mix(ACCENT, INK, 0.25f), ACCENT, 0, CLEAR), b4, UI_PPU);
        // 보조 버튼 : 테두리만. 마우스를 올리면 테두리가 청록
        Save("btn_sub_n", Frame(12, 12, 2, LINE_HI, FILL_2, ACCENT, 0, CLEAR), b4, UI_PPU);
        Save("btn_sub_h", Frame(12, 12, 2, ACCENT, Mix(FILL_2, ACCENT, 0.12f), ACCENT, 0, CLEAR), b4, UI_PPU);
        Save("btn_sub_p", Frame(12, 12, 2, ACCENT, WELL, ACCENT, 0, CLEAR), b4, UI_PPU);
        Save("btn_disabled", Frame(12, 12, 2, Mix(LINE, INK, 0.3f), Mix(FILL_2, INK, 0.45f), ACCENT, 0, CLEAR), b4, UI_PPU);

        // 입력칸 · 목록 바탕
        Save("well", Frame(8, 8, 1, LINE, WELL, ACCENT, 0, CLEAR), b2 + Vector4.one, UI_PPU);
        Save("well_h", Frame(8, 8, 1, LINE_HI, WELL, ACCENT, 0, CLEAR), b2 + Vector4.one, UI_PPU);
        Save("well_f", Frame(8, 8, 1, ACCENT, Mix(WELL, ACCENT, 0.06f), ACCENT, 0, CLEAR), b2 + Vector4.one, UI_PPU);

        // 목록의 한 줄 (흰색이라 Image.color 로 색을 입힌다)
        Save("row", Frame(8, 8, 1, C(255, 255, 255), C(255, 255, 255), ACCENT, 0, CLEAR), b2 + Vector4.one, UI_PPU);
        Save("track", Frame(4, 4, 0, WELL, WELL, ACCENT, 0, CLEAR), Vector4.one, UI_PPU);
        Save("handle", Frame(4, 4, 0, LINE_HI, LINE_HI, ACCENT, 0, CLEAR), Vector4.one, UI_PPU);

        //---------------------------------------------- 로고 · 배경 (1픽셀 = 4유닛)
        Save("logo", Logo(), Vector4.zero, BG_PPU);
        Save("bg_sky", Sky(), Vector4.zero, BG_PPU, true);
        // 눈 덮인 평원 : 먼 언덕 → 눈 안개 → 가까운 언덕 → 발밑 눈밭과 나무 한 그루
        Save("bg_far", Hills(11, 92, 22, 0.011f, C(0x24, 0x2E, 0x46), C(0x4C, 0x5A, 0x78)), Vector4.zero, BG_PPU, true);
        Save("bg_haze", Haze(), Vector4.zero, BG_PPU, true);
        Save("bg_mid", Hills(23, 62, 16, 0.017f, C(0x2E, 0x3A, 0x56), C(0x76, 0x88, 0xA8)), Vector4.zero, BG_PPU, true);
        Save("bg_near", Plain(), Vector4.zero, BG_PPU, true);
        Save("bg_vignette", Vignette(), Vector4.zero, BG_PPU, false, FilterMode.Bilinear);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    //------------------------------------------------------------ UI 틀
    // cut : 모서리를 깎는 픽셀 수. accentLen : 귀퉁이에서 이만큼은 테두리를 accent 색으로. lip : 투명이 아니면 아래 2줄을 이 색으로
    private static Texture2D Frame(int w, int h, int cut, Color32 border, Color32 fill, Color32 accent, int accentLen, Color32 lip)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        bool[,] inside = new bool[w, h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int dx = Mathf.Min(x, w - 1 - x), dy = Mathf.Min(y, h - 1 - y);
                inside[x, y] = dx + dy >= cut;
            }
        }
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (!inside[x, y])
                {
                    tex.SetPixel(x, y, CLEAR);
                    continue;
                }
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1
                    || !inside[x - 1, y] || !inside[x + 1, y] || !inside[x, y - 1] || !inside[x, y + 1];
                Color32 c = fill;
                if (edge)
                {
                    int dx = Mathf.Min(x, w - 1 - x), dy = Mathf.Min(y, h - 1 - y);
                    c = accentLen > 0 && dx < accentLen && dy < accentLen ? accent : border;
                }
                else if (lip.a != 0 && y <= 2)
                {
                    c = lip;
                }
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    //------------------------------------------------------------ 로고
    private static readonly Dictionary<char, string[]> LETTERS = new Dictionary<char, string[]>
    {
        { 'C', new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." } },
        { 'R', new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" } },
        { 'O', new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." } },
        { 'S', new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." } },
        { 'T', new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." } },
        { 'E', new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" } },
        { 'I', new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "#####" } },
    };

    private static Texture2D Logo()
    {
        const int K = 3;                    // 글자 한 칸의 픽셀
        const string TEXT = "CROSS TETRIS";
        int textW = (TEXT.Length * 6 - 1) * K;
        int textH = 7 * K;
        const int EMBLEM = 17, GAP = 9;
        int w = textW + 2, h = EMBLEM + GAP + textH + 2;
        Color32[] px = new Color32[w * h];
        System.Action<int, int, Color32> set = (x, y, c) =>
        {
            if (x >= 0 && y >= 0 && x < w && y < h) px[(h - 1 - y) * w + x] = c;
        };

        // 위 : 십자 모양 표식 (블록 다섯 칸, 가운데만 따뜻한 색)
        int ex = (w - EMBLEM) / 2;
        for (int cy = 0; cy < 3; cy++)
        {
            for (int cx = 0; cx < 3; cx++)
            {
                if (cx != 1 && cy != 1)
                {
                    continue;
                }
                Color32 color = cx == 1 && cy == 1 ? WARM : ACCENT;
                for (int y = 0; y < 5; y++)
                {
                    for (int x = 0; x < 5; x++)
                    {
                        Color32 c = y == 4 ? Mix(color, INK, 0.4f) : (y == 0 ? Mix(color, CREAM, 0.5f) : color);
                        set(ex + cx * 6 + x, cy * 6 + y, c);
                    }
                }
            }
        }

        // 아래 : 글자. CROSS 는 흰색, TETRIS 는 청록. 아래쪽 1/3 은 한 톤 어둡게, 오른쪽 아래로 1픽셀 그림자
        Color32 shadow = new Color32(0x05, 0x07, 0x0D, 0xC0);
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < TEXT.Length; i++)
            {
                if (TEXT[i] == ' ')
                {
                    continue;
                }
                string[] glyph = LETTERS[TEXT[i]];
                Color32 top = i < 5 ? CREAM : ACCENT;
                Color32 low = i < 5 ? C(0xB4, 0xC0, 0xD4) : Mix(ACCENT, INK, 0.28f);
                for (int gy = 0; gy < 7; gy++)
                {
                    for (int gx = 0; gx < 5; gx++)
                    {
                        if (glyph[gy][gx] != '#')
                        {
                            continue;
                        }
                        for (int y = 0; y < K; y++)
                        {
                            for (int x = 0; x < K; x++)
                            {
                                int ox = (i * 6 + gx) * K + x, oy = EMBLEM + GAP + gy * K + y;
                                if (pass == 0) set(ox + 2, oy + 2, shadow);
                                else set(ox, oy, gy >= 5 ? low : top);
                            }
                        }
                    }
                }
            }
        }

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    //------------------------------------------------------------ 배경 : 밤하늘 · 눈 덮인 언덕 두 겹 · 눈 안개 · 눈밭과 나무
    private static readonly int[,] BAYER =
    {
        { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 },
    };

    // t (0~1) 를 단계 수만큼 끊되, 단계 사이는 점묘(디더)로 섞는다
    private static float Dither(float t, int steps, int x, int y)
    {
        float v = t * steps;
        int floor = Mathf.FloorToInt(v);
        float frac = v - floor;
        float threshold = (BAYER[y & 3, x & 3] + 0.5f) / 16f;
        return Mathf.Clamp01((floor + (frac > threshold ? 1 : 0)) / (float)steps);
    }

    private static Texture2D Sky()
    {
        // 눈 오는 밤 : 눈구름에 도시 불빛이 비쳐 아래쪽이 푸르스름하게 밝다
        Color32 top = C(0x07, 0x0A, 0x16), mid = C(0x14, 0x1E, 0x36), low = C(0x34, 0x45, 0x63);
        Color32[] px = new Color32[BG_W * BG_H];
        for (int y = 0; y < BG_H; y++)          // y = 0 이 위
        {
            float t = y / (float)(BG_H - 1);
            for (int x = 0; x < BG_W; x++)
            {
                float d = Dither(t, 14, x, y);
                Color32 c = d < 0.55f ? Mix(top, mid, d / 0.55f) : Mix(mid, low, (d - 0.55f) / 0.45f);
                px[(BG_H - 1 - y) * BG_W + x] = c;
            }
        }

        // 눈구름 : 위쪽에 낮게 깔린 띠. 점묘로 가장자리를 흐린다
        for (int y = 0; y < 120; y++)
        {
            for (int x = 0; x < BG_W; x++)
            {
                float band = Mathf.PerlinNoise(x * 0.018f + 3.1f, y * 0.06f + 1.7f) * 0.75f + Mathf.PerlinNoise(x * 0.05f, y * 0.12f + 9f) * 0.25f;
                float a = Mathf.Clamp01((band - 0.5f) * 2.4f) * (1f - y / 120f) * 0.55f;
                if (a > (BAYER[y & 3, x & 3] + 0.5f) / 16f)
                {
                    int index = (BG_H - 1 - y) * BG_W + x;
                    px[index] = Mix(px[index], C(0x2A, 0x36, 0x52), 0.55f);
                }
            }
        }

        // 별 : 구름 사이로 몇 개만
        System.Random rng = new System.Random(7);
        for (int i = 0; i < 40; i++)
        {
            int x = rng.Next(BG_W), y = rng.Next(140);
            float bright = 0.25f + (float)rng.NextDouble() * 0.6f * (1f - y / 160f);
            int index = (BG_H - 1 - y) * BG_W + x;
            px[index] = Mix(px[index], C(0xC8, 0xD8, 0xF0), bright);
        }

        // 달 : 오른쪽 위. 가장자리는 점묘로 흐리고, 얇은 구름 띠가 지나간다
        const int MX = 418, MY = 50, R = 22;
        for (int y = MY - R - 10; y <= MY + R + 10; y++)
        {
            for (int x = MX - R - 10; x <= MX + R + 10; x++)
            {
                float dist = Mathf.Sqrt((x - MX) * (x - MX) + (y - MY) * (y - MY));
                int index = (BG_H - 1 - y) * BG_W + x;
                if (dist <= R)
                {
                    bool cloud = false;
                    bool crater = (x - MX + 7) * (x - MX + 7) + (y - MY + 6) * (y - MY + 6) < 18 || (x - MX - 8) * (x - MX - 8) + (y - MY - 5) * (y - MY - 5) < 9 || (x - MX - 2) * (x - MX - 2) + (y - MY + 13) * (y - MY + 13) < 5;
                    Color32 moon = crater ? C(0x9F, 0xB2, 0xC8) : C(0xC2, 0xD2, 0xE2);
                    px[index] = cloud ? Mix(px[index], moon, 0.35f) : moon;
                }
                else if (dist <= R + 9)
                {
                    float glow = 1f - (dist - R) / 9f;
                    if (glow * 0.6f > (BAYER[y & 3, x & 3] + 0.5f) / 16f)
                    {
                        px[index] = Mix(px[index], C(0x6F, 0x8F, 0xB4), 0.35f);
                    }
                }
            }
        }

        Texture2D tex = new Texture2D(BG_W, BG_H, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // 눈 덮인 언덕 한 겹 : 부드럽게 오르내리는 능선. 능선 바로 아래는 달빛을 받아 밝고 아래로 갈수록 어둡다
    private static Texture2D Hills(int seed, int baseY, int amp, float freq, Color32 shadow, Color32 lit)
    {
        Color32[] px = new Color32[BG_W * BG_H];
        float o = seed * 13.7f;
        for (int x = 0; x < BG_W; x++)
        {
            // 가로로 이어 붙여도 끊기지 않게 원 둘레를 따라 노이즈를 읽는다
            float a = x / (float)BG_W * Mathf.PI * 2f;
            float r = BG_W * freq / (Mathf.PI * 2f);
            float n = Mathf.PerlinNoise(o + Mathf.Cos(a) * r, o + Mathf.Sin(a) * r) * 0.75f
                    + Mathf.PerlinNoise(o + 40f + Mathf.Cos(a) * r * 3f, o + Mathf.Sin(a) * r * 3f) * 0.25f;
            int top = baseY + Mathf.RoundToInt((n - 0.5f) * 2f * amp);
            for (int y = 0; y <= top; y++)                 // y = 0 이 아래
            {
                int fromTop = top - y;
                Color32 c;
                if (fromTop == 0)
                {
                    c = Mix(lit, CREAM, 0.25f);             // 능선의 눈 테두리
                }
                else
                {
                    float t = Mathf.Clamp01(fromTop / 46f);
                    c = Mix(lit, shadow, Dither(t, 5, x, y));
                }
                px[y * BG_W + x] = c;
            }
        }
        Texture2D tex = new Texture2D(BG_W, BG_H, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // 발밑 눈밭과 눈 쌓인 전나무 한 그루. 달이 오른쪽 위에 있어 나무 그림자는 왼쪽으로 눕는다
    private static Texture2D Plain()
    {
        Color32[] px = new Color32[BG_W * BG_H];
        System.Action<int, int, Color32> set = (x, y, c) =>
        {
            x = ((x % BG_W) + BG_W) % BG_W;             // 가로로 이어지게
            if (y >= 0 && y < BG_H) px[y * BG_W + x] = c;   // y = 0 이 아래
        };
        System.Random rng = new System.Random(37);
        Color32 snowLit = SNOW, snowMid = C(0x9A, 0xAC, 0xC8), snowDark = C(0x5E, 0x6E, 0x8E);

        // 눈밭 : 위쪽 가장자리가 낮게 출렁인다
        int[] ground = new int[BG_W];
        for (int x = 0; x < BG_W; x++)
        {
            float a = x / (float)BG_W * Mathf.PI * 2f;
            ground[x] = 30 + Mathf.RoundToInt((Mathf.PerlinNoise(5f + Mathf.Cos(a) * 2.2f, 5f + Mathf.Sin(a) * 2.2f) - 0.5f) * 14f);
            for (int y = 0; y <= ground[x]; y++)
            {
                int fromTop = ground[x] - y;
                Color32 c = fromTop == 0 ? snowLit : Mix(snowMid, snowDark, Dither(Mathf.Clamp01(fromTop / 30f), 4, x, y));
                set(x, y, c);
            }
        }
        // 눈 결정 반짝임
        for (int i = 0; i < 70; i++)
        {
            int x = rng.Next(BG_W), y = rng.Next(2, 26);
            if (y < ground[x] - 1) set(x, y, Mix(snowMid, CREAM, 0.7f));
        }

        // 전나무 : 줄기 + 아래로 갈수록 넓은 가지 층. 층마다 위쪽에 눈이 얹혀 있다
        const int TX = 404;
        int baseY = ground[TX];
        Color32 trunk = C(0x3A, 0x26, 0x1E), needle = C(0x14, 0x30, 0x2C), needleLit = C(0x1E, 0x46, 0x3C);
        for (int y = 0; y < 24; y++) for (int x = -3; x <= 3; x++) set(TX + x, baseY - 2 + y, x >= 2 ? Mix(trunk, INK, 0.4f) : trunk);
        int[] tierBase = { 16, 48, 78, 104 };
        int[] tierHalf = { 40, 32, 24, 15 };
        int[] tierHeight = { 42, 38, 32, 30 };
        for (int t = 0; t < tierBase.Length; t++)
        {
            int by = baseY + tierBase[t];
            for (int y = 0; y < tierHeight[t]; y++)
            {
                int half = Mathf.RoundToInt(tierHalf[t] * (1f - y / (float)tierHeight[t]));
                for (int x = -half; x <= half; x++)
                {
                    // 오른쪽(달 쪽)은 조금 밝다. 아래 가장자리는 톱니처럼
                    if (y == 0 && ((x + t) & 3) == 0) continue;
                    Color32 c = x > half / 3 ? needleLit : needle;
                    set(TX + x, by + y, c);
                }
                // 눈 : 각 층 윗면 가장자리를 따라 1~2픽셀
                if (half >= 2)
                {
                    for (int x = -half; x <= half; x++)
                    {
                        if (y > 2 && y < tierHeight[t] - 3 && rng.Next(5) < 3)
                        {
                            int edge = Mathf.Abs(x) >= half - 1 ? 1 : 0;
                            if (edge == 1) set(TX + x, by + y, x > 0 ? snowLit : snowMid);
                        }
                    }
                }
            }
            // 층 아랫단 위에 쌓인 눈 띠
            int bandHalf = tierHalf[t] - 4;
            for (int x = -bandHalf; x <= bandHalf; x++)
            {
                if (rng.Next(4) == 0) continue;
                set(TX + x, by + 4 + (Mathf.Abs(x) / 6), x > 0 ? snowLit : snowMid);
            }
        }
        // 꼭대기 눈
        int tipY = baseY + tierBase[3] + tierHeight[3];
        set(TX, tipY, snowLit); set(TX, tipY - 1, snowLit); set(TX - 1, tipY - 2, snowMid); set(TX + 1, tipY - 2, snowLit);
        // 나무 그림자 (왼쪽으로)
        for (int x = 1; x < 60; x++)
        {
            int w = Mathf.Max(0, 3 - x / 20);
            for (int y = -w; y <= w; y++)
            {
                int gx = TX - 3 - x, gy = ground[((gx % BG_W) + BG_W) % BG_W] - 1 + y;
                if (((x + y) & 1) == 0) set(gx, gy, snowDark);
            }
        }
        // 나무 밑동의 눈 둔덕
        for (int x = -9; x <= 9; x++)
        {
            int h = Mathf.RoundToInt(3f * (1f - (x * x) / 81f));
            for (int y = 0; y <= h; y++) set(TX + x, baseY + y, y == h ? snowLit : snowMid);
        }

        Texture2D tex = new Texture2D(BG_W, BG_H, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // 도시 아래쪽에 깔리는 눈 안개 (위로 갈수록 점묘로 옅어진다)
    private static Texture2D Haze()
    {
        const int W = 4;
        Color32 color = C(0x4C, 0x60, 0x80);
        Color32[] px = new Color32[W * BG_H];
        for (int y = 0; y < BG_H; y++)      // y = 0 이 아래
        {
            float t = Mathf.Clamp01(1f - y / 150f);
            for (int x = 0; x < W; x++)
            {
                float a = Dither(t * 0.62f, 10, x, y);
                px[y * W + x] = new Color32(color.r, color.g, color.b, (byte)(a * 255f));
            }
        }
        Texture2D tex = new Texture2D(W, BG_H, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    private static Texture2D Vignette()
    {
        const int W = 96, H = 54;
        Texture2D tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W * 2f - 1f, ny = (y + 0.5f) / H * 2f - 1f;
                float d = Mathf.Sqrt(nx * nx + ny * ny) / 1.414f;
                float a = Mathf.SmoothStep(0.45f, 1f, d) * 0.62f;
                tex.SetPixel(x, y, new Color(0.01f, 0.015f, 0.04f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    //------------------------------------------------------------ 저장 · 임포트 설정
    private static void Save(string name, Texture2D tex, Vector4 border, float ppu, bool repeat = false, FilterMode filter = FilterMode.Point)
    {
        string path = DIR + "/" + name + ".png";
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);
        if (!File.Exists(path) || !Equal(File.ReadAllBytes(path), png))
        {
            File.WriteAllBytes(path, png);
        }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = ppu;
        importer.spriteBorder = border;
        importer.filterMode = filter;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteGenerateFallbackPhysicsShape = false;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
    }

    private static bool Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }
        return true;
    }

    // 도트 폰트는 안티앨리어싱 없이 또렷하게
    private static void SetupFont(string path)
    {
        TrueTypeFontImporter importer = AssetImporter.GetAtPath(path) as TrueTypeFontImporter;
        if (importer == null)
        {
            Debug.LogWarning("[CrossTetris] 폰트를 찾지 못했습니다: " + path);
            return;
        }
        if (importer.fontRenderingMode != FontRenderingMode.HintedRaster || importer.fontTextureCase != FontTextureCase.Dynamic)
        {
            importer.fontRenderingMode = FontRenderingMode.HintedRaster;
            importer.fontTextureCase = FontTextureCase.Dynamic;
            importer.SaveAndReimport();
        }
    }
}
