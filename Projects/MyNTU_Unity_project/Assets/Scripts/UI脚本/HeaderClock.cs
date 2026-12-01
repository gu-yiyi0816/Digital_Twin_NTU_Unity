using System;
using TMPro;
using UnityEngine;

public class HeaderClock : MonoBehaviour
{
    [Tooltip("要显示时间的 TextMeshProUGUI 目标")]
    public TextMeshProUGUI target;

    [Tooltip("时间格式，例如 HH:mm  yyyy-MM-dd ddd")]
    public string timeFormat = "HH:mm  yyyy-MM-dd ddd";

    [Tooltip("是否使用本地时间（否则使用 UTC）")]
    public bool useLocalTime = true;

    [Tooltip("更新时间间隔（秒）")]
    public float updateInterval = 1f;

    private float _timer;

    void Reset()
    {
        target = GetComponent<TextMeshProUGUI>();
    }

    void OnEnable()
    {
        _timer = 0f;
        UpdateNow();
    }

    void Update()
    {
        _timer += Time.unscaledDeltaTime;
        if (_timer >= updateInterval)
        {
            _timer = 0f;
            UpdateNow();
        }
    }

    public void UpdateNow()
    {
        if (!target) return;
        DateTime now = useLocalTime ? DateTime.Now : DateTime.UtcNow;
        try
        {
            target.text = now.ToString(timeFormat);
        }
        catch
        {
            target.text = now.ToString("HH:mm  yyyy-MM-dd ddd");
        }
    }
}
