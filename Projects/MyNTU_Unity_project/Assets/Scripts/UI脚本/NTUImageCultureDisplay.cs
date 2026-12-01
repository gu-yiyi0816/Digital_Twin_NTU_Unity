using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using System.Collections;
using System.Collections.Generic;
using TMPro;

/// <summary>
/// 南通大学图片文化展示系统
/// 整合校徽、校训、历史沿革等图片资源的展示
/// </summary>
public class NTUImageCultureDisplay : MonoBehaviour
{
    [Header("南通大学图片资源")]
    public Sprite ntuLogoTransparent;           // 处理后的透明校徽
    public Sprite ntuMottoTransparent;          // 处理后的透明校训
    public Sprite historyEvolution;             // 历史沿革图片
    public Sprite mowensuiSpirit;               // 莫文隋精神图片
    public Sprite medicalYouthGroup;            // 通医青年群体图片
    public Sprite schoolBadge;                  // 校标图片
    public Sprite centuryMotto;                 // 百年校训图片

    [Header("显示组件")]
    public Image mainDisplayImage;              // 主显示图片
    public Image logoOverlay;                   // 校徽叠加层
    public Image mottoOverlay;                  // 校训叠加层
    public TextMeshProUGUI cultureTitle;                   // 文化标题
    public TextMeshProUGUI cultureDescription;             // 文化描述

    [Header("动画配置")]
    public float transitionDuration = 1.5f;
    public float displayDuration = 6f;
    public bool autoPlay = true;

    [Header("布局与裁剪")]
    [Tooltip("将特效元素的位置限制在本组件 RectTransform 的可视范围内。")]
    public bool confineToPlayArea = true;
    [Tooltip("在面板边缘预留的安全边距像素。")]
    public Vector2 playAreaPadding = new Vector2(24, 24);

    [Header("其他效果开关")]
    [Tooltip("是否影响摄像机背景色（面板内播放时通常应关闭）")]
    public bool affectCameraBackground = false;

    [Header("特效系统")]
    public ParticleSystem cultureParticles;     // 文化氛围粒子
    public UILightingEffects lightingSystem;

    [Header("UI 花瓣特效（在面板内渲染）")]
    [Tooltip("启用在 Canvas 内部以 UI Image 实现的花瓣飘落效果。")]
    public bool enableUIPetals = true;
    [Tooltip("每波生成的花瓣数量。")]
    public int uiPetalCount = 10;
    [Tooltip("花瓣使用的精灵。建议半透明、带软边 PNG。")]
    public Sprite uiPetalSprite;
    [Tooltip("花瓣的像素尺寸范围（宽高随机在此区间内取值）。")]
    public Vector2 uiPetalSizeRange = new Vector2(18f, 36f);
    [Tooltip("单片花瓣上飘时间范围（秒）。")]
    public Vector2 uiPetalLifeRange = new Vector2(3.5f, 6f);
    [Tooltip("花瓣透明度(0-1)。")]
    [Range(0f,1f)] public float uiPetalAlpha = 0.6f;

    // 文化展示内容配置
    private CultureDisplayItem[] cultureItems = new CultureDisplayItem[]
    {
        new CultureDisplayItem
        {
            title = "南通大学校徽",
            description = "南通大学校徽承载着百年学府的深厚底蕴，圆形设计象征着完整和团结，体现了学校'祈通中西，力求精进'的办学理念。",
            imageName = "logo",
            backgroundColor = new Color(0.7f, 0.1f, 0.1f, 0.3f),
            accentColor = new Color(0.9f, 0.7f, 0.2f)
        },
        new CultureDisplayItem
        {
            title = "校训精神",
            description = "'祈通中西，力求精进'是南通大学的校训，体现了张謇先生创办学校时的远大理想和教育理念，至今仍指导着学校的发展方向。",
            imageName = "motto",
            backgroundColor = new Color(0.2f, 0.4f, 0.8f, 0.3f),
            accentColor = new Color(0.1f, 0.8f, 0.9f)
        },
        new CultureDisplayItem
        {
            title = "百年历史沿革",
            description = "从1912年张謇先生创办南通医学专门学校和南通纺织专门学校开始，南通大学走过了百年育人历程，见证了中国高等教育的发展变迁。",
            imageName = "history",
            backgroundColor = new Color(0.6f, 0.4f, 0.2f, 0.3f),
            accentColor = new Color(0.9f, 0.6f, 0.1f)
        },
        new CultureDisplayItem
        {
            title = "莫文隋精神",
            description = "'莫文隋'——莫问谁，体现了南通大学师生无私奉献、不求回报的崇高品德。这一精神已成为学校文化建设的重要组成部分。",
            imageName = "mowensui",
            backgroundColor = new Color(0.2f, 0.7f, 0.3f, 0.3f),
            accentColor = new Color(0.9f, 0.5f, 0.1f)
        },
        new CultureDisplayItem
        {
            title = "通医优秀青年群体",
            description = "南通大学医学院培养了一批批优秀的青年知识分子，他们传承着张謇先生'医者仁心'的理念，为人类健康事业贡献着青春力量。",
            imageName = "medical",
            backgroundColor = new Color(0.1f, 0.6f, 0.8f, 0.3f),
            accentColor = new Color(0.9f, 0.3f, 0.5f)
        },
        new CultureDisplayItem
        {
            title = "校标传承",
            description = "南通大学校标设计体现了学校的历史传承和现代发展，是学校形象的重要标识，代表着南通大学在新时代的精神风貌。",
            imageName = "badge",
            backgroundColor = new Color(0.8f, 0.2f, 0.5f, 0.3f),
            accentColor = new Color(0.2f, 0.9f, 0.7f)
        },
        new CultureDisplayItem
        {
            title = "百年校训传承",
            description = "百年来，南通大学始终坚持'祈通中西，力求精进'的校训精神，在传承中创新，在开放中发展，培养了无数优秀人才。",
            imageName = "century",
            backgroundColor = new Color(0.7f, 0.1f, 0.1f, 0.3f),
            accentColor = new Color(0.9f, 0.7f, 0.2f)
        }
    };

