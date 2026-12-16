using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// World 씬의 분위기 : 눈 오는 밤의 평원. 눈 덮인 원형 바닥 · 눈구름 낀 밤하늘과 먼 눈 언덕 · 달빛 · 테이블 위 주광 · 눈 · 빛 번짐.
// 소품(눈사람 · 전나무 · 모닥불)은 WinterProps 가 만든다.
// 이미 있는 씬에 덧입히는 방식이라 씬에 직접 놓은 물체는 건드리지 않는다.
public static class WorldLook
{
    private const string DIR = "Assets/Art/World";
    private const string WORLD_SCENE = "Assets/Scenes/World.unity";
    private const string ROOT = "Atmosphere";
    private const float GROUND_RADIUS = 70f;

    // 달의 방향 : +z(테이블 쪽)에서 오른쪽으로 20도, 높이 24도
    private const float MOON_AZIMUTH = 20f, MOON_ELEVATION = 24f;

    private static readonly Color ACCENT = new Color32(0x4F, 0xE3, 0xD0, 0xFF);

    [MenuItem("CrossTetris/World 씬에 밤 분위기 입히기")]
    private static void ApplyFromMenu()
    {
        Scene world = SceneManager.GetSceneByPath(WORLD_SCENE);
        if (EditorApplication.isPlaying || !world.isLoaded)
        {
            EditorUtility.DisplayDialog("CrossTetris", "플레이를 멈추고 World 씬을 연 상태에서 실행하세요.", "확인");
            return;
        }
        Apply(world);
        Debug.Log("[CrossTetris] World 씬에 밤 분위기를 입혔습니다. Ctrl+S 로 저장하세요.");
    }

    public static void Apply(Scene world)
    {
        Directory.CreateDirectory(DIR);
        Scene previous = SceneManager.GetActiveScene();
        SceneManager.SetActiveScene(world);

        GameObject old = Find(world, ROOT);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }
        GameObject root = new GameObject(ROOT);

        Materials();
        Ground(world, root.transform);
        Sky();
        Lights(world, root.transform);
        WinterProps.Build(world, root.transform);
        Snow(root.transform);
        PostProcess(world, root.transform);
        Reflection();
        RestyleUI(world);

