using TMPro;
using UnityEngine;

// Keeps the existing serialized component and enum values while retiring the
// old random fallback and expired QWeather endpoints.
public class HeaderWeather : MonoBehaviour
{
    public enum Mode { ManualText, Simulated, QWeather }
    public TextMeshProUGUI target;
    public string city = "南通";
    [Tooltip("旧 Simulated/QWeather 模式现在统一使用有来源的在线天气。")]
    public Mode mode = Mode.QWeather;
    [TextArea] public string manualText = "";
    [HideInInspector] public float updateInterval = 900f;
    [HideInInspector] public float retryIntervalOnError = 300f;
    [HideInInspector] public string qweatherApiKey = "";
    [HideInInspector] public WeatherSettings settings;
    [HideInInspector] public string qweatherLocationName = "南通";
    [HideInInspector] public bool cacheLocationId = true;
    [HideInInspector] public string[] conditions;
    [HideInInspector] public Vector2 tempRange;
    private CampusLiveData data;

    private void Reset() { target = GetComponent<TextMeshProUGUI>(); }
    private void OnEnable()
    {
        if (!target) target = GetComponent<TextMeshProUGUI>();
        data = CampusLiveData.Ensure();
        data.Changed += Render;
        Render();
    }
    private void OnDisable()
    {
        if (data != null) data.Changed -= Render;
    }
    public void UpdateNow(bool force = false)
    {
        if (data == null) data = CampusLiveData.Ensure();
        if (force) data.RefreshWeather();
        Render();
    }
    private void Render()
    {
        if (!target) return;
        if (mode == Mode.ManualText)
        {
            target.text = string.IsNullOrWhiteSpace(manualText) ? "天气未配置" : manualText.Trim() + "（手动）";
            return;
        }
        target.text = data == null ? "南通 · 天气暂不可用" :
            data.WeatherSummary + (data.WeatherAvailable ? " · 模型估算" : "");
    }
}