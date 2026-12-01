using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 智慧校园UI灯光与特效系统
/// 为大屏添加科技感的视觉效果
/// </summary>
public class UILightingEffects : MonoBehaviour
{
    public enum VisibilityMode
    {
        AlwaysOn,      // 始终可见：无面板时保持低强度，面板时高强度
        OnPanelActive, // 仅在面板激活时可见：无面板时隐藏
        Manual         // 手动控制：不自动改动，可由外部脚本调用 API
    }

    [Header("可见性与模式")]
    public VisibilityMode visibilityMode = VisibilityMode.AlwaysOn;
        [Header("高级增强（可选）")]
        [Tooltip("启用增强模式：在面板激活时整体更亮更有冲击力（不改变内容可读性）")]
        public bool enableBoostMode = true;
        [Range(1f, 2.5f)] public float boostFactor = 1.35f;
        [Tooltip("启用全屏对角高光扫光（无需材质，UI实现）")]
        public bool enableDiagonalStreaks = true;
        [ColorUsage(true, true)] public Color streakColor = new Color(1.2f, 1.2f, 1.2f, 0.06f);
        [Tooltip("扫光出现的平均间隔（秒），会有少许抖动")]
        public float streakInterval = 3.0f;
        [Tooltip("扫光条宽度（像素）")]
        public float streakWidth = 160f;
        public enum ThemePreset { Default, CyberpunkNeon, CinematicAmberTeal, CalmTeal }
        [Header("主题预设（快速切换色系）")]
        public ThemePreset themePreset = ThemePreset.Default;
    [Range(0,1f)] public float idleAlpha = 0.15f;   // 空闲态整体透明度（AlwaysOn）
    [Range(0,1f)] public float activeAlpha = 0.65f; // 面板激活态整体透明度

    [Header("粒子系统配置")]
    public ParticleSystem dataFlowParticles;  // 数据流粒子
    public ParticleSystem glowingDots;        // 发光点粒子
    public ParticleSystem networkConnections; // 网络连接线粒子

    [Header("灯光效果")]
    public Light mainAmbientLight;            // 主环境光
    public Light[] accentLights;              // 强调灯光
    public Image[] glowingPanels;             // 发光面板
    [Tooltip("左边框辉光图")]
    public Image leftBorderGlow;
    [Tooltip("右边框辉光图")]
    public Image rightBorderGlow;

    [Header("动态背景")]
    public RectTransform[] floatingElements;  // 浮动元素
    public Image backgroundGrid;              // 背景网格
    public Gradient dataFlowGradient;         // 数据流颜色渐变

    [Header("效果参数")]
    [Range(0f, 2f)] public float ambientIntensity = 0.8f;
    [Range(0f, 5f)] public float accentIntensity = 2f;
    [Range(0f, 1f)] public float particleAlpha = 0.6f;
    [Range(1f, 5f)] public float borderGlowIntensity = 2.5f;
    public Color primaryColor = new Color(0.2f, 0.8f, 1f);
    public Color secondaryColor = new Color(0.9f, 0.3f, 0.3f);

    [Header("结构控制")]
    [Tooltip("在运行时自动将本组件移动到 Canvas/EffectsRoot 下（便于与面板独立渲染）。关闭后保留场景中的原始父子层级，不再自动重定位。")]
    public bool autoReparentToEffectsRoot = true;

    private Coroutine lightingCoroutine;
    private List<LineRenderer> connectionLines = new List<LineRenderer>();
    private List<Image> uiConnectionLines = new List<Image>();

    // 运行期缓存：Canvas 与渲染模式
    private Canvas cachedCanvas;
    private bool isOverlayCanvas;
    private CanvasGroup canvasGroup;

    // 确保在运行时将该组件挂到 Canvas/EffectsRoot 下，并设置为全屏拉伸
    void Awake()
    {
        if (autoReparentToEffectsRoot)
        {
            TryAttachToCanvasEffectsRoot();
        }
        // 确保有 CanvasGroup 以便整体淡入淡出
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        // 为可能未在 Inspector 赋值的数组提供安全默认值
        if (accentLights == null) accentLights = new Light[0];
        if (glowingPanels == null) glowingPanels = new Image[0];
        if (floatingElements == null) floatingElements = new RectTransform[0];
    }

