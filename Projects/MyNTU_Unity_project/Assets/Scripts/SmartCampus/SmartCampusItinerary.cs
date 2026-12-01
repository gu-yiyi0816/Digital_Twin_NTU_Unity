using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// An ordered, local list of places the visitor wants to see in the campus model.
public sealed partial class SmartCampusDashboard
{
    const string ItineraryKey = "NTU.Explorer.Itinerary.v1";
    const int ItineraryLimit = 8;
    static readonly Color ItineraryGreen = new Color32(27, 88, 79, 255);
    static readonly Color ItineraryPaper = new Color32(224, 238, 225, 255);
    static readonly Color ItineraryPrint = new Color32(28, 65, 62, 255);
    static readonly string[][] ItineraryPresets =
    {
        new[] { "gate_south", "service_center", "canteen_2" },
        new[] { "teaching_1", "library", "canteen_3" },
        new[] { "stadium_east", "gymnasium", "fanzeng_gallery_42" }
    };
    static readonly string[] PresetNames = { "新生到校", "课前踩点", "运动与看展" };
    static readonly string[] PresetPhotos = { "gate_south", "library", "gymnasium" };
    readonly List<string> itineraryStops = new List<string>();
    bool itineraryLoaded, visitingItinerary;
    string itineraryFeedback = "";

    bool CanVisit(string id)
    {
        return !string.IsNullOrEmpty(id) && navigation != null && navigation.VerifiedPlacePositions.ContainsKey(id);
    }

    void LoadItinerary()
    {
        if (itineraryLoaded || navigation == null || navigation.Directory == null) return;
        itineraryLoaded = true;
        itineraryStops.AddRange(VerifiedItineraryStops(PlayerPrefs.GetString(ItineraryKey, "").Split('|')));
    }

    List<string> VerifiedItineraryStops(IEnumerable<string> ids)
    {
        var result = new List<string>();
        foreach (string input in ids)
        {
            var place = navigation.Directory.Find(input);
            if (place != null && CanVisit(place.id) && !result.Contains(place.id)) result.Add(place.id);
            if (result.Count == ItineraryLimit) break;
        }
        return result;
    }

    void SaveItinerary()
    {
        PlayerPrefs.SetString(ItineraryKey, string.Join("|", itineraryStops));
        PlayerPrefs.Save();
    }

    void OpenItinerary()
    {
        itineraryFeedback = "";
        DrawItinerary();
    }

    void AddItineraryPlace(string id)
    {
        LoadItinerary();
        if (!CanVisit(id)) itineraryFeedback = "此地点的三维位置仍待核验。";
        else if (itineraryStops.Contains(id)) itineraryFeedback = "此地点已在行程中。";
        else if (itineraryStops.Count >= ItineraryLimit) itineraryFeedback = "已选满八站，可先移除一个地点。";
        else
        {
            itineraryStops.Add(id);
            SaveItinerary();
            itineraryFeedback = "已加入" + navigation.Directory.Find(id).name + "。";
            if (page == 1) RefreshExplorerDirectory();
        }
        DrawItinerary();
    }

    void AddItineraryPreset(int index)
    {
        LoadItinerary();
        if (index < 0 || index >= ItineraryPresets.Length) return;
        var additions = new List<string>();
        foreach (string id in ItineraryPresets[index])
            if (CanVisit(id) && !itineraryStops.Contains(id)) additions.Add(id);
        if (additions.Count == 0) itineraryFeedback = "本组合已无可添加的地点。";
        else if (itineraryStops.Count + additions.Count > ItineraryLimit)
            itineraryFeedback = "这个组合还需 " + additions.Count + " 个位置，当前可添加 " + (ItineraryLimit - itineraryStops.Count) + " 站。";
        else
        {
            itineraryStops.AddRange(additions);
            SaveItinerary();
            itineraryFeedback = "已加入" + PresetNames[index] + "的 " + additions.Count + " 站。";
            if (page == 1 && !string.IsNullOrEmpty(selectedPlaceId)) RefreshExplorerDirectory();
        }
        DrawItinerary();
    }

    void MoveItineraryPlace(string id, int offset)
    {
        int from = itineraryStops.IndexOf(id);
        int to = from + offset;
        if ((offset != -1 && offset != 1) || from < 0 || to < 0 || to >= itineraryStops.Count) return;
        itineraryStops.RemoveAt(from);
        itineraryStops.Insert(to, id);
        SaveItinerary();
        itineraryFeedback = "已调整浏览顺序。";
        DrawItinerary();
    }

    void RemoveItineraryPlace(string id)
    {
        if (!itineraryStops.Remove(id)) return;
        SaveItinerary();
        itineraryFeedback = "已移除" + navigation.Directory.Find(id).name + "。";
        if (page == 1 && id == selectedPlaceId) RefreshExplorerDirectory();
        DrawItinerary();
    }

