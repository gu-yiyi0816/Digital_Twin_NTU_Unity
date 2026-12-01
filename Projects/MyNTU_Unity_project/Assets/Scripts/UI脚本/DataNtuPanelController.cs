using UnityEngine;
using DG.Tweening;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Linq;
using System.Collections.Generic;

[RequireComponent(typeof(CanvasGroup))]
public class DataNtuPanelController : MonoBehaviour
{
    private CanvasGroup canvasGroup;
    private bool isPanelVisible = false;
    public bool IsPanelVisible => isPanelVisible;

    public RectTransform leftPanel;
    public RectTransform rightPanel;
    public RectTransform centerPanel;
    public Button closeCenterPanelButton;

    private CanvasGroup centerPanelCanvasGroup;
    // 使用通用 Component + 反射，避免在某些编译环境下类型解析失败
    private Component dataVisualizer;
    private Component chartDrawer;
    private UILightingEffects lightingEffects;

    private float animationDurationShow = 0.8f;
    private float animationDurationHide = 0.6f;
    // 操作版本号：用于抵消交错补间回调导致的误关
    private int centerPanelOpVersion = 0;

    [Header("中文字体（可选）")]
    [Tooltip("给 TextMeshPro 文本使用的支持中文的 SDF 字体资产（用于图表标题等TMP文本）")]
    public TMP_FontAsset chineseTMPFont;
    [Tooltip("给 UnityEngine.UI.Text 使用的中文字体（动态/位图字体，建议选择包含中文字形的字体，如思源黑体等）")]
    public Font chineseUIFont;

    // 内置可视化与图表（替代 DataNTUVisualizer / ChartDrawer 外部类型）
    private class DataItem
    {
        public float value;
        public string label;
        public string subtitle;
        public string icon;
        public Color color;
    }
    private class DataSet
    {
        public string title;
        public List<DataItem> items;
    }

    // 运行时引用
    private Text mainTitleText;
    // 新结构：垂直布局的三个区域
    private RectTransform headerArea;
    private RectTransform graphArea;
    private RectTransform statsArea;
    // 图形区域：网格 + 连接线层
    private GridLayoutGroup graphGrid;
    private RectTransform linesLayer;
    private readonly List<GameObject> graphBlocks = new List<GameObject>();
    private readonly List<GameObject> lineObjects = new List<GameObject>();
    // 数值区域：水平布局
    private HorizontalLayoutGroup statsRow;
    private readonly List<GameObject> statsBlocks = new List<GameObject>();

    // 旧实现已移除（圆圈/柱状图）

    // 数据集
    private List<DataSet> dataSets;
    private int currentDataSetIndex = 0;

    [Header("侧边赛博特效")]
    [Tooltip("是否启用左右面板的赛博侧边特效（描边、呼吸内线、竖向扫描带）")]
    public bool enableSideFX = true;
    [Tooltip("侧边特效的主题颜色（建议与金色装饰线一致）")]
    public Color sideFXColor = new Color(0.93f, 0.78f, 0.35f, 1f); // 金色
    [Tooltip("竖向扫描带一次扫描的时长（秒）")]
    public float sweepInterval = 3.0f;
    [Tooltip("是否在中心面板添加轻微的全息闪烁效果（不影响可读性）")]
    public bool enableCenterHoloFlicker = true;

    void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
        canvasGroup.alpha = 0;
        gameObject.SetActive(false);

        // 仅查找已由编辑器/工具创建的节点，不再动态生成
        if (leftPanel == null) leftPanel = FindSiblingRect("LeftBgPanel");
        if (rightPanel == null) rightPanel = FindSiblingRect("RightBgPanel");
        if (centerPanel == null) centerPanel = FindSiblingRect("CenterPanel");

        // 自愈：若 DataNtuOverlay 下的某些面板被误删，则在运行时自动补齐
        EnsureOverlayPanelsExist();
        EnsureCenterPanelParent();

        if (centerPanel != null)
        {
            centerPanelCanvasGroup = centerPanel.GetComponent<CanvasGroup>();
            if (centerPanelCanvasGroup == null) centerPanelCanvasGroup = centerPanel.gameObject.AddComponent<CanvasGroup>();
            // 不再隐藏 GameObject，本控件仅通过 CanvasGroup 控制可见与交互
            centerPanelCanvasGroup.alpha = 0f;
            centerPanelCanvasGroup.blocksRaycasts = false;
            centerPanelCanvasGroup.interactable = false;
        }

        if (closeCenterPanelButton == null && centerPanel != null)
        {
            var closeTf = centerPanel.Find("CloseButton");
            if (closeTf != null) closeCenterPanelButton = closeTf.GetComponent<Button>();
        }
        // 构建左右与中间内容
        EnsureLeftRightPanelsUI();
        EnsureCenterPanelUI();

