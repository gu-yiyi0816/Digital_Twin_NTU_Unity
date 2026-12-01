using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

public class UIControl : MonoBehaviour
{
    [Header("面板控制器")]
    public NtuNewsPanelController ntuNewsPanel;
    public CampusStoriesPanelController campusStoriesPanel;
    public MediaWatchPanelController mediaWatchPanel;
    public VideoNtuPanelController videoNtuPanel;
    public DataNtuPanelController dataNtuPanel;
    public CampusHighlightsPanelController campusHighlightsPanel;

    [Header("相机控制器")]
    public CameraControl cameraControl;

    [Header("主UI元素")]
    public RectTransform RectTrans_head_img;
    public RectTransform RectTrans_bottom_img;
    public RectTransform RectTrans_FucLeft1_img; // 左侧功能面板
    public RectTransform RectTrans_FucRight1_img; // 右侧功能面板
    public RectTransform RectTrans_Func_btn_Group;
    public UILightingEffects lightingEffects;
    public UIIdleCruiseManager idleCruise;

    [Header("功能按钮")]
    public Button NtuNews_btn;
    public Button CampusStories_btn;
    public Button MediaWatch_btn;
    public Button VideoNtu_btn;
    public Button DataNtu_btn;
    public Button CampusHighlights_btn;

    [Header("弹窗与关闭按钮")]
    public Image win_min;
    public Button closeButton;
    public Button centerAreaCloseButton;

    private MonoBehaviour activePanel;
    private Dictionary<MonoBehaviour, float> panelOpenTimes = new Dictionary<MonoBehaviour, float>();
    // 首次初始化时不复位相机，避免一进 Play 就触发相机轨道逻辑导致 Transform 变化
    private bool skipCameraResetOnInit = true;

    [Header("动画参数")]
    [SerializeField] private float panelAnimationDuration = 0.5f;
    [SerializeField] private float logoAnimationDelay = 0.2f;
    [SerializeField] private float buttonGroupDelay = 0.6f;
    [SerializeField] private int popupScaleSize = 6;

    void Start()
    {
        StartCoroutine(InitializeRoutine());
    }

    private IEnumerator InitializeRoutine()
    {
        // 等待一帧，以确保所有其他启动操作都已完成
        yield return null;

        EnsureCameraControl();
        EnsureIdleCruise();
        SetupLightingEffects(); // 新增：自动设置灯光效果的父级和布局
        InitializeUI();
        BindButtonEvents();
        StartCoroutine(OfficialCampusNewsSync.RefreshLoop(
            ntuNewsPanel, campusHighlightsPanel, mediaWatchPanel));
    }

    /// <summary>
    /// 自动设置 UILightingEffects 的父级和布局，确保其独立于面板显隐。
    /// </summary>
    private void SetupLightingEffects()
    {
        // 增强：如果 lightingEffects 未在 Inspector 中分配，则尝试自动查找
        if (lightingEffects == null)
        {
            Debug.LogWarning("🤔 UILightingEffects 未在 UIControl 中分配，正在尝试自动查找...");
            lightingEffects = FindObjectOfType<UILightingEffects>(true); // true: 包含非激活的对象

            if (lightingEffects != null)
            {
                Debug.Log("✅ 成功通过自动查找分配了 UILightingEffects！");
            }
            else
            {
                Debug.LogError("❌ 自动查找 UILightingEffects 失败！请确保场景中至少有一个激活或非激活的GameObject挂载了 UILightingEffects 脚本。");
                return; // 找不到核心组件，无法继续
            }
        }

        // 1. 在整个场景中查找主 Canvas，而不是依赖父级
        Canvas mainCanvas = FindObjectOfType<Canvas>();
        if (mainCanvas == null)
        {
            Debug.LogError("❌ 场景中未能找到任何 Canvas！无法为 UILightingEffects 设置正确的父级。");
            return;
        }
        Debug.Log($"✅ 成功在场景中找到了主 Canvas: '{mainCanvas.name}'");

        // 2. 查找或创建 EffectsRoot 容器
        Transform effectsRoot = mainCanvas.transform.Find("EffectsRoot");
        if (effectsRoot == null)
        {
            GameObject erGO = new GameObject("EffectsRoot");
            effectsRoot = erGO.transform;
            effectsRoot.SetParent(mainCanvas.transform, false);
            RectTransform erRect = erGO.AddComponent<RectTransform>();
            erRect.anchorMin = new Vector2(0, 0);
            erRect.anchorMax = new Vector2(1, 1);
            erRect.offsetMin = Vector2.zero;
            erRect.offsetMax = Vector2.zero;
            Debug.Log("已自动创建 EffectsRoot 容器。");
        }

        // 3. 将 lightingEffects 移至 EffectsRoot 下，并设置为 stretch-stretch
        lightingEffects.transform.SetParent(effectsRoot, false);
        RectTransform ltRect = lightingEffects.GetComponent<RectTransform>();
        if (ltRect == null)
        {
            // 柔性处理：静默为效果对象添加 RectTransform，以便在 Canvas 下正确布局
            ltRect = lightingEffects.gameObject.AddComponent<RectTransform>();
            Debug.Log($"UILightingEffects: 已为 '{lightingEffects.name}' 自动添加 RectTransform 以适配 UI 布局。");
        }
        
        ltRect.anchorMin = new Vector2(0, 0);
        ltRect.anchorMax = new Vector2(1, 1);
        ltRect.offsetMin = Vector2.zero;
        ltRect.offsetMax = Vector2.zero;

        Debug.Log("✅ UILightingEffects 已成功设置父级为 EffectsRoot 并拉伸填充。");
    }

