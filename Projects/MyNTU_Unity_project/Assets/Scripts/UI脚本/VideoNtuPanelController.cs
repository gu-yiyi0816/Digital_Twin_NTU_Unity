using UnityEngine;
using DG.Tweening;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using UnityEngine.Networking;
using UnityEngine.Video;
using System.IO;

[RequireComponent(typeof(CanvasGroup))]
public class VideoNtuPanelController : MonoBehaviour
{
    private CanvasGroup canvasGroup;
    private bool isPanelVisible = false;
    public bool IsPanelVisible => isPanelVisible;

    [Header("左右/中央面板（在场景中绑定）")]
    public RectTransform leftPanel;
    public RectTransform rightPanel;
    public RectTransform centerPanel;
    public Button closeCenterPanelButton;

    [Header("字体（自动应用到新建TMP文本）")]
    public TMP_FontAsset defaultFontAsset;

    [Header("CenterPanel 组件（自动生成/可手工指定）")]
    [Tooltip("背景图（视频封面/配图，支持HDR颜色调制）")]
    public Image storyBackground;
    [Tooltip("HDR发光叠加（建议使用半透明渐变贴图或纯色，Additive材质更佳）")]
    public Image hdrGlowOverlay;
    [Tooltip("当远程图片不可用时使用的占位Sprite（可选）")]
    public Sprite fallbackSprite;

    [Header("视频播放（自动生成/可手工指定）")]
    [Tooltip("用于显示视频帧的RawImage（UI中显示RenderTexture）")]
    public RawImage videoSurface;
    [Tooltip("视频播放器（居中面板上）")]
    public VideoPlayer videoPlayer;
    [Tooltip("音频输出（视频音轨播放）")]
    public AudioSource audioSource;
    private RenderTexture videoRenderTexture;
    private string currentVideoUrl;

    [Header("缓存设置")]
    [Tooltip("是否将视频缓存到项目根目录（Assets 的上一级）。不勾选则使用 persistentDataPath。")]
    public bool cacheInProjectRoot = true;
    [Tooltip("缓存文件夹名称（相对于所选根目录）")]
    public string cacheFolderName = "video_cache";
    [Tooltip("自定义绝对缓存目录（优先级最高，留空则按上面选项决定）")]
    public string customAbsoluteCacheDir = "";
    [Tooltip("当URL是http时，是否强制尝试https再下载（若站点支持https）。")] 
    public bool tryUpgradeHttpToHttps = true;
    [Tooltip("允许对不安全的http链接执行文件缓存下载。关闭时将直接流播而不缓存。")] 
    public bool allowInsecureHttpDownload = false;

    [System.Serializable]
    public class VideoItem
    {
        public string title;
        public string subtitle; // 可用于日期/来源
        [TextArea(2, 5)] public string description;
        public string link;     // 原文链接
        public string imageUrl; // 配图URL（可为空）
        public string videoUrl; // 视频URL（mp4/webm等直链，优先使用）
        [HideInInspector] public Sprite spriteCache; // 运行期缓存
        [ColorUsage(true, true)] public Color accentHDR = new Color(5f, 3f, 1.5f, 0.6f);
    }

    [Header("影像通大 数据（默认4条，可在Inspector修改）")]
    public VideoItem[] videos = new VideoItem[]
    {
        new VideoItem{
            title = "2025级新生开学第一课",
            subtitle = "2025-09-30",
            description = "迎新启航，筑梦通大。",
            link = "https://news.ntu.edu.cn/2025/0930/c8094a274050/page.htm",
            imageUrl = null, // 该栏目多为视频，站内未提供固定封面，建议手动指定或使用fallback
            videoUrl = null
        },
        new VideoItem{
            title = "南通大学2025毕业季辅导员祝福视频",
            subtitle = "2025-06-25",
            description = "毕业季温情寄语，愿前程似锦。",
            link = "https://news.ntu.edu.cn/2025/0625/c8094a268762/page.htm",
            imageUrl = null,
            videoUrl = null
        },
        new VideoItem{
            title = "盛夏未央——南通大学2025年毕业季MV",
            subtitle = "2025-06-25",
            description = "青春旋律，光影留痕。",
            link = "https://news.ntu.edu.cn/2025/0625/c8094a268763/page.htm",
            imageUrl = null,
            videoUrl = null
        },
        new VideoItem{
            title = "“不忘初心跟党走 百年工运献赞歌”教职工歌咏比赛",
            subtitle = "2025-05-27",
            description = "歌声礼赞，初心不改。",
            link = "https://news.ntu.edu.cn/2025/0527/c8094a266679/page.htm",
            imageUrl = null,
            videoUrl = null
        },
    };

