using System;
using System.Collections;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>Public campus facts and regional weather, with explicit sources and freshness.</summary>
public sealed class CampusLiveData : MonoBehaviour
{
    [Serializable]
    public sealed class CampusStat
    {
        public string Key, Label, Value, Unit, Detail;
        public CampusStat(string key, string label, string value, string unit, string detail)
        { Key = key; Label = label; Value = value; Unit = unit; Detail = detail; }
    }

    public const string StatsSourceUrl = "https://www.ntu.edu.cn/xxjj/";
    public const string WeatherSourceUrl = "https://open-meteo.com/";
    private const string WeatherEndpoint = "https://api.open-meteo.com/v1/forecast?latitude=31.98&longitude=120.89&current=temperature_2m,relative_humidity_2m,weather_code,wind_speed_10m&timezone=Asia%2FShanghai&forecast_days=1";
    public static CampusLiveData Instance { get; private set; }
    public CampusStat[] Stats { get; private set; }
    public string StatsSourceDate { get; private set; } = "2026年10月";
    public string StatsStatus { get; private set; } = "已核实官网快照 · 正在更新";
    public string StatsFetchedAt { get; private set; } = "";
    public string WeatherSummary { get; private set; } = "南通 · 正在获取天气";
    public string WeatherDetail { get; private set; } = "Open-Meteo · 南通地区模型估算";
    public string WeatherStatus { get; private set; } = "正在连接";
    public string WeatherUpdatedAt { get; private set; } = "";
    public bool WeatherAvailable { get; private set; }
    public event Action Changed;

    private bool fetchingStats, fetchingWeather;
    private float nextStats, nextWeather, freshnessCheck;
    private DateTime weatherTime;
    private bool statsOnline;

    public static CampusLiveData Ensure()
    {
        if (Instance != null) return Instance;
        var existing = FindObjectOfType<CampusLiveData>();
        return existing != null ? existing : new GameObject("CampusLiveData").AddComponent<CampusLiveData>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Stats = VerifiedSnapshot();
    }

    private void Start() { RefreshNow(); }
    private void OnDestroy() { if (Instance == this) Instance = null; }
    private void Update()
    {
        float now = Time.realtimeSinceStartup;
        if (now >= nextStats && !fetchingStats) StartCoroutine(FetchStats());
        if (now >= nextWeather && !fetchingWeather) StartCoroutine(FetchWeather());
        if (now >= freshnessCheck)
        {
            freshnessCheck = now + 30f;
            if (WeatherAvailable && (ChinaNow() - weatherTime).TotalHours > 2)
                WeatherFailed("上次天气已过期");
        }
    }

    public void RefreshNow()
    {
        if (!fetchingStats) StartCoroutine(FetchStats());
        RefreshWeather();
    }
    public void RefreshWeather()
    {
        if (!fetchingWeather) StartCoroutine(FetchWeather());
    }

    private IEnumerator FetchStats()
    {
        fetchingStats = true;
        nextStats = Time.realtimeSinceStartup + 21600f;
        using (var request = UnityWebRequest.Get(StatsSourceUrl))
        {
            request.timeout = 15;
            yield return request.SendWebRequest();
            CampusStat[] parsed = null;
            string date = null;
            bool ok = request.result == UnityWebRequest.Result.Success &&
                TryParseStats(Encoding.UTF8.GetString(request.downloadHandler.data), out parsed, out date);
            if (ok)
            {
                Stats = parsed;
                StatsSourceDate = date;
                StatsFetchedAt = ChinaNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                StatsStatus = "官网已同步 · 数据截至 " + date;
                statsOnline = true;
                Debug.Log("智慧校园：学校简介已同步，数据截至 " + date + "，共 " + parsed.Length + " 项。");
            }
            else
            {
                StatsStatus = (statsOnline ? "保留最近官网数据" : "已核实官网快照") + " · 暂时无法更新";
                nextStats = Time.realtimeSinceStartup + 600f;
                Debug.LogWarning("智慧校园：学校简介暂时无法更新，保留带日期的官网数据。");
            }
        }
        fetchingStats = false;
        Changed?.Invoke();
    }