    private void InitializeUI()
    {
        HideAllPanels();
        SetupLogoAndButtons();
        if (win_min != null)
        {
            win_min.transform.localScale = Vector3.zero;
        }
        ShowMainUI();
        Debug.Log("🎯 智慧校园UI系统初始化完成 - 所有面板已隐藏，等待激活");
        // 初始化完成后，后续的 HideAllPanels 将会恢复相机到默认视角
        skipCameraResetOnInit = false;
    }

    private void BindButtonEvents()
    {
        NtuNews_btn?.onClick.AddListener(() => { idleCruise?.NotifyInteraction(); HandlePanelClick(ntuNewsPanel, NtuNews_btn, 
            () => {
                lightingEffects?.UpdateThemeColor(new Color(0.2f, 0.7f, 0.3f), new Color(1f, 0.6f, 0.1f));
                lightingEffects?.ActivatePanelMode();
                cameraControl?.RandomizeCameraView();
            }, "通大要闻"); });
        CampusStories_btn?.onClick.AddListener(() => { idleCruise?.NotifyInteraction(); HandlePanelClick(campusStoriesPanel, CampusStories_btn, 
            () => {
                lightingEffects?.ActivatePanelMode();
                lightingEffects?.CreateDataTransferEffect(new Vector3(-200, 0, 0), Vector3.zero, () => lightingEffects.CreateDataTransferEffect(Vector3.zero, new Vector3(200, 0, 0)));
                cameraControl?.RandomizeCameraView();
            }, "通大故事"); });
        MediaWatch_btn?.onClick.AddListener(() => { idleCruise?.NotifyInteraction(); HandlePanelClick(mediaWatchPanel, MediaWatch_btn, 
            () => {
                lightingEffects?.UpdateThemeColor(new Color(0.2f, 0.4f, 0.8f), new Color(0.1f, 0.8f, 0.9f));
                lightingEffects?.ActivatePanelMode();
                cameraControl?.RandomizeCameraView();
            }, "媒体看通大"); });
        VideoNtu_btn?.onClick.AddListener(() => { idleCruise?.NotifyInteraction(); HandlePanelClick(videoNtuPanel, VideoNtu_btn, 
            () => {
                lightingEffects?.UpdateThemeColor(new Color(0.7f, 0.1f, 0.1f), new Color(0.9f, 0.7f, 0.2f));
                lightingEffects?.ActivatePanelMode();
                cameraControl?.RandomizeCameraView();
            }, "影像通大"); });
        DataNtu_btn?.onClick.AddListener(() => { idleCruise?.NotifyInteraction(); HandlePanelClick(dataNtuPanel, DataNtu_btn, 
            () => {
                lightingEffects?.UpdateThemeColor(new Color(0.7f, 0.1f, 0.1f), new Color(0.9f, 0.7f, 0.2f));
                lightingEffects?.ActivatePanelMode();
                cameraControl?.RandomizeCameraView();
            }, "数据通大"); });
        CampusHighlights_btn?.onClick.AddListener(() => { idleCruise?.NotifyInteraction(); HandlePanelClick(campusHighlightsPanel, CampusHighlights_btn, 
            () => {
                lightingEffects?.UpdateThemeColor(new Color(0.7f, 0.1f, 0.1f), new Color(0.9f, 0.7f, 0.2f));
                lightingEffects?.ActivatePanelMode();
                cameraControl?.RandomizeCameraView();
            }, "校园看点"); });
        
        closeButton?.onClick.AddListener(OnCloseButtonClick);
        centerAreaCloseButton?.onClick.AddListener(OnCenterAreaCloseClick);
    }

