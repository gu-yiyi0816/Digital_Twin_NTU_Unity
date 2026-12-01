using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

// Full-screen presentation of the campus model for large displays, and an opt-in
// recorder that drives the real interface to produce promotional footage.
// Recorder usage: NTU_CampusUI.exe -showcase-record <folder> -showcase-ffmpeg <ffmpeg.exe> [-showcase-shots a,b]
public sealed partial class SmartCampusDashboard
{
    bool immersive;
    RectTransform immersiveHud;
    CanvasGroup immersiveHudGroup;
    float immersiveHudShownAt;

    void SetImmersive(bool on)
    {
        if (immersive == on || navigation == null || root == null) return;
        immersive = on;
        if (on)
        {
            CloseModal();
            navigation.PauseTour();
            root.gameObject.SetActive(false);
            navigation.SetViewport(new Rect(0f, 0f, 1f, 1f));
            if (!navigation.IsWalkMode && !showcaseActive)
            {
                navigation.ResetView();
                navigation.AutoOrbit = true;
            }
            if (!showcaseActive) BuildImmersiveHud();
            else if (showcaseCursor != null) showcaseCursor.gameObject.SetActive(false);
        }
        else
        {
            navigation.AutoOrbit = false;
            if (immersiveHud != null) Destroy(immersiveHud.gameObject);
            immersiveHud = null;
            immersiveHudGroup = null;
            root.gameObject.SetActive(true);
            if (showcaseCursor != null) showcaseCursor.gameObject.SetActive(true);
            ShowPage(page);
        }
    }

