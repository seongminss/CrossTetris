using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class CrossTetrisSceneBuilder
{
    private const string LOGIN_SCENE = "Assets/Scenes/Login.unity";
    private const string WORLD_SCENE = "Assets/Scenes/World.unity";
    private const string ROOM_AREA = "RoomArea";
    private const string GAME_SCENE_OLD = "Assets/Scenes/Game.unity";
    private const string ROOM_LOBBY = "RoomLobby";
    private const string OLD_LOBBY_SCENE = "Assets/Scenes/Lobby.unity";
    private const string MATERIAL_FOLDER = "Assets/Materials";

    private static readonly Color PANEL_COLOR = new Color(0.15f, 0.17f, 0.24f, 1f);
    private static readonly Color BORDER_BLUE = new Color32(0x3D, 0x8B, 0xFF, 0xFF);
    private const float BORDER_WIDTH = 3f;
    private static DefaultControls.Resources uiResources;
    private static Font builtinFont;

    static CrossTetrisSceneBuilder()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }
            if (!File.Exists(LOGIN_SCENE) || !File.Exists(WORLD_SCENE))
            {
                BuildScenes(true);
            }
        };
    }

    [MenuItem("CrossTetris/World 씬에 발판 · 테이블 다시 붙이기")]
    public static void AddRoomToWorldMenu()
    {
        AddRoomToWorld();
    }

    [MenuItem("CrossTetris/로그인 씬에 방 목록 UI 다시 붙이기")]
    public static void AddRoomLobbyToLoginMenu()
    {
        AddRoomLobbyToLogin();
    }

    [MenuItem("CrossTetris/로그인 씬만 다시 만들기")]
    public static void RebuildLoginMenu()
    {
        RebuildLogin(true);
    }

    private static void RebuildLogin(bool fromMenu)
    {
        if (EditorApplication.isPlaying)
        {
            return;
        }
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene opened = SceneManager.GetSceneAt(i);
            if (opened.path == LOGIN_SCENE)
            {
                if (opened.isDirty || SceneManager.sceneCount == 1)
                {
                    Debug.LogWarning("[CrossTetris] Login 씬이 열려 있어서 다시 만들지 않았습니다. World 씬을 연 뒤 메뉴 CrossTetris > 로그인 씬만 다시 만들기 를 누르세요.");
                    return;
                }
                EditorSceneManager.CloseScene(opened, true);
                break;
            }
        }
        EnsureResources();
        BuildScene(LOGIN_SCENE, BuildLogin);
        Debug.Log("[CrossTetris] Login 씬을 새 디자인(회원가입 · 팝업)으로 다시 만들었습니다." + (fromMenu ? "" : " (자동)"));
    }

    [MenuItem("CrossTetris/씬 전부 다시 만들기 (Login, World)")]
    public static void RebuildAll()
    {
        BuildScenes(false);
    }

    private static void EnsureResources()
    {
        uiResources = new DefaultControls.Resources
        {
            standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
            background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
            inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
        };
        builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private static void BuildScenes(bool onlyMissing)
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[CrossTetris] 플레이 중에는 씬을 만들 수 없습니다.");
            return;
        }

        EnsureResources();

        Directory.CreateDirectory("Assets/Scenes");
        List<string> built = new List<string>();
        if (!onlyMissing || !File.Exists(LOGIN_SCENE))
        {
            BuildScene(LOGIN_SCENE, BuildLogin);
            built.Add("Login");
        }
        if (!onlyMissing || !File.Exists(WORLD_SCENE))
        {
            BuildScene(WORLD_SCENE, BuildWorld);
            built.Add("World");
        }

        List<EditorBuildSettingsScene> buildScenes = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(LOGIN_SCENE, true),
            new EditorBuildSettingsScene(WORLD_SCENE, true),
        };
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (s.path != LOGIN_SCENE && s.path != WORLD_SCENE && s.path != GAME_SCENE_OLD && s.path != OLD_LOBBY_SCENE)
            {
                buildScenes.Add(s);
            }
        }
        EditorBuildSettings.scenes = buildScenes.ToArray();
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();

        Scene active = SceneManager.GetActiveScene();
        if (!active.isDirty && active.path != LOGIN_SCENE)
        {
            EditorSceneManager.OpenScene(LOGIN_SCENE);
        }

        Debug.Log("[CrossTetris] 씬을 만들었습니다: " + string.Join(", ", built) + ". Login 씬에서 Play 를 누르세요.");
    }

    private static void BuildScene(string path, System.Action<Camera> buildContent)
    {
        Scene previous = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        GameObject cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        Camera camera = cameraObject.AddComponent<Camera>();

        GameObject eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<InputSystemUIInputModule>();

        buildContent(camera);

        EditorSceneManager.SaveScene(scene, path);
        if (previous.IsValid())
        {
            SceneManager.SetActiveScene(previous);
        }
        EditorSceneManager.CloseScene(scene, true);
    }

    private static GameObject FindInScene(Scene scene, string path)
    {
        string[] parts = path.Split('/');
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != parts[0])
            {
                continue;
            }
            Transform found = parts.Length > 1 ? root.transform.Find(string.Join("/", parts, 1, parts.Length - 1)) : root.transform;
            if (found != null)
            {
                return found.gameObject;
            }
        }
        return null;
    }

    //------------------------------------------------------------------ Login : 방 목록 · 방 만들기
    private static void AddRoomLobbyToLogin()
    {
        if (EditorApplication.isPlaying || !File.Exists(LOGIN_SCENE))
        {
            return;
        }

        Scene login = SceneManager.GetSceneByPath(LOGIN_SCENE);
        bool openedHere = !login.isLoaded;
        if (openedHere)
        {
            login = EditorSceneManager.OpenScene(LOGIN_SCENE, OpenSceneMode.Additive);
        }

        GameObject canvasObject = FindInScene(login, "Canvas");
        LoginUI loginUI = canvasObject != null ? canvasObject.GetComponent<LoginUI>() : null;
        PopupUI popup = canvasObject != null ? canvasObject.GetComponent<PopupUI>() : null;
        if (loginUI == null || popup == null)
        {
            Debug.LogWarning("[CrossTetris] Login 씬의 Canvas 에서 LoginUI / PopupUI 를 찾지 못했습니다.");
            if (openedHere)
            {
                EditorSceneManager.CloseScene(login, true);
            }
            return;
        }

        EnsureResources();
        Transform old = canvasObject.transform.Find(ROOM_LOBBY);
        if (old != null)
        {
            Object.DestroyImmediate(old.gameObject);
        }
        GameObject lobby = BuildRoomLobby(canvasObject.transform, popup);
        Transform messagePopup = canvasObject.transform.Find("MessagePopup");
        if (messagePopup != null)
        {
            lobby.transform.SetSiblingIndex(messagePopup.GetSiblingIndex());
        }
        SetRefs(loginUI, ("roomLobby", lobby));

        EditorSceneManager.MarkSceneDirty(login);
        if (openedHere)
        {
            EditorSceneManager.SaveScene(login);
            EditorSceneManager.CloseScene(login, true);
            Debug.Log("[CrossTetris] Login 씬에 방 목록 UI 를 붙여 저장했습니다.");
        }
        else
        {
            Debug.Log("[CrossTetris] Login 씬에 방 목록 UI 를 붙였습니다. Ctrl+S 로 Login 씬을 저장하세요.");
        }
    }

    private static GameObject BuildRoomLobby(Transform canvas, PopupUI popup)
    {
        GameObject lobby = new GameObject(ROOM_LOBBY, typeof(RectTransform));
        lobby.transform.SetParent(canvas, false);
        RectTransform lobbyRect = lobby.GetComponent<RectTransform>();
        lobbyRect.anchorMin = Vector2.zero;
        lobbyRect.anchorMax = Vector2.one;
        lobbyRect.offsetMin = lobbyRect.offsetMax = Vector2.zero;

        RectTransform list = CreateBorderedPanel(lobby.transform, "RoomList", new Vector2(1100, 940));
        CreateLabel(list, "Title", "대기실", 40, new Vector2(-360, 420), new Vector2(300, 60), FontStyle.Bold, TextAnchor.MiddleLeft);
        (GameObject scrollObject, RectTransform contentRect) = CreateScrollList(list, "Scroll", new Vector2(0, 190), new Vector2(1040, 400), 6);

        GameObject row = new GameObject("RowTemplate", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        row.transform.SetParent(contentRect, false);
        row.GetComponent<RectTransform>().sizeDelta = new Vector2(0, 64);
        row.GetComponent<LayoutElement>().preferredHeight = 64;
        Image rowImage = row.GetComponent<Image>();
        rowImage.color = new Color(1f, 1f, 1f, 0.06f);
        Button rowButton = row.GetComponent<Button>();
        rowButton.targetGraphic = rowImage;
        Navigation noNavigation = new Navigation { mode = Navigation.Mode.None };
        rowButton.navigation = noNavigation;
        Text rowLabel = CreateLabel(row.transform, "Label", "방 제목", 24, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.MiddleLeft);
        RectTransform rowLabelRect = rowLabel.rectTransform;
        rowLabelRect.anchorMin = Vector2.zero;
        rowLabelRect.anchorMax = Vector2.one;
        rowLabelRect.offsetMin = new Vector2(18, 0);
        rowLabelRect.offsetMax = new Vector2(-220, 0);
        rowLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        rowLabel.supportRichText = true;
        rowLabel.raycastTarget = false;
        Text rowState = CreateLabel(row.transform, "State", "1/2   대기", 24, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.MiddleRight);
        RectTransform rowStateRect = rowState.rectTransform;
        rowStateRect.anchorMin = new Vector2(1, 0);
        rowStateRect.anchorMax = new Vector2(1, 1);
        rowStateRect.pivot = new Vector2(1, 0.5f);
        rowStateRect.sizeDelta = new Vector2(200, 0);
        rowStateRect.anchoredPosition = new Vector2(-18, 0);
        rowState.supportRichText = true;
        rowState.raycastTarget = false;

        Text empty = CreateLabel(scrollObject.transform, "EmptyText", "열린 방이 없습니다. '방 생성' 으로 방을 만들어 보세요.", 24, Vector2.zero, new Vector2(800, 60), FontStyle.Normal, TextAnchor.MiddleCenter);
        empty.color = new Color(0.7f, 0.74f, 0.82f);
        empty.raycastTarget = false;

        CreateLabel(list, "UserListTitle", "접속 중인 유저", 28, new Vector2(-330, -45), new Vector2(380, 50), FontStyle.Bold, TextAnchor.MiddleLeft);
        (GameObject userScroll, RectTransform userContent) = CreateScrollList(list, "UserScroll", new Vector2(-170, -260), new Vector2(700, 360), 0);
        RectTransform userViewport = (RectTransform)userContent.parent;
        userViewport.offsetMax = new Vector2(-34, -8 - USER_ROW_HEIGHT + 1);
        GameObject userHeader = CreateTableRow(userScroll.transform, "UserHeader", "", "닉네임", "전적", true);
        RectTransform headerRect = userHeader.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0, 1);
        headerRect.anchorMax = new Vector2(1, 1);
        headerRect.pivot = new Vector2(0.5f, 1);
        headerRect.offsetMin = new Vector2(8, -8 - USER_ROW_HEIGHT);
        headerRect.offsetMax = new Vector2(-34, -8);
        GameObject userRow = CreateTableRow(userContent, "UserRowTemplate", "1", "닉네임[대기실]", "0승0패 승률 00.00%", false);

        Button openCreate = CreateButton(list, "CreateButton", "방 생성", new Vector2(290, -405), new Vector2(150, 60), 26);
        Button enter = CreateButton(list, "EnterButton", "방 입장", new Vector2(455, -405), new Vector2(150, 60), 26);

        RectTransform create = CreateBorderedPanel(lobby.transform, "RoomCreate", new Vector2(640, 300));
        CreateLabel(create, "Title", "방 만들기", 36, new Vector2(0, 100), new Vector2(600, 56), FontStyle.Bold, TextAnchor.MiddleCenter);
        CreateLabel(create, "TitleLabel", "방 제목", 24, new Vector2(-230, 10), new Vector2(120, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField titleInput = CreateInput(create, "TitleInput", "방 제목은 1~20자 이내로 입력해주세요", new Vector2(60, 10), new Vector2(440, 56), false);
        Button submit = CreateButton(create, "SubmitButton", "만들기", new Vector2(-110, -95), new Vector2(200, 60), 26);
        Button cancel = CreateButton(create, "CancelButton", "취소", new Vector2(110, -95), new Vector2(200, 60), 26);
        create.parent.gameObject.SetActive(false);

        RoomLobbyUI lobbyUI = lobby.AddComponent<RoomLobbyUI>();
        SetRefs(lobbyUI,
            ("listContent", contentRect), ("rowTemplate", row), ("emptyText", empty),
            ("openCreateButton", openCreate), ("enterButton", enter),
            ("userListContent", userContent), ("userRowTemplate", userRow),
            ("createPanel", create.parent.gameObject), ("titleInput", titleInput),
            ("createButton", submit), ("cancelCreateButton", cancel), ("popup", popup));

        lobby.SetActive(false);
        return lobby;
    }

    private const float USER_ROW_HEIGHT = 44f;
    private static readonly Color TABLE_CELL = new Color(0.12f, 0.14f, 0.2f, 1f);
    private static readonly Color TABLE_HEADER_CELL = new Color(0.2f, 0.23f, 0.32f, 1f);

    private static GameObject CreateTableRow(Transform parent, string name, string no, string nickname, string record, bool header)
    {
        GameObject row = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<RectTransform>().sizeDelta = new Vector2(0, USER_ROW_HEIGHT);
        row.GetComponent<LayoutElement>().preferredHeight = USER_ROW_HEIGHT;
        Image line = row.GetComponent<Image>();
        line.color = BORDER_BLUE;
        line.raycastTarget = false;
        HorizontalLayoutGroup layout = row.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(1, 1, 1, 1);
        layout.spacing = 1;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        CreateTableCell(row.transform, "No", no, 60, 0, TextAnchor.MiddleCenter, header);
        CreateTableCell(row.transform, "Nickname", nickname, 0, 1, TextAnchor.MiddleLeft, header);
        CreateTableCell(row.transform, "Record", record, 250, 0, TextAnchor.MiddleCenter, header);
        return row;
    }

    private static void CreateTableCell(Transform row, string name, string text, float width, float flexible, TextAnchor alignment, bool header)
    {
        GameObject cell = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        cell.transform.SetParent(row, false);
        Image image = cell.GetComponent<Image>();
        image.color = header ? TABLE_HEADER_CELL : TABLE_CELL;
        image.raycastTarget = false;
        LayoutElement element = cell.GetComponent<LayoutElement>();
        element.preferredWidth = width;
        element.flexibleWidth = flexible;

        Text label = CreateLabel(cell.transform, "Label", text, 22, Vector2.zero, Vector2.zero, header ? FontStyle.Bold : FontStyle.Normal, alignment);
        RectTransform rect = label.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(alignment == TextAnchor.MiddleLeft ? 14 : 4, 0);
        rect.offsetMax = new Vector2(-4, 0);
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.supportRichText = true;
        label.raycastTarget = false;
    }

    private static (GameObject, RectTransform) CreateScrollList(Transform parent, string name, Vector2 position, Vector2 size, float spacing)
    {
        GameObject scrollObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scrollObject.transform.SetParent(parent, false);
        SetRect(scrollObject, position, size);
        scrollObject.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);

        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewport.transform.SetParent(scrollObject.transform, false);
        RectTransform viewportRect = viewport.GetComponent<RectTransform>();
        viewportRect.anchorMin = Vector2.zero;
        viewportRect.anchorMax = Vector2.one;
        viewportRect.offsetMin = new Vector2(8, 8);
        viewportRect.offsetMax = new Vector2(-34, -8);
        viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);

        GameObject content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(0.5f, 1);
        contentRect.offsetMin = contentRect.offsetMax = Vector2.zero;
        VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        GameObject scrollbarObject = DefaultControls.CreateScrollbar(uiResources);
        scrollbarObject.name = "Scrollbar";
        scrollbarObject.transform.SetParent(scrollObject.transform, false);
        RectTransform scrollbarRect = scrollbarObject.GetComponent<RectTransform>();
        scrollbarRect.anchorMin = new Vector2(1, 0);
        scrollbarRect.anchorMax = new Vector2(1, 1);
        scrollbarRect.pivot = new Vector2(1, 0.5f);
        scrollbarRect.sizeDelta = new Vector2(22, -16);
        scrollbarRect.anchoredPosition = new Vector2(-6, 0);
        Scrollbar scrollbar = scrollbarObject.GetComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;

        ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
        scroll.viewport = viewportRect;
        scroll.content = contentRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40;
        scroll.verticalScrollbar = scrollbar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        return (scrollObject, contentRect);
    }

    //------------------------------------------------------------------ World : 발판 · 테이블 (방)
    private static void AddRoomToWorld()
    {
        if (EditorApplication.isPlaying || !File.Exists(WORLD_SCENE))
        {
            return;
        }

        Scene world = SceneManager.GetSceneByPath(WORLD_SCENE);
        bool openedHere = !world.isLoaded;
        if (openedHere)
        {
            world = EditorSceneManager.OpenScene(WORLD_SCENE, OpenSceneMode.Additive);
        }

        GameObject canvasObject = FindInScene(world, "Canvas");
        GameObject player = FindInScene(world, "Player");
        if (canvasObject == null || player == null)
        {
            Debug.LogWarning("[CrossTetris] World 씬에서 Canvas 또는 Player 를 찾지 못했습니다.");
            if (openedHere)
            {
                EditorSceneManager.CloseScene(world, true);
            }
            return;
        }

        EnsureResources();
        foreach (string path in new[] { ROOM_AREA, "Canvas/LeaveButton", "Canvas/LogoutButton", "Canvas/RoomTitle" })
        {
            GameObject old = FindInScene(world, path);
            if (old != null)
            {
                Object.DestroyImmediate(old);
            }
        }
        WorldRoom oldRoom = canvasObject.GetComponent<WorldRoom>();
        if (oldRoom != null)
        {
            Object.DestroyImmediate(oldRoom);
        }

        Scene previous = SceneManager.GetActiveScene();
        SceneManager.SetActiveScene(world);
        BuildWorldRoom(canvasObject.transform, player.transform);
        if (previous.IsValid())
        {
            SceneManager.SetActiveScene(previous);
        }

        EditorSceneManager.MarkSceneDirty(world);
        if (openedHere)
        {
            EditorSceneManager.SaveScene(world);
            EditorSceneManager.CloseScene(world, true);
            Debug.Log("[CrossTetris] World 씬에 발판 · 테이블을 붙여 저장했습니다.");
        }
        else
        {
            Debug.Log("[CrossTetris] World 씬에 발판 · 테이블을 붙였습니다. Ctrl+S 로 World 씬을 저장하세요.");
        }
    }

    private static void BuildWorldRoom(Transform canvas, Transform player)
    {
        Material tableMat = GetOrCreateMaterial("Table", new Color(0.45f, 0.32f, 0.22f));
        Material padMat = GetOrCreateMaterial("Pad", new Color(0.35f, 0.37f, 0.42f));

        GameObject area = new GameObject(ROOM_AREA);

        GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        table.name = "Table";
        table.transform.SetParent(area.transform, false);
        table.transform.position = new Vector3(0f, 0.5f, 5f);
        table.transform.localScale = new Vector3(2.4f, 0.5f, 2.4f);
        table.GetComponent<MeshRenderer>().sharedMaterial = tableMat;

        TextMesh tableText = CreateTextMesh(area.transform, "TableText", new Vector3(0f, 2.4f, 5f), 0.08f, "상대를 기다리는 중...");

        Collider[] pads = new Collider[2];
        TextMesh[] labels = new TextMesh[2];
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? -2.5f : 2.5f;
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad" + (i + 1);
            pad.transform.SetParent(area.transform, false);
            pad.transform.position = new Vector3(x, 0.05f, 2.5f);
            pad.transform.localScale = new Vector3(1.8f, 0.1f, 1.8f);
            pad.GetComponent<MeshRenderer>().sharedMaterial = padMat;
            pads[i] = pad.GetComponent<Collider>();
            labels[i] = CreateTextMesh(area.transform, "Pad" + (i + 1) + "Label", new Vector3(x, 3.6f, 2.5f), 0.04f, "빈 자리");
        }

        Text title = CreateLabel(canvas, "RoomTitle", "방 제목", 34, Vector2.zero, new Vector2(900f, 60f), FontStyle.Bold, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -20f);
        title.raycastTarget = false;
        Outline outline = title.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.6f);

        WorldRoom room = canvas.gameObject.AddComponent<WorldRoom>();
        SerializedObject so = new SerializedObject(room);
        so.FindProperty("player").objectReferenceValue = player;
        SerializedProperty padProp = so.FindProperty("pads");
        SerializedProperty labelProp = so.FindProperty("padLabels");
        padProp.arraySize = 2;
        labelProp.arraySize = 2;
        for (int i = 0; i < 2; i++)
        {
            padProp.GetArrayElementAtIndex(i).objectReferenceValue = pads[i];
            labelProp.GetArrayElementAtIndex(i).objectReferenceValue = labels[i];
        }
        so.FindProperty("tableText").objectReferenceValue = tableText;
        so.FindProperty("roomTitleText").objectReferenceValue = title;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static TextMesh CreateTextMesh(Transform parent, string name, Vector3 position, float size, string text)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        TextMesh mesh = go.AddComponent<TextMesh>();
        mesh.font = builtinFont;
        mesh.fontSize = 64;
        mesh.characterSize = size;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = Color.white;
        mesh.text = text;
        go.GetComponent<MeshRenderer>().sharedMaterial = builtinFont.material;
        return mesh;
    }

    //------------------------------------------------------------------ Login
    private static void BuildLogin(Camera camera)
    {
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.09f, 0.13f);
        camera.orthographic = true;

        GameObject canvasObject = CreateCanvas();
        Transform root = canvasObject.transform;

        RectTransform login = CreateBorderedPanel(root, "Login", new Vector2(640, 600));
        CreateLabel(login, "Title", "CrossTetris", 56, new Vector2(0, 230), new Vector2(600, 80), FontStyle.Bold, TextAnchor.MiddleCenter);
        CreateLabel(login, "IPLabel", "서버 IP", 24, new Vector2(-200, 130), new Vector2(160, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField ip = CreateInput(login, "IPInput", "127.0.0.1", new Vector2(70, 130), new Vector2(380, 56), false);
        CreateLabel(login, "IDLabel", "아이디", 24, new Vector2(-200, 50), new Vector2(160, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField id = CreateInput(login, "IDInput", "아이디 입력", new Vector2(70, 50), new Vector2(380, 56), false);
        CreateLabel(login, "PWLabel", "비밀번호", 24, new Vector2(-200, -30), new Vector2(160, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField pw = CreateInput(login, "PWInput", "비밀번호 입력", new Vector2(70, -30), new Vector2(380, 56), true);
        Button loginButton = CreateButton(login, "LoginButton", "로그인", new Vector2(0, -125), new Vector2(360, 64), 28);
        Button openRegister = CreateButton(login, "RegisterButton", "회원가입", new Vector2(0, -205), new Vector2(360, 64), 28);

        RectTransform register = CreateBorderedPanel(root, "Register", new Vector2(800, 680));
        CreateLabel(register, "Title", "회원가입", 48, new Vector2(0, 270), new Vector2(760, 70), FontStyle.Bold, TextAnchor.MiddleCenter);
        CreateLabel(register, "IDLabel", "아이디", 24, new Vector2(-280, 170), new Vector2(180, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField regId = CreateRegisterInput(register, "IDInput", "아이디는 영문, 숫자 4~16자 이내로 입력해주세요", 170, false);
        CreateLabel(register, "PWLabel", "비밀번호", 24, new Vector2(-280, 90), new Vector2(180, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField regPw = CreateRegisterInput(register, "PWInput", "비밀번호는 공백없이 4~16자 이내로 입력해주세요", 90, true);
        CreateLabel(register, "PWConfirmLabel", "비밀번호 확인", 24, new Vector2(-280, 10), new Vector2(180, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField regPwConfirm = CreateRegisterInput(register, "PWConfirmInput", "비밀번호를 확인해주세요", 10, true);
        CreateLabel(register, "NicknameLabel", "닉네임", 24, new Vector2(-280, -70), new Vector2(180, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        InputField regNickname = CreateRegisterInput(register, "NicknameInput", "닉네임은 한글, 영문, 숫자 1~12자 이내로 입력해주세요", -70, false);
        Button registerButton = CreateButton(register, "SubmitButton", "가입하기", new Vector2(0, -170), new Vector2(360, 64), 28);
        Button cancelButton = CreateButton(register, "CancelButton", "취소", new Vector2(0, -250), new Vector2(360, 64), 28);
        register.parent.gameObject.SetActive(false);

        GameObject lobby = BuildRoomLobby(root, null);
        PopupUI popup = CreatePopup(root);
        SetRefs(lobby.GetComponent<RoomLobbyUI>(), ("popup", popup));

        LoginUI loginUI = canvasObject.AddComponent<LoginUI>();
        SetRefs(loginUI,
            ("loginPanel", login.parent.gameObject), ("ipInput", ip), ("idInput", id), ("pwInput", pw),
            ("loginButton", loginButton), ("openRegisterButton", openRegister),
            ("registerPanel", register.parent.gameObject), ("regIdInput", regId), ("regPwInput", regPw),
            ("regPwConfirmInput", regPwConfirm), ("regNicknameInput", regNickname),
            ("registerButton", registerButton), ("cancelRegisterButton", cancelButton),
            ("popup", popup), ("roomLobby", lobby));
    }

    private static InputField CreateRegisterInput(Transform parent, string name, string placeholder, float y, bool password)
    {
        InputField input = CreateInput(parent, name, placeholder, new Vector2(90, y), new Vector2(560, 56), password);
        Text placeholderText = (Text)input.placeholder;
        placeholderText.fontSize = 20;
        placeholderText.resizeTextForBestFit = true;
        placeholderText.resizeTextMinSize = 12;
        placeholderText.resizeTextMaxSize = 20;
        placeholderText.alignment = TextAnchor.MiddleLeft;
        return input;
    }

    private static PopupUI CreatePopup(Transform root)
    {
        GameObject overlay = new GameObject("MessagePopup", typeof(RectTransform), typeof(Image));
        overlay.transform.SetParent(root, false);
        RectTransform overlayRect = overlay.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = overlayRect.offsetMax = Vector2.zero;
        overlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.5f);

        RectTransform window = CreateBorderedPanel(overlay.transform, "Window", new Vector2(560, 260));
        Text title = CreateLabel(window, "Title", "제목", 30, new Vector2(0, 80), new Vector2(500, 50), FontStyle.Bold, TextAnchor.MiddleLeft);
        Text message = CreateLabel(window, "Message", "내용", 24, new Vector2(0, 5), new Vector2(500, 80), FontStyle.Normal, TextAnchor.UpperLeft);
        Button confirm = CreateButton(window, "ConfirmButton", "확인", new Vector2(185, -85), new Vector2(140, 56), 24);
        overlay.SetActive(false);

        PopupUI popup = root.gameObject.AddComponent<PopupUI>();
        SetRefs(popup, ("root", overlay), ("titleText", title), ("messageText", message), ("confirmButton", confirm));
        return popup;
    }

    private static RectTransform CreateBorderedPanel(Transform parent, string name, Vector2 size)
    {
        RectTransform border = CreatePanel(parent, size + Vector2.one * (BORDER_WIDTH * 2f), BORDER_BLUE);
        border.name = name + "Border";
        RectTransform panel = CreatePanel(border, size, PANEL_COLOR);
        panel.name = name + "Panel";
        return panel;
    }

    //------------------------------------------------------------------ World
    private static void BuildWorld(Camera camera)
    {
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.nearClipPlane = 0.1f;
        camera.transform.position = new Vector3(0f, 2.8f, -4f);
        camera.transform.rotation = Quaternion.Euler(20f, 0f, 0f);

        GameObject lightObject = new GameObject("Directional Light");
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        light.shadows = LightShadows.Soft;
        lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        Material groundMat = GetOrCreateMaterial("Ground", new Color(0.42f, 0.55f, 0.42f));
        Material boxMat = GetOrCreateMaterial("Box", new Color(0.75f, 0.68f, 0.55f));
        Material playerMat = GetOrCreateMaterial("Player", new Color(0.25f, 0.55f, 0.95f));
        Material noseMat = GetOrCreateMaterial("PlayerNose", new Color(1f, 0.85f, 0.3f));

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(5f, 1f, 5f);
        ground.GetComponent<MeshRenderer>().sharedMaterial = groundMat;

        GameObject landmarks = new GameObject("Landmarks");
        CreateBox(landmarks.transform, new Vector3(5f, 0.5f, 5f), new Vector3(2f, 1f, 2f), boxMat);
        CreateBox(landmarks.transform, new Vector3(-6f, 0.25f, 3f), new Vector3(3f, 0.5f, 3f), boxMat);
        CreateBox(landmarks.transform, new Vector3(-6f, 0.75f, 6f), new Vector3(3f, 1.5f, 3f), boxMat);
        CreateBox(landmarks.transform, new Vector3(0f, 1.5f, 12f), new Vector3(8f, 3f, 1f), boxMat);
        CreateBox(landmarks.transform, new Vector3(10f, 1f, -6f), new Vector3(1f, 2f, 1f), boxMat);
        CreateBox(landmarks.transform, new Vector3(-10f, 1f, -8f), new Vector3(1f, 2f, 1f), boxMat);

        GameObject description = GameObject.CreatePrimitive(PrimitiveType.Cube);
        description.name = "DescriptionPanel";
        description.transform.position = new Vector3(-10.69f, 5f, 12.12f);
        description.transform.rotation = Quaternion.Euler(0f, -45f, 0f);
        description.transform.localScale = new Vector3(10f, 10f, 0.1f);
        description.GetComponent<MeshRenderer>().sharedMaterial = boxMat;

        GameObject player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        player.name = "Player";
        player.tag = "Player";
        player.transform.position = new Vector3(0f, 1.05f, 0f);
        Object.DestroyImmediate(player.GetComponent<CapsuleCollider>());
        player.GetComponent<MeshRenderer>().sharedMaterial = playerMat;
        CharacterController controller = player.AddComponent<CharacterController>();
        controller.height = 2f;
        controller.radius = 0.5f;
        controller.center = Vector3.zero;
        PlayerController playerController = player.AddComponent<PlayerController>();
        SetRefs(playerController, ("cameraTransform", camera.transform));

        GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
        nose.name = "Front";
        Object.DestroyImmediate(nose.GetComponent<BoxCollider>());
        nose.transform.SetParent(player.transform, false);
        nose.transform.localPosition = new Vector3(0f, 0.45f, 0.45f);
        nose.transform.localScale = new Vector3(0.5f, 0.2f, 0.2f);
        nose.GetComponent<MeshRenderer>().sharedMaterial = noseMat;

        GameObject nameTag = new GameObject("NameTag");
        nameTag.transform.SetParent(player.transform, false);
        nameTag.transform.localPosition = new Vector3(0f, 1.45f, 0f);
        TextMesh textMesh = nameTag.AddComponent<TextMesh>();
        textMesh.font = builtinFont;
        textMesh.fontSize = 64;
        textMesh.characterSize = 0.05f;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.color = Color.white;
        textMesh.text = "Player";
        nameTag.GetComponent<MeshRenderer>().sharedMaterial = builtinFont.material;
        nameTag.AddComponent<NameTag>();

        ThirdPersonCamera thirdPersonCamera = camera.gameObject.AddComponent<ThirdPersonCamera>();
        SetRefs(thirdPersonCamera, ("target", player.transform));

        GameObject canvasObject = CreateCanvas();

        RectTransform chatPanel = CreatePanel(canvasObject.transform, new Vector2(640, 330), new Color(0f, 0f, 0f, 0.35f));
        chatPanel.name = "ChatPanel";
        chatPanel.anchorMin = chatPanel.anchorMax = Vector2.zero;
        chatPanel.pivot = Vector2.zero;
        chatPanel.anchoredPosition = new Vector2(20f, 20f);
        chatPanel.gameObject.AddComponent<RectMask2D>();

        Text chatLog = CreateLabel(chatPanel, "ChatLog", "", 22, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.LowerLeft);
        RectTransform logRect = chatLog.rectTransform;
        logRect.anchorMin = Vector2.zero;
        logRect.anchorMax = Vector2.one;
        logRect.offsetMin = new Vector2(14f, 70f);
        logRect.offsetMax = new Vector2(-14f, -10f);
        chatLog.supportRichText = true;
        chatLog.raycastTarget = false;

        InputField chatInput = CreateInput(chatPanel, "ChatInput", "Enter 를 눌러 채팅", Vector2.zero, Vector2.zero, false);
        chatInput.characterLimit = 100;
        RectTransform inputRect = chatInput.GetComponent<RectTransform>();
        inputRect.anchorMin = new Vector2(0f, 0f);
        inputRect.anchorMax = new Vector2(1f, 0f);
        inputRect.pivot = new Vector2(0.5f, 0f);
        inputRect.offsetMin = new Vector2(10f, 10f);
        inputRect.offsetMax = new Vector2(-10f, 58f);

        ChatUI chatUI = canvasObject.AddComponent<ChatUI>();
        SetRefs(chatUI, ("chatInput", chatInput), ("chatLog", chatLog));
        SerializedObject chatSo = new SerializedObject(chatUI);
        chatSo.FindProperty("maxLines").intValue = 9;
        chatSo.ApplyModifiedPropertiesWithoutUndo();

        BuildWorldRoom(canvasObject.transform, player.transform);

        canvasObject.AddComponent<WorldManager>();
    }

    private static void CreateBox(Transform parent, Vector3 position, Vector3 size, Material material)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "Box";
        box.transform.SetParent(parent, false);
        box.transform.position = position;
        box.transform.localScale = size;
        box.GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    private static Material GetOrCreateMaterial(string name, Color color)
    {
        Directory.CreateDirectory(MATERIAL_FOLDER);
        string path = MATERIAL_FOLDER + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
        {
            return material;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }
        material = new Material(shader);
        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", color);
        }
        material.color = color;
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    //------------------------------------------------------------------ UI 도우미
    private static void SetRefs(Object component, params (string name, Object value)[] refs)
    {
        SerializedObject so = new SerializedObject(component);
        foreach ((string name, Object value) in refs)
        {
            so.FindProperty(name).objectReferenceValue = value;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject CreateCanvas()
    {
        GameObject canvasObject = new GameObject("Canvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasObject.AddComponent<GraphicRaycaster>();
        return canvasObject;
    }

    private static RectTransform CreatePanel(Transform parent, Vector2 size, Color color)
    {
        GameObject panelObject = DefaultControls.CreatePanel(uiResources);
        panelObject.transform.SetParent(parent, false);
        RectTransform rect = panelObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
        panelObject.GetComponent<Image>().color = color;
        return rect;
    }

    private static Text CreateLabel(Transform parent, string name, string text, int fontSize, Vector2 position, Vector2 size, FontStyle style, TextAnchor alignment)
    {
        GameObject go = DefaultControls.CreateText(uiResources);
        go.name = name;
        go.transform.SetParent(parent, false);
        Text label = go.GetComponent<Text>();
        label.text = text;
        label.fontSize = fontSize;
        label.fontStyle = style;
        label.alignment = alignment;
        label.color = Color.white;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        SetRect(go, position, size);
        return label;
    }

    private static InputField CreateInput(Transform parent, string name, string placeholder, Vector2 position, Vector2 size, bool password)
    {
        GameObject go = DefaultControls.CreateInputField(uiResources);
        go.name = name;
        go.transform.SetParent(parent, false);
        SetRect(go, position, size);

        InputField input = go.GetComponent<InputField>();
        input.characterLimit = 32;
        input.lineType = InputField.LineType.SingleLine;
        if (password)
        {
            input.contentType = InputField.ContentType.Password;
        }
        input.textComponent.fontSize = 24;
        input.textComponent.supportRichText = false;
        Text placeholderText = input.placeholder as Text;
        if (placeholderText != null)
        {
            placeholderText.text = placeholder;
            placeholderText.fontSize = 24;
        }
        return input;
    }

    private static Button CreateButton(Transform parent, string name, string text, Vector2 position, Vector2 size, int fontSize)
    {
        GameObject go = DefaultControls.CreateButton(uiResources);
        go.name = name;
        go.transform.SetParent(parent, false);
        SetRect(go, position, size);

        Text label = go.GetComponentInChildren<Text>();
        label.text = text;
        label.fontSize = fontSize;
        label.fontStyle = FontStyle.Bold;
        return go.GetComponent<Button>();
    }

    private static void SetRect(GameObject go, Vector2 position, Vector2 size)
    {
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }
}
