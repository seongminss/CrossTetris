using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Collections.Generic;

// 게임 소리 (BGM + 효과음 4종). 씬에 아무것도 놓지 않아도 첫 씬이 뜰 때 스스로 생기고 DontDestroyOnLoad 로 끝까지 살아 있어
// Login → World 를 오가도 BGM 이 끊기지 않는다.
// BGM : Login · World 는 Resources 의 "BGM_Winter", Tetris 씬은 "BGM_Battle". 파일이 없으면 코드로 만든 오르골 루프.
//       씬이 바뀌어 곡이 달라질 때만 짧게 페이드하고, 돌아오면 멈췄던 자리부터 이어서 튼다.
// 효과음 : 전부 AudioClip.Create 로 합성 (외부 파일 없음).
// UI 버튼 클릭음 : 씬의 모든 Button(비활성 포함)을 찾아 onClick 에 한 번씩 연결한다. 나중에 생기는 팝업/목록 버튼도 주기적으로 다시 찾는다.
public class GameAudio : MonoBehaviour
{
    private const int RATE = 44100;
    private const float BGM_VOLUME = 0.18f;
    private const float SFX_VOLUME = 0.45f;
    private const float CLICK_VOLUME = 0.25f;
    private const float BUTTON_SCAN_SEC = 0.5f;

    private static GameAudio instance;

    private const string BATTLE_SCENE = "Tetris";
    private const float BGM_FADE_SEC = 0.6f;
    private const float BATTLE_INTRO_SKIP_SEC = 0f; // Tetris BGM 앞부분을 건너뛸 초. 루프로 돌아올 때도 여기부터 튼다 (0 이면 처음부터)

    private AudioSource bgm, sfx;
    private AudioClip worldMusic, battleMusic;
    private readonly Dictionary<AudioClip, float> resumeAt = new Dictionary<AudioClip, float>();
    private Coroutine bgmFade;
    private AudioListener ownListener;
    private readonly HashSet<Button> hookedButtons = new HashSet<Button>();
    private float nextButtonScan;
    private AudioClip clickClip, padClip, lockClip, garbageClip, tickClip, goClip, winClip, loseClip;
    private int lastWorldCount = -1;
    private float lastGarbageTime = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        GameObject go = new GameObject("[GameAudio]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GameAudio>();
    }

    private void Awake()
    {
        bgm = gameObject.AddComponent<AudioSource>();
        bgm.loop = true;
        bgm.playOnAwake = false;
        bgm.volume = BGM_VOLUME;
        bgm.spatialBlend = 0f;

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;

        clickClip = MakeClick();
        padClip = MakePad();
        lockClip = MakeLock();
        garbageClip = MakeGarbage();
        tickClip = MakeTick();
        goClip = MakeGo();
        winClip = MakeWin();
        loseClip = MakeLose();

        AudioClip musicBox = null;
        worldMusic = Resources.Load<AudioClip>("BGM_Winter");
        battleMusic = Resources.Load<AudioClip>("BGM_Battle");
        if (worldMusic == null || battleMusic == null) musicBox = MakeMusicBox();
        if (worldMusic == null) worldMusic = musicBox;
        if (battleMusic == null) battleMusic = musicBox;
        bgm.clip = MusicFor(SceneManager.GetActiveScene().name);
        bgm.Play();

        // Login · World 씬 카메라에는 AudioListener 가 없다. 씬에 없을 때만 우리 것을 켠다 (2D 소리라 위치는 상관없음)
        ownListener = gameObject.AddComponent<AudioListener>();
        CheckListener();
        SceneManager.sceneLoaded += OnSceneLoaded;
        RoomState.GameEnded += OnRoomGameEnded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        RoomState.GameEnded -= OnRoomGameEnded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        CheckListener();
        SwitchMusic(MusicFor(scene.name));
        hookedButtons.RemoveWhere(b => b == null);
        HookButtons();
    }

