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

    private const float HEADER_HEIGHT = 64f;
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
        PixelArt.Generate();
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
        EnsurePopupCancel(popup);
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
        Stretch((RectTransform)lobby.transform, Vector2.zero, Vector2.zero);

        RectTransform list = CreateWindow(lobby.transform, "RoomList", new Vector2(1100, 940), "대기실", Vector2.zero);
        Text headerHint = CreateLabel(list, "HeaderHint", "더블클릭 또는 [방 입장] 으로 들어가기", 24, new Vector2(110, 430), new Vector2(520, 40), FontStyle.Normal, TextAnchor.MiddleRight);
        headerHint.color = PixelArt.DIM;

        (GameObject scrollObject, RectTransform contentRect) = CreateScrollList(list, "Scroll", new Vector2(0, 186), new Vector2(1040, 392), 6);

        GameObject row = new GameObject("RowTemplate", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        row.transform.SetParent(contentRect, false);
        row.GetComponent<RectTransform>().sizeDelta = new Vector2(0, 60);
        row.GetComponent<LayoutElement>().preferredHeight = 60;
        Image rowImage = row.GetComponent<Image>();
        rowImage.sprite = PixelArt.S("row");
        rowImage.type = Image.Type.Sliced;
        rowImage.color = new Color32(0x14, 0x1D, 0x30, 0xFF);
        Button rowButton = row.GetComponent<Button>();
        rowButton.targetGraphic = rowImage;
        rowButton.transition = Selectable.Transition.None;
        rowButton.navigation = new Navigation { mode = Navigation.Mode.None };
        Text rowLabel = CreateLabel(row.transform, "Label", "방 제목", 24, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.MiddleLeft);
        Stretch(rowLabel.rectTransform, new Vector2(22, 0), new Vector2(-220, 0));
        rowLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        rowLabel.supportRichText = true;
        Text rowState = CreateLabel(row.transform, "State", "1/2   대기", 24, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.MiddleRight);
        RectTransform rowStateRect = rowState.rectTransform;
        rowStateRect.anchorMin = new Vector2(1, 0);
        rowStateRect.anchorMax = new Vector2(1, 1);
        rowStateRect.pivot = new Vector2(1, 0.5f);
        rowStateRect.sizeDelta = new Vector2(200, 0);
        rowStateRect.anchoredPosition = new Vector2(-22, 0);
        rowState.supportRichText = true;

        Text empty = CreateLabel(scrollObject.transform, "EmptyText", "열린 방이 없습니다. '방 생성' 으로 방을 만들어 보세요.", 24, Vector2.zero, new Vector2(900, 60), FontStyle.Normal, TextAnchor.MiddleCenter);
        empty.color = PixelArt.DIM;

        CreateSectionTitle(list, "UserListTitle", "접속 중인 유저", new Vector2(-530, -48));
        (GameObject userScroll, RectTransform userContent) = CreateScrollList(list, "UserScroll", new Vector2(-150, -262), new Vector2(760, 356), -2);
        RectTransform userViewport = (RectTransform)userContent.parent;
        userViewport.offsetMax = new Vector2(-30, -10 - USER_ROW_HEIGHT + 2);
        GameObject userHeader = CreateTableRow(userScroll.transform, "UserHeader", "", "닉네임", "전적", true);
        RectTransform headerRect = userHeader.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0, 1);
        headerRect.anchorMax = new Vector2(1, 1);
        headerRect.pivot = new Vector2(0.5f, 1);
        headerRect.offsetMin = new Vector2(10, -10 - USER_ROW_HEIGHT);
        headerRect.offsetMax = new Vector2(-30, -10);
        GameObject userRow = CreateTableRow(userContent, "UserRowTemplate", "1", "닉네임[대기실]", "0승0패 승률 00.00%", false);

        // 오른쪽 아래 : 게임 방법
        CreateSectionTitle(list, "TipTitle", "게임 방법", new Vector2(250, -48));
        GameObject tips = new GameObject("Tips", typeof(RectTransform), typeof(Image));
        tips.transform.SetParent(list, false);
        SetRect(tips, new Vector2(385, -202), new Vector2(270, 236));
        Image tipsImage = tips.GetComponent<Image>();
        tipsImage.sprite = PixelArt.S("well");
        tipsImage.type = Image.Type.Sliced;
        tipsImage.raycastTarget = false;
        Text tipText = CreateLabel(tips.transform, "Text",
            "<color=#4FE3D0>1</color>  방을 만들거나\n    들어가기\n<color=#4FE3D0>2</color>  둘 다 발판 위로\n<color=#4FE3D0>3</color>  5초 뒤 대전 시작\n<color=#7F8CA8>ESC  방 나가기</color>",
            24, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.UpperLeft);
        Stretch(tipText.rectTransform, new Vector2(20, 14), new Vector2(-10, -20));
        tipText.supportRichText = true;
        tipText.lineSpacing = 1.3f;

        Button openCreate = CreateButton(list, "CreateButton", "방 생성", new Vector2(315, -398), new Vector2(128, 64), 24, "btn_sub");
        Button enter = CreateButton(list, "EnterButton", "방 입장", new Vector2(455, -398), new Vector2(128, 64), 24, "btn_main");
        // 오른쪽 위 : 로그아웃 (ESC 와 같음)
        Button logout = CreateButton(list, "LogoutButton", "로그아웃", new Vector2(470, 430), new Vector2(128, 52), 24, "btn_sub");

        // 방 만들기 창 : 뒤를 어둡게 가린다
        GameObject createRoot = new GameObject("RoomCreateOverlay", typeof(RectTransform), typeof(Image));
        createRoot.transform.SetParent(lobby.transform, false);
        Stretch((RectTransform)createRoot.transform, Vector2.zero, Vector2.zero);
        createRoot.GetComponent<Image>().color = new Color(0.01f, 0.02f, 0.05f, 0.72f);
        RectTransform create = CreateWindow(createRoot.transform, "RoomCreate", new Vector2(680, 320), "방 만들기", Vector2.zero);
        CreateFieldLabel(create, "TitleLabel", "방 제목", new Vector2(-250, 16));
        InputField titleInput = CreateInput(create, "TitleInput", "1~20자", new Vector2(60, 16), new Vector2(460, 56), false);
        Button submit = CreateButton(create, "SubmitButton", "만들기", new Vector2(-115, -88), new Vector2(210, 64), 24, "btn_main");
        Button cancel = CreateButton(create, "CancelButton", "취소", new Vector2(115, -88), new Vector2(210, 64), 24, "btn_sub");
        createRoot.SetActive(false);

        RoomLobbyUI lobbyUI = lobby.AddComponent<RoomLobbyUI>();
        SetRefs(lobbyUI,
            ("listContent", contentRect), ("rowTemplate", row), ("emptyText", empty),
            ("openCreateButton", openCreate), ("enterButton", enter), ("logoutButton", logout),
            ("userListContent", userContent), ("userRowTemplate", userRow),
            ("createPanel", createRoot), ("titleInput", titleInput),
            ("createButton", submit), ("cancelCreateButton", cancel), ("popup", popup));

        lobby.SetActive(false);
        return lobby;
    }

    // 작은 제목 : 청록 네모 + 흐린 글자
    private static void CreateSectionTitle(Transform parent, string name, string text, Vector2 leftCenter)
    {
        GameObject mark = new GameObject(name + "Mark", typeof(RectTransform), typeof(Image));
        mark.transform.SetParent(parent, false);
        SetRect(mark, leftCenter + new Vector2(5, 0), new Vector2(10, 10));
        mark.GetComponent<Image>().color = PixelArt.ACCENT;
        mark.GetComponent<Image>().raycastTarget = false;
        Text label = CreateLabel(parent, name, text, 24, leftCenter + new Vector2(24 + 150, 0), new Vector2(300, 40), FontStyle.Normal, TextAnchor.MiddleLeft);
        label.color = PixelArt.DIM;
    }

    private static Text CreateFieldLabel(Transform parent, string name, string text, Vector2 position)
    {
        Text label = CreateLabel(parent, name, text, 24, position, new Vector2(200, 50), FontStyle.Normal, TextAnchor.MiddleCenter);
        label.color = PixelArt.DIM;
        return label;
    }

    private const float USER_ROW_HEIGHT = 46f;

    // 표의 한 줄 : 줄 자체가 격자선이고 그 위에 칸을 2유닛(1픽셀) 띄워 올린다
    private static GameObject CreateTableRow(Transform parent, string name, string no, string nickname, string record, bool header)
    {
        GameObject row = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<RectTransform>().sizeDelta = new Vector2(0, USER_ROW_HEIGHT);
        row.GetComponent<LayoutElement>().preferredHeight = USER_ROW_HEIGHT;
        Image line = row.GetComponent<Image>();
        line.color = new Color32(0x1E, 0x2A, 0x40, 0xFF);
        line.raycastTarget = false;
        HorizontalLayoutGroup layout = row.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(2, 2, 2, 2);
        layout.spacing = 2;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        CreateTableCell(row.transform, "No", no, 64, 0, TextAnchor.MiddleCenter, header);
        CreateTableCell(row.transform, "Nickname", nickname, 0, 1, TextAnchor.MiddleLeft, header);
        CreateTableCell(row.transform, "Record", record, 296, 0, TextAnchor.MiddleCenter, header);
        return row;
    }

    private static void CreateTableCell(Transform row, string name, string text, float width, float flexible, TextAnchor alignment, bool header)
    {
        GameObject cell = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        cell.transform.SetParent(row, false);
        Image image = cell.GetComponent<Image>();
        image.color = header ? (Color)PixelArt.FILL_2 : new Color32(0x0B, 0x10, 0x1C, 0xFF);
        image.raycastTarget = false;
        LayoutElement element = cell.GetComponent<LayoutElement>();
        element.preferredWidth = width;
        element.flexibleWidth = flexible;

        Text label = CreateLabel(cell.transform, "Label", text, 24, Vector2.zero, Vector2.zero, FontStyle.Normal, alignment);
        Stretch(label.rectTransform, new Vector2(alignment == TextAnchor.MiddleLeft ? 14 : 4, 0), new Vector2(-4, 0));
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.supportRichText = true;
        label.color = header ? (Color)PixelArt.ACCENT : (name == "No" ? (Color)PixelArt.DIM : (Color)PixelArt.CREAM);
    }

    private static (GameObject, RectTransform) CreateScrollList(Transform parent, string name, Vector2 position, Vector2 size, float spacing)
    {
        GameObject scrollObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scrollObject.transform.SetParent(parent, false);
        SetRect(scrollObject, position, size);
        Image back = scrollObject.GetComponent<Image>();
        back.sprite = PixelArt.S("well");
        back.type = Image.Type.Sliced;

        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewport.transform.SetParent(scrollObject.transform, false);
        RectTransform viewportRect = viewport.GetComponent<RectTransform>();
        Stretch(viewportRect, new Vector2(10, 10), new Vector2(-30, -10));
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

        // 얇은 스크롤바
        GameObject scrollbarObject = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
        scrollbarObject.transform.SetParent(scrollObject.transform, false);
        RectTransform scrollbarRect = scrollbarObject.GetComponent<RectTransform>();
        scrollbarRect.anchorMin = new Vector2(1, 0);
        scrollbarRect.anchorMax = new Vector2(1, 1);
        scrollbarRect.pivot = new Vector2(1, 0.5f);
        scrollbarRect.sizeDelta = new Vector2(8, -20);
        scrollbarRect.anchoredPosition = new Vector2(-12, 0);
        Image track = scrollbarObject.GetComponent<Image>();
        track.color = new Color32(0x12, 0x1A, 0x2B, 0xFF);

        GameObject sliding = new GameObject("Sliding Area", typeof(RectTransform));
        sliding.transform.SetParent(scrollbarObject.transform, false);
        Stretch((RectTransform)sliding.transform, Vector2.zero, Vector2.zero);
        GameObject handleObject = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handleObject.transform.SetParent(sliding.transform, false);
        RectTransform handleRect = (RectTransform)handleObject.transform;
        handleRect.offsetMin = handleRect.offsetMax = Vector2.zero;
        Image handle = handleObject.GetComponent<Image>();
        handle.color = PixelArt.LINE_HI;

        Scrollbar scrollbar = scrollbarObject.GetComponent<Scrollbar>();
        scrollbar.handleRect = handleRect;
        scrollbar.targetGraphic = handle;
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        ColorBlock barColors = scrollbar.colors;
        barColors.colorMultiplier = 1f;
        barColors.highlightedColor = new Color(1.4f, 1.4f, 1.4f);
        barColors.pressedColor = new Color(1.7f, 1.7f, 1.7f);
        scrollbar.colors = barColors;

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
        camera.backgroundColor = PixelArt.NIGHT;
        camera.orthographic = true;

        GameObject canvasObject = CreateCanvas();
        Transform root = canvasObject.transform;
        PixelFontFilter fontFilter = canvasObject.AddComponent<PixelFontFilter>();
        SetRefArray(fontFilter, "fonts", PixelArt.Font, PixelArt.FontBold);

        BuildBackdrop(root);

        //---------------------------------------------- 로그인 (타이틀 화면)
        RectTransform login = CreateWindow(root, "Login", new Vector2(600, 420), "LOGIN", new Vector2(0, -170));
        Transform loginRoot = login.parent;

        GameObject logo = new GameObject("Logo", typeof(RectTransform), typeof(Image));
        logo.transform.SetParent(loginRoot, false);
        Image logoImage = logo.GetComponent<Image>();
        logoImage.sprite = PixelArt.S("logo");
        logoImage.raycastTarget = false;
        logoImage.SetNativeSize();
        ((RectTransform)logo.transform).anchoredPosition = new Vector2(0, 470);

        Text subtitle = CreateLabel(loginRoot, "Subtitle", "1 VS 1   십자 투영 테트리스", 24, new Vector2(0, 330), new Vector2(900, 40), FontStyle.Normal, TextAnchor.MiddleCenter);
        subtitle.color = PixelArt.DIM;
        AddShadow(subtitle);
        // 부제 양옆의 가는 선
        foreach (float side in new[] { -1f, 1f })
        {
            GameObject rule = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            rule.transform.SetParent(loginRoot, false);
            SetRect(rule, new Vector2(side * 290, 330), new Vector2(160, 2));
            rule.GetComponent<Image>().color = PixelArt.LINE_HI;
            rule.GetComponent<Image>().raycastTarget = false;
        }

        CreateFieldLabel(login, "IPLabel", "서버 IP", new Vector2(-200, 92));
        InputField ip = CreateInput(login, "IPInput", "127.0.0.1", new Vector2(70, 92), new Vector2(380, 56), false);
        CreateFieldLabel(login, "IDLabel", "아이디", new Vector2(-200, 22));
        InputField id = CreateInput(login, "IDInput", "아이디 입력", new Vector2(70, 22), new Vector2(380, 56), false);
        CreateFieldLabel(login, "PWLabel", "비밀번호", new Vector2(-200, -48));
        InputField pw = CreateInput(login, "PWInput", "비밀번호 입력", new Vector2(70, -48), new Vector2(380, 56), true);
        Button loginButton = CreateButton(login, "LoginButton", "로그인", new Vector2(-132, -140), new Vector2(248, 64), 24, "btn_main");
        Button openRegister = CreateButton(login, "RegisterButton", "회원가입", new Vector2(132, -140), new Vector2(248, 64), 24, "btn_sub");

        //---------------------------------------------- 회원가입
        RectTransform register = CreateWindow(root, "Register", new Vector2(860, 720), "회원가입", Vector2.zero);
        InputField regId = CreateRegisterRow(register, "ID", "아이디", "영문, 숫자 4~16자", 200, false);
        InputField regPw = CreateRegisterRow(register, "PW", "비밀번호", "공백 없이 4~16자", 96, true);
        InputField regPwConfirm = CreateRegisterRow(register, "PWConfirm", "비밀번호 확인", "비밀번호를 한 번 더 입력", -8, true);
        InputField regNickname = CreateRegisterRow(register, "Nickname", "닉네임", "한글, 영문, 숫자 1~12자", -112, false);
        Button registerButton = CreateButton(register, "SubmitButton", "가입하기", new Vector2(-150, -266), new Vector2(270, 64), 24, "btn_main");
        Button cancelButton = CreateButton(register, "CancelButton", "취소", new Vector2(150, -266), new Vector2(270, 64), 24, "btn_sub");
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

    // 눈 오는 밤 도시 배경 : 하늘 → 먼 건물 → 눈 안개 → 중간 건물 → 가까운 건물 → 눈 → 가장자리 어둡게
    private static void BuildBackdrop(Transform root)
    {
        GameObject backdrop = new GameObject("Backdrop", typeof(RectTransform));
        backdrop.transform.SetParent(root, false);
        Stretch((RectTransform)backdrop.transform, Vector2.zero, Vector2.zero);

        string[] names = { "bg_sky", "bg_far", "bg_haze", "bg_mid", "bg_near" };
        float[] speeds = { 0f, 0.002f, 0f, 0.004f, 0.007f };
        Object[] layers = new Object[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            GameObject layer = new GameObject(names[i], typeof(RectTransform), typeof(RawImage));
            layer.transform.SetParent(backdrop.transform, false);
            Stretch((RectTransform)layer.transform, Vector2.zero, Vector2.zero);
            RawImage image = layer.GetComponent<RawImage>();
            image.texture = PixelArt.T(names[i]);
            image.raycastTarget = false;
            layers[i] = image;
        }

        GameObject snow = new GameObject("Snow", typeof(RectTransform));
        snow.transform.SetParent(backdrop.transform, false);
        Stretch((RectTransform)snow.transform, Vector2.zero, Vector2.zero);

        GameObject vignette = new GameObject("Vignette", typeof(RectTransform), typeof(RawImage));
        vignette.transform.SetParent(backdrop.transform, false);
        Stretch((RectTransform)vignette.transform, Vector2.zero, Vector2.zero);
        RawImage vignetteImage = vignette.GetComponent<RawImage>();
        vignetteImage.texture = PixelArt.T("bg_vignette");
        vignetteImage.raycastTarget = false;

        PixelBackground background = backdrop.AddComponent<PixelBackground>();
        SetRefArray(background, "layers", layers);
        SetRefs(background, ("snowLayer", snow.transform));
        SerializedObject so = new SerializedObject(background);
        SerializedProperty speedProperty = so.FindProperty("speeds");
        speedProperty.arraySize = speeds.Length;
        for (int i = 0; i < speeds.Length; i++)
        {
            speedProperty.GetArrayElementAtIndex(i).floatValue = speeds[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // 회원가입의 한 줄 : 이름표 + 입력칸 + 그 아래 작은 안내
    private static InputField CreateRegisterRow(Transform parent, string name, string label, string hint, float y, bool password)
    {
        CreateFieldLabel(parent, name + "Label", label, new Vector2(-310, y));
        InputField input = CreateInput(parent, name + "Input", label, new Vector2(90, y), new Vector2(560, 56), password);
        Text hintText = CreateLabel(parent, name + "Hint", hint, 24, new Vector2(98, y - 44), new Vector2(544, 30), FontStyle.Normal, TextAnchor.MiddleLeft);
        hintText.color = new Color32(0x55, 0x62, 0x80, 0xFF);
        return input;
    }

    private static PopupUI CreatePopup(Transform root)
    {
        GameObject overlay = new GameObject("MessagePopup", typeof(RectTransform), typeof(Image));
        overlay.transform.SetParent(root, false);
        Stretch((RectTransform)overlay.transform, Vector2.zero, Vector2.zero);
        overlay.GetComponent<Image>().color = new Color(0.01f, 0.02f, 0.05f, 0.72f);

        RectTransform window = CreateWindow(overlay.transform, "Window", new Vector2(600, 300), "제목", Vector2.zero);
        Text title = window.Find("Title").GetComponent<Text>();
        Text message = CreateLabel(window, "Message", "내용", 24, new Vector2(0, 4), new Vector2(520, 120), FontStyle.Normal, TextAnchor.UpperLeft);
        message.lineSpacing = 1.25f;
        Button confirm = CreateButton(window, "ConfirmButton", "확인", new Vector2(195, -96), new Vector2(160, 60), 24, "btn_main");
        Button cancel = CreatePopupCancel(window);
        overlay.SetActive(false);

        PopupUI popup = root.gameObject.AddComponent<PopupUI>();
        SetRefs(popup, ("root", overlay), ("titleText", title), ("messageText", message), ("confirmButton", confirm), ("cancelButton", cancel));
        return popup;
    }

    // 확인 · 취소 팝업의 취소 버튼 : 확인 버튼 왼쪽. 평소엔 꺼져 있고 PopupUI.ShowConfirm 때만 보인다
    private static Button CreatePopupCancel(Transform window)
    {
        Button cancel = CreateButton(window, "CancelButton", "취소", new Vector2(25, -96), new Vector2(160, 60), 24, "btn_sub");
        cancel.gameObject.SetActive(false);
        return cancel;
    }

    // 예전에 만든 팝업에 취소 버튼이 없으면 붙인다
    private static void EnsurePopupCancel(PopupUI popup)
    {
        SerializedObject so = new SerializedObject(popup);
        SerializedProperty cancelProperty = so.FindProperty("cancelButton");
        if (cancelProperty.objectReferenceValue != null)
        {
            return;
        }
        Button confirm = (Button)so.FindProperty("confirmButton").objectReferenceValue;
        Transform window = confirm.transform.parent;
        Transform old = window.Find("CancelButton");
        if (old != null)
        {
            Object.DestroyImmediate(old.gameObject);
        }
        SetRefs(popup, ("cancelButton", CreatePopupCancel(window)));
    }

    private static RectTransform CreateBorderedPanel(Transform parent, string name, Vector2 size)
    {
        return CreateWindow(parent, name, size, null, Vector2.zero);
    }

    // 창 : (이름)Border 가 뿌리(그림자 포함), 그 안의 (이름)Panel 에 내용을 넣는다.
    // title 을 주면 왼쪽 위에 청록 막대 + 제목, 그 아래 가는 구분선이 붙는다 (위에서 72유닛)
    private static RectTransform CreateWindow(Transform parent, string name, Vector2 size, string title, Vector2 position)
    {
        GameObject rootObject = new GameObject(name + "Border", typeof(RectTransform), typeof(PixelPopIn));
        rootObject.transform.SetParent(parent, false);
        SetRect(rootObject, position, size);

        GameObject shadow = new GameObject("Shadow", typeof(RectTransform), typeof(Image));
        shadow.transform.SetParent(rootObject.transform, false);
        Stretch((RectTransform)shadow.transform, new Vector2(8, -8), new Vector2(8, -8));
        Image shadowImage = shadow.GetComponent<Image>();
        shadowImage.sprite = PixelArt.S("shadow");
        shadowImage.type = Image.Type.Sliced;
        shadowImage.color = new Color(1f, 1f, 1f, 0.45f);
        shadowImage.raycastTarget = false;

        GameObject panelObject = new GameObject(name + "Panel", typeof(RectTransform), typeof(Image));
        panelObject.transform.SetParent(rootObject.transform, false);
        SetRect(panelObject, Vector2.zero, size);
        Image panelImage = panelObject.GetComponent<Image>();
        panelImage.sprite = PixelArt.S("panel");
        panelImage.type = Image.Type.Sliced;

        if (title != null)
        {
            float top = size.y * 0.5f, left = -size.x * 0.5f;
            GameObject bar = new GameObject("TitleBar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(panelObject.transform, false);
            SetRect(bar, new Vector2(left + 33, top - 40), new Vector2(6, 28));
            bar.GetComponent<Image>().color = PixelArt.ACCENT;
            bar.GetComponent<Image>().raycastTarget = false;

            Text titleText = CreateLabel(panelObject.transform, "Title", title, 36, new Vector2(left + 50 + 250, top - 40), new Vector2(500, 50), FontStyle.Bold, TextAnchor.MiddleLeft);
            titleText.horizontalOverflow = HorizontalWrapMode.Overflow;

            GameObject divider = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            divider.transform.SetParent(panelObject.transform, false);
            SetRect(divider, new Vector2(0, top - HEADER_HEIGHT - 6), new Vector2(size.x - 56, 2));
            divider.GetComponent<Image>().color = PixelArt.LINE;
            divider.GetComponent<Image>().raycastTarget = false;
        }
        return (RectTransform)panelObject.transform;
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

        // 밤 · 비 · 조명 등 분위기
        WorldLook.Apply(SceneManager.GetActiveScene());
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

    private static int PixelFontSize(int size)
    {
        // Galmuri11 은 12픽셀 단위일 때 또렷하다
        return Mathf.Max(24, Mathf.FloorToInt(size / 12f + 0.5f) * 12);
    }

    private static Text CreateLabel(Transform parent, string name, string text, int fontSize, Vector2 position, Vector2 size, FontStyle style, TextAnchor alignment)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        Text label = go.GetComponent<Text>();
        label.font = style == FontStyle.Bold ? PixelArt.FontBold : PixelArt.Font;
        label.fontStyle = FontStyle.Normal;
        label.fontSize = PixelFontSize(fontSize);
        label.text = text;
        label.alignment = alignment;
        label.color = PixelArt.CREAM;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        SetRect(go, position, size);
        return label;
    }

    // 창 밖(배경 위)에 놓는 글자에만 1픽셀 그림자를 준다
    private static void AddShadow(Text label)
    {
        float px = label.fontSize / 12f;
        Shadow shadow = label.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0.02f, 0.03f, 0.05f, 0.85f);
        shadow.effectDistance = new Vector2(px, -px);
    }

    private static InputField CreateInput(Transform parent, string name, string placeholder, Vector2 position, Vector2 size, bool password)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
        go.transform.SetParent(parent, false);
        SetRect(go, position, size);
        Image image = go.GetComponent<Image>();
        image.sprite = PixelArt.S("well");
        image.type = Image.Type.Sliced;

        Text placeholderText = CreateLabel(go.transform, "Placeholder", placeholder, 24, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.MiddleLeft);
        Stretch(placeholderText.rectTransform, new Vector2(18, 2), new Vector2(-14, -2));
        placeholderText.color = new Color32(0x4A, 0x57, 0x74, 0xFF);
        placeholderText.horizontalOverflow = HorizontalWrapMode.Overflow;

        Text text = CreateLabel(go.transform, "Text", "", 24, Vector2.zero, Vector2.zero, FontStyle.Normal, TextAnchor.MiddleLeft);
        Stretch(text.rectTransform, new Vector2(18, 2), new Vector2(-14, -2));
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;

        InputField input = go.GetComponent<InputField>();
        input.targetGraphic = image;
        input.textComponent = text;
        input.placeholder = placeholderText;
        input.characterLimit = 32;
        input.lineType = InputField.LineType.SingleLine;
        if (password)
        {
            input.contentType = InputField.ContentType.Password;
        }
        input.customCaretColor = true;
        input.caretColor = PixelArt.ACCENT;
        input.caretWidth = 2;
        input.caretBlinkRate = 1.4f;
        input.selectionColor = new Color(0.31f, 0.89f, 0.82f, 0.35f);
        // 포커스를 받으면 테두리가 청록으로
        input.transition = Selectable.Transition.SpriteSwap;
        input.spriteState = new SpriteState
        {
            highlightedSprite = PixelArt.S("well_h"),
            pressedSprite = PixelArt.S("well_f"),
            selectedSprite = PixelArt.S("well_f"),
        };
        return input;
    }

    // skin : "btn_main" (청록으로 채운 주 버튼) 또는 "btn_sub" (테두리만 있는 보조 버튼)
    private static Button CreateButton(Transform parent, string name, string text, Vector2 position, Vector2 size, int fontSize, string skin = "btn_main")
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(PixelButton));
        go.transform.SetParent(parent, false);
        SetRect(go, position, size);
        Image image = go.GetComponent<Image>();
        image.sprite = PixelArt.S(skin + "_n");
        image.type = Image.Type.Sliced;

        Button button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.SpriteSwap;
        button.spriteState = new SpriteState
        {
            highlightedSprite = PixelArt.S(skin + "_h"),
            pressedSprite = PixelArt.S(skin + "_p"),
            selectedSprite = PixelArt.S(skin + "_n"),
            disabledSprite = PixelArt.S("btn_disabled"),
        };

        bool main = skin == "btn_main";
        Text label = CreateLabel(go.transform, "Text", text, fontSize, Vector2.zero, Vector2.zero, main ? FontStyle.Bold : FontStyle.Normal, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform, new Vector2(0, main ? 4 : 0), Vector2.zero);
        label.color = main ? (Color)PixelArt.INK : (Color)PixelArt.CREAM;
        SetRefs(go.GetComponent<PixelButton>(), ("label", label.rectTransform));
        return button;
    }

    private static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void SetRefArray(Object component, string name, params Object[] values)
    {
        SerializedObject so = new SerializedObject(component);
        SerializedProperty property = so.FindProperty(name);
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetRect(GameObject go, Vector2 position, Vector2 size)
    {
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }
}