    private CanvasGroup centerPanelCanvasGroup;

    private float animationDurationShow = 0.8f;
    private float animationDurationHide = 0.6f;
    private int currentIndex = -1;
    
    [Header("侧边赛博特效（影像通大）")]
    [Tooltip("是否启用左右面板的赛博侧边特效（描边、呼吸内线、竖向扫描带、角括号）")]
    public bool enableSideFX = true;
    [Tooltip("侧边特效主题颜色（建议金色/琥珀色，电影感）")]
    public Color sideFXColor = new Color(1.0f, 0.78f, 0.42f, 1f);
    [Tooltip("竖向扫描带一次扫描的时长（秒）")]
    public float sweepInterval = 2.6f;

    [Header("中心影院感特效（替代心跳）")]
    [Tooltip("是否启用中心面板的影院感叠加特效（不缩放视频）")]
    public bool enableCinematicFX = true;
    [Tooltip("叠加层闪烁Alpha范围")] public Vector2 flickerAlphaRange = new Vector2(0.01f, 0.06f);
    [Tooltip("叠加层闪烁的一个完整周期（秒），值越大闪烁越慢")]
    public float flickerCycle = 10.0f;
    [Tooltip("每个闪烁周期结束后的停顿时长（秒）")]
    public float flickerPause = 0.6f;
    [Tooltip("斜扫光宽度（像素）")] public float sweepWidth = 180f;
    [Tooltip("斜扫光不透明度")] public float sweepAlpha = 0.06f;
    [Tooltip("斜扫光角度（度）")] public float sweepAngle = 28f;
    [Tooltip("一次扫过时长（秒）")] public float sweepPeriod = 10.0f;

    // 运行期影院感序列与对象
    private Sequence cinematicFlickerSeq;
    private Sequence cinematicSweepSeq;
    private RectTransform cinematicSweepTf;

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

        if (centerPanel != null)
        {
            centerPanelCanvasGroup = centerPanel.GetComponent<CanvasGroup>();
            if (centerPanelCanvasGroup == null) centerPanelCanvasGroup = centerPanel.gameObject.AddComponent<CanvasGroup>();
            centerPanel.gameObject.SetActive(false);
        }

        // 确保CenterPanel内部UI
        EnsureCenterPanelUI();
        // 构建左右列表（编辑态/运行期均可）
        BuildSidePanels();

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

        // 背景图（用于占位/封面）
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

        // 视频显示层（RawImage + RenderTexture）
        EnsureVideoInfra();

        // HDR 叠加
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

    public void ShowPanel()
    {
        if (isPanelVisible) return;
        isPanelVisible = true;
        gameObject.SetActive(true);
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
        
        if (enableSideFX)
        {
            EnsureSideFX(leftPanel, true);
            EnsureSideFX(rightPanel, false);
        }
        
        ShowCenterPanel();
        Debug.Log("影像通大面板已显示");
    }