        EditorSceneManager.MarkSceneDirty(world);
        if (previous.IsValid() && previous != world)
        {
            SceneManager.SetActiveScene(previous);
        }
    }

    private static GameObject Find(Scene scene, string name)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == name)
            {
                return go;
            }
        }
        return null;
    }

    //------------------------------------------------------------ 재질
    private static Material Mat(string path, string shaderName, Color color, float smoothness, float metallic)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find(shaderName);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }
        material.color = color;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void Emission(Material material, Color color, Texture map)
    {
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        material.SetColor("_EmissionColor", color);
        if (map != null)
        {
            material.SetTexture("_EmissionMap", map);
        }
    }

    private static void Materials()
    {
        const string LIT = "Universal Render Pipeline/Lit";
        Mat("Assets/Materials/Box.mat", LIT, new Color(0.17f, 0.22f, 0.32f), 0.55f, 0.1f);
        Mat("Assets/Materials/Table.mat", LIT, new Color(0.20f, 0.24f, 0.33f), 0.7f, 0.2f);
        Mat("Assets/Materials/Pad.mat", LIT, new Color(0.2f, 0.25f, 0.34f), 0.6f, 0f);
        Material player = Mat("Assets/Materials/Player.mat", LIT, new Color(0.31f, 0.89f, 0.82f), 0.5f, 0f);
        Emission(player, new Color(0.31f, 0.89f, 0.82f) * 0.25f, null);
        Mat("Assets/Materials/PlayerNose.mat", LIT, new Color(0.91f, 0.93f, 0.95f), 0.4f, 0f);
    }

    //------------------------------------------------------------ 바닥 : 원판 + 빛나는 테두리
    private static void Ground(Scene world, Transform root)
    {
        // 격자 무늬 (발광용). 멀리서 지글거리지 않게 밉맵 · 이방성 필터를 쓴다
        const int G = 128;
        Texture2D grid = new Texture2D(G, G, TextureFormat.RGBA32, false);
        for (int y = 0; y < G; y++)
        {
            for (int x = 0; x < G; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, G - 1 - x), Mathf.Min(y, G - 1 - y));
                float v = d == 0 ? 1f : (d == 1 ? 0.35f : 0f);
                grid.SetPixel(x, y, new Color(v, v, v, 1f));
            }
        }
        grid.Apply();
        Texture2D gridTex = SaveTexture("grid", grid, false, FilterMode.Trilinear, true, TextureWrapMode.Repeat, 8);

        // 눈 덮인 바닥 : 달빛에 푸르스름하고 매끈하지 않다. 바람에 쓸린 듯한 옅은 얼룩만 있다
        const int N = 256;
        Texture2D drift = new Texture2D(N, N, TextureFormat.RGBA32, false);
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                // 이음매 없이 반복되게 네 귀퉁이를 섞는다
                float u = x / (float)N, v = y / (float)N;
                float n = 0f;
                for (int o = 0; o < 3; o++)
                {
                    float f = 4f * (1 << o);
                    float a = Mathf.PerlinNoise(u * f, v * f), b = Mathf.PerlinNoise((u - 1f) * f, v * f);
                    float c = Mathf.PerlinNoise(u * f, (v - 1f) * f), d = Mathf.PerlinNoise((u - 1f) * f, (v - 1f) * f);
                    n += Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v) / (1 << o);
                }
                float g = 0.86f + (n / 1.75f - 0.5f) * 0.22f;
                drift.SetPixel(x, y, new Color(g, g, g * 1.02f, 1f));
            }
        }
        drift.Apply();
        Texture2D driftTex = SaveTexture("snow_ground", drift, false, FilterMode.Trilinear, true, TextureWrapMode.Repeat, 8);

        Material ground = Mat("Assets/Materials/Ground.mat", "Universal Render Pipeline/Lit", new Color(0.62f, 0.68f, 0.80f), 0.12f, 0f);
        ground.SetTexture("_BaseMap", driftTex);
        ground.SetTextureScale("_BaseMap", new Vector2(0.12f, 0.12f));
        ground.DisableKeyword("_EMISSION");
        ground.SetColor("_EmissionColor", Color.black);
        ground.SetTexture("_EmissionMap", null);
        ground.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;

        string meshPath = DIR + "/GroundDisc.asset";
        AssetDatabase.DeleteAsset(meshPath);
        Mesh disc = DiscMesh(GROUND_RADIUS, 192, 0.6f);
        AssetDatabase.CreateAsset(disc, meshPath);

        GameObject go = Find(world, "Ground");
        if (go == null)
        {
            go = new GameObject("Ground", typeof(MeshFilter), typeof(MeshRenderer));
        }
        go.transform.position = Vector3.zero;
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        go.GetComponent<MeshFilter>().sharedMesh = disc;
        go.GetComponent<MeshRenderer>().sharedMaterial = ground;
        foreach (Collider c in go.GetComponents<Collider>())
        {
            Object.DestroyImmediate(c);
        }
        go.AddComponent<MeshCollider>().sharedMesh = disc;

        // 테두리 : 얇은 고리가 빛난다
        string rimPath = DIR + "/GroundRim.asset";
        AssetDatabase.DeleteAsset(rimPath);
        Mesh rim = RingMesh(GROUND_RADIUS - 0.3f, GROUND_RADIUS + 0.02f, 192);
        AssetDatabase.CreateAsset(rim, rimPath);
        Material rimMat = Mat(DIR + "/Rim.mat", "Universal Render Pipeline/Unlit", ACCENT * 2.6f, 0f, 0f);
        GameObject rimObject = new GameObject("GroundRim", typeof(MeshFilter), typeof(MeshRenderer));
        rimObject.transform.SetParent(root, false);
        rimObject.transform.position = new Vector3(0f, 0.012f, 0f);
        rimObject.GetComponent<MeshFilter>().sharedMesh = rim;
        MeshRenderer rimRenderer = rimObject.GetComponent<MeshRenderer>();
        rimRenderer.sharedMaterial = rimMat;
        rimRenderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private static Mesh DiscMesh(float radius, int segments, float depth)
    {
        // 윗면(가운데 1 + 둘레) + 옆면(둘레 위 · 아래)
        Vector3[] v = new Vector3[1 + segments + (segments + 1) * 2];
        Vector3[] n = new Vector3[v.Length];
        Vector2[] uv = new Vector2[v.Length];
        int[] tri = new int[segments * 3 + segments * 6];
        v[0] = Vector3.zero;
        n[0] = Vector3.up;
        for (int i = 0; i < segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            Vector3 p = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            v[1 + i] = p;
            n[1 + i] = Vector3.up;
            uv[1 + i] = new Vector2(p.x, p.z) * 0.5f;      // 격자 한 칸 = 2m
            int next = (i + 1) % segments;
            tri[i * 3] = 0;
            tri[i * 3 + 1] = 1 + next;
            tri[i * 3 + 2] = 1 + i;
        }
        int s = 1 + segments, t = segments * 3;
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v[s + i * 2] = dir * radius;
            v[s + i * 2 + 1] = dir * radius + Vector3.down * depth;
            n[s + i * 2] = n[s + i * 2 + 1] = dir;
            uv[s + i * 2] = uv[s + i * 2 + 1] = new Vector2(0.25f, 0.25f);
            if (i < segments)
            {
                int b = s + i * 2;
                tri[t++] = b; tri[t++] = b + 2; tri[t++] = b + 1;
                tri[t++] = b + 1; tri[t++] = b + 2; tri[t++] = b + 3;
            }
        }
        Mesh mesh = new Mesh { name = "GroundDisc", vertices = v, normals = n, uv = uv, triangles = tri };
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    private static Mesh RingMesh(float inner, float outer, int segments)
    {
        Vector3[] v = new Vector3[(segments + 1) * 2];
        Vector3[] n = new Vector3[v.Length];
        int[] tri = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v[i * 2] = dir * inner;
            v[i * 2 + 1] = dir * outer;
            n[i * 2] = n[i * 2 + 1] = Vector3.up;
            if (i < segments)
            {
                int b = i * 2, t = i * 6;
                tri[t] = b; tri[t + 1] = b + 2; tri[t + 2] = b + 1;
                tri[t + 3] = b + 1; tri[t + 4] = b + 2; tri[t + 5] = b + 3;
            }
        }
        Mesh mesh = new Mesh { name = "GroundRim", vertices = v, normals = n, triangles = tri };
        mesh.RecalculateBounds();
        return mesh;
    }

    //------------------------------------------------------------ 하늘 : 탁 트인 밤하늘 (부드러운 색 번짐 · 별 · 달 · 옅은 구름)
    private static float Fbm(Vector3 d)
    {
        // 방향만으로 정하는 무늬라 이음매가 없다. 구름이 옆으로 길게 퍼지도록 높이 쪽을 더 촘촘히 본다
        float sum = 0f, amp = 0.5f, f = 2.2f;
        for (int i = 0; i < 4; i++)
        {
            sum += amp * Mathf.PerlinNoise(d.x * f + 31.7f + d.y * f * 1.8f, d.z * f + 17.3f - d.y * f * 2.4f);
            f *= 2.1f;
            amp *= 0.5f;
        }
        return sum / 0.9375f;
    }

    private static void Sky()
    {
        const int W = 4096, H = 2048;
        Color32[] px = new Color32[W * H];          // y = 0 이 아래
        Vector3 moonDir = Direction(MOON_AZIMUTH, MOON_ELEVATION);
        float moonCos = Mathf.Cos(2.3f * Mathf.Deg2Rad), moonEdge = Mathf.Cos(2.1f * Mathf.Deg2Rad);

        // 눈 오는 밤 : 눈구름에 도시 불빛이 비쳐 수평선 쪽이 잿빛 푸른색. 수평선 아래는 눈밭
        Color zenith = new Color(0.020f, 0.028f, 0.060f), mid = new Color(0.055f, 0.080f, 0.150f);
        Color horizon = new Color(0.20f, 0.25f, 0.33f), below = new Color(0.15f, 0.18f, 0.24f), deep = new Color(0.09f, 0.11f, 0.15f);
        Color moonGlow = new Color(0.50f, 0.64f, 0.88f), moonFace = new Color(0.62f, 0.67f, 0.74f);
        System.Random rng = new System.Random(5);

        float[] cosPhi = new float[W], sinPhi = new float[W];
        for (int x = 0; x < W; x++)
        {
            float phi = (0.5f - (x + 0.5f) / W) * Mathf.PI * 2f;
            cosPhi[x] = Mathf.Cos(phi);
            sinPhi[x] = Mathf.Sin(phi);
        }

        for (int y = 0; y < H; y++)
        {
            float el = ((y + 0.5f) / H - 0.5f) * Mathf.PI;
            float sinE = Mathf.Sin(el), cosE = Mathf.Cos(el);
            float e01 = el / (Mathf.PI * 0.5f);
            for (int x = 0; x < W; x++)
            {
                Color c;
                if (el >= 0f)
                {
                    Vector3 dir = new Vector3(cosE * cosPhi[x], sinE, cosE * sinPhi[x]);
                    float k = 1f - e01;
                    c = Color.Lerp(zenith, mid, Mathf.Pow(k, 1.6f));
                    c = Color.Lerp(c, horizon, Mathf.Pow(k, 4.2f));

                    float d = Mathf.Max(0f, Vector3.Dot(dir, moonDir));
                    // 옅은 구름 : 달 가까이는 달빛을 받아 조금 밝다
                    float band = Mathf.SmoothStep(0f, 0.12f, e01) * (1f - Mathf.SmoothStep(0.45f, 0.9f, e01));
                    if (band > 0.001f)
                    {
                        float a = Mathf.SmoothStep(0.34f, 0.66f, Fbm(dir)) * band * 0.75f;
                        Color cloud = Color.Lerp(new Color(0.13f, 0.16f, 0.24f), new Color(0.36f, 0.42f, 0.54f), Mathf.Pow(d, 4f));
                        c = Color.Lerp(c, cloud, a);
                    }
                    // 달무리
                    c += moonGlow * (Mathf.Pow(d, 30f) * 0.05f + Mathf.Pow(d, 500f) * 0.22f);
                    if (d > moonCos)
                    {
                        float shade = 0.88f + 0.12f * Mathf.PerlinNoise(dir.x * 22f + 3f, dir.y * 22f + 7f);
                        c = Color.Lerp(c, moonFace * shade, Mathf.InverseLerp(moonCos, moonEdge, d));
                    }
                }
                else
                {
                    float depth = -e01;
                    c = Color.Lerp(horizon * 0.85f, below, Mathf.SmoothStep(0f, 0.07f, depth));
                    c = Color.Lerp(c, deep, Mathf.SmoothStep(0.07f, 0.5f, depth));
                }

                // 어두운 색 번짐에 띠가 생기지 않게 아주 약한 잡티를 섞는다
                float n = ((float)rng.NextDouble() - 0.5f) * (1.6f / 255f);
                px[y * W + x] = new Color(c.r + n, c.g + n, c.b + n, 1f);
            }
        }

        // 별 : 눈구름 사이로 드문드문. 밝은 별은 주변이 살짝 번진다
        for (int i = 0; i < 1400; i++)
        {
            float sy = 0.02f + (float)rng.NextDouble() * 0.98f;
            float phi = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(1f - sy * sy);
            Vector3 dir = new Vector3(r * Mathf.Cos(phi), sy, r * Mathf.Sin(phi));
            if (Vector3.Dot(dir, moonDir) > 0.99f)
            {
                continue;
            }
            float bright = (0.2f + Mathf.Pow((float)rng.NextDouble(), 3f) * 0.8f) * Mathf.SmoothStep(0f, 0.22f, sy);
            float tint = (float)rng.NextDouble();
            Color color = (tint < 0.15f ? new Color(1f, 0.86f, 0.72f) : (tint < 0.5f ? new Color(0.78f, 0.88f, 1f) : Color.white)) * bright;
            int cx = Mathf.FloorToInt((0.5f - Mathf.Atan2(dir.z, dir.x) / (Mathf.PI * 2f)) * W), cy = Mathf.FloorToInt((Mathf.Asin(sy) / Mathf.PI + 0.5f) * H);
            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    float w = ox == 0 && oy == 0 ? 1f : (ox == 0 || oy == 0 ? 0.4f : 0.16f);
                    int yy = cy + oy;
                    if (w <= 0f || yy < 0 || yy >= H)
                    {
                        continue;
                    }
                    int index = yy * W + (((cx + ox) % W) + W) % W;
                    Color32 b = px[index];
                    px[index] = new Color(b.r / 255f + color.r * w, b.g / 255f + color.g * w, b.b / 255f + color.b * w, 1f);
                }
            }
        }

        // 수평선의 눈 언덕 두 겹 : 먼 겹은 눈발에 묻혀 흐리고, 가까운 겹은 능선이 달빛에 밝다
        const int HZ = H / 2;
        Hills(px, W, HZ, 7, 46, 1.3f, Color.Lerp(horizon, new Color(0.30f, 0.34f, 0.42f), 0.5f), new Color(0.36f, 0.41f, 0.50f));
        Hills(px, W, HZ, 19, 24, 2.1f, new Color(0.17f, 0.20f, 0.27f), new Color(0.42f, 0.48f, 0.58f));

        // 수평선 아래 눈밭 : 군데군데 눈 결정이 반짝인다
        for (int i = 0; i < 2600; i++)
        {
            int y = HZ - 2 - (int)(Mathf.Pow((float)rng.NextDouble(), 1.6f) * (HZ - 4));
            int x = rng.Next(W);
            Color c = px[y * W + x];
            px[y * W + x] = Color.Lerp(c, new Color(0.75f, 0.82f, 0.95f), 0.25f + (float)rng.NextDouble() * 0.3f);
        }

        Texture2D tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        Texture2D skyTex = SaveTexture("sky_night", tex, false, FilterMode.Bilinear, false, TextureWrapMode.Repeat, 1);

        string path = DIR + "/SkyNight.mat";
        Material sky = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (sky == null)
        {
            sky = new Material(Shader.Find("Skybox/Panoramic"));
            AssetDatabase.CreateAsset(sky, path);
        }
        sky.SetTexture("_MainTex", skyTex);
        sky.SetFloat("_Exposure", 0.85f);
        sky.SetFloat("_Rotation", 0f);
        EditorUtility.SetDirty(sky);

        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.12f, 0.15f, 0.24f);
        RenderSettings.ambientEquatorColor = new Color(0.10f, 0.12f, 0.18f);
        RenderSettings.ambientGroundColor = new Color(0.10f, 0.12f, 0.16f);     // 눈에 반사된 빛
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.12f, 0.15f, 0.21f);   // 눈발에 먼 곳이 뿌옇게
        RenderSettings.fogDensity = 0.014f;
    }

    // 파노라마 수평선 위의 언덕 한 겹. 이음매 없이 한 바퀴 이어진다. 능선 바로 아래가 가장 밝고 아래로 갈수록 어두워진다
    private static void Hills(Color32[] px, int w, int hz, int seed, int maxHeight, float roughness, Color shadow, Color lit)
    {
        for (int x = 0; x < w; x++)
        {
            float a = x / (float)w * Mathf.PI * 2f;
            float n = Mathf.PerlinNoise(seed + Mathf.Cos(a) * roughness, seed + Mathf.Sin(a) * roughness) * 0.75f
                    + Mathf.PerlinNoise(seed + 50f + Mathf.Cos(a) * roughness * 4f, seed + Mathf.Sin(a) * roughness * 4f) * 0.25f;
            int top = Mathf.RoundToInt(Mathf.SmoothStep(0f, 1f, n) * maxHeight);
            for (int y = 0; y <= top; y++)
            {
                float t = Mathf.Clamp01((top - y) / 22f);
                Color c = Color.Lerp(lit, shadow, Mathf.SmoothStep(0f, 1f, t));
                // 아래쪽은 수평선 눈안개에 묻힌다
                Color hzColor = px[(hz - 1) * w + x];
                c = Color.Lerp(hzColor, c, Mathf.SmoothStep(0f, 1f, y / 10f));
                c.a = 1f;
                px[(hz + y) * w + x] = c;
            }
        }
    }

    private static Texture2D SaveTexture(string name, Texture2D tex, bool sprite, FilterMode filter, bool mipmaps, TextureWrapMode wrap, int aniso)
    {
        string path = DIR + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
        if (sprite)
        {
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 128f;
            importer.alphaIsTransparency = true;
        }
        importer.filterMode = filter;
        importer.mipmapEnabled = mipmaps;
        importer.wrapMode = wrap;
        importer.anisoLevel = aniso;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = 4096;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    //------------------------------------------------------------ 조명
    private static Vector3 Direction(float azimuth, float elevation)
    {
        float a = azimuth * Mathf.Deg2Rad, e = elevation * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
    }

    private static void Lights(Scene world, Transform root)
    {
        // 달빛 : 달이 있는 쪽에서 비춘다. 그림자가 너무 길지 않게 실제 달보다 높은 각도
        GameObject sun = Find(world, "Directional Light");
        if (sun == null)
        {
            sun = new GameObject("Directional Light", typeof(Light));
        }
        Light moon = sun.GetComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = new Color(0.62f, 0.74f, 1f);
        moon.intensity = 0.4f;
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = 0.7f;
        sun.transform.rotation = Quaternion.LookRotation(-Direction(MOON_AZIMUTH, 46f));

        // 테이블 위 주광
        GameObject key = new GameObject("TableKeyLight", typeof(Light));
        key.transform.SetParent(root, false);
        key.transform.position = new Vector3(0f, 8f, 4.2f);
        key.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        Light spot = key.GetComponent<Light>();
        spot.type = LightType.Spot;
        spot.color = new Color(1f, 0.92f, 0.78f);
        spot.intensity = 46f;
        spot.range = 16f;
        spot.spotAngle = 78f;
        spot.innerSpotAngle = 38f;
        spot.shadows = LightShadows.Soft;

        // 바닥 가까이에서 번지는 청록빛
        GameObject fill = new GameObject("TableGlowLight", typeof(Light));
        fill.transform.SetParent(root, false);
        fill.transform.position = new Vector3(0f, 1.6f, 5f);
        Light point = fill.GetComponent<Light>();
        point.type = LightType.Point;
        point.color = ACCENT;
        point.intensity = 3f;
        point.range = 9f;
        point.shadows = LightShadows.None;

        // 바닥에 비친 빛 : 부드러운 원 그림을 눕혀서 깐다
        const int S = 128;
        Texture2D glow = new Texture2D(S, S, TextureFormat.RGBA32, false);
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S, S) * 0.5f) / (S * 0.5f);
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
                glow.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        glow.Apply();
        SaveTexture("glow", glow, true, FilterMode.Bilinear, false, TextureWrapMode.Clamp, 1);
        Sprite glowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(DIR + "/glow.png");

        FloorGlow(root, "TableFloorGlow", glowSprite, new Vector3(0f, 0.02f, 4.4f), 15f, new Color(1f, 0.86f, 0.62f, 0.20f));
        FloorGlow(root, "Pad1FloorGlow", glowSprite, new Vector3(-2.5f, 0.021f, 2.5f), 5f, new Color(0.31f, 0.89f, 0.82f, 0.22f));
        FloorGlow(root, "Pad2FloorGlow", glowSprite, new Vector3(2.5f, 0.021f, 2.5f), 5f, new Color(0.31f, 0.89f, 0.82f, 0.22f));
    }

    private static void FloorGlow(Transform root, string name, Sprite sprite, Vector3 position, float size, Color color)
    {
        GameObject go = new GameObject(name, typeof(SpriteRenderer));
        go.transform.SetParent(root, false);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(size, size, 1f);
        SpriteRenderer renderer = go.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
    }

    //------------------------------------------------------------ 눈 : 플레이어를 따라다니는 넓은 상자에서 천천히 흩날리며 내린다
    private static void Snow(Transform root)
    {
        // 부드러운 동그라미 눈송이
        const int S = 32;
        Texture2D flake = new Texture2D(S, S, TextureFormat.RGBA32, false);
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S, S) * 0.5f) / (S * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                flake.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, a * 1.6f)));
            }
        }
        flake.Apply();
        Texture2D flakeTex = SaveTexture("snowflake", flake, false, FilterMode.Bilinear, true, TextureWrapMode.Clamp, 1);
        Material material = Mat(DIR + "/Snow.mat", "Sprites/Default", new Color(0.88f, 0.93f, 1f, 0.9f), 0f, 0f);
        material.mainTexture = flakeTex;

        GameObject go = new GameObject("Snow", typeof(ParticleSystem), typeof(FollowPosition));
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(0f, 18f, 0f);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);      // 아래로

        ParticleSystem ps = go.GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = 16f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.55f), Color.white);
        main.maxParticles = 9000;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 520f;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(56f, 56f, 0.1f);

        // 바람에 날려 좌우로 흔들리며 내린다
        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.45f, -0.15f);
        velocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.15f);
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.45f;
        noise.frequency = 0.25f;
        noise.scrollSpeed = 0.15f;
        noise.quality = ParticleSystemNoiseQuality.Medium;

        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = 0.05f;
    }

    //------------------------------------------------------------ 빛 번짐 등 후처리
    private static void PostProcess(Scene world, Transform root)
    {
        string path = DIR + "/WorldNightProfile.asset";
        AssetDatabase.DeleteAsset(path);
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);

        Bloom bloom = AddOverride<Bloom>(profile);
        bloom.threshold.Override(1.1f);
        bloom.intensity.Override(0.65f);
        bloom.scatter.Override(0.72f);
        Vignette vignette = AddOverride<Vignette>(profile);
        vignette.intensity.Override(0.26f);
        vignette.smoothness.Override(0.45f);
        ColorAdjustments color = AddOverride<ColorAdjustments>(profile);
        color.postExposure.Override(0f);
        color.contrast.Override(8f);
        color.saturation.Override(6f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        GameObject go = new GameObject("GlobalVolume", typeof(Volume));
        go.transform.SetParent(root, false);
        Volume volume = go.GetComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;

        foreach (GameObject rootObject in world.GetRootGameObjects())
        {
            foreach (Camera camera in rootObject.GetComponentsInChildren<Camera>(true))
            {
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.allowHDR = true;
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            }
        }
    }

    private static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
    {
        T component = profile.Add<T>(false);
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);
        return component;
    }

    //------------------------------------------------------------ 반사 : 하늘을 한 번 찍어 두고 매끈한 바닥에 비치게 한다
    private static void Reflection()
    {
        string path = DIR + "/WorldReflection.cubemap";
        try
        {
            GameObject temp = new GameObject("ReflectionCapture", typeof(Camera));
            temp.transform.position = new Vector3(0f, 1.5f, 0f);
            Camera camera = temp.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.cullingMask = 0;                     // 하늘만
            camera.allowHDR = false;
            Cubemap cube = new Cubemap(256, TextureFormat.RGBA32, true);
            bool ok = camera.RenderToCubemap(cube);
            Object.DestroyImmediate(temp);
            if (!ok)
            {
                Object.DestroyImmediate(cube);
                return;
            }
            cube.Apply(true);
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(cube, path);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
            RenderSettings.reflectionIntensity = 1f;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[CrossTetris] 반사용 하늘을 찍지 못했습니다: " + e.Message);
        }
    }

    //------------------------------------------------------------ 월드의 UI · 글자를 메인화면과 같은 글꼴로
    private static void RestyleUI(Scene world)
    {
        Font font = PixelArt.Font, bold = PixelArt.FontBold;
        if (font == null || bold == null)
        {
            return;
        }

        foreach (GameObject rootObject in world.GetRootGameObjects())
        {
            // 머리 위 이름표 · 발판 글자
            foreach (TextMesh mesh in rootObject.GetComponentsInChildren<TextMesh>(true))
            {
                if (mesh.GetComponent<NameTag>() == null && mesh.transform.root.name != "RoomArea")
                {
                    continue;
                }
                mesh.font = bold;
                mesh.fontSize = 60;
                mesh.GetComponent<MeshRenderer>().sharedMaterial = bold.material;
                EditorUtility.SetDirty(mesh);
            }

            // 월드에 세워 둔 안내판 글자 : 어두워진 판 위에서도 읽히게
            foreach (Canvas board in rootObject.GetComponentsInChildren<Canvas>(true))
            {
                if (board.renderMode != RenderMode.WorldSpace)
                {
                    continue;
                }
                foreach (Text text in board.GetComponentsInChildren<Text>(true))
                {
                    text.font = text.fontStyle == FontStyle.Bold ? bold : font;
                    text.fontStyle = FontStyle.Normal;
                    text.color = PixelArt.CREAM;
                    EditorUtility.SetDirty(text);
                }
            }

            ChatUI chat = rootObject.GetComponentInChildren<ChatUI>(true);
            if (chat == null)
            {
                continue;
            }
            Transform canvas = chat.transform;

            PixelFontFilter filter = canvas.GetComponent<PixelFontFilter>();
            if (filter == null)
            {
                filter = canvas.gameObject.AddComponent<PixelFontFilter>();
            }
            SerializedObject so = new SerializedObject(filter);
            SerializedProperty fonts = so.FindProperty("fonts");
            fonts.arraySize = 2;
            fonts.GetArrayElementAtIndex(0).objectReferenceValue = font;
            fonts.GetArrayElementAtIndex(1).objectReferenceValue = bold;
            so.ApplyModifiedPropertiesWithoutUndo();

            Transform panel = canvas.Find("ChatPanel");
            if (panel != null)
            {
                Image image = panel.GetComponent<Image>();
                image.sprite = PixelArt.S("panel");
                image.type = Image.Type.Sliced;
                image.color = new Color(1f, 1f, 1f, 0.82f);

                Text log = Label(panel.Find("ChatLog"), font, 24, PixelArt.CREAM);
                if (log != null)
                {
                    log.rectTransform.offsetMin = new Vector2(18f, 76f);
                    log.rectTransform.offsetMax = new Vector2(-18f, -14f);
                    log.lineSpacing = 1.15f;
                }
                Transform input = panel.Find("ChatInput");
                if (input != null)
                {
                    Image inputImage = input.GetComponent<Image>();
                    inputImage.sprite = PixelArt.S("well");
                    inputImage.type = Image.Type.Sliced;
                    inputImage.color = Color.white;
                    RectTransform inputRect = (RectTransform)input;
                    inputRect.offsetMin = new Vector2(12f, 12f);
                    inputRect.offsetMax = new Vector2(-12f, 64f);
                    InputField field = input.GetComponent<InputField>();
                    field.transition = Selectable.Transition.SpriteSwap;
                    field.spriteState = new SpriteState
                    {
                        highlightedSprite = PixelArt.S("well_h"),
                        pressedSprite = PixelArt.S("well_f"),
                        selectedSprite = PixelArt.S("well_f"),
                    };
                    field.customCaretColor = true;
                    field.caretColor = PixelArt.ACCENT;
                    field.caretWidth = 2;
                    field.selectionColor = new Color(0.31f, 0.89f, 0.82f, 0.35f);
                    Label(field.textComponent != null ? field.textComponent.transform : null, font, 24, PixelArt.CREAM);
                    Label(field.placeholder != null ? field.placeholder.transform : null, font, 24, new Color32(0x4A, 0x57, 0x74, 0xFF));
                }
            }

            Text title = Label(canvas.Find("RoomTitle"), bold, 36, PixelArt.CREAM);
            if (title != null)
            {
                foreach (Shadow effect in title.GetComponents<Shadow>())     // Outline 도 Shadow 의 한 종류
                {
                    Object.DestroyImmediate(effect);
                }
                Shadow shadow = title.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.02f, 0.03f, 0.05f, 0.85f);
                shadow.effectDistance = new Vector2(3f, -3f);
                title.rectTransform.anchoredPosition = new Vector2(0f, -28f);
            }

            // 상대 캐릭터 색
            WorldRoom room = canvas.GetComponent<WorldRoom>();
            if (room != null)
            {
                SerializedObject roomSo = new SerializedObject(room);
                SerializedProperty remote = roomSo.FindProperty("remoteColor");
                if (remote != null)
                {
                    remote.colorValue = new Color(1f, 0.48f, 0.36f);
                    roomSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }
    }

    private static Text Label(Transform target, Font font, int size, Color color)
    {
        if (target == null)
        {
            return null;
        }
        Text text = target.GetComponent<Text>();
        if (text == null)
        {
            return null;
        }
        text.font = font;
        text.fontStyle = FontStyle.Normal;
        text.fontSize = size;
        text.resizeTextForBestFit = false;
        text.color = color;
        EditorUtility.SetDirty(text);
        return text;
    }
}