    private void TryAttachToCanvasEffectsRoot()
    {
        // 全局查找主 Canvas（不依赖父子层级）
        Canvas mainCanvas = FindObjectOfType<Canvas>();
        if (mainCanvas == null)
        {
            Debug.LogError("UILightingEffects: 场景中未找到 Canvas，无法设置父级为 EffectsRoot。");
            return;
        }

        cachedCanvas = mainCanvas;
        isOverlayCanvas = cachedCanvas.renderMode == RenderMode.ScreenSpaceOverlay;

        // 确保自身拥有 RectTransform（作为UI对象）
        RectTransform selfRect = GetComponent<RectTransform>();
        if (selfRect == null)
        {
            selfRect = gameObject.AddComponent<RectTransform>();
        }

        // 查找或创建 EffectsRoot 容器
        Transform effectsRoot = mainCanvas.transform.Find("EffectsRoot");
        if (effectsRoot == null)
        {
            GameObject rootGO = new GameObject("EffectsRoot", typeof(RectTransform));
            effectsRoot = rootGO.transform;
            effectsRoot.SetParent(mainCanvas.transform, false);

            RectTransform rootRect = rootGO.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.localScale = Vector3.one;

            Debug.Log("UILightingEffects: 已自动创建 Canvas/EffectsRoot。");
        }

        // 重新设置父级到 EffectsRoot（若尚未在其下）
        if (transform.parent != effectsRoot)
        {
            transform.SetParent(effectsRoot, false);
            Debug.Log("UILightingEffects: 已将自身移动到 Canvas/EffectsRoot 下。");
        }

        // 设置为全屏拉伸（stretch-stretch）
        selfRect.anchorMin = Vector2.zero;
        selfRect.anchorMax = Vector2.one;
        selfRect.offsetMin = Vector2.zero;
        selfRect.offsetMax = Vector2.zero;
        selfRect.localScale = Vector3.one;
    }

    void Start()
    {
        // 延迟初始化，等待UI创建完成
        StartCoroutine(DelayedInitialization());
    }
    
    IEnumerator DelayedInitialization()
    {
        // 等待一帧，确保UI组件已创建
        yield return null;
        
        InitializeLightingSystem();
        StartDataFlowEffect();
        CreateNetworkVisualization();
        StartFloatingAnimation();
            if (enableDiagonalStreaks) StartDiagonalStreaks();

        // 根据模式设置初始可见性
        ApplyInitialVisibility();
    }

    private void ApplyInitialVisibility()
    {
        switch (visibilityMode)
        {
            case VisibilityMode.AlwaysOn:
                SetGlobalAlphaImmediate(idleAlpha);
                break;
            case VisibilityMode.OnPanelActive:
                SetGlobalAlphaImmediate(0f);
                break;
            case VisibilityMode.Manual:
                // 不做自动处理
                break;
        }
        Debug.Log($"UILightingEffects: 初始可见性设置完成 Mode={visibilityMode}, Overlay={isOverlayCanvas}");
    }

    private void SetGlobalAlphaImmediate(float a)
    {
        if (canvasGroup != null)
            canvasGroup.alpha = Mathf.Clamp01(a);
    }

    private void TweenGlobalAlpha(float to, float duration = 0.25f)
    {
        if (canvasGroup == null) return;
        DOTween.Kill(canvasGroup); // 避免叠加
        canvasGroup.DOFade(Mathf.Clamp01(to), duration).SetEase(Ease.OutCubic);
    }

    // 面板激活：提高整体可见度
    public void ActivatePanelMode()
    {
        if (visibilityMode == VisibilityMode.Manual) return;
        float baseTarget = activeAlpha;
        float target = enableBoostMode ? Mathf.Clamp01(baseTarget * boostFactor) : baseTarget;
        TweenGlobalAlpha(target, 0.35f);
        // 边框辉光增强
        RefreshBorderGlow(leftBorderGlow);
        RefreshBorderGlow(rightBorderGlow);
    }