    public void HidePanel()
    {
        if (!isPanelVisible) return;
        isPanelVisible = false;
        canvasGroup.DOFade(0, 0.5f).OnComplete(() => {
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
        centerPanelCanvasGroup.alpha = 1;
        centerPanel.transform.localScale = Vector3.one * 0.9f;

        centerPanel.transform.DOScale(1, 0.5f).SetEase(Ease.OutBack);

        // 默认展示第0条
        if (currentIndex < 0) currentIndex = 0;
        ShowVideoAt(currentIndex);
    }

    public void HideCenterPanel()
    {
        if (centerPanel == null) return;
        // 停止视频播放
        StopVideo();
        centerPanel.transform.DOScale(0.95f, 0.3f).SetEase(Ease.InCubic).OnComplete(() =>
        {
            centerPanel.gameObject.SetActive(false);
            centerPanel.transform.localScale = Vector3.one;
        });
    }

    #region 左右列表构建与交互
    private void BuildSidePanels()
    {
        if (videos == null || videos.Length == 0) return;
        if (leftPanel == null && rightPanel == null)
        {
            leftPanel = leftPanel ?? FindSiblingRect("LeftBgPanel");
            rightPanel = rightPanel ?? FindSiblingRect("RightBgPanel");
            if (leftPanel == null && rightPanel == null) return;
        }

        var leftContainer = EnsureListContainer(leftPanel, "LeftVideos");
        var rightContainer = EnsureListContainer(rightPanel, "RightVideos");

        ClearContainerChildren(leftContainer);
        ClearContainerChildren(rightContainer);

        int half = Mathf.CeilToInt(videos.Length / 2f);
        for (int i = 0; i < videos.Length; i++)
        {
            var target = i < half ? leftContainer : rightContainer;
            CreateVideoListItem(target, videos[i], i);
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

    private void CreateVideoListItem(RectTransform parent, VideoItem data, int index)
    {
        if (parent == null || data == null) return;

        var item = new GameObject($"VideoItem_{index}", typeof(RectTransform), typeof(Image), typeof(Button));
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
        btn.onClick.AddListener(() => OnVideoItemClicked(index));

        var layout = item.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.spacing = 4f;

        // 副标题（日期/来源）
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
        title.fontSize = 28f;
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

        // 边框发光
        var glowGo = new GameObject("GlowBorder", typeof(RectTransform), typeof(Image));
        glowGo.transform.SetParent(item.transform, false);
        var glowRt = glowGo.GetComponent<RectTransform>();
        glowRt.anchorMin = Vector2.zero;
        glowRt.anchorMax = Vector2.one;
        glowRt.offsetMin = new Vector2(0, 8);
        glowRt.offsetMax = new Vector2(0, -8);
        var glowImg = glowGo.GetComponent<Image>();
        glowImg.raycastTarget = false;
        glowImg.color = new Color(1f, 1f, 1f, 0.0f);
        if (Application.isPlaying)
        {
            var glowSeq = DOTween.Sequence();
            glowSeq.Append(glowImg.DOFade(0.12f, 1.2f).SetEase(Ease.InOutSine));
            glowSeq.Append(glowImg.DOFade(0.02f, 1.2f).SetEase(Ease.InOutSine));
            glowSeq.SetLoops(-1).SetTarget(glowImg);
        }
    }

    private void OnVideoItemClicked(int index)
    {
        ShowVideoAt(index);
        // 如需跳转原文，可取消注释：
        // if (videos != null && index >= 0 && index < videos.Length && !string.IsNullOrEmpty(videos[index].link))
        //     Application.OpenURL(videos[index].link);
    }
    #endregion

    #region 中央显示与图片加载
    private void ShowVideoAt(int index)
    {
        if (videos == null || index < 0 || index >= videos.Length) return;
        currentIndex = index;
        EnsureCenterPanelUI();

        var item = videos[index];

        // 设置HDR叠加颜色初值
        if (hdrGlowOverlay != null)
        {
            var baseHDR = item.accentHDR;
            baseHDR.a = 0f;
            hdrGlowOverlay.color = baseHDR;
        }

        // 优先播放视频
        if (!string.IsNullOrEmpty(item.videoUrl))
        {
            PlayVideo(item.videoUrl);
            PulseHDR();
            return;
        }

        // 其次显示图片
        if (item.spriteCache != null)
        {
            ShowImageMode(item.spriteCache);
            PulseHDR();
        }
        else if (!string.IsNullOrEmpty(item.imageUrl))
        {
            StartRoutine(LoadSpriteFromUrl(item.imageUrl, sprite =>
            {
                item.spriteCache = sprite != null ? sprite : fallbackSprite;
                ShowImageMode(item.spriteCache);
                PulseHDR();
            }));
        }
        else
        {
            ShowImageMode(fallbackSprite);
            PulseHDR();
        }
    }

    private void ApplySprite(Sprite sprite)
    {
        if (storyBackground == null) return;
        storyBackground.DOKill();
        var c = storyBackground.color; c.a = 1f; storyBackground.color = c;
        storyBackground.sprite = sprite;
    }

    private void ShowImageMode(Sprite sprite)
    {
        // 停掉视频，显示图片
        StopVideo();
        if (videoSurface != null) videoSurface.enabled = false;
        if (storyBackground != null) storyBackground.enabled = true;
        ApplySprite(sprite);
        if (enableCinematicFX) StartCinematicFX(false);
    }

    private void PulseHDR()
    {
        if (hdrGlowOverlay == null) return;
        hdrGlowOverlay.DOKill();
        var c = hdrGlowOverlay.color; // a=0
        var seq = DOTween.Sequence();
        seq.Join(hdrGlowOverlay.DOFade(0.6f, 0.35f).SetEase(Ease.OutCubic));
        seq.Append(hdrGlowOverlay.DOFade(0f, 0.6f).SetEase(Ease.InCubic));
        seq.Join(DOTween.To(
            () => hdrGlowOverlay.color,
            v => hdrGlowOverlay.color = v,
            new Color(c.r * 1.6f, c.g * 1.6f, c.b * 1.6f, 0f),
            0.45f
        ).SetEase(Ease.OutQuad));
    }

    private IEnumerator LoadSpriteFromUrl(string url, System.Action<Sprite> onDone)
    {
        if (string.IsNullOrEmpty(url)) { onDone?.Invoke(null); yield break; }
        using (var req = UnityWebRequestTexture.GetTexture(url))
        {
            yield return req.SendWebRequest();
#if UNITY_2020_2_OR_NEWER
            if (req.result != UnityWebRequest.Result.Success)
#else
            if (req.isNetworkError || req.isHttpError)
#endif
            {
                Debug.LogWarning($"[VideoNtu] 下载图片失败: {url}, error={req.error}");
                onDone?.Invoke(null);
            }
            else
            {
                var tex = DownloadHandlerTexture.GetContent(req);
                if (tex == null) { onDone?.Invoke(null); yield break; }
                var sp = Sprite.Create(tex, new Rect(0,0,tex.width, tex.height), new Vector2(0.5f,0.5f), 100f);
                onDone?.Invoke(sp);
            }
        }
    }

    private void EnsureVideoInfra()
    {
        // RawImage
        if (videoSurface == null)
        {
            var go = new GameObject("VideoSurface", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(centerPanel, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(24, 80);
            rt.offsetMax = new Vector2(-24, -120);
            videoSurface = go.GetComponent<RawImage>();
            videoSurface.raycastTarget = false;
            videoSurface.enabled = false; // 初始隐藏
        }

        // VideoPlayer
        if (videoPlayer == null)
        {
            videoPlayer = centerPanel.GetComponent<VideoPlayer>();
            if (videoPlayer == null) videoPlayer = centerPanel.gameObject.AddComponent<VideoPlayer>();
            videoPlayer.playOnAwake = false;
            videoPlayer.isLooping = false;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.waitForFirstFrame = true;
            videoPlayer.skipOnDrop = true;
            videoPlayer.aspectRatio = VideoAspectRatio.FitInside;
        }
        // 事件联动：播放准备完成、播放结束
        try { videoPlayer.prepareCompleted -= OnVideoPrepared; } catch {}
        videoPlayer.prepareCompleted += OnVideoPrepared;
        try { videoPlayer.loopPointReached -= OnVideoEnded; } catch {}
        videoPlayer.loopPointReached += OnVideoEnded;

        // AudioSource
        if (audioSource == null)
        {
            audioSource = centerPanel.GetComponent<AudioSource>();
            if (audioSource == null) audioSource = centerPanel.gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
        }

        // 绑定音轨到AudioSource
        videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        videoPlayer.EnableAudioTrack(0, true);
        videoPlayer.SetTargetAudioSource(0, audioSource);

        // RenderTexture
        if (videoRenderTexture == null)
        {
            videoRenderTexture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32);
            videoRenderTexture.name = "VideoNtu_RT";
        }
        videoPlayer.targetTexture = videoRenderTexture;
        videoSurface.texture = videoRenderTexture;

        // 确保显示层顺序：背景在下，视频在中，HDR叠加在上
        if (storyBackground != null) storyBackground.transform.SetSiblingIndex(0);
        if (videoSurface != null) videoSurface.transform.SetSiblingIndex(1);
        if (hdrGlowOverlay != null) hdrGlowOverlay.transform.SetSiblingIndex(2);
    }

    private void PlayVideo(string url)
    {
        EnsureVideoInfra();
        currentVideoUrl = url;
        // 先隐藏图片，显示视频层
        if (storyBackground != null) storyBackground.enabled = false;
        if (videoSurface != null) videoSurface.enabled = true;

        // 仅对直链文件做缓存（mp4/webm等），HLS(m3u8)直接流播
        if (IsCacheableUrl(url))
        {
            StartRoutine(EnsureCachedVideo(url, filePath =>
            {
                if (url != currentVideoUrl) return; // 已经切换了
                var fileUri = ToFileUri(filePath);
                PrepareAndPlay(fileUri);
            }));
        }
        else
        {
            PrepareAndPlay(url);
        }
    }

    private void PrepareAndPlay(string url)
    {
        if (videoPlayer == null) EnsureVideoInfra();
        StopVideo();
        videoPlayer.url = url;
        videoPlayer.prepareCompleted -= OnVideoPrepared;
        videoPlayer.prepareCompleted += OnVideoPrepared;
        videoPlayer.Prepare();
    }

    private void OnVideoPrepared(VideoPlayer vp)
    {
        // 依据视频尺寸重建RT，避免拉伸模糊
        int w = (int)vp.width;
        int h = (int)vp.height;
        if (w > 0 && h > 0)
        {
            if (videoRenderTexture == null || videoRenderTexture.width != w || videoRenderTexture.height != h)
            {
                if (videoRenderTexture != null)
                {
                    videoRenderTexture.Release();
                    Destroy(videoRenderTexture);
                }
                videoRenderTexture = new RenderTexture(Mathf.Clamp(w, 256, 3840), Mathf.Clamp(h, 256, 2160), 0, RenderTextureFormat.ARGB32);
                videoRenderTexture.name = $"VideoNtu_RT_{w}x{h}";
                videoPlayer.targetTexture = videoRenderTexture;
                if (videoSurface != null) videoSurface.texture = videoRenderTexture;
            }
        }
        vp.Play();
        if (audioSource != null) audioSource.Play();
        if (enableCinematicFX) StartCinematicFX(true);
    }

    private void OnVideoEnded(VideoPlayer vp)
    {
        if (enableCinematicFX) StartCinematicFX(false);
    }

    private void StopVideo()
    {
        if (videoPlayer != null)
        {
            try { videoPlayer.prepareCompleted -= OnVideoPrepared; } catch {}
            if (videoPlayer.isPlaying) videoPlayer.Stop();
        }
        if (audioSource != null && audioSource.isPlaying) audioSource.Stop();
        StopCinematicFX();
    }

    private bool IsCacheableUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return false;
        var lower = url.ToLowerInvariant();
        if (lower.Contains(".m3u8")) return false; // HLS不做整文件缓存
        return lower.StartsWith("http://") || lower.StartsWith("https://");
    }

    private IEnumerator EnsureCachedVideo(string url, System.Action<string> onReadyPath)
    {
        // http链接在未允许不安全下载时，直接走流播（避免InvalidOperationException）
        if (IsHttpUrl(url) && !allowInsecureHttpDownload)
        {
            // 可选：尝试自动升级到https
            if (tryUpgradeHttpToHttps)
            {
                var httpsUrl = UpgradeToHttps(url);
                if (!string.IsNullOrEmpty(httpsUrl))
                {
                    // 尝试用https继续缓存流程
                    url = httpsUrl;
                }
                else
                {
                    onReadyPath?.Invoke(url);
                    yield break;
                }
            }
            else
            {
                onReadyPath?.Invoke(url);
                yield break;
            }
        }

        var cacheDir = GetCacheDirectory();
        if (!Directory.Exists(cacheDir)) Directory.CreateDirectory(cacheDir);
        var ext = GetUrlExtension(url);
        var fileName = ComputeMD5(url) + ext;
        var filePath = Path.Combine(cacheDir, fileName);
        if (File.Exists(filePath)) { onReadyPath?.Invoke(filePath); yield break; }

        var tmpPath = filePath + ".downloading";
        if (File.Exists(tmpPath)) { try { File.Delete(tmpPath); } catch {} }

        using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
        {
            req.downloadHandler = new DownloadHandlerFile(tmpPath);
            // 捕获不安全链接等导致的运行期异常（注意：yield 不能放在带 catch 的 try 内）
            UnityWebRequestAsyncOperation op = null;
            try
            {
                op = req.SendWebRequest();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[VideoNtu] 下载发起失败: {url}, ex={ex.GetType().Name}: {ex.Message}. 改为直接流播。");
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch {}
                onReadyPath?.Invoke(url);
                yield break;
            }
            yield return op;
#if UNITY_2020_2_OR_NEWER
            if (req.result != UnityWebRequest.Result.Success)
#else
            if (req.isNetworkError || req.isHttpError)
#endif
            {
                Debug.LogWarning($"[VideoNtu] 视频下载失败: {url}, error={req.error}");
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch {}
                onReadyPath?.Invoke(url); // 回退直接URL播放
            }
            else
            {
                try
                {
                    if (File.Exists(filePath)) File.Delete(filePath);
                    File.Move(tmpPath, filePath);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[VideoNtu] 缓存落盘失败，改为直播: {ex.Message}");
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch {}
                    onReadyPath?.Invoke(url);
                    yield break;
                }
                onReadyPath?.Invoke(filePath);
            }
        }
    }

    private bool IsHttpUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return false;
        var lower = url.ToLowerInvariant();
        return lower.StartsWith("http://");
    }

    private string UpgradeToHttps(string url)
    {
        if (string.IsNullOrEmpty(url)) return url;
        if (url.StartsWith("http://", System.StringComparison.OrdinalIgnoreCase))
        {
            return "https://" + url.Substring("http://".Length);
        }
        return url;
    }

    private string GetCacheDirectory()
    {
        // 优先使用自定义绝对路径
        if (!string.IsNullOrEmpty(customAbsoluteCacheDir))
        {
            return customAbsoluteCacheDir;
        }
        // 使用项目根目录（Assets 的上一级）
        if (cacheInProjectRoot)
        {
            try
            {
                var assetsPath = Application.dataPath; // .../My project/Assets
                var projectRoot = Directory.GetParent(assetsPath)?.FullName ?? assetsPath;
                return Path.Combine(projectRoot, string.IsNullOrEmpty(cacheFolderName) ? "video_cache" : cacheFolderName);
            }
            catch
            {
                // 发生异常则退回到持久化目录
            }
        }
        // 默认：持久化目录
        return Path.Combine(Application.persistentDataPath, string.IsNullOrEmpty(cacheFolderName) ? "video_cache" : cacheFolderName);
    }

    private string GetUrlExtension(string url)
    {
        try
        {
            var u = new System.Uri(url);
            var ext = Path.GetExtension(u.AbsolutePath);
            if (string.IsNullOrEmpty(ext)) return ".mp4";
            // 只允许常见视频扩展
            switch (ext.ToLowerInvariant())
            {
                case ".mp4": case ".webm": case ".mov": case ".m4v": return ext.ToLowerInvariant();
                default: return ".mp4";
            }
        }
        catch { return ".mp4"; }
    }

    private string ComputeMD5(string input)
    {
        using (var md5 = System.Security.Cryptography.MD5.Create())
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(input);
            var hash = md5.ComputeHash(bytes);
            return System.BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
    }

    private string ToFileUri(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;
        var p = path.Replace('\\', '/');
        p = p.TrimStart('/');
        return "file:///" + p;
    }
    #endregion

    #region 工具/安全协程与编辑器辅助
    private Coroutine StartRoutine(IEnumerator routine)
    {
        if (routine == null) return null;
        if (isActiveAndEnabled && gameObject.activeInHierarchy) return StartCoroutine(routine);
        return CoroutineHost.Run(routine);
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

    private void ScheduleRebuildSidePanelsEditor()
    {
        if (_editorRebuildScheduled) return;
        _editorRebuildScheduled = true;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            _editorRebuildScheduled = false;
            if (this == null || gameObject == null) return;
            EnsureCenterPanelUI();
            BuildSidePanels();
        };
    }
#else
    private void OnValidate() {}
    private void Reset() {}
#endif

    private class CoroutineHost : MonoBehaviour
    {
        private static CoroutineHost _inst;
        public static CoroutineHost Instance
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("__VideoNtuCoroutineHost__");
                    DontDestroyOnLoad(go);
                    _inst = go.AddComponent<CoroutineHost>();
                }
                return _inst;
            }
        }
        public static Coroutine Run(IEnumerator routine) => Instance.StartCoroutine(routine);
    }
    #endregion

