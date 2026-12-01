using UnityEngine;
using DG.Tweening;
using UnityEngine.UI;
using TMPro;

[RequireComponent(typeof(CanvasGroup))]
public class CampusStoriesPanelController : MonoBehaviour
{
    private CanvasGroup canvasGroup;
    public RectTransform leftPanel;
    public RectTransform rightPanel;
    public RectTransform centerPanel;
    public Button closeCenterPanelButton;
    
    [Header("字体（自动应用到新建TMP文本）")]
    public TMP_FontAsset defaultFontAsset;

    [Header("CenterPanel 组件（自动生成/可手工指定）")]
    [Tooltip("背景图（Story 背景，支持HDR颜色调制）")]
    public Image storyBackground;
    [Tooltip("HDR发光叠加（建议使用半透明渐变贴图或纯色，Additive材质更佳）")]
    public Image hdrGlowOverlay;

    [System.Serializable]
    public class StoryItem
    {
        public string title;
        public string subtitle; // 可用作日期/栏目
        [TextArea(2, 5)] public string description;
        public Sprite background;
        [ColorUsage(true, true)] public Color accentHDR = new Color(5f, 3f, 1.5f, 0.6f); // HDR 颜色，>1 以获得Bloom
    }

    [Header("Stories 数据（可在Inspector填充）")]
    public StoryItem[] stories = new StoryItem[]
    {
        new StoryItem { subtitle = "历史沿革", title = "百十通大", description = "简单描述" },
        new StoryItem { subtitle = "校训", title = "百十通大", description = "简单描述" },
        new StoryItem { subtitle = "校标", title = "百十通大", description = "简单描述" },
        new StoryItem { subtitle = "“莫文隋”精神", title = "百十通大", description = "简单描述" },
        new StoryItem { subtitle = "通医优秀青年知识分子群体", title = "百十通大", description = "简单描述" },
    };

    [Header("CenterPanel 图片轮播（Inspector 自由添加）")]
    public Sprite[] centerImages;

    [Tooltip("将故事索引映射到图片索引的方式：勾选为取模，不勾选为Clamp到最后一张")]
    public bool mapStoryIndexModulo = true;

    [Header("动画参数")]
    [Tooltip("单条停留时长（秒）")]
    public float dwellSeconds = 3.0f;
    [Tooltip("转场时长（秒）")]
    public float transitionSeconds = 0.8f;
    [Tooltip("HDR发光脉冲强度（乘子）")]
    public float hdrPulseMultiplier = 1.8f;

    [Header("侧边赛博特效")]
    [Tooltip("是否启用左右面板的赛博侧边特效（描边、呼吸内线、竖向扫描带）")]
    public bool enableSideFX = true;
    [Tooltip("侧边特效的主题颜色（校园故事建议偏暖金色）")]
    public Color sideFXColor = new Color(0.95f, 0.72f, 0.38f, 1f);
    [Tooltip("竖向扫描带一次扫描的时长（秒）")]
    public float sweepInterval = 3.0f;

    private CanvasGroup centerPanelCanvasGroup;
    private float animationDurationShow = 0.8f;
    private float animationDurationHide = 0.6f;
    private int currentIndex = -1;
    private Sequence playingSeq;

    void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0;
        gameObject.SetActive(false);

        // 仅查找已由编辑器/工具创建的节点，不再动态生成
        if (leftPanel == null) leftPanel = FindSiblingRect("LeftBgPanel");
        if (rightPanel == null) rightPanel = FindSiblingRect("RightBgPanel");
        if (centerPanel == null) centerPanel = FindSiblingRect("CenterPanel");

        if (centerPanel != null)
        {
            centerPanelCanvasGroup = centerPanel.GetComponent<CanvasGroup>();
            if (centerPanelCanvasGroup == null) centerPanelCanvasGroup = centerPanel.gameObject.AddComponent<CanvasGroup>();
            centerPanel.gameObject.SetActive(false);
        }

        // 确保 CenterPanel 内部所需UI存在
        EnsureCenterPanelUI();

    // stories 已在字段初始化时预填示例五条，可在 Inspector 或脚本修改

    // Awake 仅负责启用/动画准备，不再生成左右列表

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

        // 背景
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