    void StartItinerary()
    {
        LoadItinerary();
        if (itineraryStops.Count == 0) return;
        ShowPage(1);
        navigation.SetTopDown(false);
        visitingItinerary = navigation.BeginTour(itineraryStops);
    }

    void DrawItinerary()
    {
        LoadItinerary();
        LoadSavedItineraries();
        navigation.PauseTour();
        CloseModal();
        modal = Modal("校园漫游  /  啬园校区", 1540, 826);
        Label(modal, "校园行程", 40, 102, 970, 60, 43, White, FontStyle.Bold).verticalOverflow = VerticalWrapMode.Overflow;
        Label(modal, "选择地点并调整站序，在三维校园中逐站浏览。", 44, 167, 1240, 38, 20, Muted);
        Button(modal, "保存当前行程", 1051, 125, 211, 48, () => DrawItineraryName(), ItineraryGreen, 17).interactable =
            itineraryStops.Count > 0 && itineraryLibraryAvailable && savedItineraries.Count < SavedItineraryLimit;
        Button(modal, "行程库  ·  " + savedItineraries.Count, 1278, 125, 220, 48, () => DrawSavedItineraries(), Raised, 17);
        Label(modal, "常用组合", 42, 238, 310, 38, 23, White, FontStyle.Bold);
        for (int index = 0; index < ItineraryPresets.Length; index++) DrawItineraryPreset(index);
        Button(modal, "从建筑目录选择  →", 42, 643, 363, 48, () =>
        {
            selectedPlaceId = ""; explorerQuery = ""; explorerCategory = "全部"; explorerOnlyLocated = false; explorerNotice = ""; ShowPage(1);
        }, Raised, 17);
        DrawItineraryDiagram();
        DrawItineraryOrder();
        Box(modal, "Itinerary Footer Rule", 42, 727, 1456, 1, Line);
        Label(modal, string.IsNullOrEmpty(itineraryFeedback) ? "当前清单自动保存在本机。命名后可在行程库中重复使用。" : itineraryFeedback,
            42, 756, 1010, 40, 16, string.IsNullOrEmpty(itineraryFeedback) ? Muted : Accent);
        Button(modal, "开始三维导览  →", 1172, 748, 326, 55, StartItinerary, ItineraryGreen, 21).interactable = itineraryStops.Count > 0;
    }

    void DrawItineraryPreset(int index)
    {
        int available = 0, added = 0;
        var names = new List<string>();
        foreach (string id in ItineraryPresets[index])
        {
            if (!CanVisit(id)) continue;
            names.Add(navigation.Directory.Find(id).name);
            available++;
            if (itineraryStops.Contains(id)) added++;
        }
        bool complete = added == available;
        float y = 291 + index * 113;
        var card = Button(modal, "", 42, y, 363, 102, () => AddItineraryPreset(index), Raised, 16);
        card.gameObject.name = "Itinerary preset " + PresetNames[index];
        card.interactable = !complete;
        var place = navigation.Directory.Find(PresetPhotos[index]);
        var cover = place == null || string.IsNullOrEmpty(place.photoResource) ? null : Resources.Load<Texture2D>(place.photoResource);
        if (cover != null)
        {
            var image = Rect(card.transform, "Place photo", 8, 8, 75, 86).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false; image.texture = cover; FitExplorerPhoto(image, cover);
        }
        Label(card.transform, PresetNames[index], 94, 9, 213, 37, 21, White, FontStyle.Bold);
        Label(card.transform, string.Join(" · ", names), 94, 49, 256, 47, 14, Muted);
        Label(card.transform, complete ? "✓" : "＋", 318, 9, 32, 36, 21, Accent, FontStyle.Bold, TextAnchor.MiddleCenter);
    }