    #region 赛博侧边特效与中心影院感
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
        float h = panel.rect.height > 0 ? panel.rect.height : 600f;
        DOTween.Sequence().SetTarget(panel)
            .AppendCallback(() => { sweepTf.anchoredPosition = new Vector2(sweepTf.anchoredPosition.x, -40f); })
            .Append(sweepTf.DOAnchorPosY(h + 40f, Mathf.Max(1.3f, sweepInterval + Random.Range(-0.2f, 0.2f))).SetEase(Ease.InOutSine))
            .AppendInterval(0.35f)
            .SetLoops(-1, LoopType.Restart);

        // 角括号
        EnsureCornerBrackets(panel);
    }

    private void EnsureCornerBrackets(RectTransform panel)
    {
        if (panel == null) return;
        CreateBracket(panel, "Bracket_TL");
        CreateBracket(panel, "Bracket_TR");
        CreateBracket(panel, "Bracket_BL");
        CreateBracket(panel, "Bracket_BR");
    }

    private void CreateBracket(RectTransform parent, string name)
    {
        var tf = parent.Find(name) as RectTransform;
        if (tf == null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            tf = go.GetComponent<RectTransform>();
            Vector2 anc = name.EndsWith("L") ? new Vector2(0f, name.Contains("T") ? 1f : 0f) : new Vector2(1f, name.Contains("T") ? 1f : 0f);
            tf.anchorMin = tf.anchorMax = anc;
            tf.pivot = anc;
            tf.sizeDelta = Vector2.zero;
            CreateBracketLine(tf, "H", true);
            CreateBracketLine(tf, "V", false);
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

    private void EnsureCinematicSweep()
    {
        if (centerPanel == null) return;
        if (cinematicSweepTf == null)
        {
            var go = new GameObject("CinematicSweep", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(centerPanel, false);
            cinematicSweepTf = go.GetComponent<RectTransform>();
            cinematicSweepTf.anchorMin = Vector2.zero;
            cinematicSweepTf.anchorMax = Vector2.one;
            cinematicSweepTf.pivot = new Vector2(0.5f, 0.5f);
            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            img.raycastTarget = false;
        }
        // 排序：背景(0) 视频(1) 扫光(2) HDR(3)
        if (storyBackground != null) storyBackground.transform.SetSiblingIndex(0);
        if (videoSurface != null) videoSurface.transform.SetSiblingIndex(1);
        if (cinematicSweepTf != null) cinematicSweepTf.SetSiblingIndex(2);
        if (hdrGlowOverlay != null) hdrGlowOverlay.transform.SetSiblingIndex(3);
    }

    private void StartCinematicFX(bool playing)
    {
        if (!enableCinematicFX || centerPanel == null) return;

        // 叠加层轻微闪烁
        if (cinematicFlickerSeq != null && cinematicFlickerSeq.IsActive()) cinematicFlickerSeq.Kill();
        if (hdrGlowOverlay != null)
        {
            hdrGlowOverlay.DOKill();
            float minA = Mathf.Clamp01(flickerAlphaRange.x);
            float maxA = Mathf.Clamp01(playing ? flickerAlphaRange.y : flickerAlphaRange.y * 0.7f);
            var c = hdrGlowOverlay.color; c.a = 0f; hdrGlowOverlay.color = c;
            cinematicFlickerSeq = DOTween.Sequence().SetTarget(hdrGlowOverlay);
            float cycle = Mathf.Max(0.6f, flickerCycle);
            float up = cycle * 0.48f;
            float down = cycle * 0.52f;
            float pause = Mathf.Max(0f, flickerPause);
            cinematicFlickerSeq.Append(hdrGlowOverlay.DOFade(maxA, up).SetEase(Ease.InOutSine));
            cinematicFlickerSeq.Append(hdrGlowOverlay.DOFade(minA, down).SetEase(Ease.InOutSine));
            if (pause > 0f) cinematicFlickerSeq.AppendInterval(pause);
            cinematicFlickerSeq.SetLoops(-1, LoopType.Restart);
        }

        // 斜向扫光
        if (cinematicSweepSeq != null && cinematicSweepSeq.IsActive()) cinematicSweepSeq.Kill();
        EnsureCinematicSweep();
        if (cinematicSweepTf != null)
        {
            var img = cinematicSweepTf.GetComponent<Image>();
            var panelRect = centerPanel.rect;
            float width = panelRect.width > 0 ? panelRect.width : (centerPanel.sizeDelta.x != 0 ? centerPanel.sizeDelta.x : 800f);
            float height = panelRect.height > 0 ? panelRect.height : (centerPanel.sizeDelta.y != 0 ? centerPanel.sizeDelta.y : 450f);

            cinematicSweepTf.sizeDelta = new Vector2(sweepWidth, height * 1.4f);
            cinematicSweepTf.localRotation = Quaternion.Euler(0, 0, -sweepAngle);

            var startX = -(sweepWidth + 80f);
            var endX = width + (sweepWidth + 80f);
            var baseY = 0f;

            img.color = new Color(1f, 1f, 1f, 0f);
            cinematicSweepTf.anchoredPosition = new Vector2(startX, baseY);

            cinematicSweepSeq = DOTween.Sequence().SetTarget(cinematicSweepTf);
            cinematicSweepSeq.Append(img.DOFade(sweepAlpha, 0.6f).SetEase(Ease.OutSine));
            cinematicSweepSeq.Join(cinematicSweepTf.DOAnchorPosX(endX, Mathf.Max(2.5f, sweepPeriod)).SetEase(Ease.InOutSine));
            cinematicSweepSeq.Append(img.DOFade(0f, 0.4f).SetEase(Ease.InSine));
            cinematicSweepSeq.AppendInterval(0.8f);
            cinematicSweepSeq.SetLoops(-1, LoopType.Restart);
        }
    }

    private void StopCinematicFX()
    {
        if (cinematicFlickerSeq != null && cinematicFlickerSeq.IsActive()) cinematicFlickerSeq.Kill();
        if (cinematicSweepSeq != null && cinematicSweepSeq.IsActive()) cinematicSweepSeq.Kill();
        if (hdrGlowOverlay != null) hdrGlowOverlay.DOFade(0f, 0.15f).SetEase(Ease.OutSine);
        if (cinematicSweepTf != null)
        {
            var img = cinematicSweepTf.GetComponent<Image>();
            if (img != null) img.DOFade(0f, 0.15f).SetEase(Ease.OutSine);
        }
    }
    #endregion
}