    [System.Serializable]
    public class CultureDisplayItem
    {
        public string title;
        public string description;
        public string imageName;
        public Color backgroundColor;
        public Color accentColor;
    }

    private int currentIndex = 0;
    private Coroutine autoPlayCoroutine;
    private bool hasInitialized = false;
    private bool hasShownOnce = false;

    private RectTransform rootRect;

    void Start()
    {
        rootRect = transform as RectTransform;
        if (!hasInitialized)
        {
            InitializeCultureDisplay();
            hasInitialized = true;
        }
        
        if (autoPlay)
        {
            StartAutoPlay();
        }
        
    // 显示第一个文化项目（首次直接显示，避免先黑屏再淡入）
    ShowCultureItem(0);
    }

    /// <summary>
    /// 初始化文化展示系统
    /// </summary>
    void InitializeCultureDisplay()
    {
        SetupParticleSystem();
        
        // 初始化校徽和校训叠加层
        if (logoOverlay != null && ntuLogoTransparent != null)
        {
            logoOverlay.sprite = ntuLogoTransparent;
            logoOverlay.color = new Color(1f, 1f, 1f, 0.8f);
        }
        
        if (mottoOverlay != null && ntuMottoTransparent != null)
        {
            mottoOverlay.sprite = ntuMottoTransparent;
            mottoOverlay.color = new Color(1f, 1f, 1f, 0f); // 初始透明
        }
    }

    /// <summary>
    /// 确保已完成初始化（可供外部在显示前调用）
    /// </summary>
    public void EnsureInitialized()
    {
        if (!hasInitialized)
        {
            InitializeCultureDisplay();
            hasInitialized = true;
        }
    }

    /// <summary>
    /// 设置粒子系统
    /// </summary>
    void SetupParticleSystem()
    {
        if (cultureParticles != null)
        {
            var main = cultureParticles.main;
            main.startLifetime = 5f;
            main.startSpeed = 3f;
            main.startSize = 2f;
            main.startColor = new Color(0.7f, 0.1f, 0.1f, 0.6f); // 南通大学红
            main.maxParticles = 30;

            var emission = cultureParticles.emission;
            emission.rateOverTime = 6f;

            var shape = cultureParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(800f, 600f, 1f);

            cultureParticles.Play();
        }
    }

    /// <summary>
    /// 显示指定文化项目
    /// </summary>
    public void ShowCultureItem(int index)
    {
        if (index < 0 || index >= cultureItems.Length) return;

        currentIndex = index;
        var item = cultureItems[index];

        if (!hasShownOnce)
        {
            DirectShow(item);
            hasShownOnce = true;
        }
        else
        {
            StartCoroutine(TransitionToCultureItem(item));
        }
    }