        // CenterPanel 不再创建标题/副标题/描述，专注图片轮播
    }

    // 不再创建关闭按钮，交由编辑器/工具预置

    private bool isPanelVisible = false;
    public bool IsPanelVisible => isPanelVisible;

    public void TogglePanel()
    {
        if (isPanelVisible)
        {
            HidePanel();
        }
        else
        {
            ShowPanel();
        }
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
        // 左右侧边赛博特效
        if (enableSideFX)
        {
            EnsureSideFX(leftPanel, true);
            EnsureSideFX(rightPanel, false);
        }
        
        ShowCenterPanel();
        Debug.Log("百十通大面板已显示");
    }

    public void HidePanel()
    {
        if (!isPanelVisible) return;
        isPanelVisible = false;

        canvasGroup.DOFade(0, animationDurationHide).OnComplete(() => {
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
        // 不再通过 CanvasGroup 改变整体透明度，避免影响图片透明度
        centerPanelCanvasGroup.alpha = 1;
        centerPanel.transform.localScale = Vector3.one * 0.9f;
        centerPanel.transform.DOScale(1, 0.5f).SetEase(Ease.OutBack);

        // 中央区域开启时，启动图片轮播
        PlayCenterImages(true);
    }

    public void HideCenterPanel()
    {
        if (centerPanel == null) return;
        // 先停止故事播放
        StopStories();
        // 仅做缩放隐藏，不改变图片透明度
        centerPanel.transform.DOScale(0.95f, 0.3f).SetEase(Ease.InCubic).OnComplete(() =>
        {
            centerPanel.gameObject.SetActive(false);
            centerPanel.transform.localScale = Vector3.one; // 复位
        });
    }

    #region CenterPanel 图片轮播
    public void PlayCenterImages(bool restart = false)
    {
        if (centerImages == null || centerImages.Length == 0) return;
        if (restart || currentIndex < 0 || currentIndex >= centerImages.Length)
        {
            currentIndex = 0;
        }
        PlayImageAt(currentIndex);
    }

    public void StopStories()
    {
        if (playingSeq != null && playingSeq.IsActive())
        {
            playingSeq.Kill();
            playingSeq = null;
        }
    }

    public void NextImage()
    {
        if (centerImages == null || centerImages.Length == 0) return;
        currentIndex = (currentIndex + 1) % centerImages.Length;
        PlayImageAt(currentIndex);
    }

    public void PrevImage()
    {
        if (centerImages == null || centerImages.Length == 0) return;
        currentIndex = (currentIndex - 1 + centerImages.Length) % centerImages.Length;
        PlayImageAt(currentIndex);
    }

    private void PlayImageAt(int index)
    {
        if (centerPanel == null) return;
        EnsureCenterPanelUI();
        if (centerImages == null || index < 0 || index >= centerImages.Length) return;

        // 清理上一个序列
        StopStories();

        var sprite = centerImages[index];

        // 准备初始状态
        if (storyBackground != null)
        {
            storyBackground.DOKill();
            // 保持图片透明度不变
            var c = storyBackground.color; c.a = 1f; storyBackground.color = c;
            storyBackground.sprite = sprite;
        }
        if (hdrGlowOverlay != null)
        {
            hdrGlowOverlay.DOKill();
            // 使用固定的HDR强调色或从上一条StoryItem推断，这里用一个默认的暖色调
            var baseHDR = new Color(5f, 3f, 1.5f, 0f);
            hdrGlowOverlay.color = baseHDR;
        }

        // 构建序列：背景淡入 + HDR发光脉冲 + 停留 + 轻淡出 + 下一张
        playingSeq = DOTween.Sequence().SetUpdate(true);
        // 不对图片做淡入淡出，避免改变图片透明度
        if (hdrGlowOverlay != null)
        {
            var c = hdrGlowOverlay.color; // a=0
            playingSeq.Join(hdrGlowOverlay.DOFade(0.6f, transitionSeconds * 0.5f).SetEase(Ease.OutCubic).SetUpdate(true));
            playingSeq.Append(hdrGlowOverlay.DOFade(0f, transitionSeconds * 0.8f).SetEase(Ease.InCubic).SetUpdate(true));
            playingSeq.Join(DOTween.To(
                () => hdrGlowOverlay.color,
                v => hdrGlowOverlay.color = v,
                new Color(c.r * hdrPulseMultiplier, c.g * hdrPulseMultiplier, c.b * hdrPulseMultiplier, 0f),
                transitionSeconds * 0.6f
            ).SetEase(Ease.OutQuad).SetUpdate(true));
        }

        // 停留
        playingSeq.AppendInterval(dwellSeconds).SetUpdate(true);

    // 轻淡出阶段不再修改图片透明度

        playingSeq.OnComplete(() =>
        {
            if (!gameObject.activeInHierarchy) return;
            currentIndex = (index + 1) % (centerImages != null ? centerImages.Length : 1);
            PlayImageAt(currentIndex);
        });
    }
    #endregion

    #region SidePanels 构建与特效
    // Start 不再使用，改为在 Awake 中构建左右列表

    private void BuildSidePanels()
    {
        if (stories == null || stories.Length == 0) return;
        if (leftPanel == null && rightPanel == null)
        {
            // 尝试在编辑器/运行时按名称补齐引用
            leftPanel = leftPanel ?? FindSiblingRect("LeftBgPanel");
            rightPanel = rightPanel ?? FindSiblingRect("RightBgPanel");
            if (leftPanel == null && rightPanel == null) return;
        }

        // 创建容器
        var leftContainer = EnsureListContainer(leftPanel, "LeftStories");
        var rightContainer = EnsureListContainer(rightPanel, "RightStories");

        // 先清理旧的子项，避免重复堆叠
        ClearContainerChildren(leftContainer);
        ClearContainerChildren(rightContainer);

        // 分配：前半左，后半右（奇偶/均分均可，这里均分）
        int half = Mathf.CeilToInt(stories.Length / 2f);
        for (int i = 0; i < stories.Length; i++)
        {
            var target = i < half ? leftContainer : rightContainer;
            CreateStoryListItem(target, stories[i], i);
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

    private void CreateStoryListItem(RectTransform parent, StoryItem data, int index)
    {
        if (parent == null || data == null) return;
    var item = new GameObject($"StoryItem_{index}", typeof(RectTransform), typeof(Image), typeof(Button));
        var rt = item.GetComponent<RectTransform>();
        item.transform.SetParent(parent, false);
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.pivot = new Vector2(0.5f, 1);
    // 增加整体高度，为 Description 预留更多空间
    rt.sizeDelta = new Vector2(0, 110);

        // 背板（半透明）
        var bg = item.GetComponent<Image>();
        bg.color = new Color(1,1,1,0.06f);
        bg.raycastTarget = true; // 使按钮可点击

        // 按钮
        var btn = item.GetComponent<Button>();
        btn.targetGraphic = bg;
    btn.onClick.AddListener(() => OnStoryItemClicked(index));
    // 额外：点击触发一次性局部特效增强
    btn.onClick.AddListener(() => OneShotItemFX(rt, data));

        // 容器内布局
        var layout = item.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.spacing = 4f;

        // 副标题
        var subGo = new GameObject("Subtitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        subGo.transform.SetParent(item.transform, false);
    var sub = subGo.GetComponent<TextMeshProUGUI>();
        sub.text = data.subtitle ?? string.Empty;
        sub.fontSize = 18f;
        sub.alignment = TextAlignmentOptions.Center;
        sub.color = new Color(1,1,1,0.85f);
        sub.raycastTarget = false;
        if (defaultFontAsset != null) sub.font = defaultFontAsset;
    // 限制高度，给描述留空间
    var subLE = subGo.AddComponent<LayoutElement>();
    subLE.preferredHeight = 20f;
        // 轻微描边
        var subOutline = subGo.AddComponent<Outline>();
        subOutline.effectColor = new Color(0f,0f,0f,0.35f);
        subOutline.effectDistance = new Vector2(1f, -1f);

        // 标题
        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleGo.transform.SetParent(item.transform, false);
    var title = titleGo.GetComponent<TextMeshProUGUI>();
        title.text = data.title ?? string.Empty;
        title.fontSize = 28f;
        title.alignment = TextAlignmentOptions.Center;
        title.color = Color.white;
        title.raycastTarget = false;
        if (defaultFontAsset != null) title.font = defaultFontAsset;
    // 限制高度，给描述留空间
    var titleLE = titleGo.AddComponent<LayoutElement>();
    titleLE.preferredHeight = 30f;
        // 发光边缘（文字描边 + 外部环）
        var titleOutline = titleGo.AddComponent<Outline>();
        titleOutline.effectColor = new Color(1f,1f,1f,0.4f);
        titleOutline.effectDistance = new Vector2(1.5f, -1.5f);

        // 简单描述（可选）
        if (!string.IsNullOrEmpty(data.description))
        {
            var descGo = new GameObject("Description", typeof(RectTransform), typeof(TextMeshProUGUI));
            descGo.transform.SetParent(item.transform, false);
            var desc = descGo.GetComponent<TextMeshProUGUI>();
            desc.text = data.description;
            desc.fontSize = 16f;
            desc.alignment = TextAlignmentOptions.Center;
            desc.color = new Color(1,1,1,0.8f);
            desc.raycastTarget = false;
            if (defaultFontAsset != null) desc.font = defaultFontAsset;
            // 描述可占据更多高度
            var descLE = descGo.AddComponent<LayoutElement>();
            descLE.flexibleHeight = 1f;
        }

        // 边框发光（简单版）：额外叠加一个无Raycast的Image，并做Alpha脉冲
        var glowGo = new GameObject("GlowBorder", typeof(RectTransform), typeof(Image));
        glowGo.transform.SetParent(item.transform, false);
        var glowRt = glowGo.GetComponent<RectTransform>();
    glowRt.anchorMin = Vector2.zero;
    glowRt.anchorMax = Vector2.one;
    // 减小 GlowBorder 的高度
    glowRt.offsetMin = new Vector2(0, 8);
    glowRt.offsetMax = new Vector2(0, -8);
        var glowImg = glowGo.GetComponent<Image>();
        glowImg.raycastTarget = false;
        glowImg.color = new Color(1f,1f,1f,0.0f);

        // 使用序列做轻微脉冲（不依赖Bloom，始终可见）
        if (Application.isPlaying)
        {
            var glowSeq = DOTween.Sequence();
            glowSeq.Append(glowImg.DOFade(0.12f, 1.2f).SetEase(Ease.InOutSine));
            glowSeq.Append(glowImg.DOFade(0.02f, 1.2f).SetEase(Ease.InOutSine));
            glowSeq.SetLoops(-1).SetTarget(glowImg);
        }

        // 为不同板块附加专属特效（仅运行时）
        if (Application.isPlaying)
        {
            AddItemSpecialFX(rt, data, index);
        }
    }

    private void OnStoryItemClicked(int storyIndex)
    {
        int imgIndex = GetImageIndexForStoryIndex(storyIndex);
        if (imgIndex < 0)
        {
            Debug.LogWarning("Center images not configured or mapping out of range.");
            return;
        }
        currentIndex = imgIndex;
        PlayImageAt(currentIndex);
    }

    private int GetImageIndexForStoryIndex(int storyIndex)
    {
        if (centerImages == null || centerImages.Length == 0) return -1;
        if (mapStoryIndexModulo)
        {
            return ((storyIndex % centerImages.Length) + centerImages.Length) % centerImages.Length;
        }
        else
        {
            return Mathf.Clamp(storyIndex, 0, centerImages.Length - 1);
        }
    }

    // 编辑器/脚本载入时生成左右列表
    private void OnValidate()
    {
        // 避免脚本未挂到场景或缺少transform的异常
        if (this == null || transform == null) return;
        // 尝试查找必要的面板引用
        if (leftPanel == null) leftPanel = FindSiblingRect("LeftBgPanel");
        if (rightPanel == null) rightPanel = FindSiblingRect("RightBgPanel");
        if (centerPanel == null) centerPanel = FindSiblingRect("CenterPanel");

        // 在编辑器中使用延迟回调来避免在 OnValidate 中销毁/创建对象导致的错误
        ScheduleRebuildSidePanelsEditor();
    }

    // 当组件首次添加到对象上时也构建一次
    private void Reset()
    {
        ScheduleRebuildSidePanelsEditor();
    }

    private void ClearContainerChildren(RectTransform container)
    {
        if (container == null) return;
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            var child = container.GetChild(i);
            // 在销毁前终止子树上的 DOTween 动画，避免目标被销毁后仍被访问
            DOTween.Kill(child, true);
            var graphics = child.GetComponentsInChildren<Graphic>(true);
            foreach (var g in graphics)
            {
                if (g == null) continue;
                DOTween.Kill(g, true);
                g.DOKill();
            }
            // 运行期使用 Destroy；编辑态（非运行）使用 DestroyImmediate
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
            else
#endif
            {
                UnityEngine.Object.Destroy(child.gameObject);
            }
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
#else
    private void ScheduleRebuildSidePanelsEditor() {}
#endif

    #endregion

    #region 赛博侧边特效
    private void EnsureSideFX(RectTransform panel, bool isLeft)
    {
        if (!enableSideFX || panel == null) return;

        // 外描边
        var outline = panel.GetComponent<Outline>();
        if (outline == null) outline = panel.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.6f);
        outline.effectDistance = isLeft ? new Vector2(1.5f, -1.5f) : new Vector2(-1.5f, -1.5f);

        // 内侧呼吸细线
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
        DOTween.Sequence().SetTarget(panel)
            .Append(edgeImg.DOFade(0.35f, 1.25f).SetEase(Ease.InOutSine))
            .Append(edgeImg.DOFade(0.85f, 1.25f).SetEase(Ease.InOutSine))
            .SetLoops(-1, LoopType.Restart);

        // 竖向扫描带
        var sweepName = isLeft ? "VerticalSweepLeft" : "VerticalSweepRight";
        var sweepTf = panel.Find(sweepName) as RectTransform;
        if (sweepTf == null)
        {
            var go = new GameObject(sweepName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(panel, false);
            sweepTf = go.GetComponent<RectTransform>();
            var img = go.GetComponent<Image>();
            img.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.22f);
            img.raycastTarget = false;
            sweepTf.anchorMin = new Vector2(isLeft ? 0f : 1f, 0f);
            sweepTf.anchorMax = new Vector2(isLeft ? 0f : 1f, 0f);
            sweepTf.pivot = new Vector2(isLeft ? 0f : 1f, 0f);
            sweepTf.sizeDelta = new Vector2(8f, 40f);
            sweepTf.anchoredPosition = new Vector2(isLeft ? 8f : -8f, -40f);
        }
        var sweepImg = sweepTf.GetComponent<Image>();
        sweepImg.DOKill();
        float h = panel.rect.height > 0 ? panel.rect.height : 600f;
        DOTween.Sequence().SetTarget(panel)
            .AppendCallback(() => { sweepTf.anchoredPosition = new Vector2(sweepTf.anchoredPosition.x, -40f); })
            .Append(sweepTf.DOAnchorPosY(h + 40f, Mathf.Max(1.4f, sweepInterval + Random.Range(-0.25f, 0.25f))).SetEase(Ease.InOutSine))
            .AppendInterval(0.4f)
            .SetLoops(-1, LoopType.Restart);

        // 角括号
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

            RectTransform h = CreateBracketLine(tf, "H", true);
            RectTransform v = CreateBracketLine(tf, "V", false);
        }

        foreach (Transform child in tf)
        {
            var img = child.GetComponent<Image>();
            if (img == null) continue;
            img.DOKill();
            DOTween.Sequence().SetTarget(parent)
                .Append(img.DOFade(0.25f, 1.35f).SetEase(Ease.InOutSine))
                .Append(img.DOFade(0.6f, 1.35f).SetEase(Ease.InOutSine))
                .SetLoops(-1, LoopType.Restart);
        }
    }

    private RectTransform CreateBracketLine(RectTransform parent, string name, bool horizontal)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        var img = go.GetComponent<Image>();
        img.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.55f);
        img.raycastTarget = false;
        rt.anchorMin = rt.anchorMax = parent.pivot;
        rt.pivot = new Vector2(0f,0f);
        if (horizontal) rt.sizeDelta = new Vector2(22f, 2f); else rt.sizeDelta = new Vector2(2f, 22f);
        return rt;
    }
    #endregion

    #region 侧面板板块专属特效
    private void AddItemSpecialFX(RectTransform itemRt, StoryItem data, int index)
    {
        if (itemRt == null) return;
        string key = (data.subtitle ?? data.title ?? string.Empty);
        if (key.Contains("莫文隋") || key.Contains("爱心"))
        {
            SpawnHearts(itemRt, 6);
        }
        else if (key.Contains("医") || key.Contains("医疗") || key.Contains("青年"))
        {
            SpawnMedicalCross(itemRt);
        }
        else if (key.Contains("历史") || key.Contains("沿革"))
        {
            SpawnTimeFlow(itemRt, 4);
        }
        else if (key.Contains("校训"))
        {
            SpawnShimmerStar(itemRt);
        }
        else if (key.Contains("校标") || key.Contains("校徽"))
        {
            SpawnBadgeRing(itemRt);
        }
        else
        {
            // 默认给一个轻微的右上角高光闪烁
            SpawnShimmerStar(itemRt);
        }
    }

    private void OneShotItemFX(RectTransform itemRt, StoryItem data)
    {
        if (itemRt == null) return;
        string key = (data.subtitle ?? data.title ?? string.Empty);
        if (key.Contains("莫文隋") || key.Contains("爱心"))
        {
            SpawnHearts(itemRt, 8);
        }
        else if (key.Contains("医") || key.Contains("医疗") || key.Contains("青年"))
        {
            SpawnMedicalCross(itemRt, true);
        }
        else if (key.Contains("历史") || key.Contains("沿革"))
        {
            SpawnTimeFlow(itemRt, 6);
        }
        else
        {
            SpawnShimmerStar(itemRt, true);
        }
    }

    private void SpawnHearts(RectTransform parent, int count)
    {
        var rect = parent.rect;
        float halfW = Mathf.Max(20f, rect.width * 0.5f - 8f);
        float halfH = Mathf.Max(16f, rect.height * 0.5f - 8f);
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Heart", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(24, 24);
            rt.anchoredPosition = new Vector2(Random.Range(-halfW, halfW), Random.Range(-halfH, halfH));
            var txt = go.GetComponent<TextMeshProUGUI>();
            txt.text = PickSupportedGlyph(new int[]{0x2764, 0x2665}, "♥");
            txt.fontSize = 18;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = new Color(1f, 0.35f, 0.35f, 0.85f);
            if (defaultFontAsset != null) txt.font = defaultFontAsset;

            var seq = DOTween.Sequence().SetTarget(go);
            seq.Join(rt.DOPunchScale(Vector3.one * 0.35f, 0.6f, 3, 0.3f));
            seq.Join(txt.DOFade(0f, 1.0f).From());
            seq.AppendInterval(0.3f + Random.Range(0f, 0.4f));
            seq.OnComplete(() => Destroy(go));
        }
    }

    private void SpawnMedicalCross(RectTransform parent, bool stronger = false)
    {
        var go = new GameObject("MedicalCross", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(34, 34);
        rt.anchoredPosition = Vector2.zero;
        var txt = go.GetComponent<TextMeshProUGUI>();
        txt.text = PickSupportedGlyph(new int[]{0x271A, 0x2719, 0x2716}, "+");
        txt.fontSize = stronger ? 28 : 24;
        txt.alignment = TextAlignmentOptions.Center;
        txt.color = new Color(0.2f, 0.9f, 0.5f, 0.95f);
        if (defaultFontAsset != null) txt.font = defaultFontAsset;

        var seq = DOTween.Sequence().SetTarget(go);
        seq.Join(txt.DOFade(0.3f, 0.5f).From(0.9f).SetLoops(stronger ? 6 : 4, LoopType.Yoyo));
        seq.Join(rt.DORotate(new Vector3(0,0,360f), stronger ? 2.6f : 3.6f, RotateMode.FastBeyond360));
        seq.Append(txt.DOFade(0f, 0.5f));
        seq.OnComplete(() => Destroy(go));
    }

    private void SpawnTimeFlow(RectTransform parent, int count)
    {
        var rect = parent.rect;
        float halfW = Mathf.Max(20f, rect.width * 0.5f - 10f);
        float halfH = Mathf.Max(20f, rect.height * 0.5f - 6f);
        int startYear = 1912;
        int step = Mathf.Max(10, Mathf.RoundToInt(120f / Mathf.Max(1, count)));
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Year", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(40, 20);
            float x = Random.Range(-halfW, halfW);
            float yStart = Random.Range(-halfH * 0.6f, -halfH * 0.2f);
            float yEnd = Mathf.Min(halfH, yStart + Random.Range(40f, 80f));
            rt.anchoredPosition = new Vector2(x, yStart);
            var txt = go.GetComponent<TextMeshProUGUI>();
            txt.text = (startYear + i * step).ToString();
            txt.fontSize = 14;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = new Color(0.95f, 0.8f, 0.3f, 0.85f);
            if (defaultFontAsset != null) txt.font = defaultFontAsset;

            var dur = Random.Range(1.8f, 2.6f);
            var seq = DOTween.Sequence().SetTarget(go);
            seq.Join(rt.DOAnchorPosY(yEnd, dur).SetEase(Ease.OutSine));
            seq.Join(txt.DOFade(0f, dur).From(0.9f).SetEase(Ease.InSine));
            seq.OnComplete(() => Destroy(go));
        }
    }

    private void SpawnShimmerStar(RectTransform parent, bool stronger = false)
    {
        var go = new GameObject("Shimmer", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(18, 18);
        // 右上角附近
        var rect = parent.rect; 
        rt.anchoredPosition = new Vector2(rect.width * 0.5f - 18f, rect.height * 0.5f - 18f);
        var txt = go.GetComponent<TextMeshProUGUI>();
    // 使用 U+2605 黑星，兼容性更好，避免在部分 SDF 字体缺字而回退为方框
    txt.text = "★";
        txt.fontSize = stronger ? 18 : 14;
        txt.alignment = TextAlignmentOptions.Center;
        txt.color = new Color(1f, 0.95f, 0.8f, 0.95f);
        if (defaultFontAsset != null) txt.font = defaultFontAsset;

        var seq = DOTween.Sequence().SetTarget(go);
        seq.Append(txt.DOFade(0.2f, stronger ? 0.6f : 0.8f).From(0.9f).SetEase(Ease.InOutSine));
        seq.Append(txt.DOFade(0.9f, stronger ? 0.6f : 0.8f).SetEase(Ease.InOutSine));
        seq.SetLoops(stronger ? 2 : 1, LoopType.Yoyo);
        seq.OnComplete(() => Destroy(go));
    }

    private void SpawnBadgeRing(RectTransform parent)
    {
        var go = new GameObject("BadgeRing", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(24, 24);
        rt.anchoredPosition = new Vector2(0, parent.rect.height * 0.25f);
        var txt = go.GetComponent<TextMeshProUGUI>();
        txt.text = PickSupportedGlyph(new int[]{0x25CE, 0x25CB, 0x25CF}, "O");
        txt.fontSize = 18;
        txt.alignment = TextAlignmentOptions.Center;
        txt.color = new Color(1f, 0.9f, 0.6f, 0.9f);
        if (defaultFontAsset != null) txt.font = defaultFontAsset;

        var seq = DOTween.Sequence().SetTarget(go);
        seq.Join(rt.DORotate(new Vector3(0,0,360f), 3.6f, RotateMode.FastBeyond360));
        seq.Join(txt.DOFade(0.2f, 0.9f).From(0.9f).SetEase(Ease.InOutSine));
        seq.Append(txt.DOFade(0f, 0.5f));
        seq.OnComplete(() => Destroy(go));
    }

    // 从候选Unicode中选择当前字体支持的字符，不支持则返回ASCII后备
    private string PickSupportedGlyph(int[] unicodeCandidates, string asciiFallback)
    {
        var font = defaultFontAsset;
        if (font != null && unicodeCandidates != null)
        {
            for (int i = 0; i < unicodeCandidates.Length; i++)
            {
                int code = unicodeCandidates[i];
                // 使用更广兼容的 char 重载，并启用回退搜索
                if (font.HasCharacter((char)code, true))
                {
                    return char.ConvertFromUtf32(code);
                }
            }
        }
        return asciiFallback;
    }
    #endregion
}