    public static bool TryParseStats(string html, out CampusStat[] stats, out string sourceDate)
    {
        stats = null; sourceDate = null;
        if (string.IsNullOrWhiteSpace(html)) return false;
        string text = Regex.Replace(html, "<(script|style)\\b[^>]*>.*?</\\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]+>", ""));
        text = Regex.Replace(text, "\\s+", "");
        Match date = Regex.Match(text, "数据截至(20\\d{2})年(\\d{1,2})月");
        if (!date.Success) return false;
        string[] patterns = {
            "全日制在校本科生([\\d,]+)余人", "全日制在校研究生([\\d,]+)余人",
            "学校设有(\\d+)个学院", "校区(\\d+)个校区", "等(\\d+)个学科进入ESI",
            "学校现有教职工([\\d,]+)人", "学校现有(\\d+)个本科招生专业",
            "留学生([\\d,]+)余人", "馆藏纸本文献总量约([\\d.]+)万册"
        };
        string[] values = new string[patterns.Length];
        for (int i = 0; i < patterns.Length; i++)
        {
            Match match = Regex.Match(text, patterns[i]);
            double number;
            if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Number,
                CultureInfo.InvariantCulture, out number) || number <= 0) return false;
            values[i] = i == 8 ? number.ToString("0.#", CultureInfo.InvariantCulture) : number.ToString("N0", CultureInfo.InvariantCulture);
        }
        stats = MakeStats(values);
        sourceDate = date.Groups[1].Value + "年" + date.Groups[2].Value + "月";
        return true;
    }

    private static CampusStat[] VerifiedSnapshot()
    {
        // Verified against the university's dated school profile on 2026-11-05.
        return MakeStats(new[] { "50,000", "6,800", "27", "3", "14", "3,376", "82", "1,000", "309" });
    }
    private static CampusStat[] MakeStats(string[] v)
    {
        return new[] {
            new CampusStat("undergraduates", "在校本科生", v[0] + "+", "人", "全日制，含杏林学院"),
            new CampusStat("graduates", "在校研究生", v[1] + "+", "人", "全日制研究生"),
            new CampusStat("colleges", "学院", v[2], "个", "另设独立学院及国际、继续教育学院"),
            new CampusStat("campuses", "校区", v[3], "个", "啬园 · 启秀 · 启东"),
            new CampusStat("esi", "ESI 前 1% 学科", v[4], "个", "全球学科排名前 1%"),
            new CampusStat("faculty", "教职工", v[5], "人", "含杏林大校编制"),
            new CampusStat("programs", "本科招生专业", v[6], "个", "学校简介公布的招生专业数"),
            new CampusStat("international", "留学生", v[7] + "+", "人", "学校公开统计口径"),
            new CampusStat("books", "纸本文献", "约" + v[8], "万册", "图书馆馆藏纸本文献")
        };
    }

    [Serializable] private sealed class WeatherResponse { public WeatherCurrent current; }
    [Serializable] private sealed class WeatherCurrent
    {
        public string time;
        public float temperature_2m, relative_humidity_2m, wind_speed_10m;
        public int weather_code;
    }

    private IEnumerator FetchWeather()
    {
        fetchingWeather = true;
        nextWeather = Time.realtimeSinceStartup + 900f;
        using (var request = UnityWebRequest.Get(WeatherEndpoint))
        {
            request.timeout = 15;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                WeatherFailed("天气服务暂不可用");
            }
            else
            {
                WeatherResponse response = null;
                string json = request.downloadHandler.text;
                try { response = JsonUtility.FromJson<WeatherResponse>(json); }
                catch (ArgumentException) { }
                DateTime time;
                var current = response?.current;
                bool valid = current != null &&
                    Regex.IsMatch(json, "\"temperature_2m\"\\s*:\\s*-?\\d") &&
                    Regex.IsMatch(json, "\"weather_code\"\\s*:\\s*\\d") &&
                    Regex.IsMatch(json, "\"relative_humidity_2m\"\\s*:\\s*\\d") &&
                    Regex.IsMatch(json, "\"wind_speed_10m\"\\s*:\\s*\\d") &&
                    DateTime.TryParseExact(current.time, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
                if (valid)
                {
                    time = DateTime.ParseExact(current.time, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
                    double age = (ChinaNow() - time).TotalMinutes;
                    if (age < -30 || age > 120 || float.IsNaN(current.temperature_2m) ||
                        current.temperature_2m < -70 || current.temperature_2m > 65 ||
                        current.relative_humidity_2m < 0 || current.relative_humidity_2m > 100 ||
                        current.wind_speed_10m < 0 || current.wind_speed_10m > 500)
                        WeatherFailed("天气数据已过期或不可用");
                    else
                    {
                        weatherTime = time;
                        WeatherAvailable = true;
                        WeatherUpdatedAt = time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                        WeatherSummary = "南通 · " + WeatherCode(current.weather_code) + " " + current.temperature_2m.ToString("0.#", CultureInfo.InvariantCulture) + "℃";
                        WeatherStatus = "Open-Meteo · 模型估算";
                        WeatherDetail = "湿度 " + current.relative_humidity_2m.ToString("0", CultureInfo.InvariantCulture) + "%  ·  风速 " +
                            current.wind_speed_10m.ToString("0.#", CultureInfo.InvariantCulture) + " km/h  ·  " + WeatherUpdatedAt + " (北京时间)";
                        Debug.Log("智慧校园：Open-Meteo 天气已更新 " + WeatherUpdatedAt + "，" + WeatherSummary);
                    }
                }
                else WeatherFailed("天气数据格式暂不可用");
            }
        }
        fetchingWeather = false;
        Changed?.Invoke();
    }

    private void WeatherFailed(string reason)
    {
        WeatherAvailable = false;
        WeatherSummary = "南通 · 天气暂不可用";
        WeatherStatus = reason;
        WeatherDetail = "Open-Meteo · 南通地区模型估算" +
            (string.IsNullOrEmpty(WeatherUpdatedAt) ? " · 等待更新" : " · 上次数据 " + WeatherUpdatedAt + " (北京时间)");
        nextWeather = Time.realtimeSinceStartup + 300f;
        Changed?.Invoke();
    }

    public static string WeatherCode(int code)
    {
        switch (code)
        {
            case 0: return "晴";
            case 1: return "大部晴朗";
            case 2: return "多云";
            case 3: return "阴";
            case 45: case 48: return "雾";
            case 51: case 53: case 55: return "毛毛雨";
            case 56: case 57: case 66: case 67: return "冻雨";
            case 61: return "小雨";
            case 63: return "中雨";
            case 65: return "大雨";
            case 71: case 73: case 75: case 77: return "雪";
            case 80: case 81: case 82: return "阵雨";
            case 85: case 86: return "阵雪";
            case 95: return "雷雨";
            case 96: case 99: return "雷雨伴冰雹";
            default: return "天气状况未知";
        }
    }
    private static DateTime ChinaNow() { return DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime; }
}
