using UnityEngine;
using DG.Tweening;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using UnityEngine.Networking;

[RequireComponent(typeof(CanvasGroup))]
public class MediaWatchPanelController : MonoBehaviour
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
    [Tooltip("中央图片背景（媒体配图，支持HDR颜色调制）")]
    public Image storyBackground;
    [Tooltip("HDR发光叠加（建议使用半透明渐变贴图或纯色，Additive材质更佳）")]
    public Image hdrGlowOverlay;

    [System.Serializable]
    public class MediaItem
    {
        public string title;
        public string subtitle; // 日期/来源
        [TextArea(2, 5)] public string description;
        public string link;
        public string imageUrl;
        [HideInInspector] public Sprite spriteCache;
    }

    [Header("媒体看通大（默认4条，可在Inspector中修改）")]
    public MediaItem[] mediaItems = new MediaItem[]
    {
        new MediaItem
        {
            subtitle = "2025-10-29",
            title = "《新华日报》报道我校医学育人创新融合路径",
            description = "聚焦 \"医德·医术·医创\" 三维淬炼的人才培养路径。",
            link = "https://news.ntu.edu.cn/2025/1029/c8096a275595/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/75/7d/4e6f358546a5b1a8a87a1308a289/d03c0f0e-2b4f-43b9-8c72-4e997e3ffebe.png"
        },
        new MediaItem
        {
            subtitle = "2025-10-27",
            title = "媒体报道我校师生学习党的二十届四中全会精神感悟",
            description = "省级媒体与南通电视台聚焦我校专家与师生学习感悟。",
            link = "https://news.ntu.edu.cn/2025/1027/c8096a275414/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/e9/21/662b31014303a43f1435396fbbaa/351176e2-3b84-467f-b7a7-b0f59c3cef53.png"
        },
        new MediaItem
        {
            subtitle = "2025-10-21",
            title = "我校承办的第13届中国人力资源管理论坛受媒体关注",
            description = "新华网等媒体报道论坛举办，主题聚焦AI时代人力资源。",
            link = "https://news.ntu.edu.cn/2025/1020/c8096a274965/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/ac/27/6fd829bb4690955e71ff825ef124/b9a01a4d-1859-4edb-9ef7-b3cee61ff7ba.png"
        },
        new MediaItem
        {
            subtitle = "2025-09-24",
            title = "我校“莫文隋”塑像揭幕受媒体关注",
            description = "多家主流媒体聚焦活动与 \"莫文隋\" 精神的时代传承。",
            link = "https://news.ntu.edu.cn/2025/0926/c8096a273799/page.htm",
            imageUrl = "https://news.ntu.edu.cn/_upload/article/images/87/f0/c6008c1f42ef96825910439b5528/9cee17bb-7a5e-486a-9b70-4437f29565eb.jpg"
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
    public PanelKind themeKind = PanelKind.MediaWatch;

    [Header("侧边赛博特效")]
    [Tooltip("是否启用左右面板的赛博侧边特效（描边、呼吸内线、竖向扫描带）")]
    public bool enableSideFX = true;
    [Tooltip("侧边特效的主题颜色（媒体看通大建议偏冷色调）")]
    public Color sideFXColor = new Color(0.25f, 0.8f, 1.0f, 1f); // 冷色青蓝
    [Tooltip("竖向扫描带一次扫描的时长（秒）")]
    public float sweepInterval = 2.6f;

    private CanvasGroup centerPanelCanvasGroup;
    private int currentIndex = -1;
    private bool isPanelVisible = false;
    public bool IsPanelVisible => isPanelVisible;
    private bool usesOfficialContent;
    private string lastSyncTime;

    public void ApplyOfficialItems(OfficialCampusNewsSync.Item[] items)
    {
        if (items == null || items.Length == 0) return;
        var previous = mediaItems;
        string selectedLink = previous != null && currentIndex >= 0 && currentIndex < previous.Length
            ? previous[currentIndex].link : null;
        var updated = new MediaItem[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var source = items[i];
            var item = new MediaItem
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

        mediaItems = updated;
        usesOfficialContent = true;
        lastSyncTime = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        currentIndex = 0;
        for (int i = 0; i < updated.Length; i++)
            if (updated[i].link == selectedLink) { currentIndex = i; break; }
        if (isPanelVisible)
        {
            BuildSidePanels();
            if (centerPanel != null && centerPanel.gameObject.activeSelf)
                ShowMediaAt(currentIndex);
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

        EnsureCenterPanelUI();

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
            EnsureSideFX(leftPanel, true);
            EnsureSideFX(rightPanel, false);
        }
        ShowCenterPanel();
        Debug.Log("媒体看通大面板已显示");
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

        if (currentIndex < 0 && mediaItems != null && mediaItems.Length > 0)
        {
            ShowMediaAt(0);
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
        if (mediaItems == null || mediaItems.Length == 0) return;
        if (leftPanel == null && rightPanel == null)
        {
            leftPanel = leftPanel ?? FindSiblingRect("LeftBgPanel");
            rightPanel = rightPanel ?? FindSiblingRect("RightBgPanel");
            if (leftPanel == null && rightPanel == null) return;
        }

        var leftContainer = EnsureListContainer(leftPanel, "LeftMedia");
        var rightContainer = EnsureListContainer(rightPanel, "RightMedia");

        ClearContainerChildren(leftContainer);
        ClearContainerChildren(rightContainer);

        int count = Mathf.Min(mediaItems.Length, 4);
        int half = Mathf.CeilToInt(count / 2f);
        for (int i = 0; i < count; i++)
        {
            var target = i < half ? leftContainer : rightContainer;
            CreateMediaListItem(target, mediaItems[i], i);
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

    private void CreateMediaListItem(RectTransform parent, MediaItem data, int index)
    {
        if (parent == null || data == null) return;

        var item = new GameObject($"MediaItem_{index}", typeof(RectTransform), typeof(Image), typeof(Button));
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
        btn.onClick.AddListener(() => OnMediaItemClicked(index));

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

        // 描述（可选）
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

    private void OnMediaItemClicked(int index)
    {
        ShowMediaAt(index);
    }

    public void ShowMediaAt(int index)
    {
        if (mediaItems == null || mediaItems.Length == 0 || index < 0 || index >= mediaItems.Length) return;
        currentIndex = index;
        var item = mediaItems[index];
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
                if (this == null || mediaItems == null || index >= mediaItems.Length || mediaItems[index] != item)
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

    // ============ 赛博侧边特效（左右面板） ============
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
            .Append(edgeImg.DOFade(0.35f, 1.1f).SetEase(Ease.InOutSine))
            .Append(edgeImg.DOFade(0.85f, 1.1f).SetEase(Ease.InOutSine))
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
        sweepImg.color = new Color(sideFXColor.r, sideFXColor.g, sideFXColor.b, 0.22f);
        float h = panel.rect.height > 0 ? panel.rect.height : 600f;
        DOTween.Sequence().SetTarget(panel)
            .AppendCallback(() => { sweepTf.anchoredPosition = new Vector2(sweepTf.anchoredPosition.x, -40f); })
            .Append(sweepTf.DOAnchorPosY(h + 40f, Mathf.Max(1.3f, sweepInterval + Random.Range(-0.2f, 0.2f))).SetEase(Ease.InOutSine))
            .AppendInterval(0.35f)
            .SetLoops(-1, LoopType.Restart);

        // 角括号框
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
            tf.sizeDelta = new Vector2(0,0);

            RectTransform h = CreateLine(tf, "H", true);
            RectTransform v = CreateLine(tf, "V", false);
        }

        foreach (Transform child in tf)
        {
            var img = child.GetComponent<Image>();
            if (img == null) continue;
            img.DOKill();
            DOTween.Sequence().SetTarget(parent)
                .Append(img.DOFade(0.25f, 1.2f).SetEase(Ease.InOutSine))
                .Append(img.DOFade(0.6f, 1.2f).SetEase(Ease.InOutSine))
                .SetLoops(-1, LoopType.Restart);
        }
    }

    private RectTransform CreateLine(RectTransform parent, string name, bool horizontal)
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