    // 所有面板关闭：根据模式进入空闲或隐藏
    public void EnterIdleMode()
    {
        if (visibilityMode == VisibilityMode.Manual) return;
        float baseTarget = visibilityMode == VisibilityMode.AlwaysOn ? idleAlpha : 0f;
        TweenGlobalAlpha(baseTarget, 0.3f);
        // 空闲态保持常规辉光
        RefreshBorderGlow(leftBorderGlow);
        RefreshBorderGlow(rightBorderGlow);
    }

    /// <summary>
    /// 初始化灯光系统
    /// </summary>
    void InitializeLightingSystem()
    {
        InitializeBorderEffects(); // 添加调用

        if (mainAmbientLight != null)
        {
            mainAmbientLight.intensity = ambientIntensity;
            mainAmbientLight.color = primaryColor;
        }
        
        if (accentLights != null && accentLights.Length > 0)
        {
            for (int i = 0; i < accentLights.Length; i++)
            {
                var light = accentLights[i];
                if (light == null) continue;
                
                light.intensity = 0;
                light.color = (i % 2 == 0) ? primaryColor : secondaryColor;
                StartCoroutine(AnimateAccentLight(light, i));
            }
        }
        
        if (glowingPanels != null && glowingPanels.Length > 0)
        {
            foreach (var panel in glowingPanels)
            {
                if (panel == null) continue;
                panel.color = new Color(panel.color.r, panel.color.g, panel.color.b, 0.5f);
                StartCoroutine(AnimateGlowingPanel(panel));
            }
        }
    }

    /// <summary>
    /// 初始化边框辉光效果
    /// </summary>
    void InitializeBorderEffects()
    {
        if (leftBorderGlow != null)
        {
            leftBorderGlow.material = CreateGlowMaterial();
            RefreshBorderGlow(leftBorderGlow);
        }

        if (rightBorderGlow != null)
        {
            rightBorderGlow.material = CreateGlowMaterial();
            RefreshBorderGlow(rightBorderGlow);
        }
    }

    /// <summary>
    /// 创建一个用于UI辉光的Additive材质
    /// </summary>
    Material CreateGlowMaterial()
    {
        var shader = Shader.Find("UI/Default"); // Unity内置的UI着色器
        if (Application.isMobilePlatform || !SystemInfo.supportsInstancing)
        {
            // 在某些平台或旧版Unity，可能需要更简单的Sprite着色器
            shader = Shader.Find("Sprites/Default");
        }
        
        if (shader == null)
        {
            Debug.LogError("找不到合适的UI辉光着色器 (UI/Default or Sprites/Default)。请确保它们包含在项目中。");
            return null;
        }

        Material mat = new Material(shader);
        mat.name = "UI Glow Additive";
        // 对于标准UI着色器，没有直接的混合模式选项，但我们可以通过不写入Alpha来模拟
        // 一个更可靠的方法是使用一个自定义的Additive着色器。
        // 这里我们用颜色和强度来驱动效果，并假设用户可以设置一个Additive材质。
        // 为了更强的兼容性，我们直接修改颜色。
        return mat;
    }

    /// <summary>
    /// 刷新边框辉光（基于DOTween的往复）
    /// </summary>
    void RefreshBorderGlow(Image borderImage)
    {
        if (borderImage == null) return;
        borderImage.DOKill();
        var baseColor = borderImage.color;
        var factor = enableBoostMode ? borderGlowIntensity * boostFactor : borderGlowIntensity;
        var targetColor = new Color(baseColor.r, baseColor.g, baseColor.b, Mathf.Clamp01(baseColor.a * factor));
        borderImage.DOColor(targetColor, 2.0f)
            .SetEase(Ease.InOutSine)
            .SetLoops(-1, LoopType.Yoyo);
    }

