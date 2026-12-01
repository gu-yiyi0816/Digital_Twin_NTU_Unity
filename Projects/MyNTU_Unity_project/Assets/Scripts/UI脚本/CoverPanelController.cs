using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using TMPro;

public class CoverPanelController : MonoBehaviour
{
    public CanvasGroup coverCanvasGroup;
    public TextMeshProUGUI titleText;
    public TextMeshProUGUI subtitleText;
    public Button enterButton;
    
    [Header("核心控制脚本")]
    [Tooltip("负责主流程和摄像机控制的脚本")]
    public CameraControl cameraControl;

    void Start()
    {
        // 初始化封面
        coverCanvasGroup.alpha = 0;
        titleText.transform.localScale = Vector3.zero;
        subtitleText.transform.localScale = Vector3.zero;
        enterButton.transform.localScale = Vector3.zero;

        // 确保鼠标可见并解锁
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // 添加入场动画
        ShowCoverAnimation();

        // 绑定进入按钮事件
        enterButton.onClick.AddListener(OnEnterButtonClick);
    }

    void Update()
    {
        // 持续确保鼠标解锁（防止其他脚本干扰）
        if (Cursor.lockState != CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.None;
            Debug.LogWarning("⚠️ 检测到鼠标被锁定，已自动解锁");
        }
        if (!Cursor.visible)
        {
            Cursor.visible = true;
            Debug.LogWarning("⚠️ 检测到鼠标不可见，已自动显示");
        }
    }

    private void ShowCoverAnimation()
    {
        // 序列动画
        Sequence sequence = DOTween.Sequence();
        sequence.Append(coverCanvasGroup.DOFade(1, 1.0f));
        sequence.Append(titleText.transform.DOScale(1, 0.45f).SetEase(Ease.OutBack));
        sequence.Append(subtitleText.transform.DOScale(1, 0.45f).SetEase(Ease.OutBack));
        sequence.AppendInterval(0.45f);
        sequence.Append(enterButton.transform.DOScale(1, 0.45f).SetEase(Ease.OutBounce));
    }

    private void OnEnterButtonClick()
    {
        Debug.Log("🎯 点击进入系统按钮");

        // 立刻禁用交互，防止在淡出动画期间遮挡下层UI
        if (coverCanvasGroup != null)
        {
            coverCanvasGroup.interactable = false;
            coverCanvasGroup.blocksRaycasts = false;
        }

        if (cameraControl != null)
        {
            // 调用CameraControl中的方法来处理进入系统的逻辑
            cameraControl.EnterSystem();
        }
        else
        {
            Debug.LogError("❌ CameraControl 脚本未在 CoverPanelController 中分配！", this);
        }
        
        // 按钮本身的交互可以禁用，防止重复点击
        enterButton.interactable = false;
    }
}
