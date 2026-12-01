using UnityEngine;
using DG.Tweening;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using UnityEngine.Networking;

[RequireComponent(typeof(CanvasGroup))]
public class NtuNewsPanelController : MonoBehaviour
{
    private CanvasGroup canvasGroup;

    [Header("两侧与中央面板（在场景中指定）")]
    public RectTransform leftPanel;
    public RectTransform rightPanel;
    public RectTransform centerPanel;
    public Button closeCenterPanelButton;

    [Header("字体（自动应用到新建TMP文本）")]
    public TMP_FontAsset defaultFontAsset;

    [Header("CenterPanel 组件（自动生成/可手工指定）")]
    [Tooltip("中央图片背景（新闻配图，支持HDR颜色调制）")]
    public Image storyBackground;
    [Tooltip("HDR发光叠加（建议使用半透明渐变贴图或纯色，Additive材质更佳）")]
    public Image hdrGlowOverlay;

    [System.Serializable]
    public class NewsItem
    {
        public string title;
        public string subtitle; // 建议放日期或来源
        [TextArea(2, 5)] public string description;
        [Tooltip("新闻详情链接，可用于外部打开（脚本暂未使用）")]
        public string link;
        [Tooltip("新闻主图URL（将按需下载并缓存为Sprite）")]
        public string imageUrl;

        [HideInInspector] public Sprite spriteCache; // 运行时下载后缓存
    }

    [Header("要闻（默认填充四条，可在Inspector中修改）")]
    public NewsItem[] news = new NewsItem[]
    {
        new NewsItem
        {
            subtitle = "2025-10-30",
            title = "我校在2025智汇崇川创新创业大会上作主题发言",
            description = "我校党委书记杨宇民作《赋能地方发展内生力 书写校地融合新答卷》主题发言。",
            link = "https://news.ntu.edu.cn/2025/1030/c9a275709/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/5e/ed/61c6315f447d8dc8094d4d86965a/13007060-5c91-46f9-b821-a8abcbf6e778.jpg"
        },
        new NewsItem
        {
            subtitle = "2025-10-29",
            title = "我校召开人文社科工作推进会",
            description = "围绕\"文科高质量发展\"目标，系统阐述短中长期发展路径。",
            link = "https://news.ntu.edu.cn/2025/1029/c9a275560/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/bc/07/04316d9b434e87412db3a95aa9da/694f7dbc-cce1-4c87-a7cf-632702065aa5.jpg"
        },
        new NewsItem
        {
            subtitle = "2025-10-29",
            title = "南通市残疾人联合会来校调研交流",
            description = "就科技助残等工作调研交流，推动项目共研与人才共育。",
            link = "https://news.ntu.edu.cn/2025/1029/c9a275564/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/5b/4a/192bc8ea46d2808142f94d2bf97e/60d0d951-3575-4fdc-9350-ecff68d876d6.jpg"
        },
        new NewsItem
        {
            subtitle = "2025-10-28",
            title = "第13期蓝印花布印染技艺传承与创新设计培训班结业",
            description = "30名学员完成作品百余件，推动传统印染融入现代生活。",
            link = "https://news.ntu.edu.cn/2025/1028/c9a275521/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/30/af/b87dda7d47b3bf544ba748352406/afa69858-6e47-43f5-994a-432eb1227ea9.jpg"
        },
    };

    [Header("动画参数")]
    [Tooltip("显示时长（秒）")]
    public float animationDurationShow = 0.8f;
    [Tooltip("隐藏时长（秒）")]
    public float animationDurationHide = 0.6f;
    [Tooltip("HDR发光脉冲强度（乘子）")]
    public float hdrPulseMultiplier = 1.6f;

    [Header("主题预设")]
    [Tooltip("是否根据主题预设自动设置色彩/扫描时长/HDR脉冲强度")]
    public bool useThemePreset = true;
    [Tooltip("本面板的主题类型（用于从预设中获取颜色与动画参数）")]
    public PanelKind themeKind = PanelKind.News;

    [Header("侧边特效（无需外部材质）")]
    [Tooltip("是否启用左右面板的可见特效（描边/扫光/内侧亮线）")]
    public bool enableSideFX = true;
    [Tooltip("侧边特效的主颜色（推荐与主题色接近）")]
    public Color sideFXColor = new Color(0.2f, 0.8f, 1f, 0.75f);
    [Tooltip("扫光一次的时长（秒），数值越小速度越快")]
    public float sweepInterval = 2.2f;