    private void ShowMainUI()
    {
        if (RectTrans_head_img != null) RectTrans_head_img.gameObject.SetActive(true);
        if (RectTrans_bottom_img != null) RectTrans_bottom_img.gameObject.SetActive(true);
        if (RectTrans_Func_btn_Group != null) RectTrans_Func_btn_Group.gameObject.SetActive(true);
    }

    private void HideAllPanels()
    {
        ntuNewsPanel?.HidePanel();
        campusStoriesPanel?.HidePanel();
        mediaWatchPanel?.HidePanel();
        videoNtuPanel?.HidePanel();
        dataNtuPanel?.HidePanel();
        campusHighlightsPanel?.HidePanel();
        
    // 面板全部关闭：进入灯光系统空闲模式（根据可见性模式调整可见度）
    lightingEffects?.EnterIdleMode();
        ResetAllButtonStates();
        activePanel = null;
        panelOpenTimes.Clear();

        // 新增：当所有面板关闭时，重置摄像机视角
        if (!skipCameraResetOnInit)
        {
            cameraControl?.ResetToDefaultView();
        }
    }

    private void ResetAllButtonStates()
    {
        Color defaultColor = new Color(0.2f, 0.3f, 0.5f, 0.9f);
        if (NtuNews_btn != null) NtuNews_btn.GetComponent<Image>().color = defaultColor;
        if (CampusStories_btn != null) CampusStories_btn.GetComponent<Image>().color = defaultColor;
        if (MediaWatch_btn != null) MediaWatch_btn.GetComponent<Image>().color = defaultColor;
        if (VideoNtu_btn != null) VideoNtu_btn.GetComponent<Image>().color = defaultColor;
        if (DataNtu_btn != null) DataNtu_btn.GetComponent<Image>().color = defaultColor;
        if (CampusHighlights_btn != null) CampusHighlights_btn.GetComponent<Image>().color = defaultColor;
    }

    private void SetActiveButtonHighlight(Button activeButton)
    {
        if (activeButton != null)
        {
            activeButton.GetComponent<Image>().color = new Color(0.1f, 0.6f, 0.8f, 1f);
        }
    }

    private void HandlePanelClick(MonoBehaviour panelController, Button clickedButton, System.Action effectAction, string logMessage)
    {
        if (panelController == null)
        {
            Debug.LogError($"{logMessage} 面板控制器未分配!");
            return;
        }

        var panelType = panelController.GetType();
        var showPanelMethod = panelType.GetMethod("ShowPanel");
        var hidePanelMethod = panelType.GetMethod("HidePanel");
        var isVisibleProperty = panelType.GetProperty("IsPanelVisible");

        if (showPanelMethod == null || hidePanelMethod == null || isVisibleProperty == null)
        {
            Debug.LogError($"面板 {panelController.name} 缺少 ShowPanel, HidePanel, 或 IsPanelVisible 成员。");
            return;
        }

        bool isPanelVisible = (bool)isVisibleProperty.GetValue(panelController);
        float currentTime = Time.time;
        bool isTimerExpired = !panelOpenTimes.ContainsKey(panelController) || currentTime - panelOpenTimes[panelController] > 60f;

        // Case 1: 点击的是当前已打开的面板
        if (activePanel == panelController && isPanelVisible)
        {
            // Subcase 1.1: 计时器未到期 -> 关闭面板
            if (!isTimerExpired)
            {
                hidePanelMethod.Invoke(panelController, null);
                activePanel = null;
                ResetAllButtonStates();
                lightingEffects?.EnterIdleMode();
                panelOpenTimes.Remove(panelController);
                // 关闭当前面板时，恢复相机到默认（场景）视角
                cameraControl?.ResetToDefaultView();
                Debug.Log($"📖 {logMessage} 功能已关闭");
            }
            // Subcase 1.2: 计时器已到期 -> 刷新面板 (先关后开)
            else
            {
                hidePanelMethod.Invoke(panelController, null);
                // 等待隐藏动画完成后再显示
                DOVirtual.DelayedCall(0.6f, () => {
                    showPanelMethod.Invoke(panelController, null);
                    panelOpenTimes[panelController] = Time.time; // 重置计时器
                    Debug.Log($"🔄 {logMessage} 面板已刷新, 60秒计时重置");
                });
            }
        }
        // Case 2: 点击的是新面板, 或当前没有面板打开
        else
        {
            HideAllPanels();
            activePanel = panelController;
            SetActiveButtonHighlight(clickedButton);
            showPanelMethod.Invoke(panelController, null);
            effectAction?.Invoke();
            panelOpenTimes[panelController] = currentTime; // 记录或更新打开时间
            Debug.Log($"🚀 {logMessage} 功能已激活, 60秒计时开始");
        }
    }