    void DrawItineraryDiagram()
    {
        var sheet = Box(modal, "Itinerary map", 430, 244, 556, 447, ItineraryPaper);
        Label(sheet, "地点分布", 24, 15, 348, 44, 25, ItineraryPrint, FontStyle.Bold);
        Label(sheet, "啬园校区", 376, 23, 154, 28, 15, ItineraryPrint, FontStyle.Normal, TextAnchor.MiddleRight);
        var plot = Rect(sheet, "Model points", 24, 75, 508, 287);
        var minimum = new Vector2(float.MaxValue, float.MaxValue);
        var maximum = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector3 position in navigation.VerifiedPlacePositions.Values)
        {
            Vector2 planar = new Vector2(position.x, -position.z);
            minimum = Vector2.Min(minimum, planar); maximum = Vector2.Max(maximum, planar);
        }
        if (navigation.VerifiedPlacePositions.Count > 0)
        {
            Vector2 span = maximum - minimum;
            float scale = Mathf.Min((plot.rect.width - 42) / Mathf.Max(1, span.x), (plot.rect.height - 42) / Mathf.Max(1, span.y));
            Vector2 origin = (plot.rect.size - span * scale) / 2;
            var centers = new Dictionary<string, Vector2>();
            foreach (var entry in navigation.VerifiedPlacePositions)
            {
                Vector2 projected = new Vector2(entry.Value.x, -entry.Value.z);
                Vector2 p = origin + (projected - minimum) * scale;
                centers[entry.Key] = p;
                Box(plot, "Place " + entry.Key, p.x - 3, p.y - 3, 6, 6, new Color32(126, 156, 143, 255));
            }
            for (int i = 1; i < itineraryStops.Count; i++)
            {
                Vector2 a = centers[itineraryStops[i - 1]], b = centers[itineraryStops[i]];
                DrawItineraryLine(plot, a, b, 2, new Color32(62, 132, 111, 255));
            }
            var labelCenters = new List<Vector2>();
            for (int i = 0; i < itineraryStops.Count; i++)
            {
                Vector2 point = centers[itineraryStops[i]];
                Vector2 at = ItineraryBadgePosition(point, labelCenters, plot.rect.size);
                labelCenters.Add(at);
                if (at != point) DrawItineraryLine(plot, point, at, 1, ItineraryPrint);
                var badge = Box(plot, "Map stop " + (i + 1), at.x - 11, at.y - 11, 22, 22, ItineraryPrint);
                Label(badge, (i + 1).ToString(), 0, 0, 22, 22, 14, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            }
        }
        Box(sheet, "Map legend rule", 24, 389, 508, 1, new Color32(164, 190, 172, 255));
        Label(sheet, "方点表示校园地点，连线表示镜头浏览顺序。", 24, 398, 512, 35, 15, ItineraryPrint);
    }

    void DrawItineraryLine(RectTransform plot, Vector2 from, Vector2 to, float width, Color color)
    {
        Vector2 delta = to - from;
        var line = Box(plot, "Map line", from.x, from.y, delta.magnitude, width, color);
        line.pivot = new Vector2(0, 0.5f);
        line.localEulerAngles = new Vector3(0, 0, -Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
    }

    static Vector2 ItineraryBadgePosition(Vector2 point, List<Vector2> placed, Vector2 bounds)
    {
        if (BadgeFits(point, placed)) return point;
        Vector2 nearest = point;
        float best = float.MaxValue;
        for (float y = 12; y <= bounds.y - 12; y += 24)
            for (float x = 12; x <= bounds.x - 12; x += 24)
            {
                var candidate = new Vector2(x, y);
                float distance = (candidate - point).sqrMagnitude;
                if (distance < best && BadgeFits(candidate, placed)) { nearest = candidate; best = distance; }
            }
        return nearest;
    }

    static bool BadgeFits(Vector2 candidate, List<Vector2> placed)
    {
        foreach (Vector2 prior in placed)
            if (Mathf.Abs(prior.x - candidate.x) < 24f && Mathf.Abs(prior.y - candidate.y) < 24f) return false;
        return true;
    }

    void DrawItineraryOrder()
    {
        Label(modal, "浏览顺序", 1010, 238, 320, 38, 23, White, FontStyle.Bold);
        Label(modal, itineraryStops.Count + " / " + ItineraryLimit + " 站", 1364, 241, 130, 30, 16, Accent, FontStyle.Bold, TextAnchor.MiddleRight);
        if (itineraryStops.Count == 0)
        {
            Box(modal, "Empty list", 1010, 291, 488, 158, Raised);
            Label(modal, "还没选择地点", 1034, 312, 434, 38, 23, White, FontStyle.Bold);
            Label(modal, "选择左边的组合，或去建筑目录添加想看的楼。", 1034, 358, 427, 66, 18, Muted);
        }
        for (int i = 0; i < itineraryStops.Count; i++)
        {
            string id = itineraryStops[i];
            float y = 291 + i * 51;
            var row = Box(modal, "Itinerary stop " + id, 1010, y, 488, 46, Raised);
            Label(row, (i + 1).ToString("00"), 10, 2, 34, 42, 16, Accent, FontStyle.Bold);
            Label(row, navigation.Directory.Find(id).name, 51, 1, 251, 44, 17, White);
            Button(row, "↑", 307, 5, 45, 36, () => MoveItineraryPlace(id, -1), Panel, 17).interactable = i > 0;
            Button(row, "↓", 357, 5, 45, 36, () => MoveItineraryPlace(id, 1), Panel, 17).interactable = i + 1 < itineraryStops.Count;
            Button(row, "移除", 407, 5, 74, 36, () => RemoveItineraryPlace(id), Panel, 14);
        }
    }
}
