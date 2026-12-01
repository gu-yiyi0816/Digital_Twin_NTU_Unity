using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 态势巡航 / 锁屏壁纸：
/// - 屏保（Screensaver）：无交互 idleSeconds 后启动，任意交互退出
/// - 锁屏（Lockscreen）：无交互 idleSeconds 后启动，覆盖全屏并可拦截交互；按住指定键解锁退出
/// 图片来源支持手工列表与文件夹自动加载；转场支持多种简单特效。
/// 适配 Screen Space - Overlay：双图层切换 + 可选 Ken Burns 微动效（依赖 DOTween 与 TextMeshPro）
/// </summary>
public class UIIdleCruiseManager : MonoBehaviour
{
    [Serializable]
    public class CruiseSlide
    {
        public Sprite sprite;
        [TextArea(1, 3)]
        public string title;
    }
    public enum ImageSourceMode
    {
        ManualList,        // 仅使用 Inspector 中的 Sprite 列表
        FolderPath,        // 仅使用文件夹加载 JPG/JPEG
        FolderThenManual,  // 先文件夹后手工列表（手工可补充）
        ManualThenFolder   // 先手工后文件夹（手工优先）
    }
    public enum CruiseMode { Screensaver, Lockscreen }
    public enum TransitionEffect { CrossFade, SlideHorizontal, SlideVertical, ZoomFade }
    [Header("模式/触发")]
    public CruiseMode cruiseMode = CruiseMode.Screensaver;
    [Tooltip("无交互触发巡航的秒数")]
    public float idleSeconds = 60f;
    [Tooltip("锁屏模式：按住该键以解锁退出")] public KeyCode unlockKey = KeyCode.Escape;
    [Tooltip("锁屏模式：按住解锁键的时长（秒）")] public float unlockHoldSeconds = 1.0f;
    [Tooltip("锁屏模式：是否拦截 UI 点击（阻止穿透）")] public bool blockRaycastsInLockscreen = true;

    [Header("图片来源设置")]
    public ImageSourceMode sourceMode = ImageSourceMode.ManualList;
    [Tooltip("手工指定的巡航图片（带标题），推荐使用此列表配置")] 
    public List<CruiseSlide> manualSlides = new List<CruiseSlide>();
    [Tooltip("兼容旧版本：仅图片列表，无标题。新项目请改用 manualSlides。")] 
    public List<Sprite> manualSpriteList = new List<Sprite>();
    [Header("图片目录（默认: Assets/UI/UI校园图片)")]
    public string imagesFolderPath = ""; // 为空则用默认路径

    [Header("播放参数/特效")]
    public float slideDuration = 7f;     // 单张停留（含慢速Ken Burns）
    public float crossFade = 0.8f;       // 交叉淡入时间
    public TransitionEffect transition = TransitionEffect.CrossFade;
    public bool enableKenBurns = true;
    public float kenBurnsScale = 1.08f;  // 轻微放大
    public float kenBurnsPan = 40f;      // 轻微平移像素
    [Range(0f, 0.8f)] public float dimBackground = 0f; // 置于图片之上，整体压暗

    [Header("标题显示")]
    public bool enableTitle = true;
    [Range(12, 30)] public int titleFontSize = 32;
    public Color titleTextColor = Color.white;
    public Color titleBgColor = new Color(0, 0, 0, 0.35f);
    [Tooltip("可选：为标题指定 TextMeshPro 字体（为空则使用默认字体）")]
    public TMP_FontAsset titleFont;
    [Tooltip("标题内边距：左右、上下")]
    public Vector2 titlePadding = new Vector2(20f, 16f);
    [Tooltip("距底部的偏移（像素）")]
    public float titleBottomOffset = 10f;
    [Tooltip("标题淡入淡出时间")]
    public float titleFade = 0.35f;

    [Header("时钟/提示（锁屏常用）")]
    public bool showClock = true;
    [Tooltip("时间格式：C# DateTime.ToString 格式")] public string timeFormat = "HH:mm";
    [Tooltip("日期格式：C# DateTime.ToString 格式")] public string dateFormat = "yyyy-M-d dddd";
    public bool showUnlockHint = true;
    public string unlockHint = "按住 ESC 解锁";

    [Header("字体设置")]
    [Tooltip("为标题/时钟/提示指定统一的 TextMeshPro 字体（请选择支持中文的 SDF 字体）")]
    public TMP_FontAsset uiFont;

    [Header("层级/容器")]
    public string overlayRootName = "CruiseOverlay";
    [Tooltip("覆盖层相对于主 Canvas 的尺寸比例（0-1），0.8 表示占据 80% 尺寸，居中显示")]
    [Range(0.3f, 1f)] public float overlaySizeRatio = 1.0f;
    [Tooltip("信箱式留边时的背景填充颜色（用于图片不等比全屏时的多余区域填充）")]
    public Color bgFillColor = Color.black;