    private CanvasGroup centerPanelCanvasGroup;
    private int currentIndex = -1;
    private bool usesOfficialContent;
    private string lastSyncTime;

    private void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        gameObject.SetActive(false);

        // 查找已由编辑器/工具创建的节点
        if (leftPanel == null) leftPanel = FindSiblingRect("LeftBgPanel");
        if (rightPanel == null) rightPanel = FindSiblingRect("RightBgPanel");
        if (centerPanel == null) centerPanel = FindSiblingRect("CenterPanel");

        if (centerPanel != null)
        {
            centerPanelCanvasGroup = centerPanel.GetComponent<CanvasGroup>();
            if (centerPanelCanvasGroup == null) centerPanelCanvasGroup = centerPanel.gameObject.AddComponent<CanvasGroup>();
            centerPanel.gameObject.SetActive(false);
        }

        // 主题预设（优先于Inspector默认值，若关闭则保留Inspector设置）
        if (useThemePreset)
        {
            var theme = UIThemePresets.Get(themeKind);
            sideFXColor = theme.leftColor; // 单色
            sweepInterval = theme.sweepInterval;
            hdrPulseMultiplier = theme.hdrPulseMul;
        }

        // 确保 CenterPanel 内部所需UI存在
        EnsureCenterPanelUI();