    /// <summary>
    /// 切换到文化项目的协程
    /// </summary>
    IEnumerator TransitionToCultureItem(CultureDisplayItem item)
    {
        // 1. 淡出当前内容
        if (mainDisplayImage != null)
        {
            mainDisplayImage.DOFade(0f, transitionDuration * 0.3f);
        }
        
        if (cultureTitle != null)
        {
            cultureTitle.DOFade(0f, transitionDuration * 0.3f);
        }
        
        if (cultureDescription != null)
        {
            cultureDescription.DOFade(0f, transitionDuration * 0.3f);
        }

        yield return new WaitForSeconds(transitionDuration * 0.3f);

        // 2. 更新内容
        UpdateCultureContent(item);

        // 3. 淡入新内容
        if (mainDisplayImage != null)
        {
            mainDisplayImage.DOFade(1f, transitionDuration * 0.4f);
        }
        
        if (cultureTitle != null)
        {
            cultureTitle.DOFade(1f, transitionDuration * 0.4f);
        }
        
        if (cultureDescription != null)
        {
            cultureDescription.DOFade(1f, transitionDuration * 0.4f);
        }

        // 4. 特殊效果
        yield return new WaitForSeconds(transitionDuration * 0.2f);
        ApplySpecialEffects(item);
    }

    /// <summary>
    /// 首次直接显示内容，不做淡出/淡入，避免空屏
    /// </summary>
    void DirectShow(CultureDisplayItem item)
    {
        UpdateCultureContent(item);
        if (mainDisplayImage != null)
        {
            var c = mainDisplayImage.color; c.a = 1f; mainDisplayImage.color = c;
        }
        if (cultureTitle != null)
        {
            var c = cultureTitle.color; c.a = 1f; cultureTitle.color = c;
        }
        if (cultureDescription != null)
        {
            var c = cultureDescription.color; c.a = 1f; cultureDescription.color = c;
        }
        ApplySpecialEffects(item);
    }

    /// <summary>
    /// 更新文化内容
    /// </summary>
    void UpdateCultureContent(CultureDisplayItem item)
    {
        // 更新图片
        Sprite displaySprite = GetSpriteByName(item.imageName);
        if (mainDisplayImage != null && displaySprite != null)
        {
            mainDisplayImage.sprite = displaySprite;
        }
        else if (mainDisplayImage != null && displaySprite == null)
        {
            Debug.LogWarning("NTUImageCultureDisplay: 未找到图片资源 '" + item.imageName + "'，请在组件中指定对应 Sprite。");
            // 透明处理，避免显示白块
            var c = mainDisplayImage.color; c.a = 0.0f; mainDisplayImage.color = c;
        }

        // 更新文本
        if (cultureTitle != null)
        {
            cultureTitle.text = item.title;
            cultureTitle.color = item.accentColor;
        }

        if (cultureDescription != null)
        {
            cultureDescription.text = item.description;
        }

        // 更新背景色（可选）
        if (affectCameraBackground && Camera.main != null)
        {
            Camera.main.backgroundColor = Color.Lerp(Camera.main.backgroundColor, item.backgroundColor, 0.5f);
        }

        // 更新灯光主题
        if (lightingSystem != null)
        {
            lightingSystem.UpdateThemeColor(item.accentColor, item.backgroundColor);
        }
    }

    /// <summary>
    /// 根据名称获取对应的Sprite
    /// </summary>
    Sprite GetSpriteByName(string imageName)
    {
        switch (imageName)
        {
            case "logo": return ntuLogoTransparent;
            case "motto": return ntuMottoTransparent;
            case "history": return historyEvolution;
            case "mowensui": return mowensuiSpirit;
            case "medical": return medicalYouthGroup;
            case "badge": return schoolBadge;
            case "century": return centuryMotto;
            default: return null;
        }
    }

    /// <summary>
    /// 应用特殊效果
    /// </summary>
    void ApplySpecialEffects(CultureDisplayItem item)
    {
        switch (item.imageName)
        {
            case "logo":
                // 校徽特效：旋转和发光
                if (logoOverlay != null)
                {
                    logoOverlay.transform.DORotate(new Vector3(0, 0, 360), 3f, RotateMode.FastBeyond360);
                    logoOverlay.DOFade(1f, 1f).SetLoops(2, LoopType.Yoyo);
                }
                break;

            case "motto":
                // 校训特效：渐显校训叠加层
                if (mottoOverlay != null)
                {
                    mottoOverlay.DOFade(0.6f, 1f);
                    mottoOverlay.transform.DOPunchScale(Vector3.one * 0.1f, 1f, 5, 0.3f);
                }
                break;

            case "history":
                // 历史特效：时间流逝效果
                CreateTimeFlowEffect();
                break;

            case "mowensui":
                // 莫文隋特效：爱心粒子
                CreateHeartParticleEffect();
                break;

            case "medical":
                // 医学特效：医疗十字标志
                CreateMedicalCrossEffect();
                break;
        }

        // 通用背景氛围：UI 花瓣（可选，且只在有 Sprite 的情况下）
        if (enableUIPetals && uiPetalSprite != null)
        {
            CreateUIPetals(uiPetalCount);
        }
    }