    private float lastInputTime;
    private bool isCruising;
    private Canvas cachedCanvas;
    private RectTransform overlayRoot;
    private CanvasGroup overlayCg;
    private Image bgFillImage;
    private Image dimBgImage;
    private Image slideA, slideB;
    private bool usingA = true;
    private readonly List<CruiseSlide> playlist = new List<CruiseSlide>();
    private readonly List<Sprite> dynamicSprites = new List<Sprite>();
    private readonly List<Texture2D> dynamicTextures = new List<Texture2D>();
    private Coroutine playCoroutine;

    // 标题 UI
    private RectTransform titlePanel;
    private CanvasGroup titleCg;
    private Image titleBgImage;
    private TextMeshProUGUI titleText;

    // 时钟/提示 UI
    private RectTransform clockPanel;
    private TextMeshProUGUI clockTimeText;
    private TextMeshProUGUI clockDateText;
    private RectTransform hintPanel;
    private TextMeshProUGUI hintText;

    // 运行时状态
    private float unlockHoldTimer;
    private float nextClockUpdateTime;

    [Header("毛玻璃（模糊）")]
    public bool enableBlur = false;
    [Tooltip("UI模糊Shader（URP/Built-in均可使用的UI简单模糊）")]
    public Shader uiBlurShader;
    [Range(0f, 4f)] public float blurSize = 1.0f;
    [Range(1, 4)] public int blurIterations = 1;
    private Material blurMaterial;

    void Awake()
    {
        lastInputTime = Time.unscaledTime;
        EnsureCanvasAndOverlay();
        BuildPlaylist();
        HideOverlayImmediate();
    }

