using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Search, inspect and explore a single sourced building directory.
public sealed partial class SmartCampusDashboard
{
    const string FavoritesKey = "NTU.Explorer.Favorites.v1";
    readonly Dictionary<string, RectTransform> placeLabels = new Dictionary<string, RectTransform>();
    readonly Dictionary<string, Color> placeLabelColors = new Dictionary<string, Color>();
    readonly List<Rect> occupiedLabels = new List<Rect>();
    readonly List<CampusPlace> displayedPlaces = new List<CampusPlace>();
    readonly string[] explorerCategories = { "全部", "教学", "食堂", "宿舍", "文体", "服务", "校门", "收藏" };
    readonly List<Button> categoryButtons = new List<Button>();
    HashSet<string> favoritePlaces;
    string explorerQuery = "", explorerCategory = "全部", selectedPlaceId = "", explorerNotice = "";
    InputField explorerSearch;
    RectTransform directoryBody;
    Text explorerCount, explorerGuidance, tourCaption;
    bool showBuildingLabels = true;
    bool explorerOnlyLocated;
    Button clearExplorerSearch, explorerLocationFilter;
    Text explorerLocationFilterLabel;
    Button previousTourButton, nextTourButton, endTourButton;
    const string TourIntro = "从校门、教学到阅读、用餐和运动，逐站认识校园。";

    void ClearExplorerReferences()
    {
        placeLabels.Clear(); placeLabelColors.Clear(); categoryButtons.Clear();
        explorerSearch = null; directoryBody = null;
        explorerCount = explorerGuidance = tourCaption = null;
        clearExplorerSearch = explorerLocationFilter = null;
        explorerLocationFilterLabel = null;
        previousTourButton = nextTourButton = endTourButton = null;
    }

    bool ExplorerTyping()
    {
        return explorerSearch != null && explorerSearch.isFocused;
    }

