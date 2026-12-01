using UnityEngine;
using System.Collections;
using DG.Tweening; // 添加 DOTween 命名空间

public class OrbitCamera : MonoBehaviour
{
    public Transform TargetLookAt; // 摄像机观察目标
    public float FovSmooth = 0.1f; // FoV 平滑过渡速度
    private Coroutine fovCoroutine;

    private float mouseX = 0f;
    private float mouseY = 0f;
    private float distance = 10f;

    // 用于存储初始状态的变量
    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private float initialFov;

    void Start()
    {
        if (TargetLookAt == null)
        {
            Debug.LogError("OrbitCamera: TargetLookAt 未设置！");
            enabled = false;
            return;
        }

        // 记录摄像机的初始状态
        initialPosition = transform.position;
        initialRotation = transform.rotation;
        if (Camera.main != null)
        {
            initialFov = Camera.main.fieldOfView;
        }

        // 初始化摄像机位置
        Vector3 direction = transform.position - TargetLookAt.position;
        distance = direction.magnitude;
        mouseX = transform.eulerAngles.y;
        mouseY = -transform.eulerAngles.x;
    }

    /// <summary>
    /// 将摄像机恢复到其在场景中设置的初始默认位置和旋转。
    /// </summary>
    public void MoveToDefaultView()
    {
        // 使用 DOTween 平滑地恢复位置和旋转
        transform.DOMove(initialPosition, 1f).SetEase(Ease.OutCubic);
        transform.DORotateQuaternion(initialRotation, 1f).SetEase(Ease.OutCubic);

        // 平滑地恢复初始 FoV
        if (Camera.main != null && fovCoroutine == null)
        {
            fovCoroutine = StartCoroutine(SmoothlyChangeFov(initialFov));
        }
        
        Debug.Log("🎥 摄像机已平滑恢复到默认视角。");
    }

    public void RandomizeView()
    {
        // 随机偏航角（绕Y轴）
        float randomYaw = Random.Range(0f, 360f);
        mouseX = randomYaw;

        // 保持当前俯仰角
        Quaternion rotation = Quaternion.Euler(-mouseY, mouseX, 0);
        Vector3 newPosition = TargetLookAt.position - (rotation * Vector3.forward * distance);

        transform.rotation = rotation;
        transform.position = newPosition;

        // 随机 FoV
        float randomFov = Random.Range(30f, 70f);
        if (fovCoroutine != null)
            StopCoroutine(fovCoroutine);
        fovCoroutine = StartCoroutine(SmoothlyChangeFov(randomFov));

        Debug.Log($"🎥 随机视角: Yaw={randomYaw:F1}°, FoV={randomFov:F1}°");
    }

    private IEnumerator SmoothlyChangeFov(float targetFov)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            Debug.LogError("未找到主摄像机(Camera.main)");
            yield break;
        }

        float currentFov = cam.fieldOfView;
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / FovSmooth;
            cam.fieldOfView = Mathf.Lerp(currentFov, targetFov, t);
            yield return null;
        }
        cam.fieldOfView = targetFov;
        fovCoroutine = null;
    }
}
