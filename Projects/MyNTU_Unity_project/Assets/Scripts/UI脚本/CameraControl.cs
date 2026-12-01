using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using DG.Tweening; // 添加 DOTween 命名空间以支持动画效果
using UnityEngine.UI; // 添加 UI 命名空间以支持 Button 组件

public class CameraControl : MonoBehaviour
{
    [Header("核心组件")]
    [Tooltip("需要控制的OrbitCamera脚本")]
    public OrbitCamera controlScript;

    [Header("UI组件")]
    [Tooltip("封面Panel，进入系统后会自动禁用")]
    public GameObject coverPanel;

    void Start()
    {
        if (controlScript == null)
        {
            // 尝试自动获取同游戏对象上的OrbitCamera脚本
            controlScript = GetComponent<OrbitCamera>();
            if (controlScript == null)
            {
                Debug.LogError("❌ OrbitCamera 控制脚本 (controlScript) 未分配，也未能自动获取！", this);
                // return; // 暂时不返回，继续执行下面的诊断
            }
        }

        // --- 强制诊断与自动修复 ---
        // 1. 检查并尝试自动查找 coverPanel
        if (coverPanel == null)
        {
            Debug.LogWarning("🤔 CameraControl 上的 coverPanel 字段未分配，正在尝试通过名称 'CoverPanel' 自动查找...");
            GameObject foundCover = GameObject.Find("CoverPanel");
            if (foundCover != null)
            {
                coverPanel = foundCover;
                Debug.Log("✅ 成功通过名称自动找到并分配了 CoverPanel！");
            }
            else
            {
                Debug.LogError("❌ 自动查找 CoverPanel 失败！请确认场景中存在名为 'CoverPanel' 的对象，并将其分配给 CameraControl。");
                return; // 找不到封面，后续操作无法进行
            }
        }

        // 2. 自动为“进入系统”按钮绑定事件
        Button enterButton = coverPanel.GetComponentInChildren<Button>(true); // true 表示包含非激活的子对象
        if (enterButton != null)
        {
            // 为避免在编辑器和代码中重复添加监听，先移除旧的，再添加新的
            enterButton.onClick.RemoveAllListeners();
            enterButton.onClick.AddListener(EnterSystem);
            Debug.Log($"✅ 已通过代码为按钮 '{enterButton.name}' 自动绑定 EnterSystem 事件。");
        }
        else
        {
            Debug.LogError($"❌ 在 '{coverPanel.name}' 中未能找到任何按钮来绑定 EnterSystem 事件！请检查按钮是否存在。");
        }
    }

    /// <summary>
    /// 进入系统，禁用封面并执行其他初始化操作
    /// </summary>
    public void EnterSystem()
    {
        Debug.Log("🚀 EnterSystem 方法被成功调用！"); // 关键诊断信息

        // 确保主UI控制器是激活的
        UIControl uiControl = FindObjectOfType<UIControl>(true); // true 表示包含非激活的GameObject
        if (uiControl != null)
        {
            if (!uiControl.gameObject.activeSelf)
            {
                uiControl.gameObject.SetActive(true);
                Debug.Log("✅ 主 UIControl 已被激活。");
            }
        }
        else
        {
            Debug.LogError("❌ 场景中未找到 UIControl 脚本实例！");
        }

        if (coverPanel != null)
        {
            // 优先使用CanvasGroup实现平滑淡出
            CanvasGroup canvasGroup = coverPanel.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                // 如果没有CanvasGroup，自动添加一个
                canvasGroup = coverPanel.AddComponent<CanvasGroup>();
                Debug.LogWarning("⚠️ CoverPanel 上未找到 CanvasGroup，已自动添加。");
            }

            // 执行淡出动画，并在完成后禁用GameObject
            canvasGroup.DOFade(0, 0.5f).OnComplete(() => {
                coverPanel.SetActive(false);
                Debug.Log("✅ CoverPanel 已通过淡出效果禁用。");
            });
        }
        else
        {
            Debug.LogWarning("⚠️ CoverPanel 未在 CameraControl 中分配，无法自动禁用。");
        }

    // 注意：进入系统后不修改相机 Transform，保持场景摆放；
    // 只有点击底部功能按钮时才触发视角切换。
    }

    /// <summary>
    /// 将摄像机恢复到初始默认视角
    /// </summary>
    public void ResetToDefaultView()
    {
        if (controlScript != null)
        {
            // 返回到开局时（场景摆放）的默认视角
            controlScript.MoveToDefaultView();
            Debug.Log("🎥 摄像机已恢复到默认视角。");
        }
    }

    /// <summary>
    /// 随机切换摄像机视角
    /// </summary>
    public void RandomizeCameraView()
    {
        if (controlScript != null)
        {
            controlScript.RandomizeView();
            Debug.Log("🎲 摄像机已切换到随机视角。");
        }
    }
}