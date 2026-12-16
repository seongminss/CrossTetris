using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// 눈 오는 밤 World 의 소품 : 2등신 눈사람(산타모자 · 목도리) · 눈 쌓인 전나무 한 그루 · 가운데 모닥불 · 상자 위 눈.
// 전부 기본 도형과 코드로 만든 메시라 외부 모델이 필요 없다. WorldLook.Apply 가 부른다.
public static class WinterProps
{
    private const string DIR = "Assets/Art/World";
    private const string MESH_DIR = DIR + "/Meshes";
    private const string MAT_DIR = DIR + "/Winter";

    public static readonly Color PLAYER_SCARF = new Color32(0x4F, 0xE3, 0xD0, 0xFF);   // 나 : 청록
    public static readonly Color NPC_SCARF = new Color(0.25f, 0.72f, 0.36f);           // CPU 봇 : 초록

    public static readonly Vector3 CAMPFIRE_POSITION = new Vector3(0f, 0f, 5f);   // "상대를 기다리는 중..." 문구 바로 아래 (테이블 자리)
    public static readonly Vector3 TREE_POSITION = new Vector3(10f, 0f, 11f);

    //------------------------------------------------------------ 재질 · 메시
    private static Material Mat(string name, Color color, float smoothness, Color emission)
    {
        System.IO.Directory.CreateDirectory(MAT_DIR);
        string path = MAT_DIR + "/" + name + ".mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetColor("_BaseColor", color);
        material.color = color;
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", 0f);
        if (emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor("_EmissionColor", emission);
        }
        else
        {
            material.DisableKeyword("_EMISSION");
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Mesh SaveMesh(Mesh mesh, string name)
    {
        System.IO.Directory.CreateDirectory(MESH_DIR);
        string path = MESH_DIR + "/" + name + ".asset";
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null)
        {
            old.Clear();
            EditorUtility.CopySerialized(mesh, old);
            old.name = name;
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(old);
            return old;
        }
        mesh.name = name;
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // 원뿔 : 바닥 반지름 1, 높이 1, 바닥이 y = 0
    private static Mesh Cone(int segments)
    {
        List<Vector3> v = new List<Vector3>();
        List<Vector3> n = new List<Vector3>();
        List<int> t = new List<int>();
        for (int i = 0; i < segments; i++)
        {
            float a0 = i / (float)segments * Mathf.PI * 2f, a1 = (i + 1) / (float)segments * Mathf.PI * 2f, am = (a0 + a1) * 0.5f;
            Vector3 p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            int b = v.Count;
            v.Add(p0); v.Add(Vector3.up); v.Add(p1);
            // 옆면 법선 : 반지름 1 · 높이 1 이라 45도 기울어 있다
            n.Add(new Vector3(p0.x, 1f, p0.z));
            n.Add(new Vector3(Mathf.Cos(am), 1f, Mathf.Sin(am)));
            n.Add(new Vector3(p1.x, 1f, p1.z));
            t.Add(b); t.Add(b + 1); t.Add(b + 2);
            // 바닥
            b = v.Count;
            v.Add(Vector3.zero); v.Add(p0); v.Add(p1);
            n.Add(Vector3.down); n.Add(Vector3.down); n.Add(Vector3.down);
            t.Add(b); t.Add(b + 1); t.Add(b + 2);
        }
        for (int i = 0; i < n.Count; i++) n[i] = n[i].normalized;
        Mesh mesh = new Mesh();
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // 도넛 : 큰 반지름 1, 굵기 반지름 minor
    private static Mesh Torus(float minor, int major, int around)
    {
        List<Vector3> v = new List<Vector3>();
        List<Vector3> n = new List<Vector3>();
        List<int> t = new List<int>();
        for (int i = 0; i <= major; i++)
        {
            float a = i / (float)major * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (int j = 0; j <= around; j++)
            {
                float b = j / (float)around * Mathf.PI * 2f;
                Vector3 normal = dir * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                v.Add(dir + normal * minor);
                n.Add(normal);
            }
        }
        for (int i = 0; i < major; i++)
        {
            for (int j = 0; j < around; j++)
            {
                int a = i * (around + 1) + j, b = a + around + 1;
                t.Add(a); t.Add(a + 1); t.Add(b);
                t.Add(b); t.Add(a + 1); t.Add(b + 1);
            }
        }
        Mesh mesh = new Mesh();
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh primitiveSphere, primitiveCylinder, primitiveCube;

    private static Mesh Primitive(PrimitiveType type)
    {
        GameObject temp = GameObject.CreatePrimitive(type);
        Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(temp);
        return mesh;
    }

    private static GameObject Part(Transform parent, string name, Mesh mesh, Material material, Vector3 position, Vector3 euler, Vector3 scale, bool shadows = true)
    {
        GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go;
    }

    private static Mesh cone, torus;

    private static void PrepareMeshes()
    {
        primitiveSphere = Primitive(PrimitiveType.Sphere);
        primitiveCylinder = Primitive(PrimitiveType.Cylinder);
        primitiveCube = Primitive(PrimitiveType.Cube);
        cone = SaveMesh(Cone(28), "Cone");
        torus = SaveMesh(Torus(0.24f, 32, 12), "Torus");
    }

    //------------------------------------------------------------ 전체
    public static void Build(Scene world, Transform root)
    {
        PrepareMeshes();
        Campfire(root);
        Tree(root);
        SnowOnBoxes(world, root);
        DressSnowman(world, "Player", PLAYER_SCARF);
        DressSnowman(world, "NpcBot", NPC_SCARF);
    }

    private static GameObject FindRoot(Scene scene, string name)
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

    //------------------------------------------------------------ 눈사람
    // 몸통(콜라이더 · 컨트롤러)은 그대로 두고 보이는 모양만 눈사람으로 바꾼다
    private static void DressSnowman(Scene world, string name, Color scarfColor)
    {
        GameObject body = FindRoot(world, name);
        if (body == null)
        {
            return;
        }

        // 발바닥 높이 (몸통 중심 기준)
        float feet = -1f;
        CharacterController controller = body.GetComponent<CharacterController>();
        CapsuleCollider capsule = body.GetComponent<CapsuleCollider>();
        if (controller != null) feet = controller.center.y - controller.height * 0.5f;
        else if (capsule != null) feet = capsule.center.y - capsule.height * 0.5f;

        Renderer capsuleRenderer = body.GetComponent<MeshRenderer>();
        if (capsuleRenderer != null)
        {
            capsuleRenderer.enabled = false;
        }
        foreach (string old in new[] { "Front", "Snowman" })
        {
            Transform t = body.transform.Find(old);
            if (t != null)
            {
                Object.DestroyImmediate(t.gameObject);
            }
        }

        GameObject model = new GameObject("Snowman");
        model.transform.SetParent(body.transform, false);
        model.transform.localPosition = new Vector3(0f, feet, 0f);
        Renderer[] scarf = BuildSnowman(model.transform);

        SnowmanLook look = body.GetComponent<SnowmanLook>();
        if (look == null)
        {
            look = body.AddComponent<SnowmanLook>();
        }
        SerializedObject so = new SerializedObject(look);
        so.FindProperty("model").objectReferenceValue = model.transform;
        SerializedProperty list = so.FindProperty("scarf");
        list.arraySize = scarf.Length;
        for (int i = 0; i < scarf.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = scarf[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        // 목도리 색은 재질을 따로 두어 정한다 (원격 플레이어는 실행 중에 SetScarfColor 로 바꾼다)
        Material scarfMat = Mat("Scarf_" + name, scarfColor, 0.25f, Color.black);
        foreach (Renderer r in scarf) r.sharedMaterial = scarfMat;

        // 이름표가 모자에 가리지 않게 살짝 위로
        Transform tag = body.transform.Find("NameTag");
        if (tag != null)
        {
            Vector3 p = tag.localPosition;
            p.y = Mathf.Max(p.y, feet + 2.55f);
            tag.localPosition = p;
        }
    }

    // 발바닥이 y = 0. 몸통 지름 1, 머리 지름 0.8 (2등신) → 모자 끝까지 약 2.2
    private static Renderer[] BuildSnowman(Transform model)
    {
        Material snow = Mat("SnowmanSnow", new Color(0.93f, 0.96f, 1f), 0.12f, new Color(0.06f, 0.07f, 0.09f));
        Material coal = Mat("Coal", new Color(0.04f, 0.04f, 0.05f), 0.5f, Color.black);
        Material carrot = Mat("Carrot", new Color(1f, 0.45f, 0.1f), 0.3f, new Color(0.08f, 0.03f, 0f));
        Material red = Mat("SantaRed", new Color(0.78f, 0.06f, 0.09f), 0.25f, new Color(0.05f, 0f, 0f));
        Material fur = Mat("SantaFur", new Color(0.97f, 0.97f, 0.97f), 0.05f, new Color(0.06f, 0.06f, 0.07f));
        Material twig = Mat("Twig", new Color(0.30f, 0.19f, 0.11f), 0.2f, Color.black);
        Material cheek = Mat("Cheek", new Color(1f, 0.55f, 0.6f), 0.2f, Color.black);

        // 몸 · 머리
        Part(model, "Body", primitiveSphere, snow, new Vector3(0f, 0.47f, 0f), Vector3.zero, new Vector3(1f, 0.94f, 1f));
        Part(model, "Head", primitiveSphere, snow, new Vector3(0f, 1.27f, 0f), Vector3.zero, new Vector3(0.8f, 0.78f, 0.8f));

        // 얼굴 (앞 = +z)
        Part(model, "EyeL", primitiveSphere, coal, new Vector3(-0.14f, 1.36f, 0.34f), Vector3.zero, Vector3.one * 0.09f, false);
        Part(model, "EyeR", primitiveSphere, coal, new Vector3(0.14f, 1.36f, 0.34f), Vector3.zero, Vector3.one * 0.09f, false);
        Part(model, "Nose", cone, carrot, new Vector3(0f, 1.26f, 0.36f), new Vector3(90f, 0f, 0f), new Vector3(0.06f, 0.26f, 0.06f), false);
        Part(model, "CheekL", primitiveSphere, cheek, new Vector3(-0.24f, 1.22f, 0.29f), new Vector3(0f, -35f, 0f), new Vector3(0.1f, 0.06f, 0.03f), false);
        Part(model, "CheekR", primitiveSphere, cheek, new Vector3(0.24f, 1.22f, 0.29f), new Vector3(0f, 35f, 0f), new Vector3(0.1f, 0.06f, 0.03f), false);
        for (int i = 0; i < 5; i++)
        {
            float a = (i - 2) * 0.32f;
            Part(model, "Mouth" + i, primitiveSphere, coal, new Vector3(Mathf.Sin(a) * 0.17f, 1.15f + (1f - Mathf.Cos(a)) * 0.12f, 0.355f - Mathf.Abs(a) * 0.03f), Vector3.zero, Vector3.one * 0.045f, false);
        }

        // 단추
        Part(model, "Button1", primitiveSphere, coal, new Vector3(0f, 0.66f, 0.45f), Vector3.zero, Vector3.one * 0.075f, false);
        Part(model, "Button2", primitiveSphere, coal, new Vector3(0f, 0.47f, 0.5f), Vector3.zero, Vector3.one * 0.075f, false);
        Part(model, "Button3", primitiveSphere, coal, new Vector3(0f, 0.28f, 0.46f), Vector3.zero, Vector3.one * 0.075f, false);

        // 나뭇가지 팔
        Part(model, "ArmL", primitiveCylinder, twig, new Vector3(-0.68f, 0.78f, 0f), new Vector3(0f, 0f, 58f), new Vector3(0.045f, 0.3f, 0.045f));
        Part(model, "ArmR", primitiveCylinder, twig, new Vector3(0.68f, 0.78f, 0f), new Vector3(0f, 0f, -58f), new Vector3(0.045f, 0.3f, 0.045f));
        Part(model, "FingerL", primitiveCylinder, twig, new Vector3(-0.9f, 0.98f, 0f), new Vector3(0f, 0f, 15f), new Vector3(0.03f, 0.1f, 0.03f), false);
        Part(model, "FingerR", primitiveCylinder, twig, new Vector3(0.9f, 0.98f, 0f), new Vector3(0f, 0f, -15f), new Vector3(0.03f, 0.1f, 0.03f), false);

        // 목도리 : 목에 두른 고리 + 앞으로 늘어진 끝자락 두 개
        List<Renderer> scarf = new List<Renderer>();
        scarf.Add(Part(model, "Scarf", torus, red, new Vector3(0f, 0.92f, 0f), Vector3.zero, new Vector3(0.37f, 0.42f, 0.37f)).GetComponent<Renderer>());
        scarf.Add(Part(model, "ScarfTail1", primitiveCube, red, new Vector3(0.2f, 0.72f, 0.42f), new Vector3(-18f, 0f, 8f), new Vector3(0.15f, 0.34f, 0.05f)).GetComponent<Renderer>());
        scarf.Add(Part(model, "ScarfTail2", primitiveCube, red, new Vector3(0.32f, 0.76f, 0.36f), new Vector3(-14f, 20f, 18f), new Vector3(0.13f, 0.28f, 0.05f)).GetComponent<Renderer>());

        // 산타모자 : 살짝 뒤 · 옆으로 기울어진 원뿔 + 흰 털 테두리 + 방울
        GameObject hat = new GameObject("SantaHat");
        hat.transform.SetParent(model, false);
        hat.transform.localPosition = new Vector3(0f, 1.52f, -0.02f);
        hat.transform.localRotation = Quaternion.Euler(-14f, 0f, -16f);
        Part(hat.transform, "Cap", cone, red, new Vector3(0f, 0.02f, 0f), Vector3.zero, new Vector3(0.33f, 0.62f, 0.33f));
        Part(hat.transform, "Brim", torus, fur, Vector3.zero, Vector3.zero, new Vector3(0.34f, 0.4f, 0.34f));
        Part(hat.transform, "Pompom", primitiveSphere, fur, new Vector3(0f, 0.64f, 0f), Vector3.zero, Vector3.one * 0.17f);

        return scarf.ToArray();
    }

    //------------------------------------------------------------ 전나무 한 그루
    private static void Tree(Transform root)
    {
        Material bark = Mat("Bark", new Color(0.22f, 0.14f, 0.09f), 0.15f, Color.black);
        Material needle = Mat("Needle", new Color(0.07f, 0.2f, 0.15f), 0.1f, Color.black);
        Material snow = Mat("SnowPile", new Color(0.86f, 0.9f, 0.97f), 0.08f, new Color(0.03f, 0.035f, 0.05f));

        GameObject tree = new GameObject("PineTree");
        tree.transform.SetParent(root, false);
        tree.transform.position = TREE_POSITION;
        tree.transform.rotation = Quaternion.Euler(0f, 23f, 0f);
        Part(tree.transform, "Trunk", primitiveCylinder, bark, new Vector3(0f, 0.9f, 0f), Vector3.zero, new Vector3(0.55f, 0.9f, 0.55f));

        float[] radius = { 2.6f, 2.1f, 1.6f, 1.05f };
        float[] height = { 2.4f, 2.2f, 2.0f, 1.8f };
        float[] baseY = { 1.3f, 2.6f, 3.75f, 4.8f };
        for (int i = 0; i < radius.Length; i++)
        {
            Part(tree.transform, "Tier" + i, cone, needle, new Vector3(0f, baseY[i], 0f), new Vector3(0f, i * 17f, 0f), new Vector3(radius[i], height[i], radius[i]));
            // 층 윗부분을 덮은 눈 : 같은 원뿔을 조금 키워 위쪽만 보이게 얹는다
            float k = 0.28f;
            Part(tree.transform, "Snow" + i, cone, snow, new Vector3(0f, baseY[i] + height[i] * k - 0.05f, 0f), new Vector3(0f, i * 31f, 0f),
                new Vector3(radius[i] * (1f - k) * 1.12f, height[i] * (1f - k) * 1.06f, radius[i] * (1f - k) * 1.12f), false);
            // 층 가장자리에 얹힌 눈 : 납작한 띠를 여러 조각으로
            for (int j = 0; j < 10; j++)
            {
                float a = (j / 10f + i * 0.05f) * Mathf.PI * 2f;
                Vector3 p = new Vector3(Mathf.Cos(a) * radius[i] * 0.72f, baseY[i] + height[i] * 0.3f, Mathf.Sin(a) * radius[i] * 0.72f);
                Part(tree.transform, "Lump" + i + "_" + j, primitiveSphere, snow, p, new Vector3(0f, -a * Mathf.Rad2Deg, 0f),
                    new Vector3(0.45f, 0.14f, radius[i] * 0.5f), false);
            }
        }
        Part(tree.transform, "SnowMound", primitiveSphere, snow, new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(3.2f, 0.45f, 3.2f), false);

        CapsuleCollider collider = tree.AddComponent<CapsuleCollider>();
        collider.center = new Vector3(0f, 1.5f, 0f);
        collider.radius = 0.6f;
        collider.height = 3f;
    }

    //------------------------------------------------------------ 모닥불
    private static void Campfire(Transform root)
    {
        Material stone = Mat("Stone", new Color(0.32f, 0.34f, 0.38f), 0.25f, Color.black);
        Material log = Mat("Log", new Color(0.28f, 0.17f, 0.1f), 0.15f, Color.black);
        Material ember = Mat("Ember", new Color(0.12f, 0.05f, 0.03f), 0.2f, new Color(2.4f, 0.7f, 0.15f));
        Material snow = Mat("SnowPile", new Color(0.86f, 0.9f, 0.97f), 0.08f, new Color(0.03f, 0.035f, 0.05f));

        GameObject fire = new GameObject("Campfire");
        fire.transform.SetParent(root, false);
        fire.transform.position = CAMPFIRE_POSITION;

        // 돌 테두리 (위에 눈이 살짝)
        for (int i = 0; i < 10; i++)
        {
            float a = i / 10f * Mathf.PI * 2f;
            Vector3 p = new Vector3(Mathf.Cos(a) * 0.72f, 0.08f, Mathf.Sin(a) * 0.72f);
            float s = 0.26f + (i * 7 % 5) * 0.025f;
            Part(fire.transform, "Stone" + i, primitiveSphere, stone, p, new Vector3(0f, i * 40f, 0f), new Vector3(s * 1.2f, s * 0.75f, s));
            Part(fire.transform, "StoneSnow" + i, primitiveSphere, snow, p + new Vector3(0f, s * 0.28f, 0f), Vector3.zero, new Vector3(s * 0.85f, s * 0.25f, s * 0.7f), false);
        }
        // 숯불 바닥
        Part(fire.transform, "Embers", primitiveSphere, ember, new Vector3(0f, 0.02f, 0f), Vector3.zero, new Vector3(0.9f, 0.08f, 0.9f), false);
        // 장작 : 가운데로 기댄 원뿔 모양
        for (int i = 0; i < 5; i++)
        {
            float a = i / 5f * 360f + 10f;
            Quaternion yaw = Quaternion.Euler(0f, a, 0f);
            GameObject pivot = new GameObject("LogPivot" + i);
            pivot.transform.SetParent(fire.transform, false);
            pivot.transform.localRotation = yaw;
            Part(pivot.transform, "Log", primitiveCylinder, log, new Vector3(0f, 0.3f, 0.22f), new Vector3(-32f, 0f, 0f), new Vector3(0.11f, 0.34f, 0.11f));
        }

        // 불꽃 · 불티
        Texture2D glow = AssetDatabase.LoadAssetAtPath<Texture2D>(DIR + "/glow.png");
        Material flameMat = Additive("Flame", glow);
        Flames(fire.transform, flameMat);
        Sparks(fire.transform, flameMat);

        // 불빛 (Campfire 가 일렁이게 한다)
        GameObject lightObject = new GameObject("FireLight", typeof(Light));
        lightObject.transform.SetParent(fire.transform, false);
        lightObject.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        Light light = lightObject.GetComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.24f);
        light.intensity = 7f;
        light.range = 11f;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.8f;

        Campfire flicker = fire.AddComponent<Campfire>();
        SerializedObject so = new SerializedObject(flicker);
        so.FindProperty("fireLight").objectReferenceValue = light;
        so.FindProperty("baseIntensity").floatValue = 7f;
        so.ApplyModifiedPropertiesWithoutUndo();

        CapsuleCollider collider = fire.AddComponent<CapsuleCollider>();
        collider.center = new Vector3(0f, 0.5f, 0f);
        collider.radius = 0.85f;
        collider.height = 1f;
    }

    private static Material Additive(string name, Texture texture)
    {
        System.IO.Directory.CreateDirectory(MAT_DIR);
        string path = MAT_DIR + "/" + name + ".mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", texture);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 2f);                  // 더하기
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.One);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        material.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void Flames(Transform parent, Material material)
    {
        GameObject go = new GameObject("Flames", typeof(ParticleSystem));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0.12f, 0f);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        ParticleSystem ps = go.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 200;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 60f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.22f;
        var color = ps.colorOverLifetime;
        color.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.92f, 0.55f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.12f), 0.35f), new GradientColorKey(new Color(0.8f, 0.12f, 0.04f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.12f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
        color.color = g;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.15f)));
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 1.6f;
        noise.scrollSpeed = 1.2f;
        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static void Sparks(Transform parent, Material material)
    {
        GameObject go = new GameObject("Sparks", typeof(ParticleSystem));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        ParticleSystem ps = go.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.07f);
        main.startColor = new Color(1f, 0.62f, 0.2f);
        main.maxParticles = 120;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 14f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 18f;
        shape.radius = 0.2f;
        var color = ps.colorOverLifetime;
        color.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        color.color = g;
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.9f;
        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    //------------------------------------------------------------ 상자 위에 쌓인 눈
    private static void SnowOnBoxes(Scene world, Transform root)
    {
        GameObject landmarks = FindRoot(world, "Landmarks");
        if (landmarks == null)
        {
            return;
        }
        Material snow = Mat("SnowPile", new Color(0.86f, 0.9f, 0.97f), 0.08f, new Color(0.03f, 0.035f, 0.05f));
        GameObject caps = new GameObject("BoxSnow");
        caps.transform.SetParent(root, false);
        foreach (Transform box in landmarks.transform)
        {
            Renderer r = box.GetComponent<Renderer>();
            if (r == null)
            {
                continue;
            }
            Bounds b = r.bounds;
            Part(caps.transform, "Snow_" + box.name, primitiveCube, snow, new Vector3(b.center.x, b.max.y + 0.06f, b.center.z), box.eulerAngles,
                new Vector3(b.size.x + 0.08f, 0.14f, b.size.z + 0.08f), false);
            Part(caps.transform, "SnowTop_" + box.name, primitiveSphere, snow, new Vector3(b.center.x, b.max.y + 0.12f, b.center.z), box.eulerAngles,
                new Vector3(b.size.x * 0.9f, 0.16f, b.size.z * 0.9f), false);
        }
    }
}