    /// <summary>
    /// 创建时间流逝效果
    /// </summary>
    void CreateTimeFlowEffect()
    {
        for (int i = 0; i < 5; i++)
        {
            GameObject timeParticle = new GameObject("TimeParticle");
            timeParticle.transform.SetParent(this.transform);
            
            Text yearText = timeParticle.AddComponent<Text>();
            yearText.text = (1912 + i * 20).ToString();
            yearText.color = new Color(0.9f, 0.7f, 0.2f, 0.8f);
            yearText.fontSize = 24;
            yearText.font = NTUIFont.Chinese;
            
            RectTransform rect = timeParticle.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(80, 40);
            rect.anchoredPosition = GetRandomAnchoredPosition();
            
            // 飘动动画
            float halfHeight = (rootRect != null ? rootRect.rect.height * 0.5f : 300f) - playAreaPadding.y;
            float targetY = Mathf.Min(rect.anchoredPosition.y + 100f, halfHeight);
            timeParticle.transform.DOLocalMoveY(targetY, 3f)
                .SetEase(Ease.OutCubic);
            yearText.DOFade(0f, 3f)
                .OnComplete(() => Destroy(timeParticle));
        }
    }

    /// <summary>
    /// 创建爱心粒子效果
    /// </summary>
    void CreateHeartParticleEffect()
    {
        for (int i = 0; i < 8; i++)
        {
            GameObject heart = new GameObject("Heart");
            heart.transform.SetParent(this.transform);
            
            Text heartText = heart.AddComponent<Text>();
            heartText.text = "❤";
            heartText.color = new Color(1f, 0.3f, 0.3f, 0.8f);
            heartText.fontSize = 20;
            heartText.font = NTUIFont.Chinese;
            
            RectTransform rect = heart.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(30, 30);
            rect.anchoredPosition = GetRandomAnchoredPosition();
            
            // 心跳效果
            heart.transform.DOPunchScale(Vector3.one * 0.5f, 0.5f, 3, 0.3f)
                .SetLoops(6, LoopType.Restart)
                .OnComplete(() => {
                    heartText.DOFade(0f, 1f).OnComplete(() => Destroy(heart));
                });
        }
    }

    /// <summary>
    /// 创建医疗十字效果
    /// </summary>
    void CreateMedicalCrossEffect()
    {
        GameObject cross = new GameObject("MedicalCross");
        cross.transform.SetParent(this.transform);
        
        Text crossText = cross.AddComponent<Text>();
        crossText.text = "✚";
        crossText.color = new Color(0.2f, 0.8f, 0.3f, 0.9f);
        crossText.fontSize = 48;
        crossText.font = NTUIFont.Chinese;
        
        RectTransform rect = cross.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(60, 60);
        rect.anchoredPosition = Vector2.zero;
        
        // 医疗十字闪烁效果
        crossText.DOFade(0.3f, 0.5f)
            .SetLoops(8, LoopType.Yoyo)
            .OnComplete(() => {
                crossText.DOFade(0f, 1f).OnComplete(() => Destroy(cross));
            });
        
        cross.transform.DORotate(new Vector3(0, 0, 360), 4f, RotateMode.FastBeyond360);
    }

    // 根据当前播放区域（本组件RectTransform）随机生成一个不会越界的锚点位置
    Vector2 GetRandomAnchoredPosition()
    {
        if (!confineToPlayArea || rootRect == null)
        {
            // 退化为一个中等范围，防止完全跑飞
            return new Vector2(Random.Range(-300, 300), Random.Range(-200, 200));
        }

        var half = rootRect.rect.size * 0.5f - playAreaPadding;
        float x = Random.Range(-half.x, half.x);
        float y = Random.Range(-half.y, half.y);
        return new Vector2(x, y);
    }

