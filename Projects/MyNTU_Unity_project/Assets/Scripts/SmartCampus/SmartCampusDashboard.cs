using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

// A single, responsive presentation layer. The campus model and original scenes
// remain editable; public information is supplied by separate data services.
public sealed partial class SmartCampusDashboard : MonoBehaviour
{
    static readonly Color Ink = new Color32(12, 21, 33, 255);
    static readonly Color Panel = new Color32(20, 33, 48, 255);
    static readonly Color Raised = new Color32(27, 43, 59, 255);
    static readonly Color Muted = new Color32(143, 163, 182, 255);
    static readonly Color White = new Color32(233, 240, 245, 255);
    static readonly Color Accent = new Color32(85, 218, 190, 255);
    static readonly Color Line = new Color32(42, 61, 78, 255);
    Font font;
    RectTransform root, pageRoot, mapArea, modal;
    Text clockLabel, weatherLabel, statusLabel;
    CampusLiveData data;
    CampusNewsFeed news;
    CampusNavigation navigation;
    Camera backgroundCamera;
    readonly List<Button> navButtons = new List<Button>();
    readonly Dictionary<string, RectTransform> landmarkLabels = new Dictionary<string, RectTransform>();
    readonly Dictionary<string, Texture2D> photos = new Dictionary<string, Texture2D>();
    readonly HashSet<string> pendingPhotos = new HashSet<string>();
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    int page, newsColumn;
    float nextClock;
    bool rebuild;
    readonly string[] columnNames = { "通大要闻", "校园看点", "媒体看通大" };
    readonly string[] services = { "智慧通大", "图书馆", "学术资源", "校园邮箱", "信息化服务", "正版软件" };
    readonly string[] serviceUrls = { "https://e.ntu.edu.cn/", "https://lib.ntu.edu.cn/", "https://carsi.ntu.edu.cn/", "https://mail.ntu.edu.cn/", "https://met.ntu.edu.cn/261/list.htm", "https://software.ntu.edu.cn/" };
    readonly string[] serviceDescriptions = { "融合门户 · 统一身份认证", "馆藏检索 · 阅读与学习", "校外访问 · 学术数据库", "师生邮件 · 校园沟通", "校园网络 · 服务与支持", "软件授权 · 学习与科研" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded -= OnScene;
        SceneManager.sceneLoaded += OnScene;
        Install();
    }
    static void OnScene(Scene scene, LoadSceneMode mode) { Install(); }
    static void Install()
    {
        if (SceneManager.GetActiveScene().name != "NTU UI" || FindObjectOfType<SmartCampusDashboard>() != null) return;
        new GameObject("SmartCampusDashboard").AddComponent<SmartCampusDashboard>();
    }
    void Start()
    {
        font = Resources.Load<Font>("SmartCampus/NotoSansCJKsc-Regular") ?? NTUIFont.Chinese;
        var legacy = GameObject.Find("MainCanvas");
        if (legacy != null) legacy.SetActive(false);
        if (FindObjectOfType<EventSystem>() == null) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        data = CampusLiveData.Ensure();
        news = gameObject.AddComponent<CampusNewsFeed>();
        navigation = gameObject.AddComponent<CampusNavigation>();
        navigation.LandmarkSelected += ShowLandmark;
        navigation.PlaceSelected += ExplorerPlaceSelected;
        data.Changed += Changed;
        news.Changed += Changed;
        var bg = new GameObject("DashboardBackground", typeof(Camera));
        bg.transform.SetParent(transform);
        backgroundCamera = bg.GetComponent<Camera>();
        backgroundCamera.clearFlags = CameraClearFlags.SolidColor;
        backgroundCamera.backgroundColor = Ink;
        backgroundCamera.cullingMask = 0;
        backgroundCamera.depth = -100;
        var canvasGo = new GameObject("Campus Interface", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        root = canvasGo.GetComponent<RectTransform>();
        BuildShell();
        ShowPage(0);
        Debug.Log("SmartCampusDashboard: 智慧通大新版界面已就绪。");
        BeginShowcaseIfRequested();
    }
    void Changed() { if (page != 1 && page != 5) rebuild = true; }
    void Update()
    {
        if (root == null) return;
        if (Time.unscaledTime >= nextClock)
        {
            nextClock = Time.unscaledTime + 1;
            clockLabel.text = DateTime.Now.ToString("yyyy.MM.dd  ddd   HH:mm:ss");
            weatherLabel.text = data.WeatherSummary;
            statusLabel.text = data.WeatherStatus + " · " + data.WeatherUpdatedAt;
        }
        if (rebuild && modal == null) { rebuild = false; ShowPage(page); }
        if (Input.GetKeyDown(KeyCode.Escape) && modal != null) CloseModal();
        UpdateImmersiveKeys();
        UpdateMobilityUI();
    }
    void LateUpdate()
    {
        if (navigation == null || navigation.ViewCamera == null) return;
        if (UpdateImmersive()) return;
        bool visible = mapArea != null && (page == 0 || page == 1);
        navigation.InputEnabled = visible && modal == null && !ExplorerTyping() && !showcaseActive;
        navigation.ViewCamera.enabled = visible;
        if (!visible) return;
        var corners = new Vector3[4];
        mapArea.GetWorldCorners(corners);
        navigation.SetViewport(new Rect(corners[0].x / Screen.width, corners[0].y / Screen.height,
            (corners[2].x - corners[0].x) / Screen.width, (corners[2].y - corners[0].y) / Screen.height));
        foreach (var pair in landmarkLabels)
        {
            Vector3 position;
            if (!navigation.Landmarks.TryGetValue(pair.Key, out position)) continue;
            Vector3 screen = navigation.ViewCamera.WorldToScreenPoint(position);
            bool shown = !navigation.IsWalkMode && screen.z > 0 && navigation.ViewCamera.pixelRect.Contains(screen);
            pair.Value.gameObject.SetActive(shown);
            if (!shown) continue;
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(pageRoot, screen, null, out local);
            pair.Value.anchoredPosition = local + new Vector2(-45, 36);
        }
        UpdateExplorerLabels();
    }
    void BuildShell()
    {
        Box(root, "Sidebar", 0, 0, 224, 1080, new Color32(15, 26, 40, 255));
        Box(root, "BrandMark", 30, 38, 42, 4, Accent);
        Label(root, "通大", 30, 48, 165, 65, 38, White, FontStyle.Bold);
        Label(root, "SMART CAMPUS", 32, 112, 170, 24, 14, Accent);
        Label(root, "数字校园 · 服务与探索", 32, 151, 170, 28, 14, Muted);
        Box(root, "SidebarRule", 30, 210, 164, 1, Line);
        string[] names = { "校园总览", "校园漫游", "数据通大", "校园资讯", "智慧服务", "智慧交通" };
        for (int i = 0; i < names.Length; i++)
        {
            int n = i;
            var b = Button(root, "0" + (i + 1) + "   " + names[i], 20, 248 + i * 70, 184, 56, () => ShowPage(n), Panel, 19);
            navButtons.Add(b);
        }
        Label(root, "NANTONG\nUNIVERSITY", 32, 832, 175, 65, 22, White, FontStyle.Bold);
        Label(root, "始于 1912\n祈通中西 · 力求精进", 32, 917, 170, 64, 15, Muted);
        Label(root, "校园公开信息展示", 32, 1025, 170, 22, 12, Muted);
        Box(root, "Header", 224, 0, 1696, 112, Ink);
        Label(root, "智慧通大", 254, 25, 320, 40, 28, White, FontStyle.Bold);
        Label(root, "CAMPUS INTELLIGENCE / 南通大学", 256, 72, 530, 24, 12, Muted);
        weatherLabel = Label(root, "南通 · 正在获取天气", 1040, 25, 405, 32, 18, White);
        statusLabel = Label(root, "", 1040, 63, 420, 34, 11, Muted);
        clockLabel = Label(root, "", 1470, 30, 420, 32, 18, White);
        Button(root, "刷新公开信息  ↻", 1660, 71, 224, 30, () => { data.RefreshNow(); news.RefreshNow(); }, Raised, 13);
        Box(root, "HeaderRule", 254, 111, 1630, 1, Line);
    }
    void ShowPage(int index)
    {
        if (index != 1 && navigation != null) navigation.PauseTour();
        rebuild = false;
        page = index;
        CloseModal();
        if (pageRoot != null) { pageRoot.gameObject.SetActive(false); Destroy(pageRoot.gameObject); }
        pageRoot = Rect(root, "Page", 224, 112, 1696, 968);
        mapArea = null;
        landmarkLabels.Clear();
        ClearExplorerReferences();
        ClearMobilityReferences();
        for (int i = 0; i < navButtons.Count; i++)
        {
            navButtons[i].image.color = i == page ? new Color32(37, 78, 80, 255) : Panel;
            navButtons[i].GetComponentInChildren<Text>().color = i == page ? Accent : Muted;
        }
        if (page == 0) Overview();
        else if (page == 1) Roam();
        else if (page == 2) Statistics();
        else if (page == 3) NewsPage();
        else if (page == 4) Services();
        else Traffic();
    }
    void Heading(string title, string subtitle)
    {
        Label(pageRoot, title, 30, 24, 1250, 48, 32, White, FontStyle.Bold);
        Label(pageRoot, subtitle, 32, 79, 1530, 30, 15, Muted);
    }
    void Overview()
    {
        Heading("一座校园，连接知识与生活", "CAMPUS OVERVIEW   /   啬园校区三维场景 · 校方公开信息 · 一站式服务入口");
        Button(pageRoot, "校园行程  →", 1418, 35, 248, 52, OpenItinerary, new Color32(27, 88, 79, 255), 19);
        for (int i = 0; i < Mathf.Min(4, data.Stats.Length); i++) StatCard(pageRoot, data.Stats[i], 30 + i * 415, 128, 395, 122);
        Map(30, 274, 1180, 444, false);
        Box(pageRoot, "NewsRail", 1234, 274, 432, 444, Panel);
        Label(pageRoot, "校园正在发生", 1258, 294, 365, 37, 23, White, FontStyle.Bold);
        Label(pageRoot, "通大要闻 / " + news.ColumnUpdatedAt[0], 1260, 338, 365, 24, 12, Muted);
        var items = news.Columns[0];
        if (items.Length == 0) Label(pageRoot, news.Status, 1260, 390, 360, 95, 17, Muted);
        for (int i = 0; i < Mathf.Min(3, items.Length); i++)
        {
            var item = items[i]; float y = 378 + i * 92;
            Label(pageRoot, item.date, 1260, y, 360, 20, 12, Accent);
            Button(pageRoot, item.title, 1250, y + 23, 385, 59, () => ShowArticle(item), Panel, 16);
            Box(pageRoot, "NewsRule", 1260, y + 86, 360, 1, Line);
        }
        Button(pageRoot, "全部校园资讯  →", 1260, 672, 358, 30, () => ShowPage(3), Raised, 14);
        Box(pageRoot, "ServiceStrip", 30, 742, 1180, 180, Panel);
        Label(pageRoot, "让校园服务触手可及", 56, 760, 700, 36, 23, White, FontStyle.Bold);
        for (int i = 0; i < 4; i++)
        {
            int n = i;
            Button(pageRoot, services[i] + "  ↗", 56 + i * 285, 814, 260, 54, () => OpenService(n), Raised, 18);
            Label(pageRoot, serviceDescriptions[i], 60 + i * 285, 878, 264, 25, 12, Muted);
        }
        Box(pageRoot, "SourceCard", 1234, 742, 432, 180, Panel);
        Label(pageRoot, "可信公开信息", 1260, 760, 360, 34, 21, White, FontStyle.Bold);
        Label(pageRoot, "学校简介 · " + data.StatsSourceDate + "\n" + data.StatsStatus + "\n" + news.Status, 1260, 809, 365, 90, 13, Muted);
        Footer();
    }
    void StatCard(RectTransform parent, CampusLiveData.CampusStat s, float x, float y, float w, float h)
    {
        Box(parent, "Stat " + s.Key, x, y, w, h, Panel);
        Box(parent, "Accent", x, y + 20, 3, 26, Accent);
        Label(parent, s.Label, x + 23, y + 15, w - 46, 26, 15, Muted);
        Label(parent, s.Value, x + 23, y + 43, w - 105, 66, 36, White, FontStyle.Bold);
        Label(parent, s.Unit, x + w - 88, y + 65, 72, 26, 14, Accent);
    }
    void Map(float x, float y, float w, float h, bool large)
    {
        Box(pageRoot, "MapHeader", x, y, w, 58, Panel);
        Label(pageRoot, "啬园校区  /  数字校园", x + 20, y + 13, 600, 33, 21, White, FontStyle.Bold);
        Button(pageRoot, "全屏浏览", x + w - 348, y + 13, 104, 32, () => SetImmersive(true), Raised, 13);
        Button(pageRoot, "复位视角", x + w - 232, y + 13, 104, 32, () => navigation.ResetView(), Raised, 13);
        Button(pageRoot, "步行 / 鸟瞰", x + w - 116, y + 13, 104, 32, () => { navigation.SetWalkMode(!navigation.IsWalkMode); ShowPage(page); }, Raised, 13);
        mapArea = Rect(pageRoot, "CampusViewport", x, y + 58, w, h - 102);
        foreach (var landmark in navigation.Landmarks)
        {
            string name = landmark.Key;
            var marker = Button(pageRoot, name, 0, 0, 90, 30, () => navigation.FocusLandmark(name), new Color32(24, 68, 77, 238), 12);
            landmarkLabels[name] = marker.GetComponent<RectTransform>();
        }
        Box(pageRoot, "MapFooter", x, y + h - 44, w, 44, Panel);
        Label(pageRoot, "右键拖动旋转 · 滚轮缩放 · WASD移动 · 点击地标查看详情 · F 全屏", x + 18, y + h - 37, w - 180, 29, 12, Muted);
        Button(pageRoot, "图书馆  →", x + w - 140, y + h - 36, 124, 29, () => navigation.FocusLandmark("图书馆"), Raised, 13);
    }
    void Roam()
    {
        BuildCampusExplorer();
    }
    void Statistics()
    {
        Heading("数据里的通大", "UNIVERSITY FACTS   /   官方学校简介 · " + data.StatsSourceDate + " · " + data.StatsStatus);
        for (int i = 0; i < data.Stats.Length && i < 12; i++)
        {
            int col = i % 3, row = i / 3;
            var s = data.Stats[i];
            float x = 30 + col * 554, y = 138 + row * 195;
            StatCard(pageRoot, s, x, y, 528, 128);
            Label(pageRoot, s.Detail, x + 22, y + 132, 480, 46, 13, Muted);
        }
        Box(pageRoot, "Source", 30, 744, 1636, 176, Panel);
        Label(pageRoot, "数据口径与来源", 55, 764, 500, 36, 24, White, FontStyle.Bold);
        Label(pageRoot, "展示南通大学官网公布的学校规模与学科信息。统计数据随学校公开更新，非实时在校人数或传感器读数。\n本科生等指标包含范围以官网为准；网络不可用时保留带日期的官方快照。最近获取：" + data.StatsFetchedAt, 55, 812, 1220, 82, 16, Muted);
        Button(pageRoot, "查看官方学校简介  ↗", 1340, 817, 290, 50, () => Application.OpenURL(CampusLiveData.StatsSourceUrl), Raised, 17);
        Footer();
    }
    void NewsPage()
    {
        Heading("与校园保持同步", "CAMPUS STORIES   /   南通大学新闻网 · " + news.ColumnStatus[newsColumn] + " · " + news.ColumnUpdatedAt[newsColumn]);
        for (int i = 0; i < 3; i++) { int n = i; Button(pageRoot, columnNames[i], 30 + i * 230, 128, 210, 46, () => { newsColumn = n; ShowPage(3); }, newsColumn == i ? new Color32(37, 78, 80, 255) : Raised, 17); }
        var items = news.Columns[newsColumn];
        if (items.Length == 0) Label(pageRoot, "正在连接南通大学新闻网…\n" + news.Status, 45, 250, 1400, 110, 23, Muted);
        for (int i = 0; i < Mathf.Min(4, items.Length); i++)
        {
            var item = items[i]; float x = 30 + (i % 2) * 830, y = 202 + (i / 2) * 350;
            Box(pageRoot, "Article", x, y, 806, 326, Panel);
            var photo = Photo(pageRoot, x + 18, y + 18, 310, 211);
            StartCoroutine(LoadPhoto(item.imageUrl, photo));
            Label(pageRoot, item.date + "  /  " + columnNames[newsColumn], x + 352, y + 23, 428, 27, 13, Accent);
            Label(pageRoot, item.title, x + 352, y + 68, 422, 100, 23, White, FontStyle.Bold);
            Label(pageRoot, item.summary, x + 352, y + 184, 422, 92, 15, Muted);
            Button(pageRoot, "阅读详情  →", x + 18, y + 252, 310, 48, () => ShowArticle(item), Raised, 16);
        }
        Footer();
    }
    void Services()
    {
        Heading("一个入口，连接校园服务", "CAMPUS SERVICES   /   南通大学官方站点 · 需要登录的服务将在浏览器中进行统一认证");
        for (int i = 0; i < services.Length; i++)
        {
            int n = i; float x = 30 + (i % 3) * 554, y = 140 + (i / 3) * 280;
            Box(pageRoot, "Service", x, y, 528, 250, Panel);
            Label(pageRoot, "0" + (i + 1) + "   /   CONNECT", x + 26, y + 23, 450, 27, 13, Accent);
            Label(pageRoot, services[i], x + 26, y + 68, 450, 50, 30, White, FontStyle.Bold);
            Label(pageRoot, serviceDescriptions[i], x + 26, y + 128, 450, 36, 17, Muted);
            Button(pageRoot, "进入官方服务  ↗", x + 26, y + 184, 474, 43, () => OpenService(n), Raised, 16);
        }
        Box(pageRoot, "ServiceNote", 30, 730, 1636, 186, Panel);
        Label(pageRoot, "面向学习、科研与校园生活", 58, 750, 1460, 47, 27, White, FontStyle.Bold);
        Label(pageRoot, "汇集融合门户、图书馆、学术数据库、校园邮箱与信息化服务，帮助师生快速抵达所需应用。\n访问权限、预约、账号认证及可用服务以各校方平台页面为准。", 58, 814, 1500, 76, 18, Muted);
        Footer();
    }
    void Footer() { Label(pageRoot, "NANTONG UNIVERSITY   ·   智慧校园探索与服务", 32, 940, 1100, 22, 11, Muted); }
    void Traffic()
    {
        BuildCampusMobility();
    }
    void OpenService(int index) { Application.OpenURL(serviceUrls[index]); }
    void ShowLandmark(string place)
    {
        CloseModal();
        modal = Modal(place + " · 校园地标", 1040, 590);
        Label(modal, place == "图书馆" ? "通往知识的入口" : "啬园校区 · " + place, 42, 114, 946, 54, 32, White, FontStyle.Bold);
        Label(modal, place == "图书馆" ? "探索馆藏、学术资源与阅读服务。点击下方入口，在图书馆官方平台查看馆藏、开放安排与服务信息。" : "已定位至三维校园中的对应地标。支持旋转、缩放和步行浏览。", 42, 195, 946, 130, 23, Muted);
        Label(modal, "位置来自项目三维校园模型。服务信息以学校官方页面为准。", 42, 370, 946, 65, 16, Muted);
        Button(modal, place == "图书馆" ? "进入图书馆官网  ↗" : "继续校园漫游  →", 42, 472, 550, 64, () => { if (place == "图书馆") Application.OpenURL(serviceUrls[1]); else CloseModal(); }, Raised, 21);
    }
    void ShowArticle(OfficialCampusNewsSync.Item item)
    {
        CloseModal();
        modal = Modal("校园资讯 · " + item.date, 1260, 820);
        Label(modal, item.title, 42, 104, 1176, 100, 30, White, FontStyle.Bold);
        var image = Photo(modal, 42, 228, 670, 410);
        StartCoroutine(LoadPhoto(item.imageUrl, image));
        Label(modal, "南通大学新闻网", 754, 230, 450, 38, 19, Accent);
        Label(modal, item.summary, 754, 294, 450, 265, 22, Muted);
        string syncedAt = "";
        for (int i = 0; i < news.Columns.Length; i++)
            foreach (var candidate in news.Columns[i]) if (candidate.link == item.link) syncedAt = news.ColumnUpdatedAt[i];
        Label(modal, "最近同步：" + syncedAt, 42, 682, 1100, 32, 14, Muted);
        Button(modal, "前往官网阅读完整报道  ↗", 754, 578, 450, 62, () => { string url = OfficialCampusNewsSync.OfficialUrl(item.link); if (url != null) Application.OpenURL(url); }, Raised, 20);
    }
    RectTransform Modal(string title, float w, float h)
    {
        var scrim = Box(root, "ModalScrim", 0, 0, 1920, 1080, new Color(0.015f, 0.025f, 0.04f, 0.92f));
        scrim.GetComponent<Image>().raycastTarget = true;
        var body = Box(scrim, "ModalBody", (1920 - w) / 2, (1080 - h) / 2, w, h, Panel);
        Label(body, title, 42, 27, w - 145, 42, 18, Accent);
        Button(body, "关闭  ×", w - 136, 27, 96, 38, CloseModal, Raised, 15);
        Box(body, "Rule", 42, 83, w - 84, 1, Line);
        return body;
    }
    void CloseModal() { if (modal != null) { modal.parent.gameObject.SetActive(false); Destroy(modal.parent.gameObject); modal = null; } }
    RawImage Photo(RectTransform p, float x, float y, float w, float h)
    {
        Box(p, "PhotoBacking", x, y, w, h, Raised);
        Label(p, "NANTONG UNIVERSITY", x + 20, y + h / 2 - 20, w - 40, 40, 15, Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
        var r = Rect(p, "NewsPhoto", x, y, w, h);
        var raw = r.gameObject.AddComponent<RawImage>(); raw.raycastTarget = false; raw.color = Color.clear;
        return raw;
    }
    IEnumerator LoadPhoto(string url, RawImage target)
    {
        if (string.IsNullOrEmpty(url)) yield break;
        if (!photos.ContainsKey(url))
        {
            if (pendingPhotos.Contains(url)) { while (pendingPhotos.Contains(url)) yield return null; }
            else
            {
                pendingPhotos.Add(url);
                using (var req = UnityWebRequestTexture.GetTexture(url))
                {
                    req.timeout = 15; yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var tex = DownloadHandlerTexture.GetContent(req);
                        // Twelve latest stories plus a small overlap; cap retained textures.
                        if (photos.Count >= 16)
                        {
                            var used = new HashSet<Texture>();
                            foreach (var img in root.GetComponentsInChildren<RawImage>()) if (img.texture != null) used.Add(img.texture);
                            string remove = null;
                            foreach (var pair in photos) if (!used.Contains(pair.Value)) { remove = pair.Key; break; }
                            if (remove != null) { Destroy(photos[remove]); photos.Remove(remove); }
                        }
                        photos[url] = tex;
                    }
                }
                pendingPhotos.Remove(url);
            }
        }
        Texture2D texture;
        if (target != null && photos.TryGetValue(url, out texture) && texture != null)
        {
            target.texture = texture; target.color = Color.white;
            float container = target.rectTransform.rect.width / target.rectTransform.rect.height;
            float aspect = (float)texture.width / texture.height;
            target.uvRect = aspect > container ? new Rect((1 - container / aspect) / 2, 0, container / aspect, 1) : new Rect(0, (1 - aspect / container) / 2, 1, aspect / container);
        }
    }
    RectTransform Rect(Transform p, string name, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform)); var r = go.GetComponent<RectTransform>();
        r.SetParent(p, false); r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); return r;
    }
    RectTransform Box(Transform p, string name, float x, float y, float w, float h, Color color)
    {
        var r = Rect(p, name, x, y, w, h); var im = r.gameObject.AddComponent<Image>(); im.color = color; im.raycastTarget = false; return r;
    }
    Text Label(Transform p, string value, float x, float y, float w, float h, int size, Color color, FontStyle style = FontStyle.Normal, TextAnchor align = TextAnchor.MiddleLeft)
    {
        var r = Rect(p, "Label", x, y, w, h); var t = r.gameObject.AddComponent<Text>(); t.font = font;
        t.fontSize = size; t.fontStyle = style; t.color = color; t.text = value; t.alignment = align; t.raycastTarget = false; t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate; return t;
    }
    Button Button(Transform p, string text, float x, float y, float w, float h, UnityEngine.Events.UnityAction action, Color color, int size)
    {
        var r = Box(p, "Button " + text, x, y, w, h, color); r.GetComponent<Image>().raycastTarget = true;
        var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = r.GetComponent<Image>();
        var colors = b.colors; colors.highlightedColor = new Color(1.24f, 1.34f, 1.38f); colors.pressedColor = new Color(0.68f, 0.93f, 0.89f); colors.fadeDuration = 0.12f; b.colors = colors;
        Label(r, text, 12, 0, w - 24, h, size, White); b.onClick.AddListener(action); return b;
    }
    void OnDestroy()
    {
        if (data != null) data.Changed -= Changed;
        if (news != null) news.Changed -= Changed;
        if (navigation != null) navigation.LandmarkSelected -= ShowLandmark;
        if (navigation != null) navigation.PlaceSelected -= ExplorerPlaceSelected;
        foreach (var texture in photos.Values) if (texture != null) Destroy(texture);
        foreach (var item in owned) if (item != null) Destroy(item);
    }
}
