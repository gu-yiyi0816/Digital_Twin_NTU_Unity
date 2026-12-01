using UnityEngine;
using DG.Tweening;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using UnityEngine.Networking;

[RequireComponent(typeof(CanvasGroup))]
public partial class CampusHighlightsPanelController : MonoBehaviour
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
    [Tooltip("中央图片背景（看点配图，支持HDR颜色调制）")]
    public Image storyBackground;
    [Tooltip("HDR发光叠加（建议使用半透明渐变贴图或纯色，Additive材质更佳）")]
    public Image hdrGlowOverlay;

    [System.Serializable]
    public class HighlightItem
    {
        public string title;
        public string subtitle; // 建议放日期或来源
        [TextArea(2, 5)] public string description;
        public string link; // 详情链接
        public string imageUrl; // 主图URL
        [HideInInspector] public Sprite spriteCache; // 运行时缓存
    }

    [Header("校园看点（默认4条，可在Inspector中修改）")]
    public HighlightItem[] highlights = new HighlightItem[]
    {
        new HighlightItem
        {
            subtitle = "2025-10-30",
            title = "我校召开《南通家纺产业高质量发展》专题报告交流研讨会",
            description = "聚焦校地融合与家纺产业转型升级，优化报告结构与政策建议。",
            link = "https://news.ntu.edu.cn/2025/1030/c8092a275692/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/2a/95/c93f2ec44fbaac72af949de5775d/1f1cb774-8875-499a-97b7-c304dc27dbcb.jpg"
        },
        new HighlightItem
        {
            subtitle = "2025-10-30",
            title = "南通大学校友会如皋分会举行换届大会",
            description = "如皋分会圆满换届，深化校地合作，凝聚校友力量。",
            link = "https://news.ntu.edu.cn/2025/1030/c8092a275694/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/5d/99/41d50d5b41dca2a9ff0dc7a56158/c13d98a5-00b0-4fcf-a666-5681541b7291.jpg"
        },
        new HighlightItem
        {
            subtitle = "2025-10-30",
            title = "艺术学院、交通与土木工程学院联合举办2026届毕业生秋季校园招聘会",
            description = "近70家企业、近1000个岗位，助力毕业生高质量就业。",
            link = "https://news.ntu.edu.cn/2025/1030/c8092a275675/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/88/da/66f8c234424ba15b932df6d234aa/0df8b4b6-2150-4634-9d47-62092d7a63da.jpg"
        },
        new HighlightItem
        {
            subtitle = "2025-10-30",
            title = "我校举办第四届思想政治理论课教学展示活动",
            description = "展示思政课教学风采与成果，强化立德树人根本任务。",
            link = "https://news.ntu.edu.cn/2025/1030/c8092a275641/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/6d/26/f7c68f70413cb24cd8390776b036/0a91a68c-4509-4851-8238-d5c9ecb91a0b.jpg"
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
    [Tooltip("是否根据主题预设自动设置左右色彩/扫描时长/HDR脉冲强度")]
    public bool useThemePreset = true;
    [Tooltip("本面板的主题类型（用于从预设中获取颜色与动画参数）")]
    public PanelKind themeKind = PanelKind.Highlights;

    [Header("侧边赛博特效（橙/青互补）")]
    [Tooltip("是否启用左右面板的赛博侧边特效（描边、呼吸内线、竖向扫描带、角括号）")]
    public bool enableSideFX = true;
    [Tooltip("左侧特效颜色（建议橙色系）")]
    public Color leftSideFXColor = new Color(1.0f, 0.65f, 0.25f, 1f);
    [Tooltip("右侧特效颜色（建议青色系）")]
    public Color rightSideFXColor = new Color(0.25f, 0.9f, 0.95f, 1f);
    [Tooltip("竖向扫描带一次扫描的时长（秒）")]
    public float sweepInterval = 2.8f;

    private CanvasGroup centerPanelCanvasGroup;
    private int currentIndex = -1;
    private bool isPanelVisible = false;
    public bool IsPanelVisible => isPanelVisible;
    private bool usesOfficialContent;
    private string lastSyncTime;

    public void ApplyOfficialItems(OfficialCampusNewsSync.Item[] items)
    {
        if (items == null || items.Length == 0) return;
        var previous = highlights;
        string selectedLink = previous != null && currentIndex >= 0 && currentIndex < previous.Length
            ? previous[currentIndex].link : null;
        var updated = new HighlightItem[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var source = items[i];
            var item = new HighlightItem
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

        highlights = updated;
        usesOfficialContent = true;
        lastSyncTime = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        currentIndex = 0;
        for (int i = 0; i < updated.Length; i++)
            if (updated[i].link == selectedLink) { currentIndex = i; break; }
        if (isPanelVisible)
        {
            BuildSidePanels();
            if (centerPanel != null && centerPanel.gameObject.activeSelf)
                ShowHighlightAt(currentIndex);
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

    private void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        gameObject.SetActive(false);

    // 查找引用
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
            leftSideFXColor = theme.leftColor;
            rightSideFXColor = theme.useDual ? theme.rightColor : theme.leftColor;
            sweepInterval = theme.sweepInterval;
            hdrPulseMultiplier = theme.hdrPulseMul;
        }

        // 确保 CenterPanel 必要UI
        EnsureCenterPanelUI();

        // 绑定关闭按钮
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

        var rectMask = centerPanel.GetComponent<RectMask2D>();
        if (rectMask == null) centerPanel.gameObject.AddComponent<RectMask2D>();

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
            hdrGlowOverlay.color = new Color(2f, 1.2f, 0.5f, 0f);
            hdrGlowOverlay.raycastTarget = false;
        }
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

        BuildSidePanels();
        if (enableSideFX)
        {
            EnsureSideFX(leftPanel, true, leftSideFXColor);
            EnsureSideFX(rightPanel, false, rightSideFXColor);
        }
        ShowCenterPanel();
        Debug.Log("校园看点面板已显示");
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

        if (currentIndex < 0 && highlights != null && highlights.Length > 0)
        {
            ShowHighlightAt(0);
        }
    }

    public void HideCenterPanel()
    {
        if (centerPanel == null) return;
        centerPanel.transform.DOScale(0.95f, 0.3f).SetEase(Ease.InCubic).OnComplete(() =>
        {
            centerPanel.gameObject.SetActive(false);
            centerPanel.transform.localScale = Vector3.one;
        });
    }

    // ============ 两侧列表 ============
    private void BuildSidePanels()
    {
        if (highlights == null || highlights.Length == 0) return;
        if (leftPanel == null && rightPanel == null)
        {
            leftPanel = leftPanel ?? FindSiblingRect("LeftBgPanel");
            rightPanel = rightPanel ?? FindSiblingRect("RightBgPanel");
            if (leftPanel == null && rightPanel == null) return;
        }

        var leftContainer = EnsureListContainer(leftPanel, "LeftHighlights");
        var rightContainer = EnsureListContainer(rightPanel, "RightHighlights");

        ClearContainerChildren(leftContainer);
        ClearContainerChildren(rightContainer);

        int count = Mathf.Min(highlights.Length, 4);
        int half = Mathf.CeilToInt(count / 2f);
        for (int i = 0; i < count; i++)
        {
            var target = i < half ? leftContainer : rightContainer;
            CreateHighlightListItem(target, highlights[i], i);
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

    private void CreateHighlightListItem(RectTransform parent, HighlightItem data, int index)
    {
        if (parent == null || data == null) return;

        var item = new GameObject($"HighlightItem_{index}", typeof(RectTransform), typeof(Image), typeof(Button));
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
        btn.onClick.AddListener(() => OnHighlightItemClicked(index));

        var layout = item.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.spacing = 4f;

        // 日期/来源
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

        // 描述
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

    private void OnHighlightItemClicked(int index)
    {
        ShowHighlightAt(index);
    }

    public void ShowHighlightAt(int index)
    {
        if (highlights == null || highlights.Length == 0 || index < 0 || index >= highlights.Length) return;
        currentIndex = index;
        var item = highlights[index];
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

        if (item.spriteCache != null)
        {
            ApplySprite(item.spriteCache);
        }
        else
        {
            ApplySprite(null);
            StartRoutine(LoadSpriteFromUrl(item.imageUrl, sprite =>
            {
                if (this == null || highlights == null || index >= highlights.Length || highlights[index] != item)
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
        storyBackground.sprite = sprite;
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
                Debug.LogWarning($"下载图片失败: {url} => {req.error}");
                onDone?.Invoke(null);
                yield break;
            }

            var tex = DownloadHandlerTexture.GetContent(req);
            if (tex == null) { onDone?.Invoke(null); yield break; }
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            onDone?.Invoke(sprite);
        }
    }

    // ============ 协程启动兼容 ============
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

// ============ 侧边赛博特效实现 ============
partial class CampusHighlightsPanelController
{
    private void EnsureSideFX(RectTransform panel, bool isLeft, Color fxColor)
    {
        if (!enableSideFX || panel == null) return;

        // 外描边
        var outline = panel.GetComponent<Outline>();
        if (outline == null) outline = panel.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(fxColor.r, fxColor.g, fxColor.b, 0.6f);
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
            img.color = new Color(fxColor.r, fxColor.g, fxColor.b, 0.9f);
            img.raycastTarget = false;
            edgeTf.anchorMin = new Vector2(isLeft ? 0f : 1f, 0f);
            edgeTf.anchorMax = new Vector2(isLeft ? 0f : 1f, 1f);
            edgeTf.pivot = new Vector2(isLeft ? 0f : 1f, 0.5f);
            edgeTf.sizeDelta = new Vector2(3f, 0f);
            edgeTf.anchoredPosition = Vector2.zero;
        }
        var edgeImg = edgeTf.GetComponent<Image>();
        edgeImg.DOKill();
        edgeImg.color = new Color(fxColor.r, fxColor.g, fxColor.b, 0.85f);
        DOTween.Sequence().SetTarget(panel)
            .Append(edgeImg.DOFade(0.35f, 1.15f).SetEase(Ease.InOutSine))
            .Append(edgeImg.DOFade(0.85f, 1.15f).SetEase(Ease.InOutSine))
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
            img.color = new Color(fxColor.r, fxColor.g, fxColor.b, 0.22f);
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
            .Append(sweepTf.DOAnchorPosY(h + 40f, Mathf.Max(1.35f, sweepInterval + Random.Range(-0.2f, 0.2f))).SetEase(Ease.InOutSine))
            .AppendInterval(0.35f)
            .SetLoops(-1, LoopType.Restart);

        // 角括号框
        EnsureCornerBrackets(panel, fxColor);
    }

    private void EnsureCornerBrackets(RectTransform panel, Color fxColor)
    {
        if (panel == null) return;
        CreateBracket(panel, "Bracket_TL", fxColor);
        CreateBracket(panel, "Bracket_TR", fxColor);
        CreateBracket(panel, "Bracket_BL", fxColor);
        CreateBracket(panel, "Bracket_BR", fxColor);
    }

    private void CreateBracket(RectTransform parent, string name, Color fxColor)
    {
        var tf = parent.Find(name) as RectTransform;
        if (tf == null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            tf = go.GetComponent<RectTransform>();
            // 根据名称定位四角
            Vector2 anc = name.EndsWith("L") ? new Vector2(0f, name.Contains("T") ? 1f : 0f) : new Vector2(1f, name.Contains("T") ? 1f : 0f);
            tf.anchorMin = tf.anchorMax = anc;
            tf.pivot = anc;
            tf.sizeDelta = Vector2.zero;

            CreateBracketLine(tf, "H", true, fxColor);
            CreateBracketLine(tf, "V", false, fxColor);
        }

        foreach (Transform child in tf)
        {
            var img = child.GetComponent<Image>();
            if (img == null) continue;
            img.DOKill();
            DOTween.Sequence().SetTarget(parent)
                .Append(img.DOFade(0.25f, 1.25f).SetEase(Ease.InOutSine))
                .Append(img.DOFade(0.6f, 1.25f).SetEase(Ease.InOutSine))
                .SetLoops(-1, LoopType.Restart);
        }
    }

    private RectTransform CreateBracketLine(RectTransform parent, string name, bool horizontal, Color fxColor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        var img = go.GetComponent<Image>();
        img.color = new Color(fxColor.r, fxColor.g, fxColor.b, 0.55f);
        img.raycastTarget = false;
        rt.anchorMin = rt.anchorMax = parent.pivot;
        rt.pivot = new Vector2(0f,0f);
        if (horizontal) rt.sizeDelta = new Vector2(22f, 2f); else rt.sizeDelta = new Vector2(2f, 22f);
        return rt;
    }
}