    void Update()
    {
        if (!isCruising)
        {
            // 捕获常见交互：键盘、鼠标点击、移动、触摸
            if (Input.anyKeyDown || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
                lastInputTime = Time.unscaledTime;
            if (Mathf.Abs(Input.GetAxisRaw("Mouse X")) > 0.001f || Mathf.Abs(Input.GetAxisRaw("Mouse Y")) > 0.001f)
                lastInputTime = Time.unscaledTime;
            if (Input.touchCount > 0)
                lastInputTime = Time.unscaledTime;

            // 触发巡航
            if (Time.unscaledTime - lastInputTime >= idleSeconds)
            {
                StartCruise();
            }
            return;
        }

        // 巡航中：不同模式的交互策略
        if (cruiseMode == CruiseMode.Screensaver)
        {
            if (Input.anyKeyDown || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
                StopCruise();
            if (Mathf.Abs(Input.GetAxisRaw("Mouse X")) > 0.001f || Mathf.Abs(Input.GetAxisRaw("Mouse Y")) > 0.001f)
                StopCruise();
            if (Input.touchCount > 0)
                StopCruise();
        }
        else // Lockscreen
        {
            UpdateClockUI();
            // 解锁长按
            if (Input.GetKey(unlockKey))
            {
                unlockHoldTimer += Time.unscaledDeltaTime;
                if (unlockHoldTimer >= unlockHoldSeconds)
                {
                    StopCruise();
                }
            }
            else
            {
                unlockHoldTimer = 0f;
            }
        }
    }

    public void NotifyInteraction()
    {
        lastInputTime = Time.unscaledTime;
        if (isCruising)
        {
            if (cruiseMode == CruiseMode.Screensaver)
                StopCruise();
            else
                UpdateClockUI(); // 锁屏时仅刷新，不退出
        }
    }

    public void StartCruise()
    {
        if (isCruising) return;
        if (playlist.Count == 0)
        {
            Debug.LogWarning("UIIdleCruiseManager: 没有找到任何可播放的图片，巡航不会启动。");
            return;
        }
        isCruising = true;
        ShowOverlay();
        playCoroutine = StartCoroutine(PlayLoop());
        Debug.Log("UIIdleCruiseManager: 巡航开始。");
    }

    public void StopCruise()
    {
        if (!isCruising) return;
        isCruising = false;
        if (playCoroutine != null)
        {
            StopCoroutine(playCoroutine);
            playCoroutine = null;
        }
        HideOverlay();
        Debug.Log("UIIdleCruiseManager: 巡航停止（收到交互）。");
    }

    private void EnsureCanvasAndOverlay()
    {
        cachedCanvas = FindObjectOfType<Canvas>();
        if (cachedCanvas == null)
        {
            Debug.LogError("UIIdleCruiseManager: 场景中未找到 Canvas。");
            return;
        }

        // 使用 Canvas/EffectsRoot，如果没有则直接挂到 Canvas 下
        Transform effectsRoot = cachedCanvas.transform.Find("EffectsRoot");
        Transform parent = effectsRoot != null ? effectsRoot : cachedCanvas.transform;

        // 创建/查找覆盖层
        Transform exist = parent.Find(overlayRootName);
        if (exist == null)
        {
            var go = new GameObject(overlayRootName, typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(parent, false);
            overlayRoot = go.GetComponent<RectTransform>();
            overlayCg = go.GetComponent<CanvasGroup>();
            overlayCg.interactable = false;
            overlayCg.blocksRaycasts = (cruiseMode == CruiseMode.Lockscreen) && blockRaycastsInLockscreen; // 锁屏可拦截
            Stretch(overlayRoot);

            // 背景填充层（最底层，防止留边处透出）
            CreateOrGetBgFill();
            // 背景压暗层
            CreateOrGetDimBg();
            // 双图层交叉淡入
            slideA = CreateSlideImage("SlideA");
            slideB = CreateSlideImage("SlideB");

            // 标题层
            CreateOrGetTitlePanel();
            // 时钟与提示
            CreateOrGetClockPanel();
            CreateOrGetHintPanel();
        }
        else
        {
            overlayRoot = exist as RectTransform ?? exist.GetComponent<RectTransform>();
            overlayCg = overlayRoot.GetComponent<CanvasGroup>();
            if (overlayCg == null) overlayCg = overlayRoot.gameObject.AddComponent<CanvasGroup>();
            overlayCg.blocksRaycasts = (cruiseMode == CruiseMode.Lockscreen) && blockRaycastsInLockscreen;
            // 关键节点按名称查找，避免误拿标题等 Image
            bgFillImage = overlayRoot.Find("BgFill")?.GetComponent<Image>();
            if (bgFillImage == null) CreateOrGetBgFill();
            dimBgImage = overlayRoot.Find("DimBg")?.GetComponent<Image>();
            if (dimBgImage == null) CreateOrGetDimBg();
            slideA = overlayRoot.Find("SlideA")?.GetComponent<Image>();
            slideB = overlayRoot.Find("SlideB")?.GetComponent<Image>();
            if (slideA == null) slideA = CreateSlideImage("SlideA");
            if (slideB == null) slideB = CreateSlideImage("SlideB");

            // 标题层
            CreateOrGetTitlePanel();
            // 时钟与提示
            CreateOrGetClockPanel();
            CreateOrGetHintPanel();
        }

        // 依据模式放置与重排
        PlaceOverlayByMode();
        ReorderOverlayChildren();

        // 应用覆盖层尺寸比例
        ApplyOverlaySize();

        // 应用模糊材质
        ApplyBlurSettings();
    }

    private void CreateOrGetBgFill()
    {
        var exist = overlayRoot.Find("BgFill");
        if (exist == null)
        {
            var go = new GameObject("BgFill", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(overlayRoot, false);
            var rt = go.GetComponent<RectTransform>();
            Stretch(rt);
            bgFillImage = go.GetComponent<Image>();
            bgFillImage.color = bgFillColor; // 不透明背景
            bgFillImage.raycastTarget = false;
        }
        else
        {
            bgFillImage = exist.GetComponent<Image>();
            if (bgFillImage == null) bgFillImage = exist.gameObject.AddComponent<Image>();
            var rt = exist as RectTransform ?? exist.GetComponent<RectTransform>();
            Stretch(rt);
            bgFillImage.color = bgFillColor;
            bgFillImage.raycastTarget = false;
        }
    }

    private Image CreateSlideImage(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(overlayRoot, false);
        var rt = go.GetComponent<RectTransform>();
        Stretch(rt);
        var img = go.GetComponent<Image>();
        img.color = Color.white;
        img.raycastTarget = false;
        img.preserveAspect = true;
        return img;
    }

    private void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;
    }

    private void ApplyOverlaySize()
    {
        if (overlayRoot == null) return;
        float ratio = cruiseMode == CruiseMode.Lockscreen ? 1f : Mathf.Clamp01(overlaySizeRatio);
        float margin = (1f - ratio) * 0.5f;
        overlayRoot.anchorMin = new Vector2(margin, margin);
        overlayRoot.anchorMax = new Vector2(1f - margin, 1f - margin);
        overlayRoot.offsetMin = Vector2.zero;
        overlayRoot.offsetMax = Vector2.zero;
        overlayRoot.pivot = new Vector2(0.5f, 0.5f);
    }

    private void CreateOrGetDimBg()
    {
        var exist = overlayRoot.Find("DimBg");
        if (exist == null)
        {
            var go = new GameObject("DimBg", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(overlayRoot, false);
            var rt = go.GetComponent<RectTransform>();
            Stretch(rt);
            dimBgImage = go.GetComponent<Image>();
            dimBgImage.color = new Color(0f, 0f, 0f, dimBackground);
            dimBgImage.raycastTarget = false;
        }
        else
        {
            dimBgImage = exist.GetComponent<Image>();
            if (dimBgImage == null) dimBgImage = exist.gameObject.AddComponent<Image>();
            var rt = exist as RectTransform ?? exist.GetComponent<RectTransform>();
            Stretch(rt);
            dimBgImage.color = new Color(0f, 0f, 0f, dimBackground);
            dimBgImage.raycastTarget = false;
        }
    }

    private void CreateOrGetTitlePanel()
    {
        var exist = overlayRoot.Find("TitlePanel");
        if (exist == null)
        {
            var panel = new GameObject("TitlePanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            panel.transform.SetParent(overlayRoot, false);
            titlePanel = panel.GetComponent<RectTransform>();
            titleCg = panel.GetComponent<CanvasGroup>();
            titleBgImage = panel.GetComponent<Image>();
            titleBgImage.color = titleBgColor;
            titleBgImage.raycastTarget = false;

            // 锚定到底部，居中，宽度80%
            titlePanel.anchorMin = new Vector2(0.3f, 0f);
            titlePanel.anchorMax = new Vector2(0.7f, 0f);
            titlePanel.pivot = new Vector2(0.5f, 0f);
            titlePanel.anchoredPosition = new Vector2(0f, titleBottomOffset);
            float height = titleFontSize + titlePadding.y * 2f;
            titlePanel.sizeDelta = new Vector2(0f, height);

            // 文本
            var textGo = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(titlePanel, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(titlePadding.x, titlePadding.y);
            trt.offsetMax = new Vector2(-titlePadding.x, -titlePadding.y);
            titleText = textGo.GetComponent<TextMeshProUGUI>();
            titleText.text = "";
            titleText.alignment = TextAlignmentOptions.Center;
            titleText.fontSize = titleFontSize;
            titleText.color = titleTextColor;
            titleText.raycastTarget = false;
            if (uiFont != null) titleText.font = uiFont; else if (titleFont != null) titleText.font = titleFont;

            titleCg.alpha = 0f;
            titlePanel.gameObject.SetActive(enableTitle);
        }
        else
        {
            titlePanel = exist as RectTransform ?? exist.GetComponent<RectTransform>();
            titleCg = titlePanel.GetComponent<CanvasGroup>();
            if (titleCg == null) titleCg = titlePanel.gameObject.AddComponent<CanvasGroup>();
            titleBgImage = titlePanel.GetComponent<Image>();
            if (titleBgImage == null) titleBgImage = titlePanel.gameObject.AddComponent<Image>();
            titleBgImage.color = titleBgColor;
            titleBgImage.raycastTarget = false;
            var text = titlePanel.Find("TitleText");
            if (text == null)
            {
                var textGo = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
                textGo.transform.SetParent(titlePanel, false);
                var trt = textGo.GetComponent<RectTransform>();
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(titlePadding.x, titlePadding.y);
                trt.offsetMax = new Vector2(-titlePadding.x, -titlePadding.y);
                titleText = textGo.GetComponent<TextMeshProUGUI>();
            }
            else
            {
                // 如果之前是旧的 Text，迁移为 TextMeshProUGUI（运行时用 Destroy，避免 DestroyImmediate）
                var oldText = text.GetComponent<Text>();
                if (oldText != null)
                {
                    string cached = oldText.text;
                    Color cachedColor = oldText.color;
                    var tmp = text.GetComponent<TextMeshProUGUI>();
                    if (tmp == null) tmp = text.gameObject.AddComponent<TextMeshProUGUI>();
                    tmp.text = cached;
                    tmp.color = cachedColor;
                    if (titleFont != null) tmp.font = titleFont;
                    Destroy(oldText);
                    titleText = tmp;
                }
                else
                {
                    titleText = text.GetComponent<TextMeshProUGUI>();
                    if (titleText == null)
                    {
                        titleText = text.gameObject.AddComponent<TextMeshProUGUI>();
                    }
                }
            }
            titleText.alignment = TextAlignmentOptions.Center;
            titleText.fontSize = titleFontSize;
            titleText.color = titleTextColor;
            titleText.raycastTarget = false;
            if (uiFont != null) titleText.font = uiFont; else if (titleFont != null) titleText.font = titleFont;

            // 同步位置和尺寸
            titlePanel.anchorMin = new Vector2(0.1f, 0f);
            titlePanel.anchorMax = new Vector2(0.9f, 0f);
            titlePanel.pivot = new Vector2(0.5f, 0f);
            titlePanel.anchoredPosition = new Vector2(0f, titleBottomOffset);
            float height = titleFontSize + titlePadding.y * 2f;
            titlePanel.sizeDelta = new Vector2(0f, height);

            titleCg.alpha = 0f;
            titlePanel.gameObject.SetActive(enableTitle);
        }
    }

    private void CreateOrGetClockPanel()
    {
        var exist = overlayRoot.Find("ClockPanel");
        if (exist == null)
        {
            var go = new GameObject("ClockPanel", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(overlayRoot, false);
            clockPanel = go.GetComponent<RectTransform>();
            var cg = go.GetComponent<CanvasGroup>();
            cg.alpha = 1f;
            // 居中靠上
            clockPanel.anchorMin = new Vector2(0.5f, 0.5f);
            clockPanel.anchorMax = new Vector2(0.5f, 0.5f);
            clockPanel.pivot = new Vector2(0.5f, 0.5f);
            clockPanel.anchoredPosition = new Vector2(0f, 120f);
            clockPanel.sizeDelta = new Vector2(1000f, 240f);

            // 时间
            var timeGo = new GameObject("TimeText", typeof(RectTransform), typeof(TextMeshProUGUI));
            timeGo.transform.SetParent(clockPanel, false);
            var trt = timeGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0.5f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.offsetMin = new Vector2(0f, 0f);
            trt.offsetMax = new Vector2(0f, 0f);
            clockTimeText = timeGo.GetComponent<TextMeshProUGUI>();
            clockTimeText.alignment = TextAlignmentOptions.Center;
            clockTimeText.fontSize = 96f;
            clockTimeText.color = Color.white;
            if (uiFont != null) clockTimeText.font = uiFont; else if (titleFont != null) clockTimeText.font = titleFont;

            // 日期
            var dateGo = new GameObject("DateText", typeof(RectTransform), typeof(TextMeshProUGUI));
            dateGo.transform.SetParent(clockPanel, false);
            var drt = dateGo.GetComponent<RectTransform>();
            drt.anchorMin = new Vector2(0f, 0f);
            drt.anchorMax = new Vector2(1f, 0.5f);
            drt.offsetMin = new Vector2(0f, 0f);
            drt.offsetMax = new Vector2(0f, 0f);
            clockDateText = dateGo.GetComponent<TextMeshProUGUI>();
            clockDateText.alignment = TextAlignmentOptions.Center;
            clockDateText.fontSize = 36f;
            clockDateText.color = new Color(1f, 1f, 1f, 0.9f);
            if (uiFont != null) clockDateText.font = uiFont; else if (titleFont != null) clockDateText.font = titleFont;
        }
        else
        {
            clockPanel = exist as RectTransform ?? exist.GetComponent<RectTransform>();
            clockTimeText = clockPanel.Find("TimeText")?.GetComponent<TextMeshProUGUI>();
            clockDateText = clockPanel.Find("DateText")?.GetComponent<TextMeshProUGUI>();
            if (clockTimeText == null || clockDateText == null)
            {
                foreach (Transform t in clockPanel) Destroy(t.gameObject);
                clockPanel.DetachChildren();
                Destroy(clockPanel.gameObject);
                CreateOrGetClockPanel();
                return;
            }
        }

        if (clockPanel != null) clockPanel.gameObject.SetActive(showClock);
    }

    private void CreateOrGetHintPanel()
    {
        var exist = overlayRoot.Find("HintPanel");
        if (exist == null)
        {
            var go = new GameObject("HintPanel", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(overlayRoot, false);
            hintPanel = go.GetComponent<RectTransform>();
            var cg = go.GetComponent<CanvasGroup>();
            cg.alpha = 1f;
            // 底部居中
            hintPanel.anchorMin = new Vector2(0.5f, 0f);
            hintPanel.anchorMax = new Vector2(0.5f, 0f);
            hintPanel.pivot = new Vector2(0.5f, 0f);
            hintPanel.anchoredPosition = new Vector2(0f, 36f);
            hintPanel.sizeDelta = new Vector2(1000f, 60f);

            var textGo = new GameObject("HintText", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(hintPanel, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            hintText = textGo.GetComponent<TextMeshProUGUI>();
            hintText.alignment = TextAlignmentOptions.Center;
            hintText.fontSize = 24f;
            hintText.color = new Color(1f, 1f, 1f, 0.8f);
            hintText.text = unlockHint;
            if (uiFont != null) hintText.font = uiFont; else if (titleFont != null) hintText.font = titleFont;
        }
        else
        {
            hintPanel = exist as RectTransform ?? exist.GetComponent<RectTransform>();
            hintText = hintPanel.Find("HintText")?.GetComponent<TextMeshProUGUI>();
            if (hintText == null)
            {
                foreach (Transform t in hintPanel) Destroy(t.gameObject);
                hintPanel.DetachChildren();
                Destroy(hintPanel.gameObject);
                CreateOrGetHintPanel();
                return;
            }
        }

        if (hintPanel != null) hintPanel.gameObject.SetActive(showUnlockHint && cruiseMode == CruiseMode.Lockscreen);
        if (hintText != null) hintText.text = unlockHint;
    }

    private void BuildPlaylist()
    {
        CleanupDynamicSprites();
        playlist.Clear();

        bool includeManualFirst = sourceMode == ImageSourceMode.ManualList || sourceMode == ImageSourceMode.ManualThenFolder;
        bool includeFolder = sourceMode == ImageSourceMode.FolderPath || sourceMode == ImageSourceMode.FolderThenManual || sourceMode == ImageSourceMode.ManualThenFolder;

        if (includeManualFirst)
        {
            AppendManualSlides();
        }

        if (includeFolder)
        {
            AppendFolderSprites();
        }

        if (!includeManualFirst && sourceMode == ImageSourceMode.FolderThenManual)
        {
            AppendManualSlides();
        }

        if (playlist.Count == 0)
        {
            Debug.LogWarning("UIIdleCruiseManager: 播放列表为空。请在 Inspector 添加图片或设置正确的图片目录。");
        }
        else
        {
            Debug.Log($"UIIdleCruiseManager: 播放列表就绪，共 {playlist.Count} 张。");
        }
    }

    private void AppendManualSlides()
    {
        // 新：带标题的 slides
        if (manualSlides != null)
        {
            foreach (var s in manualSlides)
            {
                if (s != null && s.sprite != null)
                {
                    playlist.Add(new CruiseSlide { sprite = s.sprite, title = s.title });
                }
            }
        }

        // 兼容旧：只有图片，无标题
        if (manualSpriteList != null)
        {
            foreach (var sp in manualSpriteList)
            {
                if (sp != null)
                {
                    playlist.Add(new CruiseSlide { sprite = sp, title = string.Empty });
                }
            }
        }
    }

    private void AppendFolderSprites()
    {
        string defaultPath = Path.Combine(Application.dataPath, "UI", "UI校园图片");
        string folder = string.IsNullOrWhiteSpace(imagesFolderPath) ? defaultPath : imagesFolderPath;
        if (!Directory.Exists(folder))
        {
            Debug.LogWarning($"UIIdleCruiseManager: 图片目录不存在 -> {folder}");
            return;
        }

        var fileList = new List<string>();
        fileList.AddRange(Directory.GetFiles(folder, "*.jpg"));
        fileList.AddRange(Directory.GetFiles(folder, "*.jpeg"));
        if (fileList.Count == 0)
        {
            Debug.LogWarning($"UIIdleCruiseManager: 图片目录下没有找到 JPG/JPEG -> {folder}");
            return;
        }

        Shuffle(fileList);
        foreach (var path in fileList)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes))
                {
                    UnityEngine.Object.Destroy(tex);
                    continue;
                }
                tex.filterMode = FilterMode.Bilinear;
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                playlist.Add(new CruiseSlide { sprite = sp, title = string.Empty });
                dynamicSprites.Add(sp);
                dynamicTextures.Add(tex);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"UIIdleCruiseManager: 加载图片失败 {path} -> {e.Message}");
            }
        }
    }

    private void CleanupDynamicSprites()
    {
        foreach (var sp in dynamicSprites)
        {
            if (sp != null) Destroy(sp);
        }
        dynamicSprites.Clear();

        foreach (var tex in dynamicTextures)
        {
            if (tex != null) Destroy(tex);
        }
        dynamicTextures.Clear();
    }

    [ContextMenu("Refresh Playlist Now")]
    public void RefreshPlaylist()
    {
        BuildPlaylist();
        if (isCruising)
        {
            // 重建后平滑切换到新列表的第一张
            StopCruise();
            StartCruise();
        }
    }

    [ContextMenu("Migrate manualSpriteList -> manualSlides")]
    private void MigrateLegacyManualList()
    {
        if (manualSpriteList == null) return;
        int added = 0;
        foreach (var sp in manualSpriteList)
        {
            if (sp == null) continue;
            if (manualSlides == null) manualSlides = new List<CruiseSlide>();
            // 避免重复：若已有相同 sprite 则跳过
            bool exists = false;
            foreach (var s in manualSlides)
            {
                if (s != null && s.sprite == sp) { exists = true; break; }
            }
            if (!exists)
            {
                manualSlides.Add(new CruiseSlide { sprite = sp, title = string.Empty });
                added++;
            }
        }
        Debug.Log($"UIIdleCruiseManager: 迁移完成，新增 {added} 条到 manualSlides。");
    }

    private IEnumerator PlayLoop()
    {
        int idx = 0;
        // 初始显示
        usingA = true;
        var first = playlist[idx % playlist.Count];
        ApplySprite(slideA, first.sprite);
        ResetSlide(slideA.rectTransform);
        ResetSlide(slideB.rectTransform);
        slideA.color = new Color(1, 1, 1, 0);
        slideB.color = new Color(1, 1, 1, 0);
        slideA.DOFade(1f, crossFade).SetEase(Ease.OutCubic);
        if (enableKenBurns) KenBurns(slideA.rectTransform);
        UpdateTitle(first);
        yield return new WaitForSeconds(slideDuration);
        idx++;

        while (isCruising)
        {
            var next = playlist[idx % playlist.Count];
            if (usingA)
            {
                ApplySprite(slideB, next.sprite);
                DoTransition(slideA, slideB);
                if (enableKenBurns) KenBurns(slideB.rectTransform);
            }
            else
            {
                ApplySprite(slideA, next.sprite);
                DoTransition(slideB, slideA);
                if (enableKenBurns) KenBurns(slideA.rectTransform);
            }
            UpdateTitle(next);
            usingA = !usingA;
            yield return new WaitForSeconds(slideDuration);
            idx++;
        }
    }

    private void ResetSlide(RectTransform rt)
    {
        rt.DOKill();
        rt.localScale = Vector3.one;
        rt.anchoredPosition = Vector2.zero;
    }

    private void ApplySprite(Image img, Sprite sp)
    {
        img.rectTransform.DOKill();
        img.sprite = sp;
        img.SetNativeSize();
        // 仍保留拉伸，自适应屏幕同时 preserveAspect
        Stretch(img.rectTransform);
    }

    private void DoTransition(Image current, Image incoming)
    {
        var crt = current.rectTransform;
        var nrt = incoming.rectTransform;
        crt.DOKill();
        nrt.DOKill();

        incoming.color = new Color(1f, 1f, 1f, 0f);
        current.color = new Color(1f, 1f, 1f, 1f);
        ResetSlide(nrt);
        ResetSlide(crt);

        float w = overlayRoot != null ? overlayRoot.rect.width : Screen.width;
        float h = overlayRoot != null ? overlayRoot.rect.height : Screen.height;
        w = Mathf.Max(1f, w);
        h = Mathf.Max(1f, h);

        switch (transition)
        {
            case TransitionEffect.CrossFade:
                incoming.DOFade(1f, crossFade).SetEase(Ease.OutCubic);
                current.DOFade(0f, crossFade).SetEase(Ease.OutCubic);
                break;
            case TransitionEffect.SlideHorizontal:
                nrt.anchoredPosition = new Vector2(w, 0f);
                var seqH = DOTween.Sequence();
                seqH.Join(nrt.DOAnchorPos(Vector2.zero, crossFade).SetEase(Ease.InOutCubic));
                seqH.Join(crt.DOAnchorPos(new Vector2(-w, 0f), crossFade).SetEase(Ease.InOutCubic));
                seqH.Join(incoming.DOFade(1f, crossFade * 0.6f));
                break;
            case TransitionEffect.SlideVertical:
                nrt.anchoredPosition = new Vector2(0f, -h);
                var seqV = DOTween.Sequence();
                seqV.Join(nrt.DOAnchorPos(Vector2.zero, crossFade).SetEase(Ease.InOutCubic));
                seqV.Join(crt.DOAnchorPos(new Vector2(0f, h), crossFade).SetEase(Ease.InOutCubic));
                seqV.Join(incoming.DOFade(1f, crossFade * 0.6f));
                break;
            case TransitionEffect.ZoomFade:
                nrt.localScale = Vector3.one * 1.08f;
                var seqZ = DOTween.Sequence();
                seqZ.Join(incoming.DOFade(1f, crossFade).SetEase(Ease.OutCubic));
                seqZ.Join(nrt.DOScale(1f, crossFade).SetEase(Ease.OutCubic));
                seqZ.Join(current.DOFade(0f, crossFade * 0.9f).SetEase(Ease.OutCubic));
                break;
        }
    }

    private void KenBurns(RectTransform rt)
    {
        rt.DOKill();
        rt.localScale = Vector3.one;
        rt.anchoredPosition = Vector2.zero;

        // 随机朝向的轻微平移
        var dir = UnityEngine.Random.insideUnitCircle.normalized * kenBurnsPan;
        var endPos = new Vector2(dir.x, dir.y);
        rt.DOScale(kenBurnsScale, slideDuration).SetEase(Ease.Linear);
        rt.DOAnchorPos(endPos, slideDuration).SetEase(Ease.InOutSine);
    }

    private void ShowOverlay()
    {
        overlayRoot.gameObject.SetActive(true);
        // 根据模式放置与排序
        PlaceOverlayByMode();
        ApplyOverlaySize();
        overlayCg.alpha = 0f;
        overlayCg.DOFade(1f, 0.35f).SetEase(Ease.OutCubic);
        ReorderOverlayChildren();
        UpdateClockUI(true);
        ApplyBlurSettings();
    }

    private void HideOverlay()
    {
        overlayCg.DOFade(0f, 0.25f).SetEase(Ease.OutCubic).OnComplete(() =>
        {
            overlayRoot.gameObject.SetActive(false);
        });
    }

    private void HideOverlayImmediate()
    {
        overlayCg.alpha = 0f;
        overlayRoot.gameObject.SetActive(false);
    }

    private void PlaceOverlayByMode()
    {
        if (overlayRoot == null || cachedCanvas == null) return;
        if (cruiseMode == CruiseMode.Lockscreen)
        {
            overlayRoot.SetAsLastSibling();
        }
        else
        {
            var header = cachedCanvas.transform.Find("HeaderPanel");
            if (header != null)
            {
                int headerIndex = header.GetSiblingIndex();
                overlayRoot.SetSiblingIndex(headerIndex);
            }
            else
            {
                overlayRoot.SetAsLastSibling();
            }
        }
    }

    private void UpdateTitle(CruiseSlide slide)
    {
        if (titlePanel == null || titleCg == null || titleText == null)
            return;

        bool hasTitle = enableTitle && slide != null && !string.IsNullOrWhiteSpace(slide.title);
        titlePanel.gameObject.SetActive(enableTitle);
        titleCg.DOKill();
        if (!enableTitle)
        {
            titleCg.alpha = 0f;
            return;
        }

        // 更新样式（允许运行时修改参数）
        titleText.fontSize = titleFontSize;
        titleText.color = titleTextColor;
    if (titleBgImage != null) titleBgImage.color = titleBgColor;
    if (uiFont != null) titleText.font = uiFont; else if (titleFont != null) titleText.font = titleFont;

        titlePanel.anchoredPosition = new Vector2(0f, titleBottomOffset);
        float height = titleFontSize + titlePadding.y * 2f;
        titlePanel.sizeDelta = new Vector2(0f, height);
        // 更新 text 边距
        var trt = titleText.rectTransform;
        trt.offsetMin = new Vector2(titlePadding.x, titlePadding.y);
        trt.offsetMax = new Vector2(-titlePadding.x, -titlePadding.y);

        if (hasTitle)
        {
            titleText.text = slide.title.Trim();
            titleCg.DOFade(1f, titleFade).SetEase(Ease.OutCubic);
        }
        else
        {
            titleCg.DOFade(0f, titleFade).SetEase(Ease.OutCubic);
        }
    }

    private void UpdateClockUI(bool force = false)
    {
        if (!showClock || clockPanel == null || !clockPanel.gameObject.activeSelf) return;
        if (!force && Time.unscaledTime < nextClockUpdateTime) return;
        nextClockUpdateTime = Time.unscaledTime + 0.5f;
        var now = System.DateTime.Now;
        if (clockTimeText != null) clockTimeText.text = now.ToString(string.IsNullOrWhiteSpace(timeFormat) ? "HH:mm" : timeFormat);
        if (clockDateText != null) clockDateText.text = now.ToString(string.IsNullOrWhiteSpace(dateFormat) ? "yyyy年M月d日 dddd" : dateFormat);
    }

    private void ReorderOverlayChildren()
    {
        if (overlayRoot == null) return;
        // 最底层：背景填充（防止留边透出）
        if (bgFillImage != null) bgFillImage.transform.SetAsFirstSibling();
        // 其上：图片
        if (slideA != null) slideA.transform.SetSiblingIndex((bgFillImage != null ? bgFillImage.transform.GetSiblingIndex() + 1 : 0));
        if (slideB != null) slideB.transform.SetSiblingIndex(slideA != null ? slideA.transform.GetSiblingIndex() + 1 : (bgFillImage != null ? bgFillImage.transform.GetSiblingIndex() + 1 : 0));
        // 压暗层覆盖在图片之上
        if (dimBgImage != null) dimBgImage.transform.SetAsLastSibling();
        // 文本层在最上
        if (titlePanel != null) titlePanel.SetAsLastSibling();
        if (clockPanel != null && clockPanel.gameObject.activeSelf) clockPanel.SetAsLastSibling();
        if (hintPanel != null && hintPanel.gameObject.activeSelf) hintPanel.SetAsLastSibling();
        // 同步状态
        if (bgFillImage != null) bgFillImage.color = bgFillColor;
        if (dimBgImage != null) dimBgImage.color = new Color(0f, 0f, 0f, dimBackground);
        if (hintPanel != null) hintPanel.gameObject.SetActive(showUnlockHint && cruiseMode == CruiseMode.Lockscreen);
    }

    private void ApplyBlurSettings()
    {
        if (slideA == null || slideB == null) return;
        if (enableBlur && uiBlurShader != null)
        {
            if (blurMaterial == null || blurMaterial.shader != uiBlurShader)
            {
                blurMaterial = new Material(uiBlurShader);
            }
            blurMaterial.SetFloat("_BlurSize", blurSize);
            blurMaterial.SetFloat("_Iterations", blurIterations);
            slideA.material = blurMaterial;
            slideB.material = blurMaterial;
        }
        else
        {
            slideA.material = null;
            slideB.material = null;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // 在编辑器中调整参数时，尽量同步外观（不严格依赖执行顺序）
        if (overlayRoot != null)
        {
            ApplyOverlaySize();
        }
        if (titleText != null)
        {
            titleText.fontSize = titleFontSize;
            titleText.color = titleTextColor;
            if (uiFont != null) titleText.font = uiFont; else if (titleFont != null) titleText.font = titleFont;
        }
        if (titleBgImage != null)
        {
            titleBgImage.color = titleBgColor;
        }
        if (bgFillImage != null)
        {
            bgFillImage.color = bgFillColor;
        }
        if (dimBgImage != null)
        {
            dimBgImage.color = new Color(0f, 0f, 0f, dimBackground);
        }
        if (clockPanel != null)
        {
            clockPanel.gameObject.SetActive(showClock);
            UpdateClockUI(true);
            if (clockTimeText != null)
            {
                if (uiFont != null) clockTimeText.font = uiFont; else if (titleFont != null) clockTimeText.font = titleFont;
            }
            if (clockDateText != null)
            {
                if (uiFont != null) clockDateText.font = uiFont; else if (titleFont != null) clockDateText.font = titleFont;
            }
        }
        if (hintPanel != null)
        {
            hintPanel.gameObject.SetActive(showUnlockHint && cruiseMode == CruiseMode.Lockscreen);
            if (hintText != null) hintText.text = unlockHint;
            if (hintText != null)
            {
                if (uiFont != null) hintText.font = uiFont; else if (titleFont != null) hintText.font = titleFont;
            }
        }
        if (titlePanel != null)
        {
            float height = titleFontSize + titlePadding.y * 2f;
            titlePanel.anchoredPosition = new Vector2(0f, titleBottomOffset);
            titlePanel.sizeDelta = new Vector2(0f, height);
            var trt = titleText != null ? titleText.rectTransform : null;
            if (trt != null)
            {
                trt.offsetMin = new Vector2(titlePadding.x, titlePadding.y);
                trt.offsetMax = new Vector2(-titlePadding.x, -titlePadding.y);
            }
        }
        if (overlayCg != null)
        {
            overlayCg.blocksRaycasts = (cruiseMode == CruiseMode.Lockscreen) && blockRaycastsInLockscreen;
        }
        ApplyBlurSettings();
        ReorderOverlayChildren();
    }
#endif

    private void Shuffle<T>(IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