    void BuildImmersiveHud()
    {
        var go = new GameObject("Immersive Hint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1100;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        immersiveHud = go.GetComponent<RectTransform>();
        immersiveHudGroup = go.GetComponent<CanvasGroup>();
        immersiveHudGroup.blocksRaycasts = false;
        immersiveHudGroup.interactable = false;
        Label(immersiveHud, "南通大学  ·  啬园校区", 48, 40, 760, 46, 30, White, FontStyle.Bold);
        Label(immersiveHud, "SMART CAMPUS   /   全屏浏览", 50, 90, 760, 26, 14, Accent);
        var bar = Box(immersiveHud, "Hint", 540, 990, 840, 46, new Color(0.05f, 0.09f, 0.13f, 0.82f));
        Label(bar, "右键旋转  ·  滚轮缩放  ·  WASD 移动  ·  Esc 返回界面", 0, 0, 840, 46, 17, White, FontStyle.Normal, TextAnchor.MiddleCenter);
        immersiveHudShownAt = Time.unscaledTime;
    }

    // Called first in LateUpdate; returns true while the full-screen view owns the camera.
    bool UpdateImmersive()
    {
        if (!immersive || navigation == null || navigation.ViewCamera == null) return false;
        navigation.InputEnabled = !showcaseActive;
        navigation.ViewCamera.enabled = true;
        navigation.SetViewport(new Rect(0f, 0f, 1f, 1f));
        if (immersiveHudGroup != null)
        {
            if (Mathf.Abs(Input.GetAxis("Mouse X")) + Mathf.Abs(Input.GetAxis("Mouse Y")) > 0.01f)
                immersiveHudShownAt = Mathf.Max(immersiveHudShownAt, Time.unscaledTime - 4f);
            immersiveHudGroup.alpha = Mathf.Clamp01(1f - (Time.unscaledTime - immersiveHudShownAt - 5f) / 1.2f);
        }
        return true;
    }

    void UpdateImmersiveKeys()
    {
        if (showcaseActive)
        {
            if (Time.realtimeSinceStartup > showcaseDeadline) FinishShowcase("recording deadline exceeded");
            return;
        }
        if (immersive)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) SetImmersive(false);
            return;
        }
        if (modal == null && (page == 0 || page == 1) && !ExplorerTyping() && Input.GetKeyDown(KeyCode.F)) SetImmersive(true);
    }

    // ------------------------------------------------------------------ recorder

    const int ShowcaseWidth = 1920, ShowcaseHeight = 1080, ShowcaseFps = 30;
    bool showcaseActive, showcaseFinished;
    float showcaseDeadline = float.MaxValue;
    string showcaseFolder;
    ShowcaseEncoder showcaseEncoder;
    readonly List<string> showcaseLog = new List<string>();
    readonly Dictionary<string, string> showcasePrefs = new Dictionary<string, string>();
    RectTransform showcaseCursor, showcaseRipple;
    RawImage showcaseRippleImage;
    Vector2 cursorPosition = new Vector2(1560f, 820f);

    static string ShowcaseArgument(string key)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == key) return args[i + 1];
        return null;
    }

    void BeginShowcaseIfRequested()
    {
        string folder = ShowcaseArgument("-showcase-record");
        if (string.IsNullOrEmpty(folder)) return;
        StartCoroutine(RunShowcase(Path.GetFullPath(folder), ShowcaseArgument("-showcase-ffmpeg"), ShowcaseArgument("-showcase-shots")));
    }

    IEnumerator RunShowcase(string folder, string ffmpeg, string only)
    {
        showcaseActive = true;
        showcaseFolder = folder;
        showcaseDeadline = Time.realtimeSinceStartup + 45f * 60f;
        Directory.CreateDirectory(folder);
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        // The recording starts from a clean planner; the visitor's own saved data is restored afterwards.
        foreach (string key in new[] { ItineraryKey, FavoritesKey, ItineraryLibraryKey })
        {
            showcasePrefs[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
            PlayerPrefs.DeleteKey(key);
        }
        itineraryStops.Clear(); itineraryLoaded = false; favoritePlaces = null;
        savedItineraries = new List<SavedItinerary>(); itineraryLibraryLoaded = false; itineraryLibraryAvailable = true;
        foreach (var module in FindObjectsOfType<BaseInputModule>()) module.enabled = false;
        if (Screen.width != ShowcaseWidth || Screen.height != ShowcaseHeight)
        {
            Screen.SetResolution(ShowcaseWidth, ShowcaseHeight, FullScreenMode.Windowed);
            for (int i = 0; i < 30; i++) yield return null;
        }
        showcaseLog.Add("screen " + Screen.width + "x" + Screen.height);
        if (string.IsNullOrEmpty(ffmpeg) || !File.Exists(ffmpeg)) { FinishShowcase("ffmpeg not found: " + ffmpeg); yield break; }
        float until = Time.realtimeSinceStartup + 45f;
        while (Time.realtimeSinceStartup < until && (news.Columns[0].Length == 0 || data.WeatherSummary.Contains("正在"))) yield return null;
        for (int attempt = 0; attempt < 3 && !data.WeatherAvailable; attempt++)
        {
            data.RefreshNow();
            float retry = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < retry && !data.WeatherAvailable) yield return null;
        }
        showcaseLog.Add("weather " + data.WeatherSummary);
        ShowPage(0);
        BuildShowcaseCursor();
        for (int i = 0; i < 20; i++) yield return null;

        var shots = new List<KeyValuePair<string, Func<IEnumerator>>>
        {
            new KeyValuePair<string, Func<IEnumerator>>("campus_hero", ShotCampusHero),
            new KeyValuePair<string, Func<IEnumerator>>("campus_flyover", ShotCampusFlyover),
            new KeyValuePair<string, Func<IEnumerator>>("library_orbit", ShotLibraryOrbit),
            new KeyValuePair<string, Func<IEnumerator>>("home_page", ShotHome),
            new KeyValuePair<string, Func<IEnumerator>>("explorer_search", ShotExplorerSearch),
            new KeyValuePair<string, Func<IEnumerator>>("explorer_category", ShotExplorerCategory),
            new KeyValuePair<string, Func<IEnumerator>>("explorer_topdown", ShotExplorerTopDown),
            new KeyValuePair<string, Func<IEnumerator>>("explorer_walk", ShotExplorerWalk),
            new KeyValuePair<string, Func<IEnumerator>>("immersive_mode", ShotImmersiveMode),
            new KeyValuePair<string, Func<IEnumerator>>("itinerary_plan", ShotItineraryPlan),
            new KeyValuePair<string, Func<IEnumerator>>("itinerary_tour", ShotItineraryTour),
            new KeyValuePair<string, Func<IEnumerator>>("data_pages", ShotDataPages),
            new KeyValuePair<string, Func<IEnumerator>>("mobility", ShotMobility),
            new KeyValuePair<string, Func<IEnumerator>>("calibration", ShotCalibration),
            new KeyValuePair<string, Func<IEnumerator>>("campus_outro", ShotCampusOutro)
        };
        bool tutorial = ShowcaseArgument("-showcase-set") == "tutorial";
        if (tutorial)
        {
            LoadTutorialTiming(ShowcaseArgument("-showcase-timing"));
            shots = TutorialShots();
        }
        var wanted = string.IsNullOrEmpty(only) ? null : new HashSet<string>(only.Split(','));
        for (int i = 0; i < shots.Count && !showcaseFinished; i++)
        {
            if (wanted != null && !wanted.Contains(shots[i].Key)) continue;
            string file = Path.Combine(folder, tutorial ? shots[i].Key + ".mp4" : (i + 1).ToString("00") + "_" + shots[i].Key + ".mp4");
            yield return RecordShot(file, ffmpeg, shots[i].Value());
        }
        FinishShowcase(null);
    }

    IEnumerator RecordShot(string file, string ffmpeg, IEnumerator body)
    {
        Time.captureDeltaTime = 1f / ShowcaseFps;
        yield return null;
        var encoder = new ShowcaseEncoder(ffmpeg, file, ShowcaseWidth, ShowcaseHeight, ShowcaseFps);
        showcaseEncoder = encoder;
        var capture = StartCoroutine(CaptureFrames(encoder));
        float start = Time.time;
        shotClock = start;
        beatStarts.Clear();
        while (!showcaseFinished)
        {
            object current;
            try
            {
                if (!body.MoveNext()) break;
                current = body.Current;
            }
            catch (Exception e)
            {
                showcaseLog.Add(Path.GetFileName(file) + " error: " + e.GetBaseException().Message);
                Debug.LogException(e);
                break;
            }
            yield return current;
        }
        yield return null;
        StopCoroutine(capture);
        showcaseEncoder = null;
        encoder.Close();
        showcaseLog.Add(Path.GetFileName(file) + " frames=" + encoder.Frames + " seconds=" + (Time.time - start).ToString("0.0") +
            (string.IsNullOrEmpty(encoder.Error) ? "" : " encoder: " + encoder.Error));
        if (beatStarts.Count > 0)
        {
            var record = new ShotRecord { name = Path.GetFileNameWithoutExtension(file), frames = encoder.Frames, beats = beatStarts.ToArray() };
            try { File.WriteAllText(Path.ChangeExtension(file, ".json"), JsonUtility.ToJson(record, true)); }
            catch (IOException) { }
        }
        Time.captureDeltaTime = 0f;
    }

    IEnumerator CaptureFrames(ShowcaseEncoder encoder)
    {
        var wait = new WaitForEndOfFrame();
        while (true)
        {
            yield return wait;
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            try { encoder.Write(frame); }
            finally { Destroy(frame); }
        }
    }

    void FinishShowcase(string error)
    {
        if (showcaseFinished) return;
        showcaseFinished = true;
        if (!string.IsNullOrEmpty(error)) showcaseLog.Add("error: " + error);
        if (showcaseEncoder != null) { showcaseEncoder.Close(); showcaseEncoder = null; }
        Time.captureDeltaTime = 0f;
        foreach (var pair in showcasePrefs)
        {
            if (pair.Value == null) PlayerPrefs.DeleteKey(pair.Key);
            else PlayerPrefs.SetString(pair.Key, pair.Value);
        }
        PlayerPrefs.Save();
        try { File.WriteAllLines(Path.Combine(showcaseFolder ?? ".", "showcase-log.txt"), showcaseLog.ToArray()); }
        catch (IOException) { }
        Debug.Log("[Showcase] " + string.Join(" | ", showcaseLog.ToArray()));
        Application.Quit(string.IsNullOrEmpty(error) ? 0 : 3);
    }

    // ------------------------------------------------------------------ shots

    Vector3 PlacePoint(string id)
    {
        Vector3 p = navigation.GetLabelPosition(id);
        return p == Vector3.zero ? navigation.CampusBounds.center : p;
    }

    float FitDistance()
    {
        navigation.ResetView();
        return navigation.OrbitDistance;
    }

    IEnumerator Orbit(Vector3 from, Vector3 to, float yaw0, float yaw1, float pitch0, float pitch1, float distance0, float distance1, float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / seconds);
            navigation.SetOrbit(Vector3.Lerp(from, to, k), Mathf.Lerp(yaw0, yaw1, k), Mathf.Lerp(pitch0, pitch1, k), Mathf.Lerp(distance0, distance1, k), true);
            yield return null;
        }
    }

    IEnumerator ShotCampusHero()
    {
        SetImmersive(true);
        Vector3 center = navigation.CampusBounds.center;
        float fit = FitDistance();
        yield return Orbit(center, center, -26f, 6f, 50f, 42f, fit * 0.74f, fit * 0.58f, 16f);
    }

    IEnumerator ShotCampusFlyover()
    {
        SetImmersive(true);
        Vector3 center = navigation.CampusBounds.center;
        float fit = FitDistance();
        yield return Orbit(center, PlacePoint("library"), 6f, 34f, 42f, 31f, fit * 0.58f, 300f, 12f);
    }

    IEnumerator ShotLibraryOrbit()
    {
        SetImmersive(true);
        Vector3 library = PlacePoint("library");
        yield return Orbit(library, library, 22f, 92f, 30f, 25f, 300f, 230f, 11f);
    }

    IEnumerator ShotHome()
    {
        SetImmersive(false);
        ShowPage(0);
        navigation.ResetView();
        navigation.AutoOrbitDegreesPerSecond = 2.2f;
        navigation.AutoOrbit = true;
        yield return Wait(2.5f);
        yield return MoveCursor(new Vector2(1500f, 548f), 0.9f);
        yield return Wait(2.2f);
        yield return MoveCursor(new Vector2(700f, 600f), 0.9f);
        yield return Wait(2.6f);
        navigation.AutoOrbit = false;
        navigation.AutoOrbitDegreesPerSecond = 3.5f;
    }

    IEnumerator ShotExplorerSearch()
    {
        SetImmersive(false);
        selectedPlaceId = ""; explorerQuery = ""; explorerCategory = "全部"; explorerOnlyLocated = false; explorerNotice = "";
        yield return Tap(FindButton(root, "02   校园漫游"));
        navigation.ResetView();
        yield return Wait(1.4f);
        yield return TypeInto(explorerSearch, "图书馆");
        yield return Wait(0.9f);
        yield return Tap(FirstDirectoryRow("图书馆"));
        yield return Wait(6.5f);
    }

    IEnumerator ShotExplorerCategory()
    {
        if (page != 1) ShowPage(1);
        yield return Tap(FindButton(pageRoot, "×"));
        yield return Wait(0.8f);
        yield return Tap(FindButton(pageRoot, "食堂"));
        yield return Wait(1.3f);
        yield return Tap(FirstDirectoryRow("第二食堂"));
        yield return Wait(5.5f);
    }

    IEnumerator ShotExplorerTopDown()
    {
        if (page != 1) ShowPage(1);
        yield return Tap(FindButton(pageRoot, "俯视地图"));
        yield return Wait(3.8f);
        yield return Tap(FindButton(pageRoot, "切换 3D"));
        yield return Wait(3.2f);
    }

    IEnumerator ShotExplorerWalk()
    {
        if (page != 1) ShowPage(1);
        navigation.ResetView();
        yield return Wait(1.2f);
        yield return Tap(FindButton(pageRoot, "步行 / 鸟瞰"));
        yield return Wait(0.6f);
        for (float t = 0f; t < 9f; t += Time.deltaTime)
        {
            navigation.StepVisitor(2.6f * Time.deltaTime, 2.2f * Time.deltaTime, 3f);
            yield return null;
        }
        yield return Tap(FindButton(pageRoot, "步行 / 鸟瞰"));
        yield return Wait(1.2f);
    }

    IEnumerator ShotImmersiveMode()
    {
        SetImmersive(false);
        if (page != 1) ShowPage(1);
        navigation.ResetView();
        yield return Wait(1.6f);
        yield return Tap(FindButton(pageRoot, "全屏浏览"));
        navigation.ResetView();
        navigation.AutoOrbitDegreesPerSecond = 5f;
        navigation.AutoOrbit = true;
        BuildImmersiveHud();
        yield return Wait(8f);
        navigation.AutoOrbitDegreesPerSecond = 3.5f;
        SetImmersive(false);
        yield return Wait(1.4f);
    }

    IEnumerator ShotItineraryPlan()
    {
        if (page != 1) ShowPage(1);
        navigation.ResetView();
        yield return Wait(0.8f);
        yield return Tap(FindButton(pageRoot, "校园行程  →"));
        yield return Wait(1.4f);
        yield return Tap(FindNamedButton(modal, "Itinerary preset 新生到校"));
        yield return Wait(2.2f);
        yield return Tap(FindRowButton(modal, "Itinerary stop canteen_2", "↑"));
        yield return Wait(2.4f);
        yield return Tap(FindButton(modal, "保存当前行程"));
        yield return Wait(0.8f);
        yield return TypeInto(modal == null ? null : modal.GetComponentInChildren<InputField>(), "报到日");
        yield return Wait(0.7f);
        yield return Tap(FindButton(modal, "保存"));
        yield return Wait(3.2f);
        yield return Tap(FindButton(modal, "返回校园行程"));
        yield return Wait(2f);
    }

    IEnumerator ShotItineraryTour()
    {
        if (modal == null) OpenItinerary();
        yield return Wait(0.8f);
        yield return Tap(FindButton(modal, "开始三维导览  →"));
        yield return Wait(5.6f);
        yield return Tap(FindButton(pageRoot, "下一站"));
        yield return Wait(5.6f);
        yield return Tap(FindButton(pageRoot, "下一站"));
        yield return Wait(5.4f);
        navigation.EndTour();
    }

    IEnumerator ShotDataPages()
    {
        SetImmersive(false);
        yield return Tap(FindButton(root, "03   数据通大"));
        yield return Wait(4.6f);
        yield return Tap(FindButton(root, "04   校园资讯"));
        yield return Wait(5.2f);
        yield return Tap(FindButton(root, "05   智慧服务"));
        yield return Wait(4f);
    }

    IEnumerator ShotMobility()
    {
        SetImmersive(false);
        yield return Tap(FindButton(root, "06   智慧交通"));
        yield return Wait(3.4f);
        yield return Tap(FindButton(pageRoot, "早高峰"));
        yield return Wait(4.2f);
        yield return Tap(FindButton(pageRoot, "安全通行"));
        yield return Wait(1.2f);
        var slider = pageRoot == null ? null : pageRoot.GetComponentInChildren<Slider>();
        if (slider != null)
        {
            var handle = slider.handleRect;
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                slider.value = Mathf.Round(Mathf.Lerp(3f, 31f, Mathf.SmoothStep(0f, 1f, t / 4f)));
                if (handle != null) PlaceCursor(ReferencePoint(handle) + new Vector2(4f, 6f));
                yield return null;
            }
        }
        yield return Wait(1.6f);
        yield return Tap(FindButton(pageRoot, "未开启  行人正在通过"));
        yield return Wait(2.6f);
    }

    IEnumerator ShotCalibration()
    {
        SetImmersive(false);
        if (page != 1) ShowPage(1);
        yield return Wait(0.6f);
        yield return Tap(FindButton(pageRoot, "空间配准核验"));
        yield return Wait(2.6f);
        var rows = modal == null ? new Button[0] : modal.GetComponentsInChildren<Button>();
        int anchors = 0;
        foreach (var row in rows)
        {
            var text = row.GetComponentInChildren<Text>();
            if (text == null || text.text.Length != 0) continue;
            if (++anchors == 2) { yield return Tap(row); break; }
        }
        yield return Wait(2.4f);
        yield return Tap(FindButton(modal, "在三维校园中定位  →"));
        yield return Wait(3.6f);
    }

    IEnumerator ShotCampusOutro()
    {
        CloseModal();
        SetImmersive(true);
        Vector3 center = navigation.CampusBounds.center;
        float fit = FitDistance();
        yield return Orbit(center, center, 0f, 16f, 46f, 52f, fit * 0.6f, fit * 0.72f, 11f);
    }

    // ------------------------------------------------------------------ tutorial

    // Buyer tutorial: every beat matches one narrated sentence; beat lengths come from the voice timing file.
    [Serializable] sealed class ShotRecord { public string name; public int frames; public float[] beats; }
    [Serializable] sealed class BeatTiming { public string id; public float[] beats; }
    [Serializable] sealed class BeatTimingFile { public BeatTiming[] steps; }
    readonly Dictionary<string, float[]> tutorialTiming = new Dictionary<string, float[]>();
    readonly List<float> beatStarts = new List<float>();
    float shotClock;

    void LoadTutorialTiming(string file)
    {
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) { showcaseLog.Add("timing file missing: " + file); return; }
        try
        {
            var doc = JsonUtility.FromJson<BeatTimingFile>(File.ReadAllText(file));
            if (doc != null && doc.steps != null)
                foreach (var step in doc.steps) if (!string.IsNullOrEmpty(step.id) && step.beats != null) tutorialTiming[step.id] = step.beats;
        }
        catch (Exception e) { showcaseLog.Add("timing file unreadable: " + e.Message); }
    }

    IEnumerator Beats(string id, params Func<IEnumerator>[] beats)
    {
        float[] known;
        tutorialTiming.TryGetValue(id, out known);
        if (known == null || known.Length != beats.Length) showcaseLog.Add("timing " + id + ": expected " + beats.Length + " beats");
        for (int i = 0; i < beats.Length && !showcaseFinished; i++)
        {
            float start = Time.time - shotClock;
            beatStarts.Add(start);
            float length = known != null && i < known.Length ? Mathf.Max(0.5f, known[i]) : 4f;
            if (beats[i] != null) yield return beats[i]();
            while (!showcaseFinished && Time.time - shotClock < start + length) yield return null;
        }
    }

    IEnumerator Chain(params Func<IEnumerator>[] steps)
    {
        foreach (var step in steps) if (step != null) yield return step();
    }

    IEnumerator Point(Button button)
    {
        if (button == null) { showcaseLog.Add("missing pointer target at " + Time.time.ToString("0.0")); yield break; }
        yield return MoveCursor(ReferencePoint(button.GetComponent<RectTransform>()) + new Vector2(10f, 8f), 0.7f);
    }

    Button FindButtonStarting(Transform scope, string prefix)
    {
        if (scope == null) return null;
        foreach (var button in scope.GetComponentsInChildren<Button>())
            foreach (var text in button.GetComponentsInChildren<Text>())
                if (text.text.StartsWith(prefix, StringComparison.Ordinal)) return button;
        return null;
    }

    IEnumerator OrbitTo(Vector3 pivot0, Vector3 pivot1, float yaw0, float yaw1, float pitch0, float pitch1, float d0, float d1, float seconds, Vector2 cursorFrom, Vector2 cursorTo)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / seconds);
            navigation.SetOrbit(Vector3.Lerp(pivot0, pivot1, k), Mathf.Lerp(yaw0, yaw1, k), Mathf.Lerp(pitch0, pitch1, k), Mathf.Lerp(d0, d1, k), true);
            PlaceCursor(Vector2.Lerp(cursorFrom, cursorTo, k));
            yield return null;
        }
    }

    IEnumerator ScrollDirectory(float from, float to, float seconds)
    {
        var scroll = directoryBody == null ? null : directoryBody.GetComponentInParent<ScrollRect>();
        if (scroll == null) { showcaseLog.Add("missing directory scroll"); yield break; }
        yield return MoveCursor(new Vector2(470f, 640f), 0.6f);
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (scroll == null) yield break;
            scroll.verticalNormalizedPosition = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }
        if (scroll != null) scroll.verticalNormalizedPosition = to;
    }

    List<KeyValuePair<string, Func<IEnumerator>>> TutorialShots()
    {
        var list = new List<KeyValuePair<string, Func<IEnumerator>>>();
        void Add(string id, Func<IEnumerator> body) { list.Add(new KeyValuePair<string, Func<IEnumerator>>(id, body)); }
        Add("u_layout", TutorialLayout);
        Add("u_home_stats", TutorialHomeStats);
        Add("u_home_map", TutorialHomeMap);
        Add("u_home_news", TutorialHomeNews);
        Add("u_home_services", TutorialHomeServices);
        Add("u_map_intro", TutorialMapIntro);
        Add("u_map_search", TutorialMapSearch);
        Add("u_map_card", TutorialMapCard);
        Add("u_map_actions", TutorialMapActions);
        Add("u_map_walk", TutorialMapWalk);
        Add("u_map_filters", TutorialMapFilters);
        Add("u_map_views", TutorialMapViews);
        Add("u_map_fullscreen", TutorialMapFullscreen);
        Add("u_map_tour", TutorialMapTour);
        Add("u_itin_open", TutorialItineraryOpen);
        Add("u_itin_edit", TutorialItineraryEdit);
        Add("u_itin_save", TutorialItinerarySave);
        Add("u_itin_library", TutorialItineraryLibrary);
        Add("u_itin_tour", TutorialItineraryTour);
        Add("u_facts", TutorialFacts);
        Add("u_news", TutorialNews);
        Add("u_services", TutorialServices);
        Add("u_mob_status", TutorialMobilityStatus);
        Add("u_mob_arrival", TutorialMobilityArrival);
        Add("u_mob_safety", TutorialMobilitySafety);
        Add("u_calibration", TutorialCalibration);
        Add("u_outro", TutorialOutro);
        return list;
    }

    IEnumerator TutorialLayout()
    {
        SetImmersive(false); CloseModal(); ShowPage(0);
        navigation.ResetView(); navigation.AutoOrbit = false;
        yield return Beats("u_layout",
            () => MoveCursor(new Vector2(980f, 620f), 1.2f),
            () => Chain(() => MoveCursor(new Vector2(118f, 276f), 0.8f), () => MoveCursor(new Vector2(118f, 626f), 2.2f)),
            () => Chain(() => MoveCursor(new Vector2(1180f, 48f), 0.9f), () => MoveCursor(new Vector2(1620f, 48f), 1.1f)),
            () => Tap(FindButton(root, "刷新公开信息  ↻")),
            () => MoveCursor(new Vector2(900f, 620f), 1f));
    }

    IEnumerator TutorialHomeStats()
    {
        if (page != 0) ShowPage(0);
        yield return Beats("u_home_stats",
            () => Chain(() => MoveCursor(new Vector2(420f, 300f), 0.8f), () => MoveCursor(new Vector2(1500f, 300f), 2.4f)),
            () => MoveCursor(new Vector2(1100f, 330f), 0.8f));
    }

    IEnumerator TutorialHomeMap()
    {
        if (page != 0) ShowPage(0);
        Vector3 center = navigation.CampusBounds.center;
        float fit = FitDistance();
        Vector3 side = center + new Vector3(fit * 0.10f, 0f, fit * 0.05f);
        yield return Beats("u_home_map",
            () => MoveCursor(new Vector2(640f, 640f), 0.9f),
            () => OrbitTo(center, center, -8f, 34f, 50f, 43f, fit, fit, 2.6f, new Vector2(560f, 640f), new Vector2(820f, 610f)),
            () => OrbitTo(center, center, 34f, 34f, 43f, 40f, fit, fit * 0.62f, 1.8f, new Vector2(820f, 610f), new Vector2(820f, 612f)),
            () => OrbitTo(center, side, 34f, 34f, 40f, 40f, fit * 0.62f, fit * 0.62f, 2f, new Vector2(820f, 612f), new Vector2(820f, 614f)),
            () => Chain(() => Run(navigation.ResetView), () => Wait(1.2f), () => Tap(FindButton(pageRoot, "图书馆") ?? FindButton(pageRoot, "图书馆  →")), () => Wait(1.8f), () => Run(CloseModal)),
            () => Chain(() => Point(FindButton(pageRoot, "全屏浏览")), () => Wait(0.4f), () => Point(FindButton(pageRoot, "步行 / 鸟瞰")), () => Wait(0.3f), () => Tap(FindButton(pageRoot, "复位视角"))));
    }

    IEnumerator Run(Action action) { action(); yield break; }

    IEnumerator TutorialHomeNews()
    {
        CloseModal();
        if (page != 0) ShowPage(0);
        var items = news.Columns[0];
        string first = items.Length > 0 ? items[0].title : null;
        yield return Beats("u_home_news",
            () => MoveCursor(new Vector2(1660f, 420f), 0.9f),
            () => first == null ? Wait(0.1f) : Tap(FindButton(pageRoot, first)),
            () => Point(FindButtonStarting(modal, "前往官网")),
            () => Tap(modal == null ? null : FindButton(modal, "关闭  ×")),
            () => Point(FindButton(pageRoot, "全部校园资讯  →")));
    }

    IEnumerator TutorialHomeServices()
    {
        if (page != 0) ShowPage(0);
        yield return Beats("u_home_services",
            () => Chain(() => Point(FindButton(pageRoot, services[0] + "  ↗")), () => Wait(0.5f), () => Point(FindButton(pageRoot, services[3] + "  ↗"))),
            () => Point(FindButton(pageRoot, services[1] + "  ↗")),
            () => MoveCursor(new Vector2(1660f, 900f), 0.9f));
    }

    IEnumerator TutorialMapIntro()
    {
        selectedPlaceId = ""; explorerQuery = ""; explorerCategory = "全部"; explorerOnlyLocated = false; explorerNotice = "";
        yield return Beats("u_map_intro",
            () => Chain(() => Tap(FindButton(root, "02   校园漫游")), () => Run(navigation.ResetView)),
            () => Chain(() => MoveCursor(new Vector2(480f, 560f), 0.9f), () => Wait(0.6f), () => MoveCursor(new Vector2(1300f, 560f), 1.2f)));
    }

    IEnumerator TutorialMapSearch()
    {
        if (page != 1) ShowPage(1);
        yield return Beats("u_map_search",
            () => TypeInto(explorerSearch, "图书馆"),
            () => MoveCursor(new Vector2(470f, 470f), 0.8f),
            () => Tap(FirstDirectoryRow("图书馆")));
    }

    IEnumerator TutorialMapCard()
    {
        yield return Beats("u_map_card",
            () => MoveCursor(new Vector2(470f, 400f), 0.8f),
            () => MoveCursor(new Vector2(470f, 640f), 0.8f),
            () => ScrollDirectory(1f, 0f, 2.6f),
            () => Point(FindButtonStarting(pageRoot, "查看校方资料")));
    }

    IEnumerator TutorialMapActions()
    {
        yield return Beats("u_map_actions",
            () => Chain(() => ScrollDirectory(0f, 1f, 1.2f), () => MoveCursor(new Vector2(470f, 448f), 0.6f)),
            () => Chain(() => Tap(FindButton(pageRoot, "加入行程")), () => Wait(1.6f), () => Run(() => { CloseModal(); RefreshExplorerDirectory(); })),
            () => Tap(CardButton("收藏")),
            () => Tap(CardButton("定位")));
    }

    // Buttons of the open building card; the category row also has a “收藏” chip.
    Button CardButton(string label)
    {
        var locate = FindButton(pageRoot, "定位");
        return locate != null ? FindButton(locate.transform.parent, label) : null;
    }

    IEnumerator TutorialMapWalk()
    {
        yield return Beats("u_map_walk",
            () => Tap(FindButton(pageRoot, "周边步行")),
            () => WalkAround(4.2f),
            () => Chain(() => Run(() => { navigation.SetWalkMode(false); ShowPage(1); }), () => Wait(0.4f)));
    }

    IEnumerator WalkAround(float seconds)
    {
        yield return MoveCursor(new Vector2(1060f, 600f), 0.5f);
        // Turn away from the facade first, then walk along it.
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            bool turning = t < seconds * 0.4f;
            navigation.StepVisitor((turning ? 0.4f : 2.2f) * Time.deltaTime, (turning ? 40f : -4f) * Time.deltaTime, 4f);
            PlaceCursor(new Vector2(1060f + (turning ? t / (seconds * 0.4f) * 90f : 90f), 600f));
            yield return null;
        }
    }

    IEnumerator TutorialMapFilters()
    {
        if (page != 1) ShowPage(1);
        yield return Beats("u_map_filters",
            () => Tap(FindButton(pageRoot, "← 返回建筑列表")),
            () => Tap(FindButton(pageRoot, "×")),
            () => Chain(() => Tap(FindButton(pageRoot, "食堂")), () => Wait(0.9f), () => Tap(FindButton(pageRoot, "教学"))),
            () => Tap(FindButton(pageRoot, "收藏")),
            () => Chain(() => Tap(FindButton(pageRoot, "全部")), () => Wait(0.5f), () => Tap(explorerLocationFilter)));
        if (explorerOnlyLocated) { explorerOnlyLocated = false; RefreshExplorerDirectory(); }
    }

    IEnumerator TutorialMapViews()
    {
        if (page != 1) ShowPage(1);
        yield return Beats("u_map_views",
            () => Chain(() => Run(navigation.ResetView), () => Wait(0.6f), () => Tap(FindButton(pageRoot, "俯视地图"))),
            () => Tap(FindButton(pageRoot, "切换 3D")),
            () => Tap(FindButton(pageRoot, "隐藏标签")),
            () => Tap(FindButton(pageRoot, "显示标签")),
            () => Tap(FindButton(pageRoot, "复位")));
    }

    IEnumerator TutorialMapFullscreen()
    {
        if (page != 1) ShowPage(1);
        yield return Beats("u_map_fullscreen",
            () => Chain(() => Tap(FindButton(pageRoot, "全屏浏览")), () => Run(() =>
            {
                navigation.ResetView(); navigation.AutoOrbitDegreesPerSecond = 5f; navigation.AutoOrbit = true; BuildImmersiveHud();
            })),
            () => Wait(0.2f),
            () => Run(() => { navigation.AutoOrbitDegreesPerSecond = 3.5f; SetImmersive(false); }));
    }

    IEnumerator TutorialMapTour()
    {
        if (page != 1) ShowPage(1);
        yield return Beats("u_map_tour",
            () => Tap(FindButton(pageRoot, "新生认识校园")),
            () => Chain(() => Tap(FindButton(pageRoot, "下一站")), () => Wait(1.6f), () => Tap(FindButton(pageRoot, "上一站"))),
            () => Tap(FindButton(pageRoot, "自动 / 暂停")),
            () => Tap(FindButton(pageRoot, "结束导览")));
        navigation.EndTour();
    }

    IEnumerator TutorialItineraryOpen()
    {
        if (page != 1) ShowPage(1);
        navigation.ResetView();
        yield return Beats("u_itin_open",
            () => Tap(FindButton(pageRoot, "校园行程  →")),
            () => MoveCursor(new Vector2(450f, 520f), 0.9f),
            () => Tap(FindNamedButton(modal, "Itinerary preset 新生到校")),
            () => Point(FindButtonStarting(modal, "从建筑目录选择")));
    }

    IEnumerator TutorialItineraryEdit()
    {
        if (modal == null) OpenItinerary();
        yield return Beats("u_itin_edit",
            () => Tap(FindRowButton(modal, "Itinerary stop canteen_2", "↑")),
            () => Tap(FindRowButton(modal, "Itinerary stop library", "移除")),
            () => MoveCursor(new Vector2(560f, 900f), 0.9f));
    }

    IEnumerator TutorialItinerarySave()
    {
        if (modal == null) OpenItinerary();
        yield return Beats("u_itin_save",
            () => Chain(() => Tap(FindButton(modal, "保存当前行程")), () => Wait(0.5f), () => TypeInto(modal == null ? null : modal.GetComponentInChildren<InputField>(), "报到日")),
            () => Tap(FindButton(modal, "保存")));
    }

    IEnumerator TutorialItineraryLibrary()
    {
        yield return Beats("u_itin_library",
            () => MoveCursor(new Vector2(560f, 420f), 0.9f),
            () => Chain(() => Point(FindButton(modal, "重命名")), () => Wait(0.6f), () => Point(FindButton(modal, "删除"))),
            () => Tap(FindButtonStarting(modal, "载入当前行程")));
    }

    IEnumerator TutorialItineraryTour()
    {
        if (modal == null) OpenItinerary();
        yield return Beats("u_itin_tour",
            () => Tap(FindButtonStarting(modal, "开始三维导览")),
            () => Wait(0.2f),
            () => Tap(FindButton(pageRoot, "下一站")),
            () => Wait(0.2f));
        navigation.EndTour();
    }

    IEnumerator TutorialFacts()
    {
        SetImmersive(false); CloseModal();
        yield return Beats("u_facts",
            () => Tap(FindButton(root, "03   数据通大")),
            () => MoveCursor(new Vector2(560f, 440f), 1f),
            () => Point(FindButtonStarting(pageRoot, "查看官方学校简介")));
    }

    IEnumerator TutorialNews()
    {
        yield return Beats("u_news",
            () => Tap(FindButton(root, "04   校园资讯")),
            () => Chain(() => Tap(FindButton(pageRoot, columnNames[1])), () => Wait(1.4f), () => Tap(FindButton(pageRoot, columnNames[2])), () => Wait(1.4f), () => Tap(FindButton(pageRoot, columnNames[0]))),
            () => Chain(() => Tap(FindButton(pageRoot, "阅读详情  →")), () => Wait(2.2f), () => Tap(modal == null ? null : FindButton(modal, "关闭  ×"))));
    }

    IEnumerator TutorialServices()
    {
        yield return Beats("u_services",
            () => Tap(FindButton(root, "05   智慧服务")),
            () => Chain(() => MoveCursor(new Vector2(500f, 330f), 0.8f), () => MoveCursor(new Vector2(1600f, 330f), 1.6f), () => MoveCursor(new Vector2(1600f, 610f), 0.8f), () => MoveCursor(new Vector2(500f, 610f), 1.6f)),
            () => Point(FindButton(pageRoot, "进入官方服务  ↗")));
    }

    IEnumerator TutorialMobilityStatus()
    {
        yield return Beats("u_mob_status",
            () => Tap(FindButton(root, "06   智慧交通")),
            () => Chain(() => Tap(FindButton(pageRoot, "早高峰")), () => Wait(1.4f), () => Tap(FindButton(pageRoot, "活动散场"))),
            () => Tap(FindButton(pageRoot, "来访车辆")),
            () => Tap(FindButton(pageRoot, "图书馆片区")),
            () => Chain(() => Tap(FindButton(pageRoot, "暂停演示")), () => Wait(1.2f), () => Tap(FindButton(pageRoot, "重新演示"))),
            () => MoveCursor(new Vector2(900f, 560f), 1f));
    }

    IEnumerator TutorialMobilityArrival()
    {
        yield return Beats("u_mob_arrival",
            () => Tap(FindButton(pageRoot, "到校助手")),
            () => Chain(() => Tap(FindButton(pageRoot, "体育馆")), () => Wait(0.8f), () => Tap(FindButtonStarting(pageRoot, "在三维校园查看")), () => Wait(2.6f),
                        () => Run(() => { ShowPage(5); var tab = FindButton(pageRoot, "到校助手"); if (tab != null) tab.onClick.Invoke(); })),
            () => Chain(() => Tap(FindButtonStarting(pageRoot, "待确认")), () => Wait(0.5f), () => Tap(FindButtonStarting(pageRoot, "待确认")), () => Wait(0.5f), () => Tap(FindButtonStarting(pageRoot, "待确认"))));
    }

    IEnumerator TutorialMobilitySafety()
    {
        yield return Beats("u_mob_safety",
            () => Tap(FindButton(pageRoot, "安全通行")),
            () => MoveCursor(new Vector2(1450f, 420f), 0.9f),
            () => DragSpeedSlider(3f, 31f, 3.4f),
            () => Chain(() => Tap(FindButton(pageRoot, "未开启  行人正在通过")), () => Wait(1f), () => Tap(FindButton(pageRoot, "未开启  雨天 / 低能见度"))),
            () => MoveCursor(new Vector2(1450f, 760f), 1f));
    }

    IEnumerator DragSpeedSlider(float from, float to, float seconds)
    {
        var slider = pageRoot == null ? null : pageRoot.GetComponentInChildren<Slider>();
        if (slider == null) { showcaseLog.Add("missing speed slider"); yield break; }
        var handle = slider.handleRect;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (slider == null) yield break;
            slider.value = Mathf.Round(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds)));
            if (handle != null) PlaceCursor(ReferencePoint(handle) + new Vector2(4f, 6f));
            yield return null;
        }
    }

    IEnumerator TutorialCalibration()
    {
        yield return Beats("u_calibration",
            () => Chain(() => Tap(FindButton(root, "02   校园漫游")), () => Wait(0.6f), () => Tap(FindButton(pageRoot, "空间配准核验"))),
            () => Tap(SecondAnchorRow()),
            () => Tap(FindButtonStarting(modal, "在三维校园中定位")));
        CloseModal();
    }

    Button SecondAnchorRow()
    {
        if (modal == null) return null;
        int anchors = 0;
        foreach (var row in modal.GetComponentsInChildren<Button>())
        {
            var text = row.GetComponentInChildren<Text>();
            if (text == null || text.text.Length != 0) continue;
            if (++anchors == 2) return row;
        }
        return null;
    }

    IEnumerator TutorialOutro()
    {
        CloseModal();
        SetImmersive(true);
        Vector3 center = navigation.CampusBounds.center;
        float fit = FitDistance();
        yield return Beats("u_outro",
            () => Orbit(center, center, 0f, 9f, 46f, 49f, fit * 0.6f, fit * 0.66f, 4f),
            () => Orbit(center, center, 9f, 16f, 49f, 52f, fit * 0.66f, fit * 0.72f, 3f));
    }

    // ------------------------------------------------------------------ pointer helpers

    IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
    }

    Button FindButton(Transform scope, string label)
    {
        if (scope == null) return null;
        foreach (var button in scope.GetComponentsInChildren<Button>())
        {
            var text = button.GetComponentInChildren<Text>();
            if (text != null && text.text == label) return button;
        }
        return null;
    }

    Button FindNamedButton(Transform scope, string objectName)
    {
        if (scope == null) return null;
        foreach (var button in scope.GetComponentsInChildren<Button>())
            if (button.gameObject.name == objectName) return button;
        return null;
    }

    Button FindRowButton(Transform scope, string rowName, string label)
    {
        if (scope == null) return null;
        foreach (var rect in scope.GetComponentsInChildren<RectTransform>())
            if (rect.gameObject.name == rowName) return FindButton(rect, label);
        return null;
    }

    Button FirstDirectoryRow(string name)
    {
        if (directoryBody == null) return null;
        foreach (var button in directoryBody.GetComponentsInChildren<Button>())
            foreach (var text in button.GetComponentsInChildren<Text>())
                if (text.text == name) return button;
        return null;
    }

    Vector2 ReferencePoint(RectTransform rect)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector3 center = (corners[0] + corners[2]) * 0.5f;
        return new Vector2(center.x / Screen.width * 1920f, (1f - center.y / Screen.height) * 1080f);
    }

    IEnumerator Tap(Button button)
    {
        if (button == null) { showcaseLog.Add("missing button at " + Time.time.ToString("0.0")); yield break; }
        Vector2 target = ReferencePoint(button.GetComponent<RectTransform>());
        yield return MoveCursor(target + new Vector2(6f, 8f), 0.6f);
        if (button == null) yield break;
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        yield return Wait(0.2f);
        if (button == null) yield break;
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
        StartCoroutine(Ripple(target + new Vector2(6f, 8f)));
        yield return Wait(0.12f);
        if (button == null) yield break;
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        if (button != null) ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerExitHandler);
    }

    IEnumerator TypeInto(InputField field, string value)
    {
        if (field == null) { showcaseLog.Add("missing input field at " + Time.time.ToString("0.0")); yield break; }
        Vector2 target = ReferencePoint(field.GetComponent<RectTransform>());
        yield return MoveCursor(new Vector2(target.x - field.GetComponent<RectTransform>().rect.width * 0.3f, target.y + 6f), 0.6f);
        StartCoroutine(Ripple(cursorPosition));
        yield return Wait(0.35f);
        for (int i = 1; i <= value.Length && field != null; i++)
        {
            field.text = value.Substring(0, i);
            yield return Wait(0.2f);
        }
    }

    IEnumerator MoveCursor(Vector2 target, float seconds)
    {
        if (showcaseCursor == null) yield break;
        Vector2 start = cursorPosition;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / seconds);
            Vector2 lift = new Vector2(0f, -Mathf.Sin(k * Mathf.PI) * Mathf.Min(60f, (target - start).magnitude * 0.12f));
            PlaceCursor(Vector2.Lerp(start, target, k) + lift);
            yield return null;
        }
        PlaceCursor(target);
    }

    void PlaceCursor(Vector2 position)
    {
        cursorPosition = position;
        if (showcaseCursor != null) showcaseCursor.anchoredPosition = new Vector2(position.x, -position.y);
    }

    IEnumerator Ripple(Vector2 at)
    {
        if (showcaseRipple == null) yield break;
        for (float t = 0f; t < 0.45f; t += Time.deltaTime)
        {
            float k = t / 0.45f;
            float size = Mathf.Lerp(14f, 70f, k);
            showcaseRipple.sizeDelta = new Vector2(size, size);
            showcaseRipple.anchoredPosition = new Vector2(at.x, -at.y);
            showcaseRippleImage.color = new Color(Accent.r, Accent.g, Accent.b, (1f - k) * 0.9f);
            yield return null;
        }
        showcaseRippleImage.color = Color.clear;
    }

    void BuildShowcaseCursor()
    {
        var go = new GameObject("Showcase Pointer", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var layer = go.GetComponent<RectTransform>();
        showcaseRipple = Rect(layer, "Ripple", 0, 0, 40, 40);
        showcaseRipple.pivot = new Vector2(0.5f, 0.5f);
        showcaseRippleImage = showcaseRipple.gameObject.AddComponent<RawImage>();
        showcaseRippleImage.texture = RingTexture();
        showcaseRippleImage.color = Color.clear;
        showcaseRippleImage.raycastTarget = false;
        showcaseCursor = Rect(layer, "Pointer", 0, 0, 30, 44);
        var image = showcaseCursor.gameObject.AddComponent<RawImage>();
        image.texture = PointerTexture();
        image.raycastTarget = false;
        PlaceCursor(cursorPosition);
    }

    static Texture2D PointerTexture()
    {
        const int width = 30, height = 44, samples = 4;
        var shape = new[] { new Vector2(2, 2), new Vector2(2, 36), new Vector2(10, 29), new Vector2(15.5f, 41), new Vector2(21, 38.5f), new Vector2(15.5f, 27), new Vector2(25.5f, 27) };
        var pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int inside = 0, edge = 0;
            for (int sy = 0; sy < samples; sy++)
            for (int sx = 0; sx < samples; sx++)
            {
                var p = new Vector2(x + (sx + 0.5f) / samples, y + (sy + 0.5f) / samples);
                if (InsidePolygon(p, shape)) inside++;
                else if (EdgeDistance(p, shape) < 1.7f) edge++;
            }
            float fill = inside / (float)(samples * samples), outline = edge / (float)(samples * samples);
            float alpha = Mathf.Clamp01(fill + outline);
            Color color = Color.Lerp(new Color(0.05f, 0.08f, 0.11f), Color.white, alpha > 0f ? fill / alpha : 0f);
            color.a = alpha;
            pixels[(height - 1 - y) * width + x] = color;
        }
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    static Texture2D RingTexture()
    {
        const int size = 96;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).magnitude / (size / 2f);
            float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.12f);
            pixels[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    static bool InsidePolygon(Vector2 p, Vector2[] polygon)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            if ((polygon[i].y > p.y) != (polygon[j].y > p.y) &&
                p.x < (polygon[j].x - polygon[i].x) * (p.y - polygon[i].y) / (polygon[j].y - polygon[i].y) + polygon[i].x)
                inside = !inside;
        return inside;
    }

    static float EdgeDistance(Vector2 p, Vector2[] polygon)
    {
        float best = float.MaxValue;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Vector2 a = polygon[j], b = polygon[i], ab = b - a;
            float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            best = Mathf.Min(best, (a + ab * k - p).magnitude);
        }
        return best;
    }

    sealed class ShowcaseEncoder
    {
        readonly string ffmpeg, file;
        readonly int width, height, fps;
        Process process;
        Stream input;
        byte[] buffer;
        public int Frames { get; private set; }
        public string Error { get; private set; }

        public ShowcaseEncoder(string ffmpeg, string file, int width, int height, int fps)
        {
            this.ffmpeg = ffmpeg; this.file = file; this.width = width; this.height = height; this.fps = fps;
        }

        public void Write(Texture2D frame)
        {
            if (Error != null || frame == null) return;
            try
            {
                if (process == null) Start(frame);
                var data = frame.GetRawTextureData<byte>();
                if (buffer == null || buffer.Length != data.Length) buffer = new byte[data.Length];
                data.CopyTo(buffer);
                input.Write(buffer, 0, buffer.Length);
                Frames++;
            }
            catch (Exception e) { Error = e.GetBaseException().Message; }
        }

        void Start(Texture2D frame)
        {
            string format;
            switch (frame.format)
            {
                case TextureFormat.RGBA32: format = "rgba"; break;
                case TextureFormat.ARGB32: format = "argb"; break;
                case TextureFormat.BGRA32: format = "bgra"; break;
                case TextureFormat.RGB24: format = "rgb24"; break;
                default: throw new NotSupportedException("screen capture format " + frame.format);
            }
            string filter = "vflip";
            if (frame.width != width || frame.height != height)
                filter += ",scale=" + width + ":" + height + ":force_original_aspect_ratio=decrease:flags=lanczos,pad=" + width + ":" + height + ":(ow-iw)/2:(oh-ih)/2";
            string arguments = "-hide_banner -loglevel error -y -f rawvideo -pix_fmt " + format + " -video_size " + frame.width + "x" + frame.height +
                " -framerate " + fps + " -i pipe:0 -an -vf " + filter + " -c:v libx264 -preset veryfast -crf 16 -pix_fmt yuv420p -movflags +faststart \"" + file + "\"";
            var info = new ProcessStartInfo(ffmpeg, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
            process = Process.Start(info);
            input = process.StandardInput.BaseStream;
        }

        public void Close()
        {
            if (process == null) return;
            try { input.Flush(); input.Close(); } catch (Exception e) { Error = Error ?? e.Message; }
            try { if (!process.WaitForExit(120000)) { process.Kill(); Error = Error ?? "ffmpeg timeout"; } }
            catch (Exception e) { Error = Error ?? e.Message; }
            process = null;
        }
    }
}
