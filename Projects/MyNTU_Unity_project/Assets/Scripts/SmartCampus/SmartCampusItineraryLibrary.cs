using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class SmartCampusDashboard
{
    const string ItineraryLibraryKey = "NTU.Explorer.ItineraryLibrary.v1";
    const int SavedItineraryLimit = 12;
    const int ItineraryNameLimit = 20;
    const int ItinerariesPerPage = 5;

    [Serializable]
    sealed class SavedItinerary
    {
        public string name;
        public string[] stops;
    }

    [Serializable]
    sealed class ItineraryLibrary
    {
        public int version;
        public List<SavedItinerary> routes;
    }

    List<SavedItinerary> savedItineraries = new List<SavedItinerary>();
    bool itineraryLibraryLoaded;
    bool itineraryLibraryAvailable = true;

    void LoadSavedItineraries()
    {
        if (itineraryLibraryLoaded) return;
        itineraryLibraryLoaded = true;
        string json = PlayerPrefs.GetString(ItineraryLibraryKey, "");
        if (string.IsNullOrEmpty(json)) return;

        ItineraryLibrary library = null;
        try { library = JsonUtility.FromJson<ItineraryLibrary>(json); }
        catch (ArgumentException) { }
        if (library == null || library.version != 1 || library.routes == null)
        {
            itineraryLibraryAvailable = false;
            return;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SavedItinerary route in library.routes)
        {
            if (route == null || route.stops == null || !ValidItineraryName(route.name) || !names.Add(route.name.Trim())) continue;
            route.name = route.name.Trim();
            savedItineraries.Add(route);
            if (savedItineraries.Count == SavedItineraryLimit) break;
        }
    }

    static bool ValidItineraryName(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > ItineraryNameLimit) return false;
        foreach (char character in value)
            if (char.IsControl(character)) return false;
        return true;
    }

    bool WriteSavedItineraries(List<SavedItinerary> next)
    {
        try
        {
            var library = new ItineraryLibrary { version = 1, routes = next };
            PlayerPrefs.SetString(ItineraryLibraryKey, JsonUtility.ToJson(library));
            PlayerPrefs.Save();
            savedItineraries = next;
            return true;
        }
        catch (PlayerPrefsException)
        {
            return false;
        }
    }

    void DrawItineraryName(SavedItinerary original = null)
    {
        bool renaming = original != null;
        CloseModal();
        modal = Modal("校园行程  /  本机行程库", 752, 444);
        Label(modal, renaming ? "重命名行程" : "保存当前行程", 42, 103, 668, 60, 36, White, FontStyle.Bold);
        string description = renaming ? "修改名称后，原有站序保留。" : "保存当前 " + itineraryStops.Count + " 站及浏览顺序。";
        Label(modal, description, 42, 171, 668, 33, 17, Muted);
        Label(modal, "行程名称", 42, 215, 230, 28, 15, White, FontStyle.Bold);
        var field = ItineraryNameField(42, 249, 668, 54);
        if (renaming) field.text = original.name;
        var status = Label(modal, "最多 " + ItineraryNameLimit + " 个字符。", 42, 316, 665, 30, 15, Muted);
        Button(modal, "取消", 452, 365, 112, 48, () =>
        {
            if (renaming) DrawSavedItineraries(savedItineraries.IndexOf(original));
            else DrawItinerary();
        }, Raised, 17);
        Button(modal, "保存", 576, 365, 134, 48, () => SaveNamedItinerary(field.text, original, status), ItineraryGreen, 17);
        field.ActivateInputField();
    }

    InputField ItineraryNameField(float x, float y, float width, float height)
    {
        var frame = Box(modal, "Itinerary name", x, y, width, height, Ink);
        var background = frame.GetComponent<Image>();
        background.raycastTarget = true;
        var field = frame.gameObject.AddComponent<InputField>();
        field.targetGraphic = background;
        field.textComponent = Label(frame, "", 16, 0, width - 32, height, 20, White);
        field.textComponent.horizontalOverflow = HorizontalWrapMode.Overflow;
        field.placeholder = Label(frame, "例如：图书馆与食堂", 16, 0, width - 32, height, 19, Muted);
        field.characterLimit = ItineraryNameLimit;
        field.lineType = InputField.LineType.SingleLine;
        return field;
    }

    void SaveNamedItinerary(string input, SavedItinerary original, Text status)
    {
        if (!ValidItineraryName(input))
        {
            status.text = "请输入有效的行程名称。";
            status.color = Accent;
            return;
        }

        string name = input.Trim();
        foreach (SavedItinerary existing in savedItineraries)
        {
            if (existing == original || !string.Equals(existing.name, name, StringComparison.OrdinalIgnoreCase)) continue;
            status.text = "行程库已有同名行程，请使用其他名称。";
            status.color = Accent;
            return;
        }

        bool renaming = original != null;
        int index = renaming ? savedItineraries.IndexOf(original) : 0;
        if (!itineraryLibraryAvailable || index < 0) return;
        if (!renaming && (itineraryStops.Count == 0 || savedItineraries.Count >= SavedItineraryLimit)) return;

        var next = new List<SavedItinerary>(savedItineraries);
        var saved = new SavedItinerary { name = name, stops = renaming ? original.stops : itineraryStops.ToArray() };
        if (renaming) next[index] = saved;
        else next.Insert(0, saved);

        if (!WriteSavedItineraries(next))
        {
            status.text = "暂时无法写入本机行程库。";
            status.color = Accent;
            return;
        }

        DrawSavedItineraries(index, renaming ? "已更新行程名称。" : "已保存当前站序。");
    }

    void DrawSavedItineraries(int selected = 0, string status = "")
    {
        LoadSavedItineraries();
        CloseModal();
        modal = Modal("校园行程  /  啬园校区", 1480, 806);
        Label(modal, "已保存行程", 42, 104, 910, 64, 42, White, FontStyle.Bold);
        Label(modal, savedItineraries.Count + " / " + SavedItineraryLimit + " 条  ·  保存在本机", 45, 177, 840, 32, 18, Muted);
        Button(modal, "返回校园行程", 1184, 125, 254, 48, DrawItinerary, Raised, 17);

        if (savedItineraries.Count == 0)
        {
            Box(modal, "Empty itinerary library", 42, 238, 1396, 235, Raised);
            Label(modal, itineraryLibraryAvailable ? "暂无已保存行程" : "行程库暂时无法读取", 68, 271, 1280, 62, 28, White, FontStyle.Bold);
            Label(modal, itineraryLibraryAvailable ? "在校园行程中添加地点，再选择“保存当前行程”。" : "当前清单仍可编辑。原有行程记录保留。",
                68, 354, 1280, 42, 20, Muted);
            if (!string.IsNullOrEmpty(status)) Label(modal, status, 42, 737, 1300, 36, 16, Accent);
            return;
        }

        selected = Mathf.Clamp(selected, 0, savedItineraries.Count - 1);
        int pageStart = selected / ItinerariesPerPage * ItinerariesPerPage;
        int pageEnd = Math.Min(pageStart + ItinerariesPerPage, savedItineraries.Count);
        Box(modal, "Saved itineraries", 42, 235, 538, 465, Ink);
        for (int index = pageStart; index < pageEnd; index++)
        {
            int routeIndex = index;
            SavedItinerary route = savedItineraries[index];
            var row = Button(modal, "", 60, 252 + (index - pageStart) * 77, 502, 65,
                () => DrawSavedItineraries(routeIndex), index == selected ? ItineraryGreen : Raised, 18);
            row.gameObject.name = "Saved itinerary " + route.name;
            Label(row.transform, route.name, 14, 0, 393, 65, 19, White, index == selected ? FontStyle.Bold : FontStyle.Normal);
            Label(row.transform, route.stops.Length + " 站", 420, 0, 63, 65, 15, index == selected ? White : Muted, FontStyle.Normal, TextAnchor.MiddleRight);
        }
        if (savedItineraries.Count > ItinerariesPerPage)
        {
            Button(modal, "上一页", 60, 649, 107, 37, () => DrawSavedItineraries(pageStart - ItinerariesPerPage), Raised, 14).interactable = pageStart > 0;
            Button(modal, "下一页", 455, 649, 107, 37, () => DrawSavedItineraries(pageEnd), Raised, 14).interactable = pageEnd < savedItineraries.Count;
            string pageText = (pageStart / ItinerariesPerPage + 1) + " / " + ((savedItineraries.Count + ItinerariesPerPage - 1) / ItinerariesPerPage);
            Label(modal, pageText, 239, 649, 145, 37, 14, Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        SavedItinerary selectedRoute = savedItineraries[selected];
        List<string> available = VerifiedItineraryStops(selectedRoute.stops);
        Box(modal, "Saved itinerary preview", 598, 235, 840, 465, Ink);
        Label(modal, selectedRoute.name, 623, 252, 742, 46, 25, White, FontStyle.Bold);
        Label(modal, "站序预览  ·  " + available.Count + " 处可定位", 623, 304, 742, 29, 16, Muted);
        for (int index = 0; index < available.Count; index++)
        {
            var row = Box(modal, "Saved itinerary stop " + available[index], 623, 345 + index * 40, 785, 35, Raised);
            Label(row, (index + 1).ToString("00"), 13, 0, 56, 35, 15, Accent, FontStyle.Bold);
            Label(row, navigation.Directory.Find(available[index]).name, 67, 0, 681, 35, 17, White);
        }

        if (available.Count < selectedRoute.stops.Length)
            Label(modal, "部分地点已无法定位，载入时自动略过。", 624, 666, 777, 26, 15, Accent);
        else if (available.Count == 0)
            Label(modal, "暂无可定位的站点。", 624, 368, 777, 40, 19, Muted);

        Label(modal, string.IsNullOrEmpty(status) ? "载入会替换当前清单，行程库中的记录保留。" : status,
            42, 732, 785, 46, 16, string.IsNullOrEmpty(status) ? Muted : Accent);
        Button(modal, "重命名", 860, 732, 126, 46, () => DrawItineraryName(selectedRoute), Raised, 16);
        Button(modal, "删除", 999, 732, 109, 46, () => ConfirmDeleteItinerary(selectedRoute), Raised, 16);
        Button(modal, "载入当前行程  →", 1121, 731, 317, 48, () => RestoreItinerary(selectedRoute), ItineraryGreen, 17).interactable = available.Count > 0;
    }

    void RestoreItinerary(SavedItinerary saved)
    {
        List<string> available = VerifiedItineraryStops(saved.stops);
        if (available.Count == 0) return;
        itineraryStops.Clear();
        itineraryStops.AddRange(available);
        SaveItinerary();
        navigation.EndTour();
        visitingItinerary = false;
        if (page == 1) RefreshExplorerDirectory();
        itineraryFeedback = "已载入「" + saved.name + "」。";
        DrawItinerary();
    }

    void ConfirmDeleteItinerary(SavedItinerary saved)
    {
        int index = savedItineraries.IndexOf(saved);
        CloseModal();
        modal = Modal("校园行程  /  本机行程库", 752, 361);
        Label(modal, "删除已保存行程", 42, 105, 668, 54, 35, White, FontStyle.Bold);
        Label(modal, "从行程库删除「" + saved.name + "」？当前清单保留。", 42, 178, 668, 57, 19, Muted);
        Button(modal, "取消", 438, 267, 116, 48, () => DrawSavedItineraries(index), Raised, 17);
        Button(modal, "确认删除", 566, 267, 144, 48, () =>
        {
            var next = new List<SavedItinerary>(savedItineraries);
            if (!next.Remove(saved)) return;
            bool removed = WriteSavedItineraries(next);
            DrawSavedItineraries(index, removed ? "已删除行程记录。" : "暂时无法写入本机行程库。");
        }, new Color32(104, 52, 57, 255), 17);
    }
}
