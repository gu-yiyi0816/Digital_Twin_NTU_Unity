using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

// The university publishes these three columns as UTF-8 HTML lists. Keep the
// scene's serialized items as the offline fallback if a request or parse fails.
public static class OfficialCampusNewsSync
{
    private const string Host = "news.ntu.edu.cn";
    private const float RefreshSeconds = 600f;
    private const int RequestTimeoutSeconds = 15;
    private static readonly Uri BaseUri = new Uri("https://news.ntu.edu.cn/");
    private static readonly Regex ListItem = new Regex(
        "<li\\s+class=['\"]news\\s+n\\d+\\s+clearfix['\"][^>]*>(.*?)</li>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);

    public sealed class Item
    {
        public string title;
        public string date;
        public string summary;
        public string link;
        public string imageUrl;
    }

    public static IEnumerator RefreshLoop(
        NtuNewsPanelController news,
        CampusHighlightsPanelController highlights,
        MediaWatchPanelController media)
    {
        while (true)
        {
            if (news != null)
                yield return Fetch("9", items => news.ApplyOfficialItems(items));
            if (highlights != null)
                yield return Fetch("8092", items => highlights.ApplyOfficialItems(items));
            if (media != null)
                yield return Fetch("8096", items => media.ApplyOfficialItems(items));

            yield return new WaitForSecondsRealtime(RefreshSeconds);
        }
    }

    private static IEnumerator Fetch(string column, Action<Item[]> onSuccess)
    {
        string url = BaseUri.AbsoluteUri + column + "/list.htm";
        using (var request = UnityWebRequest.Get(url))
        {
            request.timeout = RequestTimeoutSeconds;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"南通大学新闻网同步失败 ({column}): {request.error}；继续显示已有内容。");
                yield break;
            }

            byte[] bytes = request.downloadHandler.data;
            Item[] items = ParseList(bytes == null
                ? string.Empty : System.Text.Encoding.UTF8.GetString(bytes));
            if (items.Length == 0)
            {
                Debug.LogWarning($"南通大学新闻网栏目 {column} 未解析到新闻；继续显示已有内容。");
                yield break;
            }

            onSuccess(items);
            Debug.Log($"南通大学新闻网栏目 {column} 已同步 {items.Length} 条。");
        }
    }

    // Public so a saved official page can be checked without opening the Editor.
    public static Item[] ParseList(string html)
    {
        if (string.IsNullOrEmpty(html)) return Array.Empty<Item>();
        var result = new List<Item>(4);

        foreach (Match match in ListItem.Matches(html))
        {
            string block = match.Groups[1].Value;
            string titleBlock = InnerDiv(block, "news_title");
            string title = CleanText(titleBlock);
            string link = OfficialUrl(Attribute(titleBlock, "href"));
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(link)) continue;

            string imageBlock = InnerDiv(block, "news_imgs");
            result.Add(new Item
            {
                title = title,
                date = CleanText(InnerDiv(block, "dd2")),
                summary = Limit(CleanText(InnerDiv(block, "news_text")), 68),
                link = link,
                imageUrl = OfficialUrl(Attribute(imageBlock, "src"))
            });
            if (result.Count == 4) break;
        }

        return result.ToArray();
    }

    public static string OfficialUrl(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        Uri resolved;
        if (!Uri.TryCreate(BaseUri, WebUtility.HtmlDecode(raw.Trim()), out resolved)) return null;
        if (resolved.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(resolved.Host, Host, StringComparison.OrdinalIgnoreCase) ||
            !resolved.IsDefaultPort || !string.IsNullOrEmpty(resolved.UserInfo)) return null;
        return resolved.AbsoluteUri;
    }

    private static string InnerDiv(string html, string className)
    {
        string pattern = "<div\\s+class=['\"]" + Regex.Escape(className) +
                         "['\"][^>]*>(.*?)</div>";
        Match match = Regex.Match(html, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static string Attribute(string html, string name)
    {
        string pattern = "\\b" + Regex.Escape(name) + "\\s*=\\s*['\"]([^'\"]+)['\"]";
        Match match = Regex.Match(html, pattern, RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static string CleanText(string html)
    {
        string withoutTags = Regex.Replace(html ?? string.Empty, "<[^>]+>", " ");
        string decoded = WebUtility.HtmlDecode(withoutTags);
        return Regex.Replace(decoded, "\\s+", " ").Trim();
    }

    private static string Limit(string value, int maxLength)
    {
        if (value.Length <= maxLength) return value;
        return value.Substring(0, maxLength).TrimEnd() + "…";
    }
}