    /// <summary>
    /// 开始数据流效果
    /// </summary>
    void StartDataFlowEffect()
    {
        if (dataFlowParticles != null && !isOverlayCanvas)
        {
            var main = dataFlowParticles.main;
            main.startColor = new ParticleSystem.MinMaxGradient(dataFlowGradient);
            main.startLifetime = 3f;
            main.startSpeed = 50f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var emission = dataFlowParticles.emission;
        float baseTarget = visibilityMode == VisibilityMode.AlwaysOn ? idleAlpha : 0f;
        float target = baseTarget; // 空闲态不进行boost
        TweenGlobalAlpha(target, 0.3f);
        RefreshBorderGlow(leftBorderGlow);
        RefreshBorderGlow(rightBorderGlow);
            var shape = dataFlowParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(10f, 0.1f, 1f);

            var velocityOverLifetime = dataFlowParticles.velocityOverLifetime;
            velocityOverLifetime.enabled = true;
            velocityOverLifetime.space = ParticleSystemSimulationSpace.Local;
            velocityOverLifetime.x = new ParticleSystem.MinMaxCurve(50f, AnimationCurve.Linear(0, 1, 1, 0));

            var colorOverLifetime = dataFlowParticles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            AnimationCurve alphaCurve = new AnimationCurve();
            alphaCurve.AddKey(0f, 0f);
            alphaCurve.AddKey(0.3f, particleAlpha);
            alphaCurve.AddKey(0.7f, particleAlpha);
            alphaCurve.AddKey(1f, 0f);
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(dataFlowGradient);
            // 使用 alpha curve 替代 alphaMultiplier
            var alphaGradient = new Gradient();
            alphaGradient.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0.0f), new GradientColorKey(Color.white, 1.0f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(particleAlpha, 0.5f), new GradientAlphaKey(0f, 1f) }
            );
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(alphaGradient);