    void LoadFavorites()
    {
        if (favoritePlaces != null) return;
        favoritePlaces = new HashSet<string>(PlayerPrefs.GetString(FavoritesKey, "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
    }

    void ToggleFavorite(string id)
    {
        LoadFavorites();
        if (!favoritePlaces.Add(id)) favoritePlaces.Remove(id);
        PlayerPrefs.SetString(FavoritesKey, string.Join("|", new List<string>(favoritePlaces).ToArray()));
        PlayerPrefs.Save();
        RefreshExplorerDirectory();
    }

    void BuildCampusExplorer()
    {
        LoadFavorites();
        Heading("啬园校区建筑地图", "CAMPUS MAP   /   搜索楼号、学院与功能 · 实景参考 · 新生导览");
        Button(pageRoot, "空间配准核验", 1180, 35, 220, 52, OpenCalibration, Raised, 17);
        Button(pageRoot, "校园行程  →", 1418, 35, 248, 52, OpenItinerary, new Color32(27, 88, 79, 255), 19);
        Box(pageRoot, "Building Directory", 30, 130, 430, 718, Panel);
        Label(pageRoot, "啬园校区 · 建筑索引", 49, 145, 386, 36, 23, White, FontStyle.Bold);
        explorerSearch = ExplorerSearchField(pageRoot, 48, 195, 338, 48);
        explorerSearch.SetTextWithoutNotify(explorerQuery);
        clearExplorerSearch = Button(pageRoot, "×", 394, 195, 48, 48, () =>
        {
            explorerSearch.text = "";
            explorerSearch.ActivateInputField();
        }, Raised, 20);
        clearExplorerSearch.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleCenter;
        for (int i = 0; i < explorerCategories.Length; i++)
        {
            string category = explorerCategories[i];
            var b = Button(pageRoot, category, 48 + (i % 4) * 100, 256 + (i / 4) * 43, 94, 35,
                () => { explorerCategory = category; selectedPlaceId = ""; explorerNotice = ""; RefreshExplorerDirectory(); }, Raised, 14);
            categoryButtons.Add(b);
        }
        explorerCount = Label(pageRoot, "", 49, 345, 242, 24, 12, Muted);
        explorerLocationFilter = Button(pageRoot, "仅可定位", 299, 337, 143, 34, () =>
        {
            explorerOnlyLocated = !explorerOnlyLocated;
            selectedPlaceId = "";
            explorerNotice = "";
            RefreshExplorerDirectory();
        }, Raised, 14);
        explorerLocationFilterLabel = explorerLocationFilter.GetComponentInChildren<Text>();
        explorerLocationFilterLabel.alignment = TextAnchor.MiddleCenter;
        BuildExplorerMap(480, 130, 1186, 718);
        RefreshExplorerDirectory();
        BuildTourBar();
        Footer();
    }

    InputField ExplorerSearchField(Transform parent, float x, float y, float w, float h)
    {
        var r = Box(parent, "Search buildings", x, y, w, h, Ink);
        r.GetComponent<Image>().raycastTarget = true;
        var field = r.gameObject.AddComponent<InputField>();
        var value = Label(r, "", 14, 0, w - 28, h, 17, White);
        value.supportRichText = false;
        value.horizontalOverflow = HorizontalWrapMode.Overflow;
        var hint = Label(r, "搜索：一食堂 / 学院 / 楼号", 14, 0, w - 28, h, 16, Muted);
        field.textComponent = value; field.placeholder = hint;
        field.lineType = InputField.LineType.SingleLine;
        field.characterLimit = 80;
        field.selectionColor = new Color(0.2f, 0.55f, 0.6f, 0.5f);
        field.onValueChanged.AddListener(query => { explorerQuery = query; selectedPlaceId = ""; explorerNotice = ""; RefreshExplorerDirectory(); });
        return field;
    }

    void BuildExplorerMap(float x, float y, float w, float h)
    {
        Box(pageRoot, "Explorer Map Header", x, y, w, 58, Panel);
        Label(pageRoot, "三维校园地图", x + 20, y + 13, 300, 34, 21, White, FontStyle.Bold);
        Button(pageRoot, "全屏浏览", x + w - 546, y + 13, 102, 32, () => SetImmersive(true), Raised, 13);
        Button(pageRoot, navigation.IsTopDown ? "切换 3D" : "俯视地图", x + w - 436, y + 13, 102, 32,
            () => { navigation.SetTopDown(!navigation.IsTopDown); ShowPage(1); }, Raised, 13);
        Button(pageRoot, showBuildingLabels ? "隐藏标签" : "显示标签", x + w - 326, y + 13, 102, 32,
            () => { showBuildingLabels = !showBuildingLabels; ShowPage(1); }, Raised, 13);
        Button(pageRoot, "复位", x + w - 216, y + 13, 82, 32, () => navigation.ResetView(), Raised, 13);
        Button(pageRoot, "步行 / 鸟瞰", x + w - 126, y + 13, 114, 32,
            () => { navigation.SetWalkMode(!navigation.IsWalkMode); ShowPage(1); }, Raised, 13);
        mapArea = Rect(pageRoot, "ExplorerViewport", x, y + 58, w, h - 102);
        Box(pageRoot, "Explorer Map Footer", x, y + h - 44, w, 44, Panel);
        explorerGuidance = Label(pageRoot, "右键旋转 · 滚轮缩放 · WASD移动 · 点击建筑标签", x + 18, y + h - 36, w - 36, 30, 13, Muted);
        foreach (var place in navigation.Places)
        {
            if (!place.positionVerified) continue;
            var p = place;
            string caption = string.IsNullOrEmpty(p.buildingNumber) ? p.name : p.buildingNumber + "号楼";
            Color markerColor = ExplorerMarkerColor(p.category);
            var marker = Button(pageRoot, caption, 0, 0, 154, 36,
                () => SelectExplorerPlace(p), markerColor, 14);
            marker.GetComponentInChildren<Text>().horizontalOverflow = HorizontalWrapMode.Wrap;
            placeLabels[p.id] = marker.GetComponent<RectTransform>();
            placeLabelColors[p.id] = markerColor;
        }
    }

    bool MatchesExplorerCategory(CampusPlace p)
    {
        if (explorerCategory == "全部") return true;
        if (explorerCategory == "收藏") return favoritePlaces.Contains(p.id);
        string text = (p.category ?? "") + " " + (p.name ?? "") + " " + (p.function ?? "");
        if (explorerCategory == "教学") return text.Contains("教学") || text.Contains("科研") || text.Contains("实验") || text.Contains("学院");
        if (explorerCategory == "食堂") return text.Contains("食堂") || text.Contains("餐饮");
        if (explorerCategory == "宿舍") return text.Contains("公寓") || text.Contains("宿舍");
        if (explorerCategory == "文体") return text.Contains("体育") || text.Contains("运动") || text.Contains("艺术") || text.Contains("图书") || text.Contains("图文") || text.Contains("活动中心");
        if (explorerCategory == "校门") return text.Contains("校门") || text.Contains("出入口") || p.category == "gate" || p.category == "校门";
        return text.Contains("服务") || text.Contains("行政") || text.Contains("办公") || text.Contains("医院") || text.Contains("综合");
    }

    List<CampusPlace> FilterExplorerPlaces()
    {
        var result = new List<CampusPlace>();
        foreach (var place in navigation.SearchPlaces(explorerQuery, onlyVerifiedPositions: explorerOnlyLocated))
            if (MatchesExplorerCategory(place) && (!explorerOnlyLocated || CanVisit(place.id))) result.Add(place);
        return result;
    }

    void RefreshExplorerDirectory()
    {
        if (page != 1 || pageRoot == null || explorerCount == null) return;
        if (directoryBody != null) { directoryBody.gameObject.SetActive(false); Destroy(directoryBody.gameObject); }
        displayedPlaces.Clear(); displayedPlaces.AddRange(FilterExplorerPlaces());
        int locatedCount = 0;
        foreach (var place in displayedPlaces)
            if (CanVisit(place.id)) locatedCount++;
        explorerCount.text = displayedPlaces.Count + " 条结果  ·  " + locatedCount + " 处可定位";
        clearExplorerSearch.interactable = explorerQuery.Length > 0;
        explorerLocationFilter.image.color = explorerOnlyLocated ? ItineraryGreen : Raised;
        explorerLocationFilterLabel.text = explorerOnlyLocated ? "✓ 仅可定位" : "仅可定位";
        for (int i = 0; i < categoryButtons.Count; i++) categoryButtons[i].image.color = explorerCategories[i] == explorerCategory ? new Color32(37, 78, 80, 255) : Raised;
        CampusPlace selected = null;
        foreach (var p in navigation.Places) if (p.id == selectedPlaceId) { selected = p; break; }
        float contentHeight = selected == null ? Mathf.Max(460, displayedPlaces.Count * 82 + 20) : 928;
        var content = ExplorerScroll(pageRoot, 48, 378, 394, 450, contentHeight);
        if (selected != null) { ExplorerDetails(content, selected); return; }
        if (displayedPlaces.Count == 0)
        {
            string message = "暂未找到对应建筑。\n试试学院名、食堂或楼号。";
            if (explorerOnlyLocated) message = "无可定位结果。\n关闭筛选可查看待核验地点。";
            else if (explorerCategory == "收藏" && string.IsNullOrWhiteSpace(explorerQuery))
                message = "还没有收藏的建筑。\n找到常去地点后，点击“收藏”即可保存。";
            Label(content, message, 12, 40, 366, 130, 19, Muted);
            return;
        }
        for (int i = 0; i < displayedPlaces.Count; i++)
        {
            var p = displayedPlaces[i]; float row = i * 82;
            var b = Button(content, "", 0, row, 394, 74, () => SelectExplorerPlace(p), Raised, 15);
            string title = string.IsNullOrEmpty(p.buildingNumber) || p.name.Contains(p.buildingNumber + "号") ? p.name : p.buildingNumber + "号楼 · " + p.name;
            Label(b.transform, title, 13, 5, 365, 35, title.Length > 18 ? 16 : 18, White, FontStyle.Bold);
            string detail = !string.IsNullOrEmpty(p.college) ? p.college : ExplorerCategoryName(p.category);
            Label(b.transform, detail + (p.positionVerified ? " · 可定位" : " · 位置待核验"), 13, 43, 365, 24, 12, p.positionVerified ? Muted : new Color32(220, 181, 116, 255));
        }
    }

    RectTransform ExplorerScroll(Transform parent, float x, float y, float w, float h, float contentHeight)
    {
        var frame = Box(parent, "Directory Scroll", x, y, w, h, Panel);
        frame.GetComponent<Image>().raycastTarget = true;
        var viewport = Rect(frame, "Viewport", 0, 0, w, h);
        viewport.gameObject.AddComponent<RectMask2D>();
        var content = Rect(viewport, "Content", 0, 0, w, contentHeight);
        var scroll = frame.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport; scroll.content = content;
        scroll.horizontal = false; scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 32; scroll.inertia = true;
        // Store the frame, while returning its content for cards.
        directoryBody = frame;
        return content;
    }

    void SelectExplorerPlace(CampusPlace p)
    {
        if (navigation.FocusPlace(p.id)) return;
        ShowPlaceDetails(p, "位置待核验：可查看和收藏建筑资料，暂不能在三维模型中定位或步行。");
    }

    void ExplorerPlaceSelected(CampusPlace p) { ShowPlaceDetails(p, ""); }

    void ShowPlaceDetails(CampusPlace p, string notice)
    {
        if (p == null) return;
        var stop = navigation.CurrentTourPlace;
        // Tour navigation updates CurrentTourPlace before the camera raises PlaceSelected.
        if (stop != null && stop.id != p.id)
        {
            navigation.EndTour();
            visitingItinerary = false;
        }
        selectedPlaceId = p.id;
        explorerNotice = notice;
        if (page != 1) ShowPage(1); else RefreshExplorerDirectory();
    }

    void ExplorerDetails(RectTransform parent, CampusPlace p)
    {
        Button(parent, "← 返回建筑列表", 0, 0, 394, 32, () => { selectedPlaceId = ""; explorerNotice = ""; RefreshExplorerDirectory(); }, Raised, 14);
        Label(parent, p.name, 8, 42, 378, 65, p.name.Length > 16 ? 21 : 25, White, FontStyle.Bold);
        bool canLocate = p.positionVerified && CanVisit(p.id);
        Label(parent, (canLocate ? "" : "位置待核验  /  ") + (string.IsNullOrEmpty(p.buildingNumber) ? (string.IsNullOrEmpty(p.mapNumber) ? "校园地标" : "地图索引 " + p.mapNumber) : "楼栋号 " + p.buildingNumber) + "  /  " + ExplorerCategoryName(p.category), 8, 111, 378, 35, 14, Accent);
        LoadItinerary();
        bool included = itineraryStops.Contains(p.id);
        var itinerary = Button(parent, included ? "查看行程" : "加入行程", 0, 155, 100, 36,
            () => { if (included) OpenItinerary(); else AddItineraryPlace(p.id); }, ItineraryGreen, 14);
        Button(parent, favoritePlaces.Contains(p.id) ? "已收藏" : "收藏", 106, 155, 75, 36, () => ToggleFavorite(p.id), Raised, 14);
        var walk = Button(parent, "周边步行", 187, 155, 104, 36, () =>
        {
            explorerNotice = navigation.EnterWalkNearPlace(p.id) ? "已进入建筑周边。WASD行走，右键转向，Esc返回鸟瞰。" : "暂未找到安全的室外起步点，请从校门进入步行。";
        }, canLocate ? new Color32(37, 78, 80, 255) : Raised, 14);
        var locate = Button(parent, "定位", 297, 155, 97, 36, () => SelectExplorerPlace(p), Raised, 14);
        if (!canLocate)
        {
            foreach (var action in new[] { itinerary, walk, locate })
            {
                action.interactable = false;
                action.GetComponentInChildren<Text>().color = Muted;
            }
        }
        Label(parent, (string.IsNullOrEmpty(p.college) ? "" : p.college + "\n") + (p.function ?? ""), 8, 197, 378, 78, 15, Muted);
        Box(parent, "Reference Photo Back", 0, 285, 394, 136, Ink);
        bool hasReferencePhoto = !string.IsNullOrEmpty(p.photoResource) || !string.IsNullOrEmpty(p.photoUrl);
        var photoHint = Label(parent, hasReferencePhoto ? "正在加载建筑实景…" : "暂无已核实的实景照片", 18, 326, 356, 45, 18, Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
        var photo = Photo(parent, 0, 285, 394, 136);
        var localPhoto = string.IsNullOrEmpty(p.photoResource) ? null : Resources.Load<Texture2D>(p.photoResource);
        if (localPhoto != null) { photo.texture = localPhoto; photo.color = Color.white; photoHint.text = ""; FitExplorerPhoto(photo, localPhoto); }
        else if (!string.IsNullOrEmpty(p.photoUrl)) StartCoroutine(LoadExplorerReference(p.photoUrl, photo, photoHint));
        else if (hasReferencePhoto) photoHint.text = "实景照片暂不可用";
        Label(parent, hasReferencePhoto ? (p.photoScope == "group" ? "组团参考照片 · 下滚查看完整说明 ↓" : "实景参考 · 下滚查看完整说明 ↓") : "实景细节待补充 · 下滚查看资料 ↓", 8, 426, 378, 26, 12, Muted);
        Label(parent, "功能与用途", 8, 462, 378, 30, 18, White, FontStyle.Bold);
        Label(parent, p.function ?? "暂无已核实说明", 8, 490, 378, 100, 17, Muted);
        Label(parent, "相关学院 / 单位", 8, 594, 378, 30, 18, White, FontStyle.Bold);
        Label(parent, string.IsNullOrEmpty(p.college) ? "公开资料未明确，暂不指定学院归属。" : p.college, 8, 632, 378, 62, 16, Muted);
        Label(parent, "资料说明", 8, 709, 378, 30, 18, White, FontStyle.Bold);
        var notes = Label(parent, ExplorerModelNote(p) + "\n" + (p.notes ?? ""), 8, 750, 378, 110, 14, Muted);
        float notesHeight = Mathf.Max(110, notes.preferredHeight + 8);
        notes.rectTransform.sizeDelta = new Vector2(378, notesHeight);
        float sourceY = 750 + notesHeight + 17;
        if (!string.IsNullOrEmpty(p.sourceUrl)) Button(parent, "查看校方资料 ↗", 0, sourceY, 394, 38, () => Application.OpenURL(p.sourceUrl), Raised, 15);
        parent.sizeDelta = new Vector2(parent.sizeDelta.x, sourceY + 51);
    }

    void FitExplorerPhoto(RawImage target, Texture2D texture)
    {
        float container = target.rectTransform.rect.width / target.rectTransform.rect.height;
        float aspect = (float)texture.width / texture.height;
        target.uvRect = aspect > container ? new Rect((1 - container / aspect) / 2, 0, container / aspect, 1) : new Rect(0, (1 - aspect / container) / 2, 1, aspect / container);
    }

    IEnumerator LoadExplorerReference(string url, RawImage photo, Text hint)
    {
        yield return LoadPhoto(url, photo);
        if (photo != null && hint != null) hint.text = photo.texture != null ? "" : "实景照片暂不可用\n可查看校方资料";
    }

    string ExplorerCategoryName(string category)
    {
        switch (category)
        {
            case "dining": return "校园餐饮";
            case "learning": return "学习与阅读";
            case "teaching": return "教学空间";
            case "research": return "科研实验";
            case "sports": return "体育运动";
            case "culture": return "文化艺术";
            case "service": return "校园服务";
            case "gate": return "校园出入口";
            case "dormitory": case "residential": case "residence": case "housing": return "学生公寓";
            default: return category ?? "校园建筑";
        }
    }

    string ExplorerModelNote(CampusPlace place)
    {
        if (!place.positionVerified) return "三维位置仍待核验。";
        if (place.modelStatus == "map_registered" || place.modelStatus == "map_only") return "根据校方地图对齐的参考位置，用于校园概览。";
        if (place.modelStatus == "missing") return "官方图参考位置；该处建筑模型仍待补全。";
        if (place.modelStatus == "reference_reconstruction") return "依据地图和照片补建的参考模型，尺寸细节尚待实测校准。";
        return "位置已与现有模型对应，用于校园概览。";
    }

    Color ExplorerMarkerColor(string category)
    {
        switch (category)
        {
            case "dining": return new Color32(112, 74, 35, 245);
            case "sports": return new Color32(31, 84, 63, 245);
            case "teaching": case "research": case "learning": return new Color32(33, 69, 104, 245);
            case "residence": return new Color32(88, 62, 93, 245);
            case "culture": return new Color32(104, 60, 70, 245);
            case "gate": return new Color32(55, 69, 81, 245);
            default: return new Color32(22, 58, 66, 245);
        }
    }

    void BuildTourBar()
    {
        Box(pageRoot, "Freshman Tour", 30, 867, 1636, 58, Panel);
        Button(pageRoot, "新生认识校园", 43, 878, 176, 36, StartFreshmanTour, new Color32(37, 78, 80, 255), 16);
        tourCaption = Label(pageRoot, TourIntro, 238, 877, 890, 38, 15, Muted);
        Button(pageRoot, "自动 / 暂停", 1158, 878, 126, 36,
            () => { if (navigation.IsTourPlaying) navigation.PauseTour(); else { if (navigation.TourCount == 0) StartFreshmanTour(); navigation.PlayTour(15); } ShowPage(1); }, Raised, 14);
        previousTourButton = Button(pageRoot, "上一站", 1292, 878, 110, 36, () => navigation.PreviousTourStop(), Raised, 14);
        nextTourButton = Button(pageRoot, "下一站", 1410, 878, 110, 36, () => navigation.NextTourStop(), Raised, 14);
        endTourButton = Button(pageRoot, "结束导览", 1528, 878, 124, 36, () => { navigation.EndTour(); ShowPage(1); }, Raised, 14);
    }

    void StartFreshmanTour()
    {
        visitingItinerary = false;
        var stops = new List<string>();
        string[] keywords = { "南门", "图书馆", "图文信息", "第一食堂", "第二食堂", "第三食堂", "体育馆", "艺术馆" };
        foreach (string keyword in keywords)
            foreach (var place in navigation.Places)
                if (place.positionVerified && place.name.Contains(keyword) && !stops.Contains(place.id)) { stops.Add(place.id); break; }
        if (stops.Count == 0) { explorerNotice = "导览地点仍在核验中，请先查看建筑目录。"; return; }
        navigation.BeginTour(stops);
    }

    void UpdateExplorerLabels()
    {
        if (page != 1 || mapArea == null) return;
        occupiedLabels.Clear();
        if (explorerGuidance != null)
            explorerGuidance.text = !string.IsNullOrEmpty(explorerNotice) ? explorerNotice :
                (!string.IsNullOrEmpty(selectedPlaceId) ? (navigation.IsWalkMode ? navigation.GuidanceSummary(selectedPlaceId).Replace("\n", " · ") : "已定位建筑 · 滚轮查看外观 · 左侧查看功能与实景，或进入建筑周边步行") : "右键旋转 · 滚轮缩放 · WASD移动 · 搜索楼号、学院或功能");
        var stop = navigation.CurrentTourPlace;
        if (tourCaption != null)
            tourCaption.text = stop == null ? (string.IsNullOrEmpty(selectedPlaceId) ? TourIntro : "自由浏览  ·  可从「新生认识校园」或「校园行程」开始导览。") :
                (visitingItinerary ? "校园行程  " : "认识校园  ") + (navigation.TourIndex + 1) + " / " + navigation.TourCount + "    " + stop.name + "  ·  使用下一站逐个探索";
        if (previousTourButton != null) previousTourButton.interactable = stop != null && navigation.TourIndex > 0;
        if (nextTourButton != null) nextTourButton.interactable = stop != null && navigation.TourIndex + 1 < navigation.TourCount;
        if (endTourButton != null) endTourButton.interactable = stop != null;
        // Selected label has priority; other labels disappear when overlapping.
        UpdatePlaceLabel(selectedPlaceId, true);
        foreach (var pair in placeLabels) if (pair.Key != selectedPlaceId) UpdatePlaceLabel(pair.Key, false);
    }

    void UpdatePlaceLabel(string id, bool selected)
    {
        RectTransform label; Vector3 point;
        if (string.IsNullOrEmpty(id) || !placeLabels.TryGetValue(id, out label) || !navigation.VerifiedPlacePositions.TryGetValue(id, out point)) return;
        bool matches = selected;
        if (!matches) foreach (var place in displayedPlaces) if (place.id == id) { matches = true; break; }
        Vector3 screen = navigation.ViewCamera.WorldToScreenPoint(point + Vector3.up * 12f);
        Rect view = navigation.ViewCamera.pixelRect;
        float scale = root.GetComponent<Canvas>().scaleFactor;
        var labelRect = new Rect(screen.x - 77 * scale, screen.y + 8 * scale, 154 * scale, 36 * scale);
        bool shown = (showBuildingLabels || selected) && matches && screen.z > 0 &&
            labelRect.xMin >= view.xMin && labelRect.xMax <= view.xMax && labelRect.yMin >= view.yMin && labelRect.yMax <= view.yMax;
        if (shown && !selected)
            foreach (var occupied in occupiedLabels) if (occupied.Overlaps(labelRect)) { shown = false; break; }
        label.gameObject.SetActive(shown);
        if (!shown) return;
        occupiedLabels.Add(labelRect);
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(pageRoot, screen, null, out local);
        label.anchoredPosition = local + new Vector2(-77, 44);
        label.GetComponent<Image>().color = selected ? new Color32(30, 113, 104, 255) : placeLabelColors[id];
    }
}