    // 在 UI 内部生成花瓣
    void CreateUIPetals(int count)
    {
        if (rootRect == null) rootRect = transform as RectTransform;
        var half = (rootRect != null ? rootRect.rect.size * 0.5f : new Vector2(300f, 200f)) - playAreaPadding;

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("UIPetal", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(this.transform, false);

            var img = go.GetComponent<Image>();
            img.sprite = uiPetalSprite;
            var c = Color.white; c.a = uiPetalAlpha; img.color = c;
            img.preserveAspect = true;

            var rt = go.GetComponent<RectTransform>();
            float size = Random.Range(uiPetalSizeRange.x, uiPetalSizeRange.y);
            rt.sizeDelta = new Vector2(size, size);

            // 起点在下半区域，终点在上半区域
            float startX = Random.Range(-half.x, half.x);
            float startY = Random.Range(-half.y, -half.y * 0.2f);
            float endX = startX + Random.Range(-half.x * 0.2f, half.x * 0.2f);
            float endY = Random.Range(0f, half.y);
            rt.anchoredPosition = new Vector2(startX, startY);

            float life = Random.Range(uiPetalLifeRange.x, uiPetalLifeRange.y);
            // 路径：向上漂浮并轻微摆动
            var seq = DOTween.Sequence();
            seq.Join(rt.DOAnchorPos(new Vector2(endX, endY), life).SetEase(Ease.OutSine));
            seq.Join(rt.DORotate(new Vector3(0, 0, Random.Range(-90f, 90f)), life, RotateMode.Fast));
            seq.Join(img.DOFade(0f, life).SetEase(Ease.InSine));
            seq.OnComplete(() => Destroy(go));
        }
    }

    /// <summary>
    /// 下一个文化项目
    /// </summary>
    public void NextCultureItem()
    {
        int nextIndex = (currentIndex + 1) % cultureItems.Length;
        ShowCultureItem(nextIndex);
        RestartAutoPlay();
    }

    /// <summary>
    /// 上一个文化项目
    /// </summary>
    public void PrevCultureItem()
    {
        int prevIndex = (currentIndex - 1 + cultureItems.Length) % cultureItems.Length;
        ShowCultureItem(prevIndex);
        RestartAutoPlay();
    }

    /// <summary>
    /// 开始自动播放
    /// </summary>
    void StartAutoPlay()
    {
        if (autoPlayCoroutine != null)
            StopCoroutine(autoPlayCoroutine);
            
        autoPlayCoroutine = StartCoroutine(AutoPlayCoroutine());
    }

    /// <summary>
    /// 重启自动播放
    /// </summary>
    void RestartAutoPlay()
    {
        if (autoPlay)
            StartAutoPlay();
    }

    /// <summary>
    /// 自动播放协程
    /// </summary>
    IEnumerator AutoPlayCoroutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(displayDuration);
            NextCultureItem();
        }
    }

    /// <summary>
    /// 外部控制：开始播放（可选择从第一项开始）
    /// </summary>
    public void Play(bool fromStart = false)
    {
        EnsureInitialized();
        if (fromStart)
        {
            currentIndex = 0;
            hasShownOnce = false; // 重置首次显示逻辑
            ShowCultureItem(0);
        }
        StartAutoPlay();
    }

    /// <summary>
    /// 外部控制：停止播放
    /// </summary>
    public void StopPlay()
    {
        CleanupAnimations();
        if (autoPlayCoroutine != null)
        {
            StopCoroutine(autoPlayCoroutine);
            autoPlayCoroutine = null;
        }
        StopAllCoroutines();
    }

    /// <summary>
    /// 显示特定主题
    /// </summary>
    public void ShowLogoTheme() => ShowCultureItem(0);
    public void ShowMottoTheme() => ShowCultureItem(1);
    public void ShowHistoryTheme() => ShowCultureItem(2);
    public void ShowMowensuiTheme() => ShowCultureItem(3);
    public void ShowMedicalTheme() => ShowCultureItem(4);
    public void ShowBadgeTheme() => ShowCultureItem(5);
    public void ShowCenturyTheme() => ShowCultureItem(6);

    /// <summary>
    /// 当组件被禁用时停止所有动画
    /// </summary>
    void OnDisable()
    {
        CleanupAnimations();
        
        if (autoPlayCoroutine != null)
        {
            StopCoroutine(autoPlayCoroutine);
            autoPlayCoroutine = null;
        }
        
        StopAllCoroutines();
    }

    void OnDestroy()
    {
        CleanupAnimations();
        
        if (autoPlayCoroutine != null)
            StopCoroutine(autoPlayCoroutine);
            
        StopAllCoroutines();
    }

    /// <summary>
    /// 清理所有DOTween动画
    /// </summary>
    private void CleanupAnimations()
    {
        // 停止目标是当前组件的所有动画
        DOTween.Kill(this);
        DOTween.Kill(gameObject);
        DOTween.Kill(transform);
        
        // 清理UI组件的动画
        if (mainDisplayImage != null)
            DOTween.Kill(mainDisplayImage);
        if (cultureTitle != null)
            DOTween.Kill(cultureTitle);
        if (cultureDescription != null)
            DOTween.Kill(cultureDescription);
        if (logoOverlay != null)
            DOTween.Kill(logoOverlay);
        if (mottoOverlay != null)
            DOTween.Kill(mottoOverlay);
    }
}