            dataFlowParticles.Play();
        }

        CreateGlowingDots();
    }

    /// <summary>
    /// 创建发光点效果
    /// </summary>
    void CreateGlowingDots()
    {
        if (glowingDots != null && !isOverlayCanvas)
        {
            var main = glowingDots.main;
            main.startColor = primaryColor;
            main.startLifetime = 2f;
            main.startSpeed = 0f;
            main.startSize = 5f;
            main.maxParticles = 50;

            var emission = glowingDots.emission;
            emission.rateOverTime = 10f;

            var shape = glowingDots.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 100f;

            var sizeOverLifetime = glowingDots.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = AnimationCurve.Linear(0, 0.2f, 1, 1f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = glowingDots.colorOverLifetime;
            colorOverLifetime.enabled = true;
            // 创建带透明度变化的渐变
            var alphaGradient = new Gradient();
            alphaGradient.SetKeys(
                new GradientColorKey[] { new GradientColorKey(primaryColor, 0.0f), new GradientColorKey(primaryColor, 1.0f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) }
            );
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(alphaGradient);

            glowingDots.Play();
        }
    }

    /// <summary>
    /// 创建网络可视化效果
    /// </summary>
    void CreateNetworkVisualization()
    {
        StartCoroutine(DrawNetworkConnections());
    }

    /// <summary>
    /// 绘制网络连接线
    /// </summary>
    IEnumerator DrawNetworkConnections()
    {
        // 模拟校园网络节点
        Vector3[] campusNodes = new Vector3[]
        {
            new Vector3(-200, 100, 0),   // 教学区
            new Vector3(200, 100, 0),    // 生活区
            new Vector3(0, 200, 0),      // 行政区
            new Vector3(-100, -100, 0),  // 体育区
            new Vector3(100, -100, 0),   // 科研区
            new Vector3(0, 0, 0)         // 数据中心
        };

        for (int i = 0; i < campusNodes.Length; i++)
        {
            for (int j = i + 1; j < campusNodes.Length; j++)
            {
                yield return StartCoroutine(CreateConnectionLine(campusNodes[i], campusNodes[j]));
                yield return new WaitForSeconds(0.2f);
            }
        }

        // 持续动画效果
        StartCoroutine(AnimateConnectionLines());
    }

    /// <summary>
    /// 创建连接线
    /// </summary>
    IEnumerator CreateConnectionLine(Vector3 start, Vector3 end)
    {
        if (isOverlayCanvas)
        {
            // 使用 UI Image 画线，适配 Screen Space - Overlay
            GameObject lineUI = new GameObject("UIConnection", typeof(RectTransform), typeof(Image));
            lineUI.transform.SetParent(this.transform, false);
            var img = lineUI.GetComponent<Image>();
            img.color = new Color(primaryColor.r, primaryColor.g, primaryColor.b, 0.5f);

            RectTransform rt = lineUI.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 0.5f); // 从起点向终点延展
            rt.anchoredPosition = start;

            Vector3 dir = end - start;
            float length = dir.magnitude;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            rt.localRotation = Quaternion.Euler(0, 0, angle);
            rt.sizeDelta = new Vector2(0f, 2f);

            // 动画展开线段
            yield return rt.DOSizeDelta(new Vector2(length, 2f), 0.5f).SetEase(Ease.OutCubic).WaitForCompletion();

            uiConnectionLines.Add(img);
        }
        else
        {
            GameObject lineObject = new GameObject("NetworkConnection");
            lineObject.transform.SetParent(this.transform);
            lineObject.transform.localPosition = Vector3.zero;

            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.material = CreateLineMaterial();
            Color lineColor = new Color(primaryColor.r, primaryColor.g, primaryColor.b, 0.5f);
            line.startColor = lineColor;
            line.endColor = lineColor;
            line.startWidth = 2f;
            line.endWidth = 2f;
            line.positionCount = 2;
            line.useWorldSpace = false;

            // 动画绘制连接线
            float duration = 0.5f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = elapsed / duration;
                
                Vector3 currentEnd = Vector3.Lerp(start, end, progress);
                line.SetPosition(0, start);
                line.SetPosition(1, currentEnd);
                
                yield return null;
            }

            line.SetPosition(0, start);
            line.SetPosition(1, end);
            
            connectionLines.Add(line);
        }
    }

    /// <summary>
    /// 动画连接线效果
    /// </summary>
    IEnumerator AnimateConnectionLines()
    {
        while (true)
        {
            if (isOverlayCanvas)
            {
                // UI 线段的透明度律动
                foreach (var img in uiConnectionLines)
                {
                    if (img != null)
                    {
                        float alpha = 0.3f + 0.4f * Mathf.Sin(Time.time * 2f + img.GetHashCode());
                        var c = img.color;
                        c.a = alpha;
                        img.color = c;
                    }
                }
            }
            else
            {
                foreach (var line in connectionLines)
                {
                    if (line != null)
                    {
                        // 数据流动效果
                        line.material.SetFloat("_ScrollSpeed", Time.time * 2f);
                        
                        // 亮度变化
                        float alpha = 0.3f + 0.4f * Mathf.Sin(Time.time * 2f + line.GetHashCode());
                        Color currentColor = line.startColor;
                        currentColor.a = alpha;
                        line.startColor = currentColor;
                        line.endColor = currentColor;
                    }
                }
            }
            yield return new WaitForSeconds(0.1f);
        }
    }

    /// <summary>
    /// 创建线条材质
    /// </summary>
    Material CreateLineMaterial()
    {
        Material mat = new Material(Shader.Find("Sprites/Default"));
        mat.SetColor("_Color", primaryColor);
        return mat;
    }

    /// <summary>
    /// 动画强调灯光
    /// </summary>
    IEnumerator AnimateAccentLight(Light light, int index)
    {
        float baseIntensity = light.intensity;
        float phase = index * Mathf.PI / 2f;
        
        while (true)
        {
            float intensity = baseIntensity + 0.5f * Mathf.Sin(Time.time * 2f + phase);
            light.intensity = intensity;
            
            // 颜色变化
            float hue = (Time.time * 0.1f + index * 0.2f) % 1f;
            light.color = Color.HSVToRGB(hue, 0.8f, 1f);
            
            yield return new WaitForSeconds(0.05f);
        }
    }

    /// <summary>
    /// 动画发光面板
    /// </summary>
    IEnumerator AnimateGlowingPanel(Image panel)
    {
        float baseAlpha = panel.color.a;
        Color baseColor = panel.color;
        
        while (true)
        {
            float alpha = baseAlpha + 0.3f * Mathf.Sin(Time.time * 3f);
            Color newColor = baseColor;
            newColor.a = alpha;
            panel.color = newColor;
            
            yield return new WaitForSeconds(0.02f);
        }
    }

    /// <summary>
    /// 开始浮动动画
    /// </summary>
    void StartFloatingAnimation()
    {
        if (floatingElements == null || floatingElements.Length == 0) return;
        for (int i = 0; i < floatingElements.Length; i++)
        {
            if (floatingElements[i] != null)
            {
                AnimateFloatingElement(floatingElements[i], i);
            }
        }
    }

    /// <summary>
    /// 浮动元素动画
    /// </summary>
    void AnimateFloatingElement(RectTransform element, int index)
    {
        Vector3 originalPos = element.localPosition;
        float amplitude = 20f + index * 5f;
        float speed = 1f + index * 0.2f;
        float phase = index * Mathf.PI / 3f;

        // Y轴浮动
        element.DOLocalMoveY(originalPos.y + amplitude, speed)
            .SetLoops(-1, LoopType.Yoyo)
            .SetEase(Ease.InOutSine)
            .SetDelay(phase);

        // 轻微的X轴摆动
        element.DOLocalMoveX(originalPos.x + amplitude * 0.3f, speed * 1.5f)
            .SetLoops(-1, LoopType.Yoyo)
            .SetEase(Ease.InOutSine)
            .SetDelay(phase + 0.5f);

        // 缩放变化
        element.DOScale(1.05f, speed * 0.8f)
            .SetLoops(-1, LoopType.Yoyo)
            .SetEase(Ease.InOutSine)
            .SetDelay(phase + 1f);
    }

    /// <summary>
    /// 创建数据传输效果
    /// </summary>
    public void CreateDataTransferEffect(Vector3 from, Vector3 to, System.Action onComplete = null)
    {
        StartCoroutine(DataTransferCoroutine(from, to, onComplete));
    }

    /// <summary>
    /// 数据传输协程
    /// </summary>
    IEnumerator DataTransferCoroutine(Vector3 from, Vector3 to, System.Action onComplete)
    {
        GameObject dataParticle = new GameObject("DataTransfer");
        dataParticle.transform.SetParent(this.transform, false);

        Image particleImage = dataParticle.AddComponent<Image>();
        particleImage.color = primaryColor;
        RectTransform particleRect = dataParticle.GetComponent<RectTransform>();
        particleRect.sizeDelta = new Vector2(10, 10);
        particleRect.pivot = new Vector2(0.5f, 0.5f);
        particleRect.anchoredPosition = from;

        // 在 Overlay Canvas 下，TrailRenderer/ParticleSystem 不可见，跳过尾迹

        // 移动动画
        float duration = 1f;
        // 使用 UI 坐标移动
        yield return particleRect.DOAnchorPos(to, duration).SetEase(Ease.InOutCubic).WaitForCompletion();

        // 到达效果
        particleImage.DOFade(0f, 0.2f);
        particleRect.DOScale(2f, 0.2f);

        yield return new WaitForSeconds(0.2f);
        
        Destroy(dataParticle);
        onComplete?.Invoke();
    }

    /// <summary>
    /// 警报效果
    /// </summary>
    public void TriggerAlertEffect(Color alertColor)
    {
        StartCoroutine(AlertEffectCoroutine(alertColor));
    }

    /// <summary>
    /// 警报效果协程
    /// </summary>
    IEnumerator AlertEffectCoroutine(Color alertColor)
    {
        Color originalColor = primaryColor;
        
        // 闪烁效果
        for (int i = 0; i < 6; i++)
        {
            SetAllLightsColor(alertColor);
            yield return new WaitForSeconds(0.2f);
            SetAllLightsColor(originalColor);
            yield return new WaitForSeconds(0.2f);
        }
        
        SetAllLightsColor(originalColor);
    }

    /// <summary>
    /// 设置所有灯光颜色
    /// </summary>
    void SetAllLightsColor(Color color)
    {
        if (mainAmbientLight != null)
            mainAmbientLight.color = color;
            
        foreach (var light in accentLights)
        {
            if (light != null)
                light.color = color;
        }
    }

    /// <summary>
    /// 公共方法：更新主题颜色
    /// </summary>
    public void UpdateThemeColor(Color newPrimaryColor, Color newSecondaryColor)
    {
        primaryColor = newPrimaryColor;
        secondaryColor = newSecondaryColor;
        
        // 更新所有效果的颜色
        if (dataFlowParticles != null)
        {
            var main = dataFlowParticles.main;
            main.startColor = primaryColor;
        }
        
        if (glowingDots != null)
        {
            var main = glowingDots.main;
            main.startColor = primaryColor;
        }
    }

    public void ApplyPreset(ThemePreset preset)
    {
        themePreset = preset;
        switch (preset)
        {
            case ThemePreset.CyberpunkNeon:
                primaryColor = new Color(0.2f, 1.2f, 1.6f);
                secondaryColor = new Color(1.2f, 0.2f, 0.8f);
                activeAlpha = 0.7f; idleAlpha = 0.18f; boostFactor = 1.45f;
                break;
            case ThemePreset.CinematicAmberTeal:
                primaryColor = new Color(0.25f, 0.9f, 0.95f);
                secondaryColor = new Color(1.0f, 0.65f, 0.25f);
                activeAlpha = 0.65f; idleAlpha = 0.16f; boostFactor = 1.35f;
                break;
            case ThemePreset.CalmTeal:
                primaryColor = new Color(0.2f, 0.8f, 0.8f);
                secondaryColor = new Color(0.4f, 0.9f, 0.9f);
                activeAlpha = 0.55f; idleAlpha = 0.12f; boostFactor = 1.2f;
                break;
            default:
                // 保持当前颜色
                break;
        }
        // 即刻刷新可见度与相关UI
        ActivatePanelMode();
    }

    void StartDiagonalStreaks()
    {
        var root = GetComponent<RectTransform>();
        if (root == null) return;
        var holder = transform.Find("DiagonalStreaks") as RectTransform;
        if (holder == null)
        {
            var go = new GameObject("DiagonalStreaks", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            holder = go.GetComponent<RectTransform>();
            holder.anchorMin = Vector2.zero; holder.anchorMax = Vector2.one;
            holder.offsetMin = Vector2.zero; holder.offsetMax = Vector2.zero;
        }
        // 循环生成扫光条
        DOVirtual.DelayedCall(Random.Range(0.2f, 0.8f), () =>
        {
            DOTween.Sequence().SetTarget(holder)
                .AppendCallback(() => SpawnOneStreak(holder))
                .AppendInterval(Mathf.Max(0.8f, streakInterval + Random.Range(-0.6f, 0.6f)))
                .SetLoops(-1, LoopType.Restart);
        });
    }

    void SpawnOneStreak(RectTransform parent)
    {
        var root = GetComponent<RectTransform>();
        if (root == null) return;
        float w = root.rect.width; float h = root.rect.height;
        float diag = Mathf.Sqrt(w * w + h * h);
        var go = new GameObject("Streak", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        var img = go.GetComponent<Image>();
        img.color = streakColor;
        img.raycastTarget = false;
        rt.sizeDelta = new Vector2(diag * 1.2f, Mathf.Clamp(streakWidth, 60f, 400f));
        float angle = Random.Range(30f, 60f) * (Random.value > 0.5f ? 1f : -1f);
        rt.localRotation = Quaternion.Euler(0, 0, angle);
        rt.anchoredPosition = new Vector2(-w * 0.6f, Random.Range(-h * 0.2f, h * 0.2f));
        float duration = Random.Range(1.2f, 1.8f);
        // 动画：穿过画面 + 呼吸透亮
        DOTween.Sequence().SetTarget(parent)
            .Join(rt.DOAnchorPosX(w * 0.8f, duration).SetEase(Ease.InOutSine))
            .Join(img.DOFade(Mathf.Clamp01(streakColor.a * 1.0f), duration * 0.5f).SetEase(Ease.OutSine))
            .Append(img.DOFade(0f, duration * 0.4f).SetEase(Ease.InSine))
            .OnComplete(() => { if (go != null) Destroy(go); });
    }

    /// <summary>
    /// 当组件被禁用时停止所有动画
    /// </summary>
    void OnDisable()
    {
        CleanupAnimations();
        
        if (lightingCoroutine != null)
        {
            StopCoroutine(lightingCoroutine);
            lightingCoroutine = null;
        }
        
        StopAllCoroutines();
    }

    void OnDestroy()
    {
        CleanupAnimations();
        
        if (lightingCoroutine != null)
        {
            StopCoroutine(lightingCoroutine);
        }
        
        StopAllCoroutines();
    }

    /// <summary>
    /// 清理所有DOTween动画
    /// </summary>
    public void CleanupAnimations()
    {
        // 停止所有相关的动画
        DOTween.Kill(this);
        DOTween.Kill(gameObject);
        DOTween.Kill(transform);
    }
}