    private void SetupLogoAndButtons()
    {
        if (RectTrans_head_img != null)
        {
            RectTrans_head_img.anchoredPosition = new Vector2(RectTrans_head_img.anchoredPosition.x, 200);
            RectTrans_head_img.DOAnchorPosY(0, panelAnimationDuration).SetDelay(logoAnimationDelay);
        }
        if (RectTrans_bottom_img != null)
        {
            RectTrans_bottom_img.anchoredPosition = new Vector2(RectTrans_bottom_img.anchoredPosition.x, -200);
            RectTrans_bottom_img.DOAnchorPosY(0, panelAnimationDuration).SetDelay(logoAnimationDelay);
        }
        if (RectTrans_Func_btn_Group != null)
        {
            RectTrans_Func_btn_Group.anchoredPosition = new Vector2(RectTrans_Func_btn_Group.anchoredPosition.x, -200);
            RectTrans_Func_btn_Group.DOAnchorPosY(0, panelAnimationDuration).SetDelay(buttonGroupDelay);
        }
    }

    public void WinMin_Show(bool show, bool useAnimation = false)
    {
        if (win_min == null) return;
        float targetScale = show ? popupScaleSize : 0;
        float duration = show ? panelAnimationDuration : 0.2f;
        if (useAnimation)
        {
            win_min.transform.DOScale(targetScale, duration).SetTarget(this);
        }
        else
        {
            win_min.transform.localScale = Vector3.one * targetScale;
        }
    }

    public void OnCloseButtonClick()
    {
        idleCruise?.NotifyInteraction();
        WinMin_Show(false);
    }

    public void OnCenterAreaCloseClick()
    {
        idleCruise?.NotifyInteraction();
        HideAllPanels();
    }

    private void CleanupAnimations()
    {
        DOTween.Kill(gameObject);
    }

    void OnDisable() => CleanupAnimations();
    void OnDestroy() => CleanupAnimations();

    // 尝试自动绑定 CameraControl，避免未在 Inspector 手动赋值导致按钮无效
    private void EnsureCameraControl()
    {
        if (cameraControl == null)
        {
            cameraControl = FindObjectOfType<CameraControl>(true);
            if (cameraControl != null)
            {
                Debug.Log("UIControl: 已自动绑定 CameraControl。");
            }
            else
            {
                Debug.LogError("UIControl: 未找到 CameraControl，请确认已将其挂到场景主相机上。");
            }
        }
    }

    // 自动绑定/创建 Idle 巡航管理器（若已有则仅缓存引用）
    private void EnsureIdleCruise()
    {
        if (idleCruise == null)
        {
            idleCruise = FindObjectOfType<UIIdleCruiseManager>(true);
            if (idleCruise == null)
            {
                // 尝试挂在当前对象上
                idleCruise = gameObject.AddComponent<UIIdleCruiseManager>();
                Debug.Log("UIControl: 已自动创建并挂载 UIIdleCruiseManager。");
            }
            else
            {
                Debug.Log("UIControl: 已自动绑定 UIIdleCruiseManager。");
            }
        }
    }
}
