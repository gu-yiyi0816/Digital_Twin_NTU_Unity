using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;

/// <summary>
/// 数据通大圆圈组件
/// 用于创建数据展示的圆形UI元素
/// </summary>
[RequireComponent(typeof(Image))]
public class DataCircleComponent : MonoBehaviour
{
    [Header("圆圈组件")]
    public Text valueText;          // 数值文本
    public Text labelText;          // 标签文本
    public Text iconText;           // 图标文本
    public Image backgroundImage;   // 背景图片
    public Image borderImage;       // 边框图片
    
    [Header("动画配置")]
    public float hoverScale = 1.1f;
    public float animationDuration = 0.3f;
    
    private Vector3 originalScale;
    private bool isHovered = false;

    void Start()
    {
        originalScale = transform.localScale;
        SetupInteraction();
    }

    /// <summary>
    /// 设置交互效果
    /// </summary>
    void SetupInteraction()
    {
        // 添加悬停效果
        var eventTrigger = gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        
        // 鼠标进入
        var pointerEnter = new UnityEngine.EventSystems.EventTrigger.Entry();
        pointerEnter.eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter;
        pointerEnter.callback.AddListener((data) => OnPointerEnter());
        eventTrigger.triggers.Add(pointerEnter);
        
        // 鼠标离开
        var pointerExit = new UnityEngine.EventSystems.EventTrigger.Entry();
        pointerExit.eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit;
        pointerExit.callback.AddListener((data) => OnPointerExit());
        eventTrigger.triggers.Add(pointerExit);
        
        // 点击效果
        var pointerClick = new UnityEngine.EventSystems.EventTrigger.Entry();
        pointerClick.eventID = UnityEngine.EventSystems.EventTriggerType.PointerClick;
        pointerClick.callback.AddListener((data) => OnPointerClick());
        eventTrigger.triggers.Add(pointerClick);
    }

    /// <summary>
    /// 鼠标进入效果
    /// </summary>
    void OnPointerEnter()
    {
        if (!isHovered)
        {
            isHovered = true;
            transform.DOScale(originalScale * hoverScale, animationDuration)
                .SetEase(Ease.OutBack);
                
            // 增加发光效果
            if (borderImage != null)
            {
                borderImage.DOFade(1f, animationDuration);
            }
        }
    }

    /// <summary>
    /// 鼠标离开效果
    /// </summary>
    void OnPointerExit()
    {
        if (isHovered)
        {
            isHovered = false;
            transform.DOScale(originalScale, animationDuration)
                .SetEase(Ease.OutBack);
                
            // 减弱发光效果
            if (borderImage != null)
            {
                borderImage.DOFade(0.3f, animationDuration);
            }
        }
    }

    /// <summary>
    /// 点击效果
    /// </summary>
    void OnPointerClick()
    {
        // 点击脉冲效果
        transform.DOPunchScale(Vector3.one * 0.15f, 0.5f, 5, 0.3f);
        
        // 显示详细信息
        ShowDetailedInfo();
    }

    /// <summary>
    /// 设置数据内容
    /// </summary>
    public void SetData(float value, string label, string subtitle, string icon, Color color)
    {
        // 设置数值
        if (valueText != null)
        {
            valueText.text = FormatValue(value);
            valueText.color = Color.white;
        }
        
        // 设置标签
        if (labelText != null)
        {
            labelText.text = label;
            if (!string.IsNullOrEmpty(subtitle))
            {
                labelText.text += $"\n<size=10><color=#CCCCCC>{subtitle}</color></size>";
            }
            labelText.color = Color.white;
        }
        
        // 设置图标
        if (iconText != null)
        {
            iconText.text = icon;
            iconText.color = Color.white;
        }
        
        // 设置背景颜色
        if (backgroundImage != null)
        {
            backgroundImage.color = new Color(color.r, color.g, color.b, 0.8f);
        }
        
        // 设置边框颜色
        if (borderImage != null)
        {
            borderImage.color = color;
            borderImage.color = new Color(color.r, color.g, color.b, 0.3f);
        }
    }