        if (closeCenterPanelButton != null)
        {
            closeCenterPanelButton.onClick.AddListener(HideCenterPanel);
        }
    }

    // 若 CenterPanel 被错误地移动到其他父节点（例如 UILightingEffects 误挂到自身导致的重定位），将其拉回 Overlay
    private void EnsureCenterPanelParent()
    {
        if (centerPanel == null) return;
        Transform overlay = transform.parent != null ? transform.parent : transform;
        if (centerPanel.parent != overlay)
        {
            Debug.LogWarning($"CenterPanel 父级异常，检测到位于 '{centerPanel.parent?.name}'. 已自动还原到 '{overlay.name}'.");
            centerPanel.SetParent(overlay, false);
        }
    }

    private RectTransform FindSiblingRect(string name)
    {
        var p = transform.parent != null ? transform.parent : transform;
        var tf = p.Find(name);
        if (tf == null) return null;
        return tf as RectTransform ?? tf.GetComponent<RectTransform>();
    }

    // 运行时自愈：保障 LeftBgPanel / RightBgPanel / CenterPanel (+CloseButton) 存在
    private void EnsureOverlayPanelsExist()
    {
        Transform overlay = transform.parent != null ? transform.parent : transform;
        // Left
        if (leftPanel == null)
        {
            var leftGo = new GameObject("LeftBgPanel", typeof(RectTransform), typeof(Image));
            leftGo.transform.SetParent(overlay, false);
            leftPanel = leftGo.GetComponent<RectTransform>();
            var img = leftGo.GetComponent<Image>();
            img.color = new Color(0.1f, 0.1f, 0.1f, 0.5f);
            leftPanel.anchorMin = new Vector2(0, 0.5f);
            leftPanel.anchorMax = new Vector2(0, 0.5f);
            leftPanel.pivot = new Vector2(0, 0.5f);
            leftPanel.sizeDelta = new Vector2(400, 700);
            leftPanel.anchoredPosition = Vector2.zero;
            // 面板保持激活，仅用于布局；初始通过位置/透明度隐藏
        }

        // Right
        if (rightPanel == null)
        {
            var rightGo = new GameObject("RightBgPanel", typeof(RectTransform), typeof(Image));
            rightGo.transform.SetParent(overlay, false);
            rightPanel = rightGo.GetComponent<RectTransform>();
            var img = rightGo.GetComponent<Image>();
            img.color = new Color(0.1f, 0.1f, 0.1f, 0.5f);
            rightPanel.anchorMin = new Vector2(1, 0.5f);
            rightPanel.anchorMax = new Vector2(1, 0.5f);
            rightPanel.pivot = new Vector2(1, 0.5f);
            rightPanel.sizeDelta = new Vector2(400, 700);
            rightPanel.anchoredPosition = Vector2.zero;
            // 面板保持激活，仅用于布局；初始通过位置/透明度隐藏
        }

        // Center
        if (centerPanel == null)
        {
            var centerGo = new GameObject("CenterPanel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            centerGo.transform.SetParent(overlay, false);
            centerPanel = centerGo.GetComponent<RectTransform>();
            var img = centerGo.GetComponent<Image>();
            img.color = new Color(0.2f, 0.2f, 0.2f, 0.8f);
            centerPanel.anchorMin = new Vector2(0.5f, 0.5f);
            centerPanel.anchorMax = new Vector2(0.5f, 0.5f);
            centerPanel.pivot = new Vector2(0.5f, 0.5f);
            centerPanel.sizeDelta = new Vector2(800, 700);
            centerPanel.anchoredPosition = Vector2.zero;
            // CenterPanel 保持激活，初始透明且不拦截事件

            // CloseButton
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

            closeCenterPanelButton = closeGo.GetComponent<Button>();
            closeCenterPanelButton.onClick.AddListener(HideCenterPanel);
        }
    }

    #region 构建展示内容
    // 左右面板：根据官网“数据通大”展示摘要
    private void EnsureLeftRightPanelsUI()
    {
        try
        {
            if (leftPanel != null)
            {
                if (leftPanel.Find("ContentRoot") == null)
                {
                    BuildStatsPanel(leftPanel, "学科建设", new (string, string)[]
                    {
                        ("27", "学院"),
                        ("8",  "博士学位授权点"),
                        ("25", "一级学科硕士点"),
                        ("30", "硕士专业学位点")
                    });
                }
            }

            if (rightPanel != null)
            {
                if (rightPanel.Find("ContentRoot") == null)
                {
                    BuildStatsPanel(rightPanel, "师资与专业", new (string, string)[]
                    {
                        ("12",   "ESI学科全球前1%"),
                        ("3274", "教职工"),
                        ("1913", "博士、硕士生导师"),
                        ("79",   "本科招生专业")
                    });
                }
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"EnsureLeftRightPanelsUI 失败: {e.Message}");
        }
    }

    private void BuildStatsPanel(RectTransform root, string title, (string value, string label)[] items)
    {
        var img = root.GetComponent<Image>();
        if (img != null) img.color = new Color(0.45f, 0.0f, 0.0f, 0.75f); // 南通大学红半透明

        var content = new GameObject("ContentRoot", typeof(RectTransform));
        content.transform.SetParent(root, false);
        var crt = content.GetComponent<RectTransform>();
        crt.anchorMin = Vector2.zero;
        crt.anchorMax = Vector2.one;
        crt.offsetMin = new Vector2(20, 20);
        crt.offsetMax = new Vector2(-20, -20);

        // 左侧金色装饰竖线
        var accent = new GameObject("AccentLine", typeof(Image));
        accent.transform.SetParent(content.transform, false);
        var accImg = accent.GetComponent<Image>();
        accImg.color = new Color(0.93f, 0.78f, 0.35f, 0.8f);
        var accRt = accent.GetComponent<RectTransform>();
        accRt.anchorMin = new Vector2(0, 0);
        accRt.anchorMax = new Vector2(0, 1);
        accRt.pivot = new Vector2(0, 0.5f);
        accRt.sizeDelta = new Vector2(2, 0);
        accRt.anchoredPosition = new Vector2(0, 0);

        // 标题
    var titleGo = new GameObject("Title", typeof(Text));
        titleGo.transform.SetParent(content.transform, false);
        var titleTxt = titleGo.GetComponent<Text>();
        titleTxt.text = title;
    titleTxt.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
        titleTxt.alignment = TextAnchor.UpperLeft;
        titleTxt.fontSize = 26;
        titleTxt.color = new Color(1f, 0.9f, 0.7f, 1f);
        var titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0, 1);
        titleRt.anchorMax = new Vector2(1, 1);
        titleRt.pivot = new Vector2(0, 1);
        titleRt.sizeDelta = new Vector2(0, 40);
        titleRt.anchoredPosition = new Vector2(0, 0);

        // 列表
        float y = -50f;
        for (int i = 0; i < items.Length; i++)
        {
            var row = new GameObject($"Item_{i}", typeof(RectTransform));
            row.transform.SetParent(content.transform, false);
            var rowRt = row.GetComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0, 1);
            rowRt.anchorMax = new Vector2(1, 1);
            rowRt.pivot = new Vector2(0, 1);
            rowRt.sizeDelta = new Vector2(0, 60);
            rowRt.anchoredPosition = new Vector2(0, y);
            y -= 65f;

            // 行内圆点 + 主题小图标
            var dot = new GameObject("Dot", typeof(Image));
            dot.transform.SetParent(row.transform, false);
            var dotImg = dot.GetComponent<Image>();
            dotImg.color = new Color(0.93f, 0.78f, 0.35f, 1f);
            var dotRt = dot.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0, 0.5f);
            dotRt.anchorMax = new Vector2(0, 0.5f);
            dotRt.pivot = new Vector2(0.5f, 0.5f);
            dotRt.sizeDelta = new Vector2(8, 8);
            dotRt.anchoredPosition = new Vector2(10, 0);

            var iconGo = new GameObject("Icon", typeof(Text));
            iconGo.transform.SetParent(row.transform, false);
            var iconText = iconGo.GetComponent<Text>();
            iconText.text = GetIconForLabel(items[i].label);
            iconText.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            iconText.alignment = TextAnchor.MiddleCenter;
            iconText.fontSize = 18;
            iconText.color = GetIconColorForLabel(items[i].label);
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0, 0.5f);
            iconRt.anchorMax = new Vector2(0, 0.5f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.sizeDelta = new Vector2(24, 24);
            iconRt.anchoredPosition = new Vector2(28, 0);

            var valueGo = new GameObject("Value", typeof(Text));
            valueGo.transform.SetParent(row.transform, false);
            var vTxt = valueGo.GetComponent<Text>();
            vTxt.text = items[i].value;
            vTxt.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            vTxt.alignment = TextAnchor.MiddleLeft;
            vTxt.fontSize = 34;
            vTxt.color = new Color(0.91f, 0.78f, 0.38f, 1f); // 金色
            var vRt = valueGo.GetComponent<RectTransform>();
            vRt.anchorMin = new Vector2(0, 0);
            vRt.anchorMax = new Vector2(0, 1);
            vRt.pivot = new Vector2(0, 0.5f);
            vRt.sizeDelta = new Vector2(120, 60);
            vRt.anchoredPosition = new Vector2(56, 0);

            var labelGo = new GameObject("Label", typeof(Text));
            labelGo.transform.SetParent(row.transform, false);
            var lTxt = labelGo.GetComponent<Text>();
            lTxt.text = items[i].label;
            lTxt.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            lTxt.alignment = TextAnchor.MiddleLeft;
            lTxt.fontSize = 18;
            lTxt.color = Color.white;
            var lRt = labelGo.GetComponent<RectTransform>();
            lRt.anchorMin = new Vector2(0, 0);
            lRt.anchorMax = new Vector2(1, 1);
            lRt.pivot = new Vector2(0, 0.5f);
            lRt.offsetMin = new Vector2(186, 0);
            lRt.offsetMax = new Vector2(0, 0);

            // 行底部分隔线
            var sep = new GameObject("Separator", typeof(Image));
            sep.transform.SetParent(row.transform, false);
            var sepImg = sep.GetComponent<Image>();
            sepImg.color = new Color(1f, 1f, 1f, 0.08f);
            var sepRt = sep.GetComponent<RectTransform>();
            sepRt.anchorMin = new Vector2(0, 0);
            sepRt.anchorMax = new Vector2(1, 0);
            sepRt.pivot = new Vector2(0.5f, 0);
            sepRt.sizeDelta = new Vector2(0, 1);
            sepRt.anchoredPosition = new Vector2(0, 0);
        }
    }

    private string GetIconForLabel(string label)
    {
        if (string.IsNullOrEmpty(label)) return "●";
        if (label.Contains("学院")) return "🏛"; // 学院
        if (label.Contains("博士")) return "🎓"; // 博士点
        if (label.Contains("硕士")) return "🎓"; // 硕士点
        if (label.Contains("专业")) return "⚙"; // 专业学位点
        if (label.Contains("ESI") || label.Contains("前1%")) return "★"; // 星标
        if (label.Contains("教职工")) return "👩‍🏫"; // 教职工
        if (label.Contains("导师")) return "🎖"; // 导师
        if (label.Contains("本科")) return "📖"; // 本科专业
        return "●"; // 默认圆点
    }

    private Color GetIconColorForLabel(string label)
    {
        if (string.IsNullOrEmpty(label)) return Color.white;
        if (label.Contains("学院")) return new Color(1f, 0.85f, 0.4f);
        if (label.Contains("博士") || label.Contains("硕士")) return new Color(0.9f, 0.6f, 0.2f);
        if (label.Contains("ESI") || label.Contains("前1%")) return new Color(1f, 0.95f, 0.6f);
        if (label.Contains("教职工") || label.Contains("导师")) return new Color(0.8f, 0.9f, 1f);
        return Color.white;
    }

    // 中心面板：动态可视化 + 图表 + 切换按钮
    private void EnsureCenterPanelUI()
    {
        if (centerPanel == null) return;
        try
        {
            // 仅初始化一次
            if (centerPanel.Find("DataRoot") != null) return;

            var bg = centerPanel.GetComponent<Image>();
            if (bg != null)
            {
                Color parsed;
                if (ColorUtility.TryParseHtmlString("#1E2A38", out parsed))
                {
                    bg.color = parsed; // 低饱和度灰蓝
                }
                bg.color = new Color(bg.color.r, bg.color.g, bg.color.b, 0.95f);
            }

            // 根容器 + 垂直布局
            var dataRoot = new GameObject("DataRoot", typeof(RectTransform), typeof(VerticalLayoutGroup));
            dataRoot.transform.SetParent(centerPanel, false);
            var rootRt = dataRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = new Vector2(20, 20);
            rootRt.offsetMax = new Vector2(-20, -20);
            var vlg = dataRoot.GetComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.spacing = 12f;
            vlg.padding = new RectOffset(0,0,0,0);

            // 顶部区域：标题栏
            var header = new GameObject("Header", typeof(RectTransform));
            header.transform.SetParent(dataRoot.transform, false);
            headerArea = header.GetComponent<RectTransform>();
            var headerLE = header.AddComponent<LayoutElement>();
            headerLE.minHeight = 50;
            headerLE.preferredHeight = 50;
            var titleGo = new GameObject("MainTitle", typeof(Text));
            titleGo.transform.SetParent(header.transform, false);
            mainTitleText = titleGo.GetComponent<Text>();
            mainTitleText.text = "NTU - 数据";
            mainTitleText.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            mainTitleText.fontSize = 28;
            mainTitleText.alignment = TextAnchor.MiddleLeft;
            mainTitleText.color = Color.white;
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0, 0);
            titleRt.anchorMax = new Vector2(1, 1);
            titleRt.offsetMin = Vector2.zero; titleRt.offsetMax = Vector2.zero;

            // 按钮行（仍然放在标题下）
            RectTransform btnRow = CreateButtonRow(dataRoot.transform);
            var btnLE = btnRow.gameObject.AddComponent<LayoutElement>();
            btnLE.minHeight = 40; btnLE.preferredHeight = 40;

            // 中部区域：图形展示（网格 + 连接线层）
            var graph = new GameObject("Graph", typeof(RectTransform));
            graph.transform.SetParent(dataRoot.transform, false);
            graphArea = graph.GetComponent<RectTransform>();
            var graphLE = graph.AddComponent<LayoutElement>();
            graphLE.flexibleHeight = 1;
            var gridGO = new GameObject("Grid", typeof(RectTransform), typeof(GridLayoutGroup));
            gridGO.transform.SetParent(graphArea, false);
            var gridRt = gridGO.GetComponent<RectTransform>();
            gridRt.anchorMin = new Vector2(0,0); gridRt.anchorMax = new Vector2(1,1); gridRt.offsetMin = Vector2.zero; gridRt.offsetMax = Vector2.zero;
            graphGrid = gridGO.GetComponent<GridLayoutGroup>();
            graphGrid.cellSize = new Vector2(120, 120);
            graphGrid.spacing = new Vector2(20, 20);
            graphGrid.childAlignment = TextAnchor.MiddleCenter;
            var lines = new GameObject("Lines", typeof(RectTransform));
            lines.transform.SetParent(graphArea, false);
            linesLayer = lines.GetComponent<RectTransform>();
            linesLayer.anchorMin = new Vector2(0,0); linesLayer.anchorMax = new Vector2(1,1); linesLayer.offsetMin = Vector2.zero; linesLayer.offsetMax = Vector2.zero;

            // 底部区域：数值统计（水平布局）
            var stats = new GameObject("Stats", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            stats.transform.SetParent(dataRoot.transform, false);
            statsArea = stats.GetComponent<RectTransform>();
            var statsLE = stats.AddComponent<LayoutElement>();
            statsLE.minHeight = 110; statsLE.preferredHeight = 120;
            statsRow = stats.GetComponent<HorizontalLayoutGroup>();
            statsRow.childAlignment = TextAnchor.MiddleCenter;
            statsRow.spacing = 16f;
            statsRow.childForceExpandWidth = true;
            statsRow.childForceExpandHeight = true;

            // 绑定按钮事件
            var btns = btnRow.GetComponentsInChildren<Button>(true);
            if (btns.Length >= 3)
            {
                btns[0].onClick.AddListener(ShowStudentData);
                btns[1].onClick.AddListener(ShowDisciplineData);
                btns[2].onClick.AddListener(ShowFacultyData);
            }
            // 初始化数据集并显示默认数据
            InitializeDataSets();
            ShowStudentData();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"EnsureCenterPanelUI 失败: {e.Message}");
        }
    }

    // （旧）辅助区域构建方法已移除

    private RectTransform CreateButtonRow(Transform parent)
    {
        var row = new GameObject("Buttons", typeof(RectTransform));
        row.transform.SetParent(parent, false);
        var rt = row.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.pivot = new Vector2(0.5f, 1);
        rt.sizeDelta = new Vector2(0, 40);
        rt.anchoredPosition = new Vector2(0, -55);

        CreateButton(rt, "学生规模", new Vector2(0f, 0), new Vector2(0.33f, 1));
        CreateButton(rt, "学科建设", new Vector2(0.33f, 0), new Vector2(0.66f, 1));
        CreateButton(rt, "师资力量", new Vector2(0.66f, 0), new Vector2(1f, 1));
        return rt;
    }

    private void CreateButton(RectTransform parent, string text, Vector2 anchorMin, Vector2 anchorMax)
    {
        var go = new GameObject(text + "Button", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = new Vector2(5, 0);
        rt.offsetMax = new Vector2(-5, 0);

        var img = go.GetComponent<Image>();
        img.color = new Color(0.6f, 0.15f, 0.15f, 0.9f);

        var labelGo = new GameObject("Text", typeof(Text));
        labelGo.transform.SetParent(go.transform, false);
        var txt = labelGo.GetComponent<Text>();
        txt.text = text;
        txt.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.fontSize = 18;
        txt.color = Color.white;
        var lrt = labelGo.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
    }

    // （旧）圆圈模板构建已移除

    // ================= 内置数据与渲染 =================
    private void InitializeDataSets()
    {
        dataSets = new List<DataSet>
        {
            new DataSet
            {
                title = "学生规模",
                items = new List<DataItem>
                {
                    new DataItem{ value=47000, label="全日制在校本科生", subtitle="", icon="👨‍🎓", color=new Color(0.8f,0.2f,0.2f)},
                    new DataItem{ value=6400,  label="全日制在校研究生", subtitle="", icon="🎓",   color=new Color(0.2f,0.4f,0.8f)},
                    new DataItem{ value=1000,  label="留学生",           subtitle="", icon="🌍",   color=new Color(0.2f,0.7f,0.3f)},
                    new DataItem{ value=3,     label="校区",             subtitle="", icon="🏫",   color=new Color(0.6f,0.2f,0.8f)},
                }
            },
            new DataSet
            {
                title = "学科建设",
                items = new List<DataItem>
                {
                    new DataItem{ value=27, label="学院",           subtitle="", icon="🏛️", color=new Color(0.8f,0.2f,0.2f)},
                    new DataItem{ value=8,  label="博士学位授权点", subtitle="", icon="🎯",  color=new Color(0.9f,0.6f,0.1f)},
                    new DataItem{ value=25, label="一级学科硕士点", subtitle="", icon="📚",  color=new Color(0.2f,0.6f,0.8f)},
                    new DataItem{ value=30, label="硕士专业学位点", subtitle="", icon="⚙️",  color=new Color(0.5f,0.3f,0.8f)},
                }
            },
            new DataSet
            {
                title = "师资力量",
                items = new List<DataItem>
                {
                    new DataItem{ value=12,   label="ESI学科全球排名前1%学科", subtitle="", icon="⭐",  color=new Color(0.9f,0.7f,0.1f)},
                    new DataItem{ value=3274, label="教职工",                 subtitle="", icon="👩‍🏫", color=new Color(0.2f,0.7f,0.4f)},
                    new DataItem{ value=1913, label="博士、硕士生导师",       subtitle="", icon="🎖️", color=new Color(0.7f,0.2f,0.5f)},
                    new DataItem{ value=79,   label="本科招生专业",           subtitle="", icon="📖",  color=new Color(0.3f,0.5f,0.8f)},
                }
            }
        };
    }

    private void ShowStudentData() => ShowDataSet(0);
    private void ShowDisciplineData() => ShowDataSet(1);
    private void ShowFacultyData() => ShowDataSet(2);

    private void ShowDataSet(int index)
    {
        if (dataSets == null || dataSets.Count == 0) InitializeDataSets();
        if (index < 0 || index >= dataSets.Count) return;
        currentDataSetIndex = index;
        var ds = dataSets[index];

        // 标题
        if (mainTitleText != null)
        {
            mainTitleText.text = chineseUIFont != null ? $"数据通大 • {ds.title}" : $"NTU • {ds.title}";
        }

    // 渲染中部网格 + 连接线
    RenderGraphBlocks(ds);
    // 渲染底部数值
    RenderStatsRow(ds);

        // 可选：更新灯光主题
        if (lightingEffects == null) lightingEffects = Object.FindObjectOfType<UILightingEffects>(true);
        if (lightingEffects != null && ds.items.Count > 0)
        {
            var primary = ds.items[0].color;
            var secondary = ds.items.Count > 1 ? ds.items[1].color : primary;
            lightingEffects.UpdateThemeColor(primary, secondary);
        }
    }

    private string FormatValue(float v)
    {
        if (v >= 10000f) return (v / 10000f).ToString("F1") + "万";
        if (v >= 1000f) return v.ToString("F0");
        return v.ToString("F0");
    }

    // （旧）圆圈渲染已移除

    // ============ 新版布局渲染 ============
    private void ClearGraph()
    {
        foreach (var go in graphBlocks) if (go) Destroy(go);
        graphBlocks.Clear();
        foreach (var lo in lineObjects) if (lo) Destroy(lo);
        lineObjects.Clear();
    }

    private void RenderGraphBlocks(DataSet ds)
    {
        if (graphGrid == null) return;
        ClearGraph();

        for (int i = 0; i < ds.items.Count; i++)
        {
            var it = ds.items[i];
            var block = new GameObject($"Block_{i}", typeof(RectTransform), typeof(Image));
            block.transform.SetParent(graphGrid.transform, false);
            var img = block.GetComponent<Image>();
            var c = it.color; c.a = 0.8f; img.color = c;
            var rt = block.GetComponent<RectTransform>();
            rt.sizeDelta = graphGrid.cellSize;

            // 阴影
            var sh = block.AddComponent<Shadow>();
            sh.effectColor = new Color(0,0,0,0.5f);
            sh.effectDistance = new Vector2(2, -2);

            // Label（底）
            var lblGo = new GameObject("Label", typeof(Text));
            lblGo.transform.SetParent(block.transform, false);
            var lbl = lblGo.GetComponent<Text>();
            lbl.text = it.label;
            lbl.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            lbl.alignment = TextAnchor.LowerCenter;
            lbl.fontSize = 12; lbl.color = Color.white;
            var lblRt = lblGo.GetComponent<RectTransform>();
            lblRt.anchorMin = new Vector2(0,0); lblRt.anchorMax = new Vector2(1,0); lblRt.pivot = new Vector2(0.5f,0);
            lblRt.sizeDelta = new Vector2(0, 28); lblRt.anchoredPosition = new Vector2(0, 4);

            // 数值（中）
            var valGo = new GameObject("Value", typeof(Text));
            valGo.transform.SetParent(block.transform, false);
            var val = valGo.GetComponent<Text>();
            val.text = FormatValue(it.value);
            val.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            val.alignment = TextAnchor.MiddleCenter;
            val.fontSize = 22; val.color = Color.white;
            var outline = valGo.AddComponent<Outline>(); outline.effectColor = new Color(0,0,0,0.6f); outline.effectDistance = new Vector2(1,-1);
            var valRt = valGo.GetComponent<RectTransform>();
            valRt.anchorMin = new Vector2(0,0); valRt.anchorMax = new Vector2(1,1); valRt.offsetMin = new Vector2(6,24); valRt.offsetMax = new Vector2(-6,-24);

            // 悬停高亮
            var hover = block.AddComponent<DataBlockHover>();
            hover.baseColor = img.color;
            hover.hoverColor = Color.Lerp(img.color, Color.white, 0.2f);

            graphBlocks.Add(block);
        }

        // 立即重建一次布局，随后画线
        LayoutRebuilder.ForceRebuildLayoutImmediate(graphArea);
        DrawConnectionLines();
    }

    private void DrawConnectionLines()
    {
        if (linesLayer == null || graphBlocks.Count < 2) return;
        foreach (var lo in lineObjects) if (lo) Destroy(lo); lineObjects.Clear();

        // 获取各块中心点的局部坐标
        var centers = new List<Vector2>();
        for (int i = 0; i < graphBlocks.Count; i++)
        {
            var rt = graphBlocks[i].GetComponent<RectTransform>();
            Vector2 worldCenter = rt.TransformPoint(rt.rect.center);
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(linesLayer, RectTransformUtility.WorldToScreenPoint(null, worldCenter), null, out local);
            centers.Add(local);
        }

        Color lineColor = new Color(1,1,1,0.6f);
        float thickness = 2f;
        for (int i = 0; i < centers.Count; i++)
        {
            var a = centers[i];
            var b = centers[(i+1)%centers.Count];
            var line = new GameObject($"Line_{i}", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(linesLayer, false);
            var img = line.GetComponent<Image>(); img.color = lineColor; img.raycastTarget = false;
            var rt = line.GetComponent<RectTransform>();
            DrawUiLine(rt, a, b, thickness);
            lineObjects.Add(line);
        }
    }

    private void DrawUiLine(RectTransform lineRt, Vector2 a, Vector2 b, float thickness)
    {
        var dir = b - a; var len = dir.magnitude; if (len < 0.01f) len = 0.01f;
        lineRt.anchorMin = lineRt.anchorMax = new Vector2(0.5f, 0.5f);
        lineRt.sizeDelta = new Vector2(len, thickness);
        lineRt.anchoredPosition = (a + b) * 0.5f;
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        lineRt.localRotation = Quaternion.Euler(0,0,angle);
    }

    private void ClearStats()
    {
        foreach (var go in statsBlocks) if (go) Destroy(go);
        statsBlocks.Clear();
    }

    private void RenderStatsRow(DataSet ds)
    {
        if (statsRow == null) return;
        ClearStats();

        for (int i = 0; i < ds.items.Count; i++)
        {
            var it = ds.items[i];
            var item = new GameObject($"Stat_{i}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            item.transform.SetParent(statsRow.transform, false);
            var img = item.GetComponent<Image>();
            var c = it.color; c.a = 0.25f; img.color = c;
            var le = item.GetComponent<LayoutElement>(); le.minWidth = 140; le.flexibleWidth = 1;

            // 上：数值
            var valGo = new GameObject("Value", typeof(Text));
            valGo.transform.SetParent(item.transform, false);
            var val = valGo.GetComponent<Text>();
            val.text = FormatValue(it.value);
            val.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            val.alignment = TextAnchor.MiddleCenter; val.fontSize = 20; val.color = Color.white;
            var sh1 = valGo.AddComponent<Shadow>(); sh1.effectColor = new Color(0,0,0,0.5f); sh1.effectDistance = new Vector2(2,-2);
            var valRt = valGo.GetComponent<RectTransform>();
            valRt.anchorMin = new Vector2(0,0.35f); valRt.anchorMax = new Vector2(1,1); valRt.offsetMin = new Vector2(6,6); valRt.offsetMax = new Vector2(-6,-6);

            // 下：标签
            var lblGo = new GameObject("Label", typeof(Text));
            lblGo.transform.SetParent(item.transform, false);
            var lbl = lblGo.GetComponent<Text>();
            lbl.text = it.label;
            lbl.font = chineseUIFont != null ? chineseUIFont : NTUIFont.Chinese;
            lbl.alignment = TextAnchor.LowerCenter; lbl.fontSize = 13; lbl.color = new Color(1,1,1,0.9f);
            var lblRt = lblGo.GetComponent<RectTransform>();
            lblRt.anchorMin = new Vector2(0,0); lblRt.anchorMax = new Vector2(1,0.4f); lblRt.offsetMin = new Vector2(6,6); lblRt.offsetMax = new Vector2(-6,-6);

            statsBlocks.Add(item);
        }
    }
    
    // 通过类型名添加组件
    private Component AddComponentByName(GameObject go, string typeName)
    {
        System.Type t = null;
        // 1) 直取
        t = System.Type.GetType(typeName, throwOnError: false, ignoreCase: true);
        // 2) 遍历程序域程序集，忽略动态与编辑器程序集
        if (t == null)
        {
            var asms = System.AppDomain.CurrentDomain.GetAssemblies();
            foreach (var asm in asms)
            {
                try
                {
                    if (asm.IsDynamic) continue;
                    var asmName = asm.GetName().Name;
                    // 仅搜索运行时代码常见程序集
                    if (!(asmName == "Assembly-CSharp" || asmName == "Assembly-CSharp-firstpass" || asmName.StartsWith("Unity.")))
                        continue;

                    foreach (var tp in asm.GetTypes())
                    {
                        if (tp.Name.Equals(typeName, System.StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrEmpty(tp.FullName) && tp.FullName.EndsWith("." + typeName)))
                        {
                            t = tp;
                            break;
                        }
                    }
                    if (t != null) break;
                }
                catch { /* 忽略加载失败的程序集 */ }
            }
        }
        if (t == null)
        {
            Debug.LogWarning($"未找到类型 {typeName}，跳过挂载。");
            return null;
        }
        return go.AddComponent(t);
    }

    // 设置字段或属性（若存在）
    private void SetFieldOrProperty(object target, string name, object value)
    {
        if (target == null) return;
        var t = target.GetType();
        var f = t.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (f != null)
        {
            if (value == null || f.FieldType.IsInstanceOfType(value))
            {
                f.SetValue(target, value);
                return;
            }
        }
        var p = t.GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (p != null && p.CanWrite)
        {
            if (value == null || p.PropertyType.IsInstanceOfType(value))
            {
                p.SetValue(target, value);
            }
        }
    }

    // 将按钮绑定到目标对象的方法
    private void BindButtonToMethod(Button btn, object target, string methodName)
    {
        if (btn == null || target == null) return;
        var mi = target.GetType().GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (mi == null) return;
        btn.onClick.AddListener(() => {
            try { mi.Invoke(target, null); } catch (System.Exception e) { Debug.LogWarning($"调用 {methodName} 异常: {e.Message}"); }
        });
    }
    #endregion

    #region 赛博侧边特效（左右面板）
    private void EnsureSideFX(RectTransform panel, bool isLeft)
    {
        if (!enableSideFX || panel == null) return;

        // 1) 外描边（提升边界清晰度）
        var outline = panel.GetComponent<Outline>();
        if (outline == null) outline = panel.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.6f);
        outline.effectDistance = isLeft ? new Vector2(1.5f, -1.5f) : new Vector2(-1.5f, -1.5f);

        // 2) 内侧呼吸细线
        var edgeName = isLeft ? "InnerEdgeLineLeft" : "InnerEdgeLineRight";
        var edgeTf = panel.Find(edgeName) as RectTransform;
        if (edgeTf == null)
        {
            var go = new GameObject(edgeName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(panel, false);
            edgeTf = go.GetComponent<RectTransform>();
            var img = go.GetComponent<Image>();
            img.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.9f);
            img.raycastTarget = false;
            edgeTf.anchorMin = new Vector2(isLeft ? 0f : 1f, 0f);
            edgeTf.anchorMax = new Vector2(isLeft ? 0f : 1f, 1f);
            edgeTf.pivot = new Vector2(isLeft ? 0f : 1f, 0.5f);
            edgeTf.sizeDelta = new Vector2(3f, 0f);
            edgeTf.anchoredPosition = Vector2.zero;
        }
        var edgeImg = edgeTf.GetComponent<Image>();
        edgeImg.DOKill();
        edgeImg.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.85f);
        // 呼吸动画
        DOTween.Sequence().SetTarget(panel)
            .Append(edgeImg.DOFade(0.35f, 1.2f).SetEase(Ease.InOutSine))
            .Append(edgeImg.DOFade(0.85f, 1.2f).SetEase(Ease.InOutSine))
            .SetLoops(-1, LoopType.Restart);

        // 3) 竖向扫描带（从下至上缓扫）
        var sweepName = isLeft ? "VerticalSweepLeft" : "VerticalSweepRight";
        var sweepTf = panel.Find(sweepName) as RectTransform;
        if (sweepTf == null)
        {
            var go = new GameObject(sweepName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(panel, false);
            sweepTf = go.GetComponent<RectTransform>();
            var img = go.GetComponent<Image>();
            img.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.25f);
            img.raycastTarget = false;
            // 靠内侧 8px，宽度 8-10px 之间
            sweepTf.anchorMin = new Vector2(isLeft ? 0f : 1f, 0f);
            sweepTf.anchorMax = new Vector2(isLeft ? 0f : 1f, 0f);
            sweepTf.pivot = new Vector2(isLeft ? 0f : 1f, 0f);
            sweepTf.sizeDelta = new Vector2(8f, 40f);
            sweepTf.anchoredPosition = new Vector2(isLeft ? 8f : -8f, -40f);
        }
        var sweepImg = sweepTf.GetComponent<Image>();
        sweepImg.DOKill();
        sweepImg.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.22f);
        // 根据当前高度做一次扫描循环
        float h = panel.rect.height > 0 ? panel.rect.height : 600f;
        DOTween.Sequence().SetTarget(panel)
            .AppendCallback(() => {
                // 每轮开始从底部起
                sweepTf.anchoredPosition = new Vector2(sweepTf.anchoredPosition.x, -40f);
            })
            .Append(sweepTf.DOAnchorPosY(h + 40f, Mathf.Max(1.5f, sweepInterval + Random.Range(-0.3f, 0.3f))).SetEase(Ease.InOutSine))
            .AppendInterval(0.4f)
            .SetLoops(-1, LoopType.Restart);

        // 4) 角括号（简洁赛博框架）
        EnsureCornerBrackets(panel);
    }

    private void EnsureCornerBrackets(RectTransform panel)
    {
        if (panel == null) return;
        CreateBracket(panel, "Bracket_TL", Corner.TopLeft);
        CreateBracket(panel, "Bracket_TR", Corner.TopRight);
        CreateBracket(panel, "Bracket_BL", Corner.BottomLeft);
        CreateBracket(panel, "Bracket_BR", Corner.BottomRight);
    }

    private enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

    private void CreateBracket(RectTransform parent, string name, Corner corner)
    {
        var tf = parent.Find(name) as RectTransform;
        if (tf == null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            tf = go.GetComponent<RectTransform>();
            tf.anchorMin = tf.anchorMax = new Vector2(
                (corner == Corner.TopLeft || corner == Corner.BottomLeft) ? 0f : 1f,
                (corner == Corner.BottomLeft || corner == Corner.BottomRight) ? 0f : 1f
            );
            tf.pivot = tf.anchorMin;
            tf.sizeDelta = new Vector2(0, 0);

            // 两条线：水平 + 垂直
            RectTransform h = CreateLine(tf, "H", new Vector2(0f, 0f), new Vector2((corner == Corner.TopLeft || corner == Corner.BottomLeft) ? 0f : -1f, 0f), true);
            RectTransform v = CreateLine(tf, "V", new Vector2(0f, 0f), new Vector2(0f, (corner == Corner.BottomLeft || corner == Corner.BottomRight) ? 0f : -1f), false);
            // 初始淡入
            var hi = h.GetComponent<Image>(); var vi = v.GetComponent<Image>();
            hi.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.55f);
            vi.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.55f);
        }

        // 轻微的节奏脉冲
        foreach (Transform child in tf)
        {
            var img = child.GetComponent<Image>();
            if (img == null) continue;
            img.DOKill();
            DOTween.Sequence().SetTarget(parent)
                .Append(img.DOFade(0.25f, 1.4f).SetEase(Ease.InOutSine))
                .Append(img.DOFade(0.6f, 1.4f).SetEase(Ease.InOutSine))
                .SetLoops(-1, LoopType.Restart);
        }
    }

    private RectTransform CreateLine(RectTransform parent, string name, Vector2 start, Vector2 dir, bool horizontal)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        var img = go.GetComponent<Image>();
        img.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.55f);
        img.raycastTarget = false;

        rt.anchorMin = rt.anchorMax = parent.pivot; // 相对于角点
        rt.pivot = new Vector2(horizontal ? 0f : 0f, horizontal ? 0f : 0f);
        rt.anchoredPosition = start;
        if (horizontal)
        {
            rt.sizeDelta = new Vector2(22f, 2f);
        }
        else
        {
            rt.sizeDelta = new Vector2(2f, 22f);
        }
        return rt;
    }

    private void StartHoloFlicker()
    {
        if (!enableCenterHoloFlicker || centerPanel == null) return;
        var overlay = centerPanel.Find("HoloOverlay") as RectTransform;
        if (overlay == null)
        {
            var go = new GameObject("HoloOverlay", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(centerPanel, false);
            overlay = go.GetComponent<RectTransform>();
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one;
            overlay.offsetMin = Vector2.zero; overlay.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            img.raycastTarget = false;
        }
        var overlayImg = overlay.GetComponent<Image>();
        overlayImg.DOKill();
        DOTween.Sequence().SetTarget(centerPanel)
            .Append(overlayImg.DOFade(0.03f, 0.8f).SetEase(Ease.InOutSine))
            .Append(overlayImg.DOFade(0.0f, 0.8f).SetEase(Ease.InOutSine))
            .SetLoops(-1, LoopType.Restart);
        // 轻微缩放漂移
        centerPanel.DOKill();
        DOTween.Sequence().SetTarget(centerPanel)
            .Append(centerPanel.DOScale(1.005f, 2.2f).SetEase(Ease.InOutSine))
            .Append(centerPanel.DOScale(1.000f, 2.2f).SetEase(Ease.InOutSine))
            .SetLoops(-1, LoopType.Restart);
    }
    #endregion

    public void ShowPanel()
    {
        if (isPanelVisible) return;
        isPanelVisible = true;
        gameObject.SetActive(true); // 控制器对象保持激活
        EnsureCenterPanelParent(); // 再次纠偏父级，防止被其他脚本迁走
        // 防抖：清理残留动画，避免上一次隐藏的 OnComplete 把对象设为不激活
        DOTween.Kill(canvasGroup);
        DOTween.Kill(transform);
        if (leftPanel != null) DOTween.Kill(leftPanel);
        if (rightPanel != null) DOTween.Kill(rightPanel);
        if (centerPanel != null)
        {
            DOTween.Kill(centerPanel);
            if (centerPanelCanvasGroup != null) DOTween.Kill(centerPanelCanvasGroup);
        }

        // 恢复交互能力
        if (canvasGroup != null)
        {
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = true;
        }

        canvasGroup.DOFade(1, 0.5f);
        transform.localScale = Vector3.one * 0.95f;
        
        canvasGroup.DOFade(1, animationDurationShow);
        transform.DOScale(1, animationDurationShow).SetEase(Ease.OutBack);

        if (leftPanel != null)
        {
            if (!leftPanel.gameObject.activeSelf) leftPanel.gameObject.SetActive(true);
            leftPanel.anchoredPosition = new Vector2(-leftPanel.rect.width, 0);
            leftPanel.DOAnchorPosX(0, animationDurationShow).SetEase(Ease.OutCubic);
        }
        if (rightPanel != null)
        {
            if (!rightPanel.gameObject.activeSelf) rightPanel.gameObject.SetActive(true);
            rightPanel.anchoredPosition = new Vector2(rightPanel.rect.width, 0);
            rightPanel.DOAnchorPosX(0, animationDurationShow).SetEase(Ease.OutCubic);
        }
        
        // 左右侧边赛博特效
        if (enableSideFX)
        {
            EnsureSideFX(leftPanel, true);
            EnsureSideFX(rightPanel, false);
        }

        ShowCenterPanel();
        if (enableCenterHoloFlicker)
        {
            // 稍等面板淡入后再启动全息闪烁
            DOVirtual.DelayedCall(0.55f, () => StartHoloFlicker()).SetTarget(centerPanel);
        }
        lightingEffects?.ActivatePanelMode();
        Debug.Log("数据通大面板已显示");
    }

    public void HidePanel()
    {
        if (!isPanelVisible) return;
        isPanelVisible = false;
        // 防抖：先杀掉动画，避免交错的补间回调导致状态错乱
        DOTween.Kill(canvasGroup);
        DOTween.Kill(transform);
        if (leftPanel != null) DOTween.Kill(leftPanel);
        if (rightPanel != null) DOTween.Kill(rightPanel);
        if (centerPanel != null)
        {
            DOTween.Kill(centerPanel);
            if (centerPanelCanvasGroup != null) DOTween.Kill(centerPanelCanvasGroup);
        }

        // 不再关闭 GameObject，仅通过 CanvasGroup 控制可见与交互
        canvasGroup.DOFade(0, 0.5f).OnComplete(() => {
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = false;
                canvasGroup.interactable = false;
            }
        });

        if (leftPanel != null)
        {
            leftPanel.DOAnchorPosX(-leftPanel.rect.width, animationDurationHide).SetEase(Ease.InCubic).OnComplete(() => leftPanel.gameObject.SetActive(false));
        }
        if (rightPanel != null)
        {
            rightPanel.DOAnchorPosX(rightPanel.rect.width, animationDurationHide).SetEase(Ease.InCubic).OnComplete(() => rightPanel.gameObject.SetActive(false));
        }
        
        HideCenterPanel();
        lightingEffects?.EnterIdleMode();
    }

    public void ShowCenterPanel()
    {
        if (centerPanel == null) return;
        // 防抖：确保不会被上一轮隐藏动画的回调再次误处理
        DOTween.Kill(centerPanel);
        if (centerPanelCanvasGroup != null) DOTween.Kill(centerPanelCanvasGroup);
        // 递增操作版本
        centerPanelOpVersion++;
        int myVer = centerPanelOpVersion;
        if (!centerPanel.gameObject.activeSelf) centerPanel.gameObject.SetActive(true);
        if (centerPanelCanvasGroup != null)
        {
            centerPanelCanvasGroup.alpha = 0f;
            centerPanelCanvasGroup.blocksRaycasts = true;
            centerPanelCanvasGroup.interactable = true;
        }
        centerPanel.transform.localScale = Vector3.one * 0.9f;

        centerPanelCanvasGroup.DOFade(1, 0.5f);
        centerPanel.transform.DOScale(1, 0.5f).SetEase(Ease.OutBack);
        Debug.Log($"[DataNtu] ShowCenterPanel v{myVer}");
    }

    public void HideCenterPanel()
    {
        if (centerPanel == null) return;
        // 防抖：先杀掉现有动画，避免回调覆盖
        DOTween.Kill(centerPanel);
        if (centerPanelCanvasGroup != null) DOTween.Kill(centerPanelCanvasGroup);
        // 记录调用时的版本号，若期间已执行 ShowCenterPanel（版本号递增），则不再隐藏
        int myVer = centerPanelOpVersion;
        centerPanelCanvasGroup.DOFade(0, 0.4f).OnComplete(() => {
            if (myVer == centerPanelOpVersion)
            {
                if (centerPanelCanvasGroup != null)
                {
                    centerPanelCanvasGroup.blocksRaycasts = false;
                    centerPanelCanvasGroup.interactable = false;
                }
                Debug.Log($"[DataNtu] HideCenterPanel v{myVer} -> alpha0 (kept active)");
            }
            else
            {
                Debug.Log($"[DataNtu] HideCenterPanel v{myVer} ignored (newer show v{centerPanelOpVersion})");
            }
        });
    }
}
