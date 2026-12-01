using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Shared detail treatment for the three live news columns. It keeps an article
// useful even when the university has no image or an image request fails.
public static class OfficialNewsDetailView
{
    private const string RootName = "OfficialNewsDetail";

    public static void Show(RectTransform center, TMP_FontAsset font, string title,
        string date, string summary, string link, bool isLive, string syncTime)
    {
        if (center == null) return;
        RectTransform root = center.Find(RootName) as RectTransform;
        if (root == null) root = Create(center, font);

        SetText(root, "Title", title);
        SetText(root, "Summary", string.IsNullOrWhiteSpace(summary)
            ? "点击“阅读原文”查看完整内容。" : summary);
        SetText(root, "Status", isLive
            ? $"南通大学新闻网 · 发布 {date} · 同步 {syncTime}"
            : $"本地示例 · {date} · 尚未同步官网");

        Button original = root.Find("Original")?.GetComponent<Button>();
        if (original == null) return;
        original.onClick.RemoveAllListeners();
        string safeLink = OfficialCampusNewsSync.OfficialUrl(link);
        original.interactable = !string.IsNullOrEmpty(safeLink);
        if (original.interactable)
            original.onClick.AddListener(() => Application.OpenURL(safeLink));
    }

    private static RectTransform Create(RectTransform center, TMP_FontAsset font)
    {
        var go = new GameObject(RootName, typeof(RectTransform), typeof(Image));
        var root = go.GetComponent<RectTransform>();
        root.SetParent(center, false);
        root.anchorMin = new Vector2(0f, 0f);
        root.anchorMax = new Vector2(1f, 0f);
        root.pivot = new Vector2(0.5f, 0f);
        root.anchoredPosition = new Vector2(0f, 78f);
        root.sizeDelta = new Vector2(-48f, 152f);
        var background = go.GetComponent<Image>();
        background.color = new Color(0.025f, 0.08f, 0.14f, 0.92f);
        background.raycastTarget = false;

        AddText(root, "Title", font, 22f, new Vector2(12f, 105f), new Vector2(-12f, -8f));
        AddText(root, "Summary", font, 15f, new Vector2(12f, 35f), new Vector2(-12f, -52f));
        AddText(root, "Status", font, 12f, new Vector2(12f, 6f), new Vector2(-130f, -121f));

        var buttonGo = new GameObject("Original", typeof(RectTransform), typeof(Image), typeof(Button));
        var buttonRect = buttonGo.GetComponent<RectTransform>();
        buttonRect.SetParent(root, false);
        buttonRect.anchorMin = new Vector2(1f, 0f);
        buttonRect.anchorMax = new Vector2(1f, 0f);
        buttonRect.pivot = new Vector2(1f, 0f);
        buttonRect.anchoredPosition = new Vector2(-9f, 5f);
        buttonRect.sizeDelta = new Vector2(110f, 28f);
        var image = buttonGo.GetComponent<Image>();
        image.color = new Color(0.12f, 0.44f, 0.69f, 0.95f);
        buttonGo.GetComponent<Button>().targetGraphic = image;
        AddText(buttonRect, "Label", font, 14f, new Vector2(4f, 3f), new Vector2(-4f, -3f));
        SetText(buttonRect, "Label", "阅读原文");

        return root;
    }

    private static void AddText(RectTransform parent, string name, TMP_FontAsset font,
        float size, Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        var label = go.GetComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.fontSize = size;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Left;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.richText = false;
        label.raycastTarget = false;
    }

    private static void SetText(RectTransform parent, string name, string value)
    {
        var label = parent.Find(name)?.GetComponent<TextMeshProUGUI>();
        if (label != null) label.text = value ?? string.Empty;
    }
}
