using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>Public university news for the dashboard, independent of the legacy canvas.</summary>
public sealed class CampusNewsFeed : MonoBehaviour
{
    private static readonly string[] ColumnIds = { "9", "8092", "8096" };
    private const float RefreshInterval = 600f;
    private bool refreshing;
    private bool started;

    public OfficialCampusNewsSync.Item[][] Columns { get; private set; } = new OfficialCampusNewsSync.Item[][]
    {
        Array.Empty<OfficialCampusNewsSync.Item>(),
        Array.Empty<OfficialCampusNewsSync.Item>(),
        Array.Empty<OfficialCampusNewsSync.Item>()
    };

    public string Status { get; private set; } = "等待同步南通大学新闻网";
    public string UpdatedAt { get; private set; } = "尚未同步";
    public string[] ColumnUpdatedAt { get; } = new[] { "尚未同步", "尚未同步", "尚未同步" };
    public string[] ColumnStatus { get; } = new[] { "等待同步", "等待同步", "等待同步" };
    public bool IsRefreshing => refreshing;
    public event Action Changed;

    private void Start()
    {
        started = true;
        StartCoroutine(RefreshLoop());
    }

    private void OnEnable()
    {
        if (started) StartCoroutine(RefreshLoop());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        refreshing = false;
    }

    private IEnumerator RefreshLoop()
    {
        while (true)
        {
            RefreshNow();
            yield return new WaitForSecondsRealtime(RefreshInterval);
        }
    }

    public void RefreshNow()
    {
        if (refreshing || !isActiveAndEnabled) return;
        StartCoroutine(FetchColumns());
    }

    private IEnumerator FetchColumns()
    {
        refreshing = true;
        Status = "正在同步南通大学新闻网…";
        Changed?.Invoke();
        int successes = 0;

        for (int i = 0; i < ColumnIds.Length; i++)
        {
            string url = "https://news.ntu.edu.cn/" + ColumnIds[i] + "/list.htm";
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = 15;
                yield return request.SendWebRequest();

                OfficialCampusNewsSync.Item[] items = null;
                if (request.result == UnityWebRequest.Result.Success)
                {
                    byte[] bytes = request.downloadHandler.data;
                    try
                    {
                        items = OfficialCampusNewsSync.ParseList(bytes == null
                            ? string.Empty : System.Text.Encoding.UTF8.GetString(bytes));
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("CampusNewsFeed: 新闻格式读取失败：" + ex.Message);
                    }
                }

                if (items != null && items.Length > 0)
                {
                    foreach (var item in items)
                    {
                        if (item == null) continue;
                        item.title = PublicWording(item.title);
                        item.summary = PublicWording(item.summary);
                    }
                    Columns[i] = items;
                    ColumnUpdatedAt[i] = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    UpdatedAt = ColumnUpdatedAt[i];
                    ColumnStatus[i] = "官网已同步";
                    successes++;
                    Debug.Log("CampusNewsFeed: 官网栏目 " + ColumnIds[i] + " 已同步 " + items.Length + " 条。");
                }
                else
                {
                    ColumnStatus[i] = Columns[i].Length > 0
                        ? "同步失败 · 保留上次内容" : "官网暂不可用 · 暂无新闻";
                    Debug.LogWarning("CampusNewsFeed: 栏目 " + ColumnIds[i] + " 未更新；"
                        + (request.result == UnityWebRequest.Result.Success ? "网页格式已变化或无可识别内容。" : request.error));
                }
                Changed?.Invoke();
            }
        }

        refreshing = false;
        if (successes == ColumnIds.Length)
            Status = "三个栏目已同步 · 每 10 分钟更新";
        else if (successes > 0)
            Status = successes + "/3 栏已更新 · 部分栏目暂不可用";
        else
            Status = "官网同步失败 · " + (HasContent() ? "保留上次内容" : "可稍后重试");
        Changed?.Invoke();
    }

    // Official stories are written from the university's own viewpoint ("我校", "我省").
    // The dashboard is read by visitors as well, so the referents are named explicitly.
    private static readonly string[][] PublicTerms =
    {
        new[] { "我校", "南通大学" }, new[] { "我省", "江苏省" }, new[] { "我市", "南通市" }, new[] { "我国", "中国" }
    };

    private static string PublicWording(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        foreach (var pair in PublicTerms) text = text.Replace(pair[0], pair[1]);
        return text;
    }

    private bool HasContent()
    {
        foreach (var column in Columns)
            if (column != null && column.Length > 0) return true;
        return false;
    }
}