        // 绑定关闭按钮（若存在）
        if (closeCenterPanelButton == null && centerPanel != null)
        {
            var closeTf = centerPanel.Find("CloseButton");
            if (closeTf != null) closeCenterPanelButton = closeTf.GetComponent<Button>();
        }
        if (closeCenterPanelButton != null)
        {
            closeCenterPanelButton.onClick.AddListener(HideCenterPanel);
        }
    }

    private RectTransform FindSiblingRect(string name)
    {
        var p = transform.parent != null ? transform.parent : transform;
        var tf = p.Find(name);
        if (tf == null) return null;
        return tf as RectTransform ?? tf.GetComponent<RectTransform>();
    }

    private void EnsureCenterPanelUI()
    {
        if (centerPanel == null) return;

        // 裁剪，避免溢出
        var rectMask = centerPanel.GetComponent<RectMask2D>();
        if (rectMask == null) centerPanel.gameObject.AddComponent<RectMask2D>();

        // 背景图
        if (storyBackground == null)
        {
            var go = new GameObject("StoryBackground", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(centerPanel, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(24, 80);
            rt.offsetMax = new Vector2(-24, -120);
            storyBackground = go.GetComponent<Image>();
            storyBackground.color = Color.white;
            storyBackground.preserveAspect = true;
        }

        // HDR Glow Overlay
        if (hdrGlowOverlay == null)
        {
            var go = new GameObject("HDRGlowOverlay", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(centerPanel, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(24, 80);
            rt.offsetMax = new Vector2(-24, -120);
            hdrGlowOverlay = go.GetComponent<Image>();
            hdrGlowOverlay.color = new Color(2f, 1.2f, 0.5f, 0f); // 初始透明，HDR >1 以便Bloom
            hdrGlowOverlay.raycastTarget = false;
        }
    }

    private bool isPanelVisible = false;
    public bool IsPanelVisible => isPanelVisible;

    public void ApplyOfficialItems(OfficialCampusNewsSync.Item[] items)
    {
        if (items == null || items.Length == 0) return;
        var previous = news;
        string selectedLink = previous != null && currentIndex >= 0 && currentIndex < previous.Length
            ? previous[currentIndex].link : null;
        var updated = new NewsItem[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var source = items[i];
            var item = new NewsItem
            {
                title = source.title, subtitle = source.date, description = source.summary,
                link = source.link, imageUrl = source.imageUrl
            };
            if (previous != null)
                foreach (var old in previous)
                    if (old.link == item.link && old.imageUrl == item.imageUrl)
                    {
                        item.spriteCache = old.spriteCache;
                        break;
                    }
            updated[i] = item;
        }

        news = updated;
        usesOfficialContent = true;
        lastSyncTime = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        currentIndex = 0;
        for (int i = 0; i < updated.Length; i++)
            if (updated[i].link == selectedLink) { currentIndex = i; break; }
        if (isPanelVisible)
        {
            BuildSidePanels();
            if (centerPanel != null && centerPanel.gameObject.activeSelf)
                ShowNewsAt(currentIndex);
            else
                ClearCurrentImage();
        }
        else
        {
            currentIndex = -1;
            ClearCurrentImage();
        }
        if (previous != null)
            OfficialNewsImageCache.ReleaseUnused(
                System.Array.ConvertAll(previous, x => x.spriteCache),
                System.Array.ConvertAll(updated, x => x.spriteCache),
                storyBackground != null ? storyBackground.sprite : null);
    }

    private void ClearCurrentImage()
    {
        if (storyBackground == null) return;
        storyBackground.sprite = null;
        storyBackground.color = new Color(0.025f, 0.08f, 0.14f, 1f);
    }

    public void TogglePanel()
    {
        if (isPanelVisible) HidePanel(); else ShowPanel();
    }

    public void ShowPanel()
    {
        if (isPanelVisible) return;
        isPanelVisible = true;

        gameObject.SetActive(true);
        canvasGroup.alpha = 0;
        transform.localScale = Vector3.one * 0.95f;

        canvasGroup.DOFade(1, animationDurationShow);
        transform.DOScale(1, animationDurationShow).SetEase(Ease.OutBack);

        if (leftPanel != null)
        {
            leftPanel.gameObject.SetActive(true);
            leftPanel.anchoredPosition = new Vector2(-leftPanel.rect.width, 0);
            leftPanel.DOAnchorPosX(0, animationDurationShow).SetEase(Ease.OutCubic);
        }
        if (rightPanel != null)
        {
            rightPanel.gameObject.SetActive(true);
            rightPanel.anchoredPosition = new Vector2(rightPanel.rect.width, 0);
            rightPanel.DOAnchorPosX(0, animationDurationShow).SetEase(Ease.OutCubic);
        }

        // 构建两侧新闻列表
        BuildSidePanels();

    // 显示更明显的左右边框特效（与 UILightingEffects 无耦合）
    EnsureSideFX(leftPanel, true);
    EnsureSideFX(rightPanel, false);
    EnsureCornerBrackets(leftPanel);
    EnsureCornerBrackets(rightPanel);

        ShowCenterPanel();
        Debug.Log("通大要闻面板已显示");
    }

    public void HidePanel()
    {
        if (!isPanelVisible) return;
        isPanelVisible = false;

        canvasGroup.DOFade(0, animationDurationHide).OnComplete(() =>
        {
            gameObject.SetActive(false);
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
    }

    public void ShowCenterPanel()
    {
        if (centerPanel == null) return;
        centerPanel.gameObject.SetActive(true);
        centerPanelCanvasGroup.alpha = 0;
        centerPanel.transform.localScale = Vector3.one * 0.9f;

        centerPanelCanvasGroup.DOFade(1, 0.5f);
        centerPanel.transform.DOScale(1, 0.5f).SetEase(Ease.OutBack);
        // 启动中心区域的“全息”轻微抖动/闪烁（赛博感）
        DOVirtual.DelayedCall(0.55f, StartHoloFlicker);

        // 默认显示第一条（若存在）
        if (currentIndex < 0 && news != null && news.Length > 0)
        {
            ShowNewsAt(0);
        }
    }

    public void HideCenterPanel()
    {
        if (centerPanel == null) return;
        centerPanel.transform.DOScale(0.95f, 0.3f).SetEase(Ease.InCubic).OnComplete(() =>
        {
            centerPanel.gameObject.SetActive(false);
            centerPanel.transform.localScale = Vector3.one; // 复位
        });
    }

    // ============ 两侧新闻列表 ============
    private void BuildSidePanels()
    {
        if (news == null || news.Length == 0) return;
        if (leftPanel == null && rightPanel == null)
        {
            leftPanel = leftPanel ?? FindSiblingRect("LeftBgPanel");
            rightPanel = rightPanel ?? FindSiblingRect("RightBgPanel");
            if (leftPanel == null && rightPanel == null) return;
        }

        var leftContainer = EnsureListContainer(leftPanel, "LeftNews");
        var rightContainer = EnsureListContainer(rightPanel, "RightNews");

        ClearContainerChildren(leftContainer);
        ClearContainerChildren(rightContainer);

        int half = Mathf.CeilToInt(Mathf.Min(news.Length, 4) / 2f); // 最多展示4条
        int count = Mathf.Min(news.Length, 4);
        for (int i = 0; i < count; i++)
        {
            var target = i < half ? leftContainer : rightContainer;
            CreateNewsListItem(target, news[i], i);
        }
    }

    private RectTransform EnsureListContainer(RectTransform parent, string name)
    {
        if (parent == null) return null;
        var tf = parent.Find(name) as RectTransform;
        if (tf == null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            tf = go.GetComponent<RectTransform>();
            tf.SetParent(parent, false);
            tf.anchorMin = Vector2.zero;
            tf.anchorMax = Vector2.one;
            tf.offsetMin = new Vector2(12, 12);
            tf.offsetMax = new Vector2(-12, -12);

            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.spacing = 10f;

            var fitter = go.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        }
        return tf;
    }

    // ============ 左右面板可见特效（简单直观，无需HDR/自定义材质） ============
    private void EnsureSideFX(RectTransform panel, bool isLeft)
    {
        if (!enableSideFX || panel == null) return;

        // 确保有背景图（半透明深色，衬托特效）
        var bg = panel.GetComponent<Image>();
        if (bg == null) bg = panel.gameObject.AddComponent<Image>();
        if (bg.color.a < 0.01f)
            bg.color = new Color(0.08f, 0.1f, 0.15f, 0.55f);

        // 边框描边（Unity自带 Outline，直接作用于 Image）
        var outline = panel.GetComponent<Outline>();
        if (outline == null)
        {
            outline = panel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.35f);
            outline.effectDistance = new Vector2(isLeft ? 2f : -2f, -2f);
            outline.useGraphicAlpha = true;
        }

        // 内侧高亮竖线（持续轻微呼吸）
        var edge = panel.Find("FX_EdgeLine") as RectTransform;
        if (edge == null)
        {
            var go = new GameObject("FX_EdgeLine", typeof(RectTransform), typeof(Image));
            edge = go.GetComponent<RectTransform>();
            edge.SetParent(panel, false);
            edge.pivot = new Vector2(isLeft ? 1f : 0f, 0.5f);
            edge.anchorMin = new Vector2(isLeft ? 1f : 0f, 0f);
            edge.anchorMax = new Vector2(isLeft ? 1f : 0f, 1f);
            edge.sizeDelta = new Vector2(3f, -20f); // 高度 = 面板高度 - 20 内边距
            edge.anchoredPosition = new Vector2(0, 0);
            var img = edge.GetComponent<Image>();
            img.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.18f);
            img.raycastTarget = false;
        }
        var edgeImg = edge.GetComponent<Image>();
        edgeImg.DOKill();
        edgeImg.DOFade(0.55f, 1.2f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(edgeImg);

        // 竖向扫光（从下到上，循环）
        var sweep = panel.Find("FX_Sweep") as RectTransform;
        if (sweep == null)
        {
            var go = new GameObject("FX_Sweep", typeof(RectTransform), typeof(Image));
            sweep = go.GetComponent<RectTransform>();
            sweep.SetParent(panel, false);
            // 水平拉伸，固定高度的横条
            sweep.anchorMin = new Vector2(0f, 0f);
            sweep.anchorMax = new Vector2(1f, 0f);
            sweep.pivot = new Vector2(0.5f, 0f);
            sweep.sizeDelta = new Vector2(0f, 80f);
            var img = sweep.GetComponent<Image>();
            img.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0f);
            img.raycastTarget = false;
        }
        var sweepImg = sweep.GetComponent<Image>();
        sweepImg.DOKill();
        float h = panel.rect.height;
        if (h <= 0f) h = panel.sizeDelta.y != 0 ? panel.sizeDelta.y : 700f; // 兜底高度
        sweep.anchoredPosition = new Vector2(0, -h - 60f);
        var seq = DOTween.Sequence();
        seq.Append(sweepImg.DOFade(0.35f, 0.25f));
        seq.Join(sweep.DOAnchorPosY(h + 60f, Mathf.Max(0.8f, sweepInterval)));
        seq.Append(sweepImg.DOFade(0f, 0.25f));
        seq.SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Restart).SetTarget(sweepImg);
    }

    // 四角“赛博括号”
    private void EnsureCornerBrackets(RectTransform panel)
    {
        if (!enableSideFX || panel == null) return;

        CreateBracket(panel, "TopLeft",    new Vector2(0f, 1f), new Vector2(0f, 1f));
        CreateBracket(panel, "TopRight",   new Vector2(1f, 1f), new Vector2(1f, 1f));
        CreateBracket(panel, "BottomLeft", new Vector2(0f, 0f), new Vector2(0f, 0f));
        CreateBracket(panel, "BottomRight",new Vector2(1f, 0f), new Vector2(1f, 0f));
    }

    private void CreateBracket(RectTransform parent, string name, Vector2 anchor, Vector2 pivot)
    {
        var root = parent.Find("FX_Bracket_" + name) as RectTransform;
        if (root == null)
        {
            var go = new GameObject("FX_Bracket_" + name, typeof(RectTransform));
            root = go.GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = anchor;
            root.anchorMax = anchor;
            root.pivot = pivot;
            root.sizeDelta = Vector2.zero;

            // 横线
            var h = new GameObject("H", typeof(RectTransform), typeof(Image));
            var hrt = h.GetComponent<RectTransform>();
            h.transform.SetParent(root, false);
            hrt.pivot = new Vector2(pivot.x, 1 - pivot.y);
            hrt.anchorMin = new Vector2(0f, 0.5f);
            hrt.anchorMax = new Vector2(0f, 0.5f);
            hrt.sizeDelta = new Vector2(20f, 2f);
            hrt.anchoredPosition = Vector2.zero;
            var himg = h.GetComponent<Image>();
            himg.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.5f);
            himg.raycastTarget = false;

            // 竖线
            var v = new GameObject("V", typeof(RectTransform), typeof(Image));
            var vrt = v.GetComponent<RectTransform>();
            v.transform.SetParent(root, false);
            vrt.pivot = new Vector2(1 - pivot.x, pivot.y);
            vrt.anchorMin = new Vector2(0.5f, 0f);
            vrt.anchorMax = new Vector2(0.5f, 0f);
            vrt.sizeDelta = new Vector2(2f, 20f);
            vrt.anchoredPosition = Vector2.zero;
            var vimg = v.GetComponent<Image>();
            vimg.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.5f);
            vimg.raycastTarget = false;
        }

        // 轻微闪烁动画（不打扰布局）
        foreach (Transform t in root)
        {
            var img = t.GetComponent<Image>();
            if (img == null) continue;
            img.DOKill();
            img.DOFade(0.8f, 1.1f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(img);
        }
    }

    // 中央区域“全息”轻微闪烁/抖动
    private void StartHoloFlicker()
    {
        if (centerPanel == null) return;
        if (storyBackground != null)
        {
            var tr = storyBackground.transform;
            tr.DOKill();
            tr.DOScaleY(1.01f, 1.8f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(tr);
            tr.DOScaleX(1.005f, 2.4f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(tr);
        }
        if (hdrGlowOverlay != null)
        {
            hdrGlowOverlay.DOKill();
            var baseC = new Color(1.5f, 1.2f, 2f, 0f);
            hdrGlowOverlay.color = baseC;
            var seq = DOTween.Sequence();
            seq.Append(hdrGlowOverlay.DOFade(0.08f, 1.2f));
            seq.Append(hdrGlowOverlay.DOFade(0.02f, 1.2f));
            seq.SetLoops(-1).SetEase(Ease.InOutSine).SetTarget(hdrGlowOverlay);
        }
    }

    private void CreateNewsListItem(RectTransform parent, NewsItem data, int index)
    {
        if (parent == null || data == null) return;

        var item = new GameObject($"NewsItem_{index}", typeof(RectTransform), typeof(Image), typeof(Button));
        var rt = item.GetComponent<RectTransform>();
        item.transform.SetParent(parent, false);
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.pivot = new Vector2(0.5f, 1);
        rt.sizeDelta = new Vector2(0, 110);

        var bg = item.GetComponent<Image>();
        bg.color = new Color(1, 1, 1, 0.06f);
        bg.raycastTarget = true;

        var btn = item.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(() => OnNewsItemClicked(index));

        var layout = item.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.spacing = 4f;

        // 副标题（日期）
        var subGo = new GameObject("Subtitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        subGo.transform.SetParent(item.transform, false);
        var sub = subGo.GetComponent<TextMeshProUGUI>();
        sub.text = data.subtitle ?? string.Empty;
        sub.fontSize = 18f;
        sub.alignment = TextAlignmentOptions.Center;
        sub.color = new Color(1, 1, 1, 0.85f);
        sub.raycastTarget = false;
        if (defaultFontAsset != null) sub.font = defaultFontAsset;
        var subLE = subGo.AddComponent<LayoutElement>();
        subLE.preferredHeight = 20f;
        var subOutline = subGo.AddComponent<Outline>();
        subOutline.effectColor = new Color(0f, 0f, 0f, 0.35f);
        subOutline.effectDistance = new Vector2(1f, -1f);

        // 标题
        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleGo.transform.SetParent(item.transform, false);
        var title = titleGo.GetComponent<TextMeshProUGUI>();
        title.text = data.title ?? string.Empty;
        title.fontSize = 26f;
        title.alignment = TextAlignmentOptions.Center;
        title.color = Color.white;
        title.raycastTarget = false;
        if (defaultFontAsset != null) title.font = defaultFontAsset;
        var titleLE = titleGo.AddComponent<LayoutElement>();
        titleLE.preferredHeight = 30f;
        var titleOutline = titleGo.AddComponent<Outline>();
        titleOutline.effectColor = new Color(1f, 1f, 1f, 0.4f);
        titleOutline.effectDistance = new Vector2(1.5f, -1.5f);

        // 简要描述
        if (!string.IsNullOrEmpty(data.description))
        {
            var descGo = new GameObject("Description", typeof(RectTransform), typeof(TextMeshProUGUI));
            descGo.transform.SetParent(item.transform, false);
            var desc = descGo.GetComponent<TextMeshProUGUI>();
            desc.text = data.description;
            desc.fontSize = 16f;
            desc.alignment = TextAlignmentOptions.Center;
            desc.color = new Color(1, 1, 1, 0.8f);
            desc.raycastTarget = false;
            if (defaultFontAsset != null) desc.font = defaultFontAsset;
            var descLE = descGo.AddComponent<LayoutElement>();
            descLE.flexibleHeight = 1f;
        }

        // 边缘轻微发光
        var glowGo = new GameObject("GlowBorder", typeof(RectTransform), typeof(Image));
        glowGo.transform.SetParent(item.transform, false);
        var glowRt = glowGo.GetComponent<RectTransform>();
        glowRt.anchorMin = Vector2.zero;
        glowRt.anchorMax = Vector2.one;
        glowRt.offsetMin = new Vector2(0, 8);
        glowRt.offsetMax = new Vector2(0, -8);
        var glowImg = glowGo.GetComponent<Image>();
        glowImg.raycastTarget = false;
        glowImg.color = new Color(1f, 1f, 1f, 0.02f);
        if (Application.isPlaying)
        {
            var glowSeq = DOTween.Sequence();
            glowSeq.Append(glowImg.DOFade(0.12f, 1.2f).SetEase(Ease.InOutSine));
            glowSeq.Append(glowImg.DOFade(0.02f, 1.2f).SetEase(Ease.InOutSine));
            glowSeq.SetLoops(-1).SetTarget(glowImg);
        }
    }

    private void OnNewsItemClicked(int index)
    {
        ShowNewsAt(index);
    }

    public void ShowNewsAt(int index)
    {
        if (news == null || news.Length == 0 || index < 0 || index >= news.Length) return;
        currentIndex = index;
        var item = news[index];
        OfficialNewsDetailView.Show(centerPanel, defaultFontAsset, item.title, item.subtitle,
            item.description, item.link, usesOfficialContent, lastSyncTime);

        // HDR 脉冲
        if (hdrGlowOverlay != null)
        {
            hdrGlowOverlay.DOKill();
            var c = new Color(5f, 3f, 1.5f, 0f);
            hdrGlowOverlay.color = c;
            var seq = DOTween.Sequence();
            seq.Join(hdrGlowOverlay.DOFade(0.5f, 0.35f).SetEase(Ease.OutCubic));
            seq.Append(hdrGlowOverlay.DOFade(0f, 0.55f).SetEase(Ease.InCubic));
            seq.Join(DOTween.To(() => hdrGlowOverlay.color, v => hdrGlowOverlay.color = v,
                new Color(c.r * hdrPulseMultiplier, c.g * hdrPulseMultiplier, c.b * hdrPulseMultiplier, 0f), 0.4f)
                .SetEase(Ease.OutQuad));
        }

        // 显示图片：若有缓存直接用，否则下载
        if (item.spriteCache != null)
        {
            ApplySprite(item.spriteCache);
        }
        else
        {
            ApplySprite(null);
            StartRoutine(LoadSpriteFromUrl(item.imageUrl, sprite =>
            {
                if (this == null || news == null || index >= news.Length || news[index] != item)
                {
                    if (sprite != null)
                    {
                        var texture = sprite.texture;
                        Destroy(sprite);
                        Destroy(texture);
                    }
                    return;
                }
                item.spriteCache = OfficialNewsImageCache.KeepFirst(item.spriteCache, sprite);
                // 仅当仍是当前索引时应用，避免快速切换错位
                if (currentIndex == index)
                {
                    ApplySprite(item.spriteCache);
                }
            }));
        }
    }

    private void ApplySprite(Sprite sprite)
    {
        if (storyBackground == null) return;
        storyBackground.DOKill();
        storyBackground.color = sprite != null ? Color.white : new Color(0.025f, 0.08f, 0.14f, 1f);
        var was = storyBackground.sprite;
        storyBackground.sprite = sprite;

        // 轻微缩放/淡入效果
        var t = storyBackground.transform;
        t.localScale = Vector3.one * 0.985f;
        t.DOScale(1f, 0.45f).SetEase(Ease.OutCubic);
    }

    private IEnumerator LoadSpriteFromUrl(string url, System.Action<Sprite> onDone)
    {
        if (string.IsNullOrEmpty(url)) { onDone?.Invoke(null); yield break; }
        using (var req = UnityWebRequestTexture.GetTexture(url))
        {
            req.timeout = 15;
            yield return req.SendWebRequest();
#if UNITY_2020_2_OR_NEWER
            if (req.result != UnityWebRequest.Result.Success)
#else
            if (req.isNetworkError || req.isHttpError)
#endif
            {
                Debug.LogWarning($"下载新闻图片失败: {url} => {req.error}");
                onDone?.Invoke(null);
                yield break;
            }

            var tex = DownloadHandlerTexture.GetContent(req);
            if (tex == null) { onDone?.Invoke(null); yield break; }
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            onDone?.Invoke(sprite);
        }
    }

    // ============ 协程启动兼容：对象未激活也能启动 ============
    private Coroutine StartRoutine(IEnumerator routine)
    {
        if (isActiveAndEnabled && gameObject.activeInHierarchy)
        {
            return StartCoroutine(routine);
        }
        return CoroutineHost.Instance.StartCoroutine(routine);
    }

    private class CoroutineHost : MonoBehaviour
    {
        private static CoroutineHost _instance;
        public static CoroutineHost Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("_CoroutineHost");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<CoroutineHost>();
                }
                return _instance;
            }
        }
    }

    // ============ 编辑器辅助与清理 ============
    private void ClearContainerChildren(RectTransform container)
    {
        if (container == null) return;
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            var child = container.GetChild(i);
            // 先终止该子物体及其后代上的所有 DOTween 动画，避免目标被销毁后仍然访问
            DOTween.Kill(child, true);
            var graphics = child.GetComponentsInChildren<Graphic>(true);
            foreach (var g in graphics)
            {
                if (g == null) continue;
                DOTween.Kill(g, true);
                g.DOKill();
            }
#if UNITY_EDITOR
            if (!Application.isPlaying)
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            else
#endif
                UnityEngine.Object.Destroy(child.gameObject);
        }
    }

#if UNITY_EDITOR
    private bool _editorRebuildScheduled = false;
    private void ScheduleRebuildSidePanelsEditor()
    {
        if (_editorRebuildScheduled) return;
        _editorRebuildScheduled = true;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            _editorRebuildScheduled = false;
            if (this == null || gameObject == null) return;
            BuildSidePanels();
        };
    }

    private void OnValidate()
    {
        if (this == null || transform == null) return;
        if (leftPanel == null) leftPanel = FindSiblingRect("LeftBgPanel");
        if (rightPanel == null) rightPanel = FindSiblingRect("RightBgPanel");
        if (centerPanel == null) centerPanel = FindSiblingRect("CenterPanel");
        ScheduleRebuildSidePanelsEditor();
    }

    private void Reset()
    {
        ScheduleRebuildSidePanelsEditor();
    }
#else
    private void ScheduleRebuildSidePanelsEditor() {}
#endif
}
