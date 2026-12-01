using UnityEngine;
using UnityEditor;
using UnityEngine.UI;
using TMPro;
using System.IO;

public class SmartCampusUICreator : EditorWindow
{
    [MenuItem("南通大学/快速创建智慧校园UI")]
    public static void CreateSmartCampusUI()
    {
        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas != null)
        {
            if (EditorUtility.DisplayDialog("发现现有Canvas", "场景中已存在Canvas，是否在其上创建UI？", "是", "否，创建新Canvas"))
            {
                CreateSmartCampusUIStructure(canvas);
            }
            else
            {
                CreateNewMainCanvas();
            }
        }
        else
        {
            CreateNewMainCanvas();
        }
    }

    // 一键创建简洁型 HeaderPanel（包含左侧 LOGO+校训图，中部面包屑，右侧天气）
    [MenuItem("南通大学/添加/一键创建简洁HeaderPanel")]
    public static void CreateSimpleHeaderPanel()
    {
        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            if (!EditorUtility.DisplayDialog("未找到 Canvas", "场景中没有 Canvas，是否创建一个新的主 Canvas?", "创建", "取消"))
                return;
            CreateNewMainCanvas();
            canvas = FindObjectOfType<Canvas>();
        }

        // 查找或创建 HeaderPanel（Top Stretch）
        Transform headerTf = canvas.transform.Find("HeaderPanel");
        RectTransform headerRt;
        if (headerTf == null)
        {
            headerRt = CreateUIPanel(canvas.transform, "HeaderPanel",
                new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 104), new Vector2(0.5f, 1));
            var img = headerRt.GetComponent<Image>();
            if (img != null) img.color = new Color(0.05f, 0.08f, 0.12f, 0.85f); // 深色半透明
        }
        else
        {
            headerRt = headerTf as RectTransform ?? headerTf.GetComponent<RectTransform>();
            // 调整为顶部吸附
            headerRt.anchorMin = new Vector2(0, 1);
            headerRt.anchorMax = new Vector2(1, 1);
            headerRt.pivot = new Vector2(0.5f, 1);
            headerRt.sizeDelta = new Vector2(0, 104);
            headerRt.anchoredPosition = Vector2.zero;
            var img = headerRt.GetComponent<Image>();
            if (img == null) img = headerRt.gameObject.AddComponent<Image>();
            img.color = new Color(0.05f, 0.08f, 0.12f, 0.85f);
        }

        // 如果已有内容节点，避免重复创建；检查是否存在 Content 容器
        Transform content = headerRt.Find("Content");
        RectTransform contentRt;
        if (content == null)
        {
            var go = new GameObject("Content", typeof(RectTransform));
            go.transform.SetParent(headerRt, false);
            contentRt = go.GetComponent<RectTransform>();
            SetupFillRect(contentRt);
            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 16f;
            hlg.padding = new RectOffset(24, 24, 10, 10);
            hlg.childForceExpandHeight = false;
            hlg.childForceExpandWidth = false;
            // 让布局组控制子物体的宽度，这样 LayoutElement.flexibleWidth 才会生效，
            // 中部内容可以在 HeaderPanel 的矩形范围内按可用空间自适应而不是被挤到极窄导致换行。
            hlg.childControlHeight = true;
            hlg.childControlWidth = true;
        }
        else
        {
            contentRt = content as RectTransform ?? content.GetComponent<RectTransform>();
        }

        // 左侧组：Logo + 校训
        Transform leftGroup = contentRt.Find("LeftGroup");
        if (leftGroup == null)
        {
            leftGroup = CreateHGroup(contentRt, "LeftGroup", 12f);
            // Logo
            var logo = CreateImage(leftGroup, "Logo", "Assets/Textures/智慧校园UI/UI校园图片/NTUlogo.png", 55f);
            // 校训
            var motto = CreateImage(leftGroup, "Motto", "Assets/Textures/智慧校园UI/UI校园图片/NTU校训.png", 35f);
        }

        // 弹性填充
        CreateFlexibleSpace(contentRt, "Flex");

        // 中部：标题+面包屑（竖排）
        RectTransform centerGroupRt;
        var centerGroup = contentRt.Find("CenterGroup");
        if (centerGroup == null)
        {
            var cg = new GameObject("CenterGroup", typeof(RectTransform), typeof(VerticalLayoutGroup));
            cg.transform.SetParent(contentRt, false);
            centerGroupRt = cg.GetComponent<RectTransform>();
            var vlg = cg.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            // 关键：让纵向布局组控制子项的宽度，使标题/面包屑获得 CenterGroup 的可用宽度，文本保持“水平一行”显示
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            var le = cg.AddComponent<LayoutElement>();
            // 中部标题区域：提供一个合理的最小宽度，并允许按可用空间横向伸展
            le.minWidth = 320f;
            le.flexibleWidth = 2f;
        }
        else
        {
            centerGroupRt = centerGroup as RectTransform ?? centerGroup.GetComponent<RectTransform>();
        }

        // 绝对居中覆盖层：保证标题始终位于 HeaderPanel 的几何中心（不受左右内容宽度影响）
        RectTransform overlayCenterRt;
        var overlayCenter = headerRt.Find("OverlayCenter");
        if (overlayCenter == null)
        {
            var oc = new GameObject("OverlayCenter", typeof(RectTransform), typeof(VerticalLayoutGroup));
            oc.transform.SetParent(headerRt, false);
            overlayCenterRt = oc.GetComponent<RectTransform>();
            // 覆盖整个 HeaderPanel
            SetupFillRect(overlayCenterRt);
            var v = oc.GetComponent<VerticalLayoutGroup>();
            v.spacing = 2f;
            v.childAlignment = TextAnchor.MiddleCenter;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = false;
            v.childForceExpandHeight = false;
        }
        else
        {
            overlayCenterRt = overlayCenter as RectTransform ?? overlayCenter.GetComponent<RectTransform>();
            SetupFillRect(overlayCenterRt);
        }
        // 将旧的 Title/Breadcrumb 迁移到 OverlayCenter，避免重复与错位
        MoveChildIfExists(centerGroupRt, "Title", overlayCenterRt);
        MoveChildIfExists(centerGroupRt, "Breadcrumb", overlayCenterRt);

        // 标题（大号，绝对居中层）
        if (overlayCenterRt.Find("Title") == null)
        {
            var title = CreateUITextMeshPro(overlayCenterRt, "Title", "智慧校园交互大屏", Vector2.zero, Vector2.zero, Vector2.zero, 44f);
            title.alignment = TextAlignmentOptions.Center;
            title.color = new Color(1, 1, 1, 1f);
            title.enableWordWrapping = false;
            title.overflowMode = TextOverflowModes.Ellipsis;
            if (title is TMP_Text t) t.raycastTarget = false;
        }

        // 面包屑（小号，绝对居中层）
        if (overlayCenterRt.Find("Breadcrumb") == null)
        {
            var crumb = CreateUITextMeshPro(overlayCenterRt, "Breadcrumb", "作者 > 谷晓会", Vector2.zero, Vector2.zero, Vector2.zero, 18f);
            crumb.alignment = TextAlignmentOptions.Center;
            crumb.color = new Color(1, 1, 1, 0.85f);
            crumb.enableWordWrapping = false;
            crumb.overflowMode = TextOverflowModes.Ellipsis;
            if (crumb is TMP_Text t) t.raycastTarget = false;
        }

        // 弹性填充（右侧留位置）
        CreateFlexibleSpace(contentRt, "FlexRight");

        // 时钟（右侧，简洁）
        TextMeshProUGUI clockTmp;
        var clockTf = contentRt.Find("Clock");
        if (clockTf == null)
        {
            clockTmp = CreateUITextMeshPro(contentRt, "Clock", "--:--  ----/--/-- ---", Vector2.zero, Vector2.zero, Vector2.zero, 20f);
            var lec = clockTmp.gameObject.AddComponent<LayoutElement>();
            lec.minWidth = 190f;
            lec.flexibleWidth = 0f;
            clockTmp.alignment = TextAlignmentOptions.MidlineRight;
            clockTmp.color = new Color(1, 1, 1, 0.85f);
            clockTmp.enableWordWrapping = false;
            clockTmp.overflowMode = TextOverflowModes.Ellipsis;
        }
        else
        {
            clockTmp = clockTf.GetComponent<TextMeshProUGUI>();
        }

        // 天气（右侧，简单文本）
        TextMeshProUGUI weatherTmp;
        var wt = contentRt.Find("Weather");
        if (wt == null)
        {
            weatherTmp = CreateUITextMeshPro(contentRt, "Weather", "南通 多云 24℃", Vector2.zero, Vector2.zero, Vector2.zero, 20f);
            var lew = weatherTmp.gameObject.AddComponent<LayoutElement>();
            lew.minWidth = 160f;
            lew.flexibleWidth = 0f;
            weatherTmp.alignment = TextAlignmentOptions.MidlineRight;
            weatherTmp.color = new Color(1, 1, 1, 0.85f);
            weatherTmp.enableWordWrapping = false;
            weatherTmp.overflowMode = TextOverflowModes.Ellipsis;
        }
        else
        {
            weatherTmp = wt.GetComponent<TextMeshProUGUI>();
        }

        // 挂载运行时更新组件
        if (clockTmp != null)
        {
            var clk = AddOrGet<HeaderClock>(clockTmp.gameObject);
            clk.target = clockTmp;
            clk.timeFormat = "HH:mm  yyyy-MM-dd ddd";
            clk.updateInterval = 1f;
        }
        if (weatherTmp != null)
        {
            var hw = AddOrGet<HeaderWeather>(weatherTmp.gameObject);
            hw.target = weatherTmp;
            hw.city = "江苏省南通市崇川区";
            hw.mode = HeaderWeather.Mode.QWeather; // 默认使用真实天气
            hw.updateInterval = 3600f; // 每小时更新
            hw.qweatherLocationName = "江苏省南通市崇川区";
            // 自动尝试绑定 WeatherSettings 资源（若存在并在 Resources 路径下）
            var settings = Resources.Load<WeatherSettings>("WeatherSettings");
            if (settings != null)
            {
                hw.settings = settings;
            }
            else
            {
                // 提示创建 Settings 以填写 QWeather API Key
                if (EditorUtility.DisplayDialog("需要 QWeather API Key",
                    "要联网上取实时天气，需要在 Resources/WeatherSettings.asset 中配置 QWeather API Key。是否立即创建并前往填写？",
                    "创建并前往", "稍后"))
                {
                    CreateWeatherSettingsInResources();
                    settings = Resources.Load<WeatherSettings>("WeatherSettings");
                    if (settings != null)
                    {
                        hw.settings = settings;
                        EditorGUIUtility.PingObject(settings);
                    }
                }
                else
                {
                    Debug.Log("ℹ️ 未配置 QWeather Key，HeaderWeather 将临时回退到模拟模式，填好 Key 后会自动恢复在线天气。");
                }
            }
        }

    // 提升到最上层渲染
        headerRt.SetAsLastSibling();
    // 覆盖层置于 HeaderPanel 子层级最上，以确保文本不被左右元素遮挡
    var ocTf = headerRt.Find("OverlayCenter");
    if (ocTf != null) ocTf.SetAsLastSibling();
        Selection.activeGameObject = headerRt.gameObject;
        EditorGUIUtility.PingObject(headerRt.gameObject);
        Debug.Log("✅ 已创建/更新简洁 HeaderPanel（Logo + 校训 + 面包屑 + 天气）。");
    }

    static Transform CreateHGroup(Transform parent, string name, float spacing)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        var h = go.GetComponent<HorizontalLayoutGroup>();
        h.spacing = spacing;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlHeight = true;
        h.childForceExpandHeight = false;
        h.childControlWidth = false;
        h.childForceExpandWidth = false;
        return rt;
    }

    static Image CreateImage(Transform parent, string name, string assetPath, float preferredHeight)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.preserveAspect = true;
        // 加载精灵
        var sp = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        if (sp != null)
        {
            img.sprite = sp;
        }
        else
        {
            Debug.LogWarning($"未找到图片资源: {assetPath}");
        }
        var le = go.AddComponent<LayoutElement>();
        le.preferredHeight = preferredHeight;
        le.preferredWidth = -1; // 由 preserveAspect 决定
        return img;
    }

    static void CreateFlexibleSpace(Transform parent, string name)
    {
        if (parent.Find(name) != null) return;
        var go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var le = go.GetComponent<LayoutElement>();
        le.flexibleWidth = 1f;
    }

    static T AddOrGet<T>(GameObject go) where T : Component
    {
        var t = go.GetComponent<T>();
        if (t == null) t = go.AddComponent<T>();
        return t;
    }

    static void CreateNewMainCanvas()
    {
        GameObject canvasObj = new GameObject("MainCanvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();
        EnsureEventSystem();
        CreateSmartCampusUIStructure(canvas);
    }

    static void EnsureEventSystem()
    {
        if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
        {
            var eventSystem = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.EventSystems.StandaloneInputModule));
        }
    }

    static void CreateSmartCampusUIStructure(Canvas canvas)
    {
        // 1. 创建主控制器
        GameObject controllerObj = new GameObject("SmartCampusController");
        controllerObj.transform.SetParent(canvas.transform, false);
        SetupFillRect(controllerObj.AddComponent<RectTransform>());
        UIControl uiControl = controllerObj.AddComponent<UIControl>();

        // 2. 创建基础UI (Header, Bottom, Buttons)
        uiControl.RectTrans_head_img = CreateUIPanel(canvas.transform, "HeaderPanel", new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 100), new Vector2(0.5f, 1));
        uiControl.RectTrans_bottom_img = CreateUIPanel(canvas.transform, "BottomPanel", new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 80), new Vector2(0.5f, 0));
        uiControl.RectTrans_Func_btn_Group = CreateUIPanel(uiControl.RectTrans_bottom_img, "ButtonGroup", new Vector2(0.1f, 0), new Vector2(0.9f, 1), Vector2.zero, Vector2.zero);
        
        // 3. 创建按钮并绑定到UIControl
        uiControl.NtuNews_btn = CreateUIButton(uiControl.RectTrans_Func_btn_Group, "NtuNewsButton", "通大要闻", new Vector2(0.08f, 0.5f));
        uiControl.CampusHighlights_btn = CreateUIButton(uiControl.RectTrans_Func_btn_Group, "CampusHighlightsButton", "校园看点", new Vector2(0.24f, 0.5f));
        uiControl.CampusStories_btn = CreateUIButton(uiControl.RectTrans_Func_btn_Group, "CampusStoriesButton", "百十通大", new Vector2(0.40f, 0.5f));
        uiControl.MediaWatch_btn = CreateUIButton(uiControl.RectTrans_Func_btn_Group, "MediaWatchButton", "媒体看通大", new Vector2(0.56f, 0.5f));
        uiControl.VideoNtu_btn = CreateUIButton(uiControl.RectTrans_Func_btn_Group, "VideoNtuButton", "影像通大", new Vector2(0.72f, 0.5f));
        uiControl.DataNtu_btn = CreateUIButton(uiControl.RectTrans_Func_btn_Group, "DataNtuButton", "数据通大", new Vector2(0.88f, 0.5f));

        // 4. 创建各个功能面板的控制器和UI（在 MainCanvas 阶段即生成 Left/Right/Center 结构）
        // 4.1 通大要闻
        var ntuNewsControllerObj = CreatePanelControllerObject(controllerObj.transform, "NtuNewsPanel");
        uiControl.ntuNewsPanel = ntuNewsControllerObj.AddComponent<NtuNewsPanelController>();
        CreateOverlayGroupForPanel(ntuNewsControllerObj, "NtuNewsOverlay",
            out var newsLeft, out var newsRight, out var newsCenter, out var newsCloseBtn);
        uiControl.ntuNewsPanel.leftPanel = newsLeft;
        uiControl.ntuNewsPanel.rightPanel = newsRight;
        uiControl.ntuNewsPanel.centerPanel = newsCenter;
        uiControl.ntuNewsPanel.closeCenterPanelButton = newsCloseBtn;

        // 4.2 校园看点
        var highlightsControllerObj = CreatePanelControllerObject(controllerObj.transform, "CampusHighlightsPanel");
        uiControl.campusHighlightsPanel = highlightsControllerObj.AddComponent<CampusHighlightsPanelController>();
        CreateOverlayGroupForPanel(highlightsControllerObj, "CampusHighlightsOverlay",
            out var hlLeft, out var hlRight, out var hlCenter, out var hlCloseBtn);
        uiControl.campusHighlightsPanel.leftPanel = hlLeft;
        uiControl.campusHighlightsPanel.rightPanel = hlRight;
        uiControl.campusHighlightsPanel.centerPanel = hlCenter;
        uiControl.campusHighlightsPanel.closeCenterPanelButton = hlCloseBtn;

        // 4.3 百十通大（统一 Left/Right/Center 结构）
        var storiesControllerObj = CreatePanelControllerObject(controllerObj.transform, "CampusStoriesPanel");
        uiControl.campusStoriesPanel = storiesControllerObj.AddComponent<CampusStoriesPanelController>();
        CreateOverlayGroupForPanel(storiesControllerObj, "CampusStoriesOverlay",
            out var csLeft, out var csRight, out var csCenter, out var csCloseBtn);
        uiControl.campusStoriesPanel.leftPanel = csLeft;
        uiControl.campusStoriesPanel.rightPanel = csRight;
        uiControl.campusStoriesPanel.centerPanel = csCenter;
        uiControl.campusStoriesPanel.closeCenterPanelButton = csCloseBtn;

        // 4.4 媒体看通大
        var mediaControllerObj = CreatePanelControllerObject(controllerObj.transform, "MediaWatchPanel");
        uiControl.mediaWatchPanel = mediaControllerObj.AddComponent<MediaWatchPanelController>();
        CreateOverlayGroupForPanel(mediaControllerObj, "MediaWatchOverlay",
            out var mwLeft, out var mwRight, out var mwCenter, out var mwCloseBtn);
        uiControl.mediaWatchPanel.leftPanel = mwLeft;
        uiControl.mediaWatchPanel.rightPanel = mwRight;
        uiControl.mediaWatchPanel.centerPanel = mwCenter;
        uiControl.mediaWatchPanel.closeCenterPanelButton = mwCloseBtn;

        // 4.5 影像通大
        var videoControllerObj = CreatePanelControllerObject(controllerObj.transform, "VideoNtuPanel");
        uiControl.videoNtuPanel = videoControllerObj.AddComponent<VideoNtuPanelController>();
        CreateOverlayGroupForPanel(videoControllerObj, "VideoNtuOverlay",
            out var vdLeft, out var vdRight, out var vdCenter, out var vdCloseBtn);
        uiControl.videoNtuPanel.leftPanel = vdLeft;
        uiControl.videoNtuPanel.rightPanel = vdRight;
        uiControl.videoNtuPanel.centerPanel = vdCenter;
        uiControl.videoNtuPanel.closeCenterPanelButton = vdCloseBtn;

        // 4.6 数据通大
        var dataControllerObj = CreatePanelControllerObject(controllerObj.transform, "DataNtuPanel");
        uiControl.dataNtuPanel = dataControllerObj.AddComponent<DataNtuPanelController>();
        CreateOverlayGroupForPanel(dataControllerObj, "DataNtuOverlay",
            out var dtLeft, out var dtRight, out var dtCenter, out var dtCloseBtn);
        uiControl.dataNtuPanel.leftPanel = dtLeft;
        uiControl.dataNtuPanel.rightPanel = dtRight;
        uiControl.dataNtuPanel.centerPanel = dtCenter;
        uiControl.dataNtuPanel.closeCenterPanelButton = dtCloseBtn;

        // 5. 创建其他全局组件
        uiControl.lightingEffects = new GameObject("UILightingEffectsComponent", typeof(UILightingEffects)).GetComponent<UILightingEffects>();
        uiControl.lightingEffects.transform.SetParent(controllerObj.transform, false);

        // 5.1 添加态势巡航管理器（Idle 巡航）
        var idleCruise = controllerObj.GetComponent<UIIdleCruiseManager>();
        if (idleCruise == null)
        {
            idleCruise = controllerObj.AddComponent<UIIdleCruiseManager>();
            idleCruise.idleSeconds = 60f; // 默认60秒无交互进入巡航
            idleCruise.sourceMode = UIIdleCruiseManager.ImageSourceMode.ManualThenFolder; // 手工优先 + 目录补充
            // 启用锁屏全屏巡航+毛玻璃（若已安装模糊着色器）
            idleCruise.cruiseMode = UIIdleCruiseManager.CruiseMode.Lockscreen; // 全屏覆盖
            idleCruise.enableBlur = true;
            idleCruise.blurSize = 1.5f;
            idleCruise.blurIterations = 1;
            idleCruise.dimBackground = 0.2f;
            var blurShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/UIURPBlur.shader");
            if (blurShader != null)
            {
                idleCruise.uiBlurShader = blurShader;
            }
            else
            {
                Debug.LogWarning("⚠️ 未找到 Assets/Shaders/UIURPBlur.shader。已开启毛玻璃选项，但需要你导入/指定 UI 模糊 Shader 才能生效。");
            }
            // imagesFolderPath 留空，使用脚本内默认 Assets/UI/UI校园图片
            Debug.Log("✅ 已为 SmartCampusController 自动添加 UIIdleCruiseManager 组件。");
        }

        // 6. 创建封面面板
        CreateCoverPanel(canvas, uiControl);

        Debug.Log("✅ 智慧校园UI系统创建完成！所有组件已按新架构自动绑定。");
    }

    // --- Helper Methods ---

    static void CreateCoverPanel(Canvas canvas, UIControl mainUIControl)
    {
        GameObject coverPanelObj = new GameObject("CoverPanel");
        coverPanelObj.transform.SetParent(canvas.transform, false);
        SetupFillRect(coverPanelObj.AddComponent<RectTransform>());
        
        CoverPanelController coverController = coverPanelObj.AddComponent<CoverPanelController>();
        coverController.coverCanvasGroup = coverPanelObj.AddComponent<CanvasGroup>();
        
        // 添加背景图片
        Image bgImage = coverPanelObj.AddComponent<Image>();
        bgImage.color = new Color(0.05f, 0.1f, 0.15f, 1); // 深蓝色背景

        // 创建标题
        coverController.titleText = CreateUITextMeshPro(coverPanelObj.transform, "Title", "智慧校园交互大屏", 
            new Vector2(0.5f, 0.65f), new Vector2(0.5f, 0.65f), Vector2.zero, 60f);
        
        // 创建副标题
        coverController.subtitleText = CreateUITextMeshPro(coverPanelObj.transform, "Subtitle", "南\n通\n大\n学", 
            new Vector2(0.45f, 0.65f), new Vector2(0.45f, 0.65f), Vector2.zero, 40f);

        // 创建进入按钮
        coverController.enterButton = CreateUIButton(coverPanelObj.transform, "EnterButton", "进入系统", 
            new Vector2(0.5f, 0.3f), new Vector2(0.5f, 0.3f), Vector2.zero, new Vector2(200, 60));

        // 链接 CameraControl 脚本
        CameraControl cameraControl = FindObjectOfType<CameraControl>();
        if (cameraControl != null)
        {
            coverController.cameraControl = cameraControl;
        }
        else
        {
            Debug.LogWarning("⚠️ 未在场景中找到 CameraControl 脚本。请确保主摄像机上已挂载该脚本，并将其手动分配给 CoverPanel 上的 CoverPanelController。");
        }
        
        // 主UI的显隐由封面逻辑控制，这里不再主动隐藏
        // mainUIControl.gameObject.SetActive(false);
    }

    static GameObject CreatePanelControllerObject(Transform parent, string name)
    {
        // 直接创建带 RectTransform 的对象，避免后续 AddComponent<RectTransform>() 失败
        var panelObj = new GameObject(name, typeof(RectTransform));
        panelObj.transform.SetParent(parent, false);
        SetupFillRect(panelObj.GetComponent<RectTransform>());
        panelObj.AddComponent<CanvasGroup>(); // 为动画添加CanvasGroup
        panelObj.SetActive(false); // 默认隐藏
        return panelObj;
    }

    // 在父级下创建一个 Overlay 容器，并把传入的控制器对象移到该容器下；
    // 同时创建 LeftBgPanel/RightBgPanel/CenterPanel(+CloseButton) 三个兄弟节点并返回引用
    static void CreateOverlayGroupForPanel(GameObject controllerObj, string overlayName,
        out RectTransform leftPanel, out RectTransform rightPanel, out RectTransform centerPanel, out Button closeBtn)
    {
        var parent = controllerObj.transform.parent; // 现有父级（通常为 SmartCampusController）
        // OverlayRoot 需具备 RectTransform
        var overlayRoot = new GameObject(overlayName, typeof(RectTransform));
        overlayRoot.transform.SetParent(parent, false);
        var overlayRt = overlayRoot.GetComponent<RectTransform>();
        SetupFillRect(overlayRt);

        // 将控制器对象移到 Overlay 下
        controllerObj.transform.SetParent(overlayRoot.transform, false);

        // 左侧背景面板
    var leftGo = new GameObject("LeftBgPanel", typeof(RectTransform), typeof(Image));
    leftGo.transform.SetParent(overlayRoot.transform, false);
    leftPanel = leftGo.GetComponent<RectTransform>();
    var leftImg = leftGo.GetComponent<Image>();
        leftImg.color = new Color(0.1f, 0.1f, 0.1f, 0.5f);
        leftPanel.anchorMin = new Vector2(0, 0.5f);
        leftPanel.anchorMax = new Vector2(0, 0.5f);
        leftPanel.pivot = new Vector2(0, 0.5f);
        leftPanel.sizeDelta = new Vector2(400, 700);
        leftPanel.anchoredPosition = Vector2.zero;
        leftPanel.gameObject.SetActive(false);

        // 右侧背景面板
    var rightGo = new GameObject("RightBgPanel", typeof(RectTransform), typeof(Image));
    rightGo.transform.SetParent(overlayRoot.transform, false);
    rightPanel = rightGo.GetComponent<RectTransform>();
    var rightImg = rightGo.GetComponent<Image>();
        rightImg.color = new Color(0.1f, 0.1f, 0.1f, 0.5f);
        rightPanel.anchorMin = new Vector2(1, 0.5f);
        rightPanel.anchorMax = new Vector2(1, 0.5f);
        rightPanel.pivot = new Vector2(1, 0.5f);
        rightPanel.sizeDelta = new Vector2(400, 700);
        rightPanel.anchoredPosition = Vector2.zero;
        rightPanel.gameObject.SetActive(false);

        // 中央面板
    var centerGo = new GameObject("CenterPanel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
    centerGo.transform.SetParent(overlayRoot.transform, false);
    centerPanel = centerGo.GetComponent<RectTransform>();
    var centerImg = centerGo.GetComponent<Image>();
        centerImg.color = new Color(0.2f, 0.2f, 0.2f, 0.8f);
        centerPanel.anchorMin = new Vector2(0.5f, 0.5f);
        centerPanel.anchorMax = new Vector2(0.5f, 0.5f);
        centerPanel.pivot = new Vector2(0.5f, 0.5f);
        centerPanel.sizeDelta = new Vector2(800, 700);
        centerPanel.anchoredPosition = Vector2.zero;
        centerPanel.gameObject.SetActive(false);

        // 关闭按钮
    var closeGo = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
    closeGo.transform.SetParent(centerPanel, false);
    var closeRt = closeGo.GetComponent<RectTransform>();
        closeRt.anchorMin = new Vector2(1, 1);
        closeRt.anchorMax = new Vector2(1, 1);
        closeRt.pivot = new Vector2(1, 1);
        closeRt.sizeDelta = new Vector2(24, 24);
        closeRt.anchoredPosition = new Vector2(-12, -12);
        var closeImg = closeGo.GetComponent<Image>();
        closeImg.color = new Color(1, 1, 1, 0.8f);
        // X 文本
        var txtGo = new GameObject("Text");
        txtGo.transform.SetParent(closeGo.transform, false);
        var txt = txtGo.AddComponent<Text>();
        txt.text = "X";
        txt.font = NTUIFont.Chinese;
        txt.fontSize = 18;
        txt.color = Color.black;
        txt.alignment = TextAnchor.MiddleCenter;
        var txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.sizeDelta = Vector2.zero;
        txtRt.anchoredPosition = Vector2.zero;

        closeBtn = closeGo.GetComponent<Button>();
    }

    static RectTransform CreateUIPanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta, Vector2? pivot = null)
    {
        var panel = new GameObject(name, typeof(Image));
        panel.transform.SetParent(parent, false);
        var rectTransform = panel.GetComponent<RectTransform>();
        if (pivot.HasValue)
        {
            rectTransform.pivot = pivot.Value;
        }
        rectTransform.anchorMin = anchorMin;
        rectTransform.anchorMax = anchorMax;
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = sizeDelta;
        panel.GetComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.8f);
        return rectTransform;
    }

    static Button CreateUIButton(Transform parent, string name, string text, Vector2 anchor, Vector2? size = null)
    {
        return CreateUIButton(parent, name, text, anchor, anchor, Vector2.zero, size ?? new Vector2(120, 50));
    }

    static Button CreateUIButton(Transform parent, string name, string text, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        var buttonObj = new GameObject(name, typeof(Image), typeof(Button));
        buttonObj.transform.SetParent(parent, false);
        var rectTransform = buttonObj.GetComponent<RectTransform>();
        rectTransform.anchorMin = anchorMin;
        rectTransform.anchorMax = anchorMax;
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = sizeDelta;
        buttonObj.GetComponent<Image>().color = new Color(0.2f, 0.6f, 1f, 0.8f);
        CreateUITextMeshPro(buttonObj.transform, "Text", text, Vector2.zero, Vector2.one, Vector2.zero, 24f);
        return buttonObj.GetComponent<Button>();
    }

    static TextMeshProUGUI CreateUITextMeshPro(Transform parent, string name, string text, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, float fontSize)
    {
        var textObj = new GameObject(name, typeof(TextMeshProUGUI));
        textObj.transform.SetParent(parent, false);
        var rectTransform = textObj.GetComponent<RectTransform>();
        rectTransform.anchorMin = anchorMin;
        rectTransform.anchorMax = anchorMax;
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = Vector2.zero;
        var textComponent = textObj.GetComponent<TextMeshProUGUI>();
        textComponent.text = text;
        textComponent.fontSize = fontSize;
        textComponent.color = Color.white;
        textComponent.alignment = TextAlignmentOptions.Center;

        // 加载并设置中文字体
        TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/SIMKAI SDF.asset");
        if (fontAsset != null)
        {
            textComponent.font = fontAsset;
        }
        else
        {
            Debug.LogWarning("警告：未能找到中文字体资源 'Assets/TextMesh Pro/Resources/Fonts & Materials/SIMKAI SDF.asset'。请检查路径是否正确。");
        }

        return textComponent;
    }

    static void SetupFillRect(RectTransform rect, Vector2? anchorMin = null, Vector2? anchorMax = null)
    {
        rect.anchorMin = anchorMin ?? Vector2.zero;
        rect.anchorMax = anchorMax ?? Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    static void MoveChildIfExists(Transform from, string childName, Transform to)
    {
        if (from == null || to == null) return;
        var child = from.Find(childName);
        if (child == null) return;
        child.SetParent(to, false);
        var rt = child as RectTransform ?? child.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
        }
    }

    // 额外工具：为当前场景一键添加/确保态势巡航管理器
    [MenuItem("南通大学/添加/一键添加态势巡航管理器")]
    public static void EnsureIdleCruiseManager()
    {
        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            if (!EditorUtility.DisplayDialog("未找到 Canvas", "场景中没有 Canvas，是否创建一个新的主 Canvas?", "创建", "取消"))
                return;
            CreateNewMainCanvas();
            canvas = FindObjectOfType<Canvas>();
        }

        // 优先挂载到 SmartCampusController；否则在 Canvas 下创建一个管理节点
        Transform controller = canvas.transform.Find("SmartCampusController");
        if (controller == null)
        {
            var go = new GameObject("SmartCampusController");
            controller = go.transform;
            controller.SetParent(canvas.transform, false);
            SetupFillRect(go.AddComponent<RectTransform>());
        }

        var mgr = controller.GetComponent<UIIdleCruiseManager>();
        if (mgr == null)
        {
            mgr = controller.gameObject.AddComponent<UIIdleCruiseManager>();
            mgr.idleSeconds = 60f;
            mgr.sourceMode = UIIdleCruiseManager.ImageSourceMode.ManualThenFolder;
            Debug.Log("✅ 已添加 UIIdleCruiseManager 到 SmartCampusController。");
        }
        else
        {
            Debug.Log("ℹ️ 场景中已存在 UIIdleCruiseManager。");
        }

        Selection.activeGameObject = controller.gameObject;
        EditorGUIUtility.PingObject(controller.gameObject);
    }

    // 额外工具：创建 WeatherSettings 到 Resources，方便 QWeather 使用
    [MenuItem("南通大学/添加/创建 WeatherSettings (Resources)")]
    public static void CreateWeatherSettingsInResources()
    {
        // 先查找是否已有存在的 WeatherSettings 资源
        var guids = AssetDatabase.FindAssets("t:WeatherSettings");
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Replace('\\','/').StartsWith("Assets/Resources/"))
            {
                var exist = AssetDatabase.LoadAssetAtPath<WeatherSettings>(path);
                Selection.activeObject = exist;
                EditorGUIUtility.PingObject(exist);
                Debug.Log($"ℹ️ 已存在 Resources 下的 WeatherSettings：{path}");
                return;
            }
        }

        // 确保 Resources 目录存在
        string resourcesDir = "Assets/Resources";
        if (!Directory.Exists(resourcesDir))
        {
            Directory.CreateDirectory(resourcesDir);
            AssetDatabase.Refresh();
        }

        string assetPath = Path.Combine(resourcesDir, "WeatherSettings.asset").Replace('\\','/');
        if (File.Exists(assetPath))
        {
            var exist = AssetDatabase.LoadAssetAtPath<WeatherSettings>(assetPath);
            Selection.activeObject = exist;
            EditorGUIUtility.PingObject(exist);
            Debug.Log("ℹ️ WeatherSettings.asset 已存在于 Resources，已为你选中。");
            return;
        }

        var settings = ScriptableObject.CreateInstance<WeatherSettings>();
        settings.qweatherApiKey = "在此填写你的 QWeather API Key";
        AssetDatabase.CreateAsset(settings, assetPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeObject = settings;
        EditorGUIUtility.PingObject(settings);
        Debug.Log($"✅ 已在 {assetPath} 创建 WeatherSettings。请在 Inspector 中填写 QWeather API Key。");
    }
}