    private void HookButtons()
    {
        nextButtonScan = Time.unscaledTime + BUTTON_SCAN_SEC;
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (hookedButtons.Add(b)) b.onClick.AddListener(PlayClick);
        }
    }

    private AudioClip MusicFor(string sceneName) { return sceneName == BATTLE_SCENE ? battleMusic : worldMusic; }

    private void SwitchMusic(AudioClip next)
    {
        if (next == null || (bgm.clip == next && bgmFade == null)) return;
        if (bgmFade != null) StopCoroutine(bgmFade);
        bgmFade = StartCoroutine(FadeTo(next));
    }

    private System.Collections.IEnumerator FadeTo(AudioClip next)
    {
        for (float t = 0f; t < BGM_FADE_SEC; t += Time.unscaledDeltaTime)
        {
            bgm.volume = BGM_VOLUME * (1f - t / BGM_FADE_SEC);
            yield return null;
        }
        if (bgm.clip != next)
        {
            if (bgm.clip != null) resumeAt[bgm.clip] = bgm.time;
            bgm.clip = next;
            bgm.time = resumeAt.TryGetValue(next, out float at) ? at : 0f;
            bgm.Play();
        }
        for (float t = 0f; t < BGM_FADE_SEC; t += Time.unscaledDeltaTime)
        {
            bgm.volume = BGM_VOLUME * (t / BGM_FADE_SEC);
            yield return null;
        }
        bgm.volume = BGM_VOLUME;
        bgmFade = null;
    }

    private void CheckListener()
    {
        bool other = false;
        foreach (AudioListener l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
        {
            if (l != ownListener && l.enabled) { other = true; break; }
        }
        ownListener.enabled = !other;
    }

    // 월드 테이블 카운트다운(5,4,3,2,1)은 RoomState 를 보고 숫자가 바뀔 때마다 울린다
    private void Update()
    {
        if (bgm.clip == battleMusic && bgm.isPlaying && bgm.time < BATTLE_INTRO_SKIP_SEC && battleMusic.length > BATTLE_INTRO_SKIP_SEC + 1f)
        {
            bgm.time = BATTLE_INTRO_SKIP_SEC;
        }
        if (Time.unscaledTime >= nextButtonScan) HookButtons();

        int count = -1;
        if (RoomState.CountdownEndTime > 0f)
        {
            count = Mathf.CeilToInt(RoomState.CountdownEndTime - Time.unscaledTime);
        }
        if (count != lastWorldCount)
        {
            if (count > 0) PlayTick();
            lastWorldCount = count;
        }
    }

    // 온라인 대전 승패 (서버 GAME_END_NOTIFY). 봇전은 TetrisGame 이 직접 PlayResult 를 부른다
    private void OnRoomGameEnded(bool isWin)
    {
        PlayResult(isWin);
    }

    // ------------------------------------------------------------------ 외부에서 부르는 것

    public static void PlayLock() { if (instance != null) instance.sfx.PlayOneShot(instance.lockClip, SFX_VOLUME * 0.8f); }

    public static void PlayGarbage()
    {
        if (instance == null || Time.unscaledTime - instance.lastGarbageTime < 0.15f) return;
        instance.lastGarbageTime = Time.unscaledTime;
        instance.sfx.PlayOneShot(instance.garbageClip, SFX_VOLUME);
    }

    public static void PlayTick() { if (instance != null) instance.sfx.PlayOneShot(instance.tickClip, SFX_VOLUME * 0.7f); }
    public static void PlayGo() { if (instance != null) instance.sfx.PlayOneShot(instance.goClip, SFX_VOLUME * 0.7f); }
    public static void PlayPad() { if (instance != null) instance.sfx.PlayOneShot(instance.padClip, SFX_VOLUME * 0.7f); }
    public static void PlayClick() { if (instance != null) instance.sfx.PlayOneShot(instance.clickClip, CLICK_VOLUME); }
    public static void PlayResult(bool isWin) { if (instance != null) instance.sfx.PlayOneShot(isWin ? instance.winClip : instance.loseClip, SFX_VOLUME); }

    // ------------------------------------------------------------------ 합성

    private static float Freq(int midi) { return 440f * Mathf.Pow(2f, (midi - 69) / 12f); }

    // 종소리 같은 음 하나 (기음 + 배음, 지수 감쇠, 짧은 어택)
    private static void AddBell(float[] buf, float start, float freq, float len, float amp, float decay)
    {
        int s0 = (int)(start * RATE);
        int n = (int)(len * RATE);
        for (int i = 0; i < n && s0 + i < buf.Length; i++)
        {
            float t = i / (float)RATE;
            float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * decay);
            float w = Mathf.Sin(2f * Mathf.PI * freq * t)
                    + 0.35f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * Mathf.Exp(-t * decay * 1.5f)
                    + 0.12f * Mathf.Sin(2f * Mathf.PI * freq * 3.01f * t) * Mathf.Exp(-t * decay * 2.5f);
            buf[s0 + i] += w * env * amp;
        }
    }

    private static AudioClip Clip(string name, float[] data)
    {
        float peak = 0f;
        foreach (float v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
        if (peak > 0.95f) for (int i = 0; i < data.Length; i++) data[i] *= 0.95f / peak;
        AudioClip clip = AudioClip.Create(name, data.Length, 1, RATE, false);
        clip.SetData(data, 0);
        return clip;
    }

    // UI 버튼 : 아주 짧은 "틱"
    private static AudioClip MakeClick()
    {
        float[] d = new float[(int)(0.045f * RATE)];
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)RATE;
            float env = Mathf.Min(1f, t / 0.001f) * Mathf.Exp(-t * 110f);
            d[i] = (Mathf.Sin(2f * Mathf.PI * 1250f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 2500f * t)) * env * 0.7f;
        }
        return Clip("sfx_click", d);
    }

    // 발판 밟음 : 스위치를 누르는 듯한 작고 둔탁한 나무 "딸칵" 두 번
    private static AudioClip MakePad()
    {
        float len = 0.18f;
        float[] d = new float[(int)(len * RATE)];
        System.Random r = new System.Random(4);
        float lp = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)RATE;
            float x = Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 90f);
            float t2 = t - 0.035f;
            if (t2 >= 0f) x += Mathf.Sin(2f * Mathf.PI * 380f * t2) * Mathf.Exp(-t2 * 90f) * 0.6f;
            lp += (((float)r.NextDouble() * 2f - 1f) - lp) * 0.08f;
            x += lp * Mathf.Exp(-t * 120f) * 0.5f;
            d[i] = x;
        }
        float peak = 0f;
        foreach (float v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
        for (int i = 0; i < d.Length; i++) d[i] *= 0.7f / peak;
        int fade = (int)(0.02f * RATE);
        for (int i = 0; i < fade; i++) d[d.Length - 1 - i] *= i / (float)fade;
        return Clip("sfx_pad", d);
    }

    // 블록 고정 : 짧고 둥근 "톡"
    private static AudioClip MakeLock()
    {
        float[] d = new float[(int)(0.09f * RATE)];
        System.Random r = new System.Random(1);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)RATE;
            float f = 220f - 90f * (t / 0.09f);
            float env = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-t * 45f);
            float noise = ((float)r.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 300f) * 0.25f;
            d[i] = (Mathf.Sin(2f * Mathf.PI * f * t) * 0.8f + noise) * env;
        }
        return Clip("sfx_lock", d);
    }

    // 쓰레기 받음 : 낮게 내려가는 "우웅" + 얼음 깨지는 듯한 잡음
    private static AudioClip MakeGarbage()
    {
        float len = 0.38f;
        float[] d = new float[(int)(len * RATE)];
        System.Random r = new System.Random(2);
        float phase = 0f, lp = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)RATE;
            float f = Mathf.Lerp(180f, 70f, t / len);
            phase += 2f * Mathf.PI * f / RATE;
            float env = Mathf.Min(1f, t / 0.005f) * Mathf.Exp(-t * 8f);
            float tone = Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2f);
            lp += (((float)r.NextDouble() * 2f - 1f) - lp) * 0.15f;
            d[i] = (tone * 0.6f + lp * 0.9f * Mathf.Exp(-t * 14f)) * env;
        }
        return Clip("sfx_garbage", d);
    }

    // 부드러운 음 하나 (사인파만, 느린 어택) : 마림바/나무 같은 둥근 소리
    private static void AddSoft(float[] buf, float start, float freq, float len, float amp, float attack, float decay)
    {
        int s0 = (int)(start * RATE);
        int n = (int)(len * RATE);
        for (int i = 0; i < n && s0 + i < buf.Length; i++)
        {
            float t = i / (float)RATE;
            float env = Mathf.Min(1f, t / attack) * Mathf.Exp(-t * decay);
            float w = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.08f * Mathf.Sin(2f * Mathf.PI * freq * 4f * t) * Mathf.Exp(-t * decay * 4f);
            buf[s0 + i] += w * env * amp;
        }
        int fade = Mathf.Min(n, (int)(0.05f * RATE));
        for (int i = 0; i < fade && s0 + n - 1 - i < buf.Length; i++) buf[s0 + n - 1 - i] *= i / (float)fade;
    }

    // 카운트다운 숫자 : 낮고 둥근 "톡"
    private static AudioClip MakeTick()
    {
        float[] d = new float[(int)(0.28f * RATE)];
        AddSoft(d, 0f, Freq(67), 0.28f, 0.5f, 0.008f, 16f); // G4
        return Clip("sfx_tick", d);
    }

    // 시작 : 같은 음색의 부드러운 화음 "도-솔" 이 천천히 퍼진다
    private static AudioClip MakeGo()
    {
        float[] d = new float[(int)(0.9f * RATE)];
        AddSoft(d, 0f, Freq(72), 0.9f, 0.32f, 0.02f, 4.5f);   // C5
        AddSoft(d, 0f, Freq(79), 0.9f, 0.24f, 0.02f, 4.5f);   // G5
        AddSoft(d, 0f, Freq(60), 0.9f, 0.22f, 0.03f, 4f);     // C4
        return Clip("sfx_go", d);
    }

    // 승리 : 올라가는 장조 아르페지오
    private static AudioClip MakeWin()
    {
        float[] d = new float[(int)(1.6f * RATE)];
        int[] notes = { 72, 76, 79, 84 };
        for (int k = 0; k < notes.Length; k++) AddBell(d, k * 0.12f, Freq(notes[k]), 1.6f - k * 0.12f, 0.45f, k == 3 ? 3f : 6f);
        AddBell(d, 0.36f, Freq(88), 1.2f, 0.25f, 3f);
        return Clip("sfx_win", d);
    }

    // 패배 : 내려가는 단조, 느리고 낮게
    private static AudioClip MakeLose()
    {
        float[] d = new float[(int)(1.8f * RATE)];
        int[] notes = { 67, 63, 60, 55 };
        for (int k = 0; k < notes.Length; k++) AddBell(d, k * 0.28f, Freq(notes[k]), 1.8f - k * 0.28f, 0.45f, k == 3 ? 2.5f : 5f);
        return Clip("sfx_lose", d);
    }

    // 대체 BGM : 느린 오르골 아르페지오 + 부드러운 패드, 4마디 x 2 = 약 25초 루프
    private static AudioClip MakeMusicBox()
    {
        const float BEAT = 0.5f; // 120bpm 8분음 느낌, 4/4
        int[][] chords =
        {
            new[] { 57, 64, 69, 72, 76 }, // Am
            new[] { 53, 60, 65, 69, 72 }, // F
            new[] { 48, 55, 60, 64, 67 }, // C
            new[] { 55, 62, 67, 71, 74 }, // G
            new[] { 57, 64, 69, 72, 76 }, // Am
            new[] { 53, 60, 65, 69, 72 }, // F
            new[] { 50, 57, 62, 65, 69 }, // Dm
            new[] { 52, 59, 64, 68, 71 }, // E
        };
        int[] pattern = { 1, 2, 3, 4, 3, 2, 3, 2 }; // 마디당 8개 (반 박자씩)
        float bar = BEAT * 4f;
        float len = bar * chords.Length;
        float[] d = new float[(int)(len * RATE)];
        float[] tail = new float[(int)(3f * RATE)]; // 루프 끝에서 넘치는 꼬리를 앞쪽으로 접어 넣어 이음매를 없앤다

        for (int c = 0; c < chords.Length; c++)
        {
            int[] ch = chords[c];
            float t0 = c * bar;
            // 패드 : 근음과 5도, 아주 작게, 느린 어택
            for (int k = 0; k < 2; k++)
            {
                float f = Freq(ch[k]);
                int s0 = (int)(t0 * RATE);
                int n = (int)(bar * RATE);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)RATE;
                    float env = Mathf.Min(1f, t / 0.4f) * Mathf.Min(1f, (bar - t) / 0.4f);
                    float w = Mathf.Sin(2f * Mathf.PI * f * t) + 0.2f * Mathf.Sin(2f * Mathf.PI * f * 2.003f * t);
                    d[s0 + i] += w * env * 0.07f;
                }
            }
            // 오르골 아르페지오
            for (int k = 0; k < pattern.Length; k++)
            {
                float start = t0 + k * BEAT * 0.5f;
                int midi = ch[pattern[k]] + 12;
                PlaceBell(d, tail, start, Freq(midi), 1.6f, k == 0 ? 0.22f : 0.15f, 3.2f);
            }
            // 마디 첫 박에 높은 반짝임 (눈 내리는 느낌)
            if (c % 2 == 1) PlaceBell(d, tail, t0 + BEAT * 3f, Freq(ch[4] + 24), 1.2f, 0.06f, 4f);
        }
        for (int i = 0; i < tail.Length && i < d.Length; i++) d[i] += tail[i];
        for (int i = 0; i < d.Length; i++) d[i] *= 0.9f;
        return Clip("bgm_musicbox", d);
    }

    private static void PlaceBell(float[] d, float[] tail, float start, float freq, float len, float amp, float decay)
    {
        int s0 = (int)(start * RATE);
        int n = (int)(len * RATE);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)RATE;
            float env = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * decay);
            float w = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * Mathf.Exp(-t * decay * 2f);
            int idx = s0 + i;
            if (idx < d.Length) d[idx] += w * env * amp;
            else if (idx - d.Length < tail.Length) tail[idx - d.Length] += w * env * amp;
        }
    }
}