    /// <summary>
    /// 数值动画
    /// </summary>
    public void AnimateValue(float fromValue, float toValue, float duration)
    {
        if (valueText == null) return;
        
        DOTween.To(() => fromValue, x => {
            valueText.text = FormatValue(x);
        }, toValue, duration)
        .SetEase(Ease.OutCubic)
        .OnComplete(() => {
            // 完成时的强调效果
            valueText.transform.DOPunchScale(Vector3.one * 0.2f, 0.5f, 5, 0.3f);
        });
    }

    /// <summary>
    /// 格式化数值显示
    /// </summary>
    string FormatValue(float value)
    {
        if (value >= 10000)
            return $"{value / 10000:F1}万";
        else if (value >= 1000)
            return $"{value:F0}";
        else
            return $"{value:F0}";
    }

    /// <summary>
    /// 显示详细信息
    /// </summary>
    void ShowDetailedInfo()
    {
        // 可以在这里实现弹出详细信息窗口
        string info = "";
        if (labelText != null) info += labelText.text.Replace("\n", " ");
        if (valueText != null) info += $": {valueText.text}";
        
        Debug.Log($"数据详情: {info}");
        
        // 这里可以触发更详细的数据展示
        // 比如显示该数据的历史变化、对比分析等
    }

    /// <summary>
    /// 播放入场动画
    /// </summary>
    public void PlayEntranceAnimation(float delay = 0f)
    {
        transform.localScale = Vector3.zero;
        
        transform.DOScale(originalScale, 0.8f)
            .SetDelay(delay)
            .SetEase(Ease.OutBack);
            
        // 旋转效果
        transform.DORotate(new Vector3(0, 0, 360), 1f, RotateMode.FastBeyond360)
            .SetDelay(delay)
            .SetEase(Ease.OutCubic);
    }

    /// <summary>
    /// 播放退场动画
    /// </summary>
    public void PlayExitAnimation(float delay = 0f, System.Action onComplete = null)
    {
        transform.DOScale(Vector3.zero, 0.5f)
            .SetDelay(delay)
            .SetEase(Ease.InBack)
            .OnComplete(() => {
                onComplete?.Invoke();
                Destroy(gameObject);
            });
    }

    /// <summary>
    /// 设置呼吸动画
    /// </summary>
    public void SetBreathingAnimation(bool enable)
    {
        if (enable)
        {
            transform.DOScale(originalScale * 1.05f, 2f)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine);
        }
        else
        {
            transform.DOKill();
            transform.localScale = originalScale;
        }
    }

    /// <summary>
    /// 添加脉冲效果
    /// </summary>
    public void PulseEffect()
    {
        transform.DOPunchScale(Vector3.one * 0.2f, 1f, 5, 0.5f);
        
        if (backgroundImage != null)
        {
            Color originalColor = backgroundImage.color;
            backgroundImage.DOColor(Color.white, 0.2f)
                .SetLoops(2, LoopType.Yoyo)
                .OnComplete(() => backgroundImage.color = originalColor);
        }
    }

    /// <summary>
    /// 当组件被禁用时停止所有动画
    /// </summary>
    void OnDisable()
    {
        CleanupAnimations();
    }

    void OnDestroy()
    {
        CleanupAnimations();
    }

    /// <summary>
    /// 清理所有DOTween动画
    /// </summary>
    private void CleanupAnimations()
    {
        // 停止所有相关的动画
        DOTween.Kill(this);
        DOTween.Kill(gameObject);
        DOTween.Kill(transform);
        
        // 清理UI组件的动画
        if (backgroundImage != null)
            DOTween.Kill(backgroundImage);
        if (borderImage != null)
            DOTween.Kill(borderImage);
        if (valueText != null)
            DOTween.Kill(valueText);
        if (labelText != null)
            DOTween.Kill(labelText);
        if (iconText != null)
            DOTween.Kill(iconText);
    }
}