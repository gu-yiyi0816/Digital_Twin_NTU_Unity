using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Public mobility services are deliberately independent of the research SUMO scenes.
public sealed partial class SmartCampusDashboard
{
    const string TrafficRulesUrl = "https://bwc.ntu.edu.cn/2026/0424/c4991a289804/page.htm";
    const string TrafficConductUrl = "https://bwc.ntu.edu.cn/2026/0424/c4991a289795/page.htm";
    const string TrafficAccessUrl = "https://bwc.ntu.edu.cn/2026/0424/c4991a289803/page.htm";
    const string TrafficContactUrl = "https://bwc.ntu.edu.cn/lxfs/list.htm";
    static readonly Color Amber = new Color32(244, 185, 91, 255);
    static readonly Color Coral = new Color32(246, 115, 112, 255);
    readonly string[] mobilityTabs = { "交通态势", "到校助手", "安全通行" };
    readonly string[] mobilityScenarios = { "日常通行", "早高峰", "活动散场", "雨天出行" };
    readonly string[] mobilityRoles = { "教职工", "来访车辆", "校园服务" };
    readonly string[] mobilityZones = { "西门片区", "北门片区", "教学核心", "图书馆片区", "生活片区", "体育馆片区" };
    readonly string[] mobilityDestinations = { "图书馆", "体育馆", "校园服务中心", "第一食堂", "第二食堂", "第三食堂" };
    readonly string[] mobilityDestinationIds = { "library", "gymnasium", "service_center", "canteen_1", "canteen_2", "canteen_3" };
    CampusMobilityService mobility;
    CampusMobilityMapGraphic mobilityMap;
    int mobilityTab, mobilityZone, mobilityDestination;
    float nextMobilityUpdate, trainingSpeed = 18f;
    bool trainingAtGate, trainingPedestrian, trainingEmergency, trainingRain;
    readonly bool[] mobilityReady = new bool[3];
    Text mobilityConnection, mobilityClock, mobilityRoadValue, mobilityParkingValue, mobilityEventValue;
    Text mobilityZoneTitle, mobilityZoneDetail, mobilityAdvice, mobilityEventTitle, mobilityEventDetail;
    Text mobilityPauseText, mobilitySpeedText, mobilityTrainingTitle, mobilityTrainingDetail, mobilityChecklistResult;
    readonly List<Text> mobilityParkingTexts = new List<Text>();
    readonly List<RectTransform> mobilityParkingBars = new List<RectTransform>();
    readonly List<Text> mobilityChecklistLabels = new List<Text>();
    readonly List<Text> mobilityMapLabels = new List<Text>();

    void ClearMobilityReferences()
    {
        mobilityMap = null;
        mobilityConnection = mobilityClock = mobilityRoadValue = mobilityParkingValue = mobilityEventValue = null;
        mobilityZoneTitle = mobilityZoneDetail = mobilityAdvice = mobilityEventTitle = mobilityEventDetail = null;
        mobilityPauseText = mobilitySpeedText = mobilityTrainingTitle = mobilityTrainingDetail = mobilityChecklistResult = null;
        mobilityParkingTexts.Clear(); mobilityParkingBars.Clear(); mobilityChecklistLabels.Clear(); mobilityMapLabels.Clear();
    }

    void BuildCampusMobility()
    {
        if (mobility == null) mobility = CampusMobilityService.Ensure();
        Heading("让每一次到校，都更从容", "CAMPUS MOBILITY   /   交通感知 · 到校准备 · 车路协同安全提醒");
        for (int i = 0; i < 3; i++)
        {
            int tabIndex = i;
            Button(pageRoot, mobilityTabs[i], 30 + i * 174, 128, 164, 44, () => SetMobilityTab(tabIndex),
                i == mobilityTab ? new Color32(37, 78, 80, 255) : Panel, 18);
        }
        Label(pageRoot, "出行身份", 1050, 130, 158, 40, 14, Muted);
        for (int i = 0; i < 3; i++)
        {
            int role = i;
            Button(pageRoot, mobilityRoles[i], 1210 + i * 154, 128, 146, 44, () => SetMobilityRole(role),
                (int)mobility.Role == i ? new Color32(37, 78, 80, 255) : Panel, 16);
        }
        if (mobilityTab == 0) BuildMobilityOverview();
        else if (mobilityTab == 1) BuildMobilityArrival();
        else BuildMobilitySafety();
        Footer(); nextMobilityUpdate = 0; UpdateMobilityUI();
    }

    void SetMobilityTab(int index) { mobilityTab = Mathf.Clamp(index, 0, 2); ShowPage(5); }
    void SetMobilityRole(int index)
    {
        mobility.SetRole((MobilityRole)Mathf.Clamp(index, 0, 2));
        Array.Clear(mobilityReady, 0, mobilityReady.Length); ShowPage(5);
    }
    void SetMobilityScenario(int index) { mobility.SetScenario((MobilityScenario)Mathf.Clamp(index, 0, 3)); ShowPage(5); }
    void SelectMobilityZone(int index)
    {
        mobilityZone = Mathf.Clamp(index, 0, 5);
        if (mobilityMap != null) mobilityMap.SetZone(mobilityZone);
        nextMobilityUpdate = 0; UpdateMobilityUI();
    }
    void ToggleMobilityPause()
    {
        if (mobility.IsDemoPaused) mobility.ResumeDemo(); else mobility.PauseDemo();
        nextMobilityUpdate = 0; UpdateMobilityUI();
    }

    void BuildMobilityOverview()
    {
        Box(pageRoot, "Mobility Demo Status", 30, 188, 1636, 44, new Color32(49, 43, 32, 255));
        mobilityConnection = Label(pageRoot, "场景演示 · 未接入校园实时路况、车位或车端数据", 46, 194, 860, 31, 15, Amber);
        mobilityClock = Label(pageRoot, "", 1130, 194, 510, 31, 13, Amber, FontStyle.Normal, TextAnchor.MiddleRight);
        for (int i = 0; i < 4; i++)
        {
            int scenario = i;
            Button(pageRoot, mobilityScenarios[i], 30 + i * 149, 246, 139, 37, () => SetMobilityScenario(scenario),
                (int)mobility.Scenario == i ? new Color32(37, 78, 80, 255) : Panel, 15);
        }
        var pause = Button(pageRoot, "暂停演示", 645, 246, 128, 37, ToggleMobilityPause, Raised, 14);
        mobilityPauseText = pause.GetComponentInChildren<Text>();
        Button(pageRoot, "重新演示", 783, 246, 128, 37, () => { mobility.ResetDemo(); ShowPage(5); }, Panel, 14);
        Label(pageRoot, "切换场景，观察出行提醒如何变化", 1045, 248, 605, 32, 14, Muted, FontStyle.Normal, TextAnchor.MiddleRight);
        mobilityRoadValue = MobilityMetric(30, "道路压力 · 演示", "", "六个概念片区的综合负荷", Accent);
        mobilityParkingValue = MobilityMetric(445, "剩余泊位 · 演示", "", "示例容量，不代表实际可停车数量", Accent);
        mobilityEventValue = MobilityMetric(860, "出行提醒 · 演示", "", "场景事件与风险提示", Amber);
        MobilityMetric(1275, "校方规定 · 道路 / 校门与停车场", "25 / 5", "km/h · 以现场标志及临时管制为准", White);

        Box(pageRoot, "Mobility Map Panel", 30, 416, 1068, 349, Panel);
        Label(pageRoot, "校园交通态势", 50, 425, 340, 34, 22, White, FontStyle.Bold);
        Label(pageRoot, "概念路网 · 演示车辆 · 点击片区查看提醒", 490, 431, 585, 28, 13, Muted, FontStyle.Normal, TextAnchor.MiddleRight);
        var map = Rect(pageRoot, "Mobility Concept Map", 47, 468, 1034, 246);
        mobilityMap = map.gameObject.AddComponent<CampusMobilityMapGraphic>();
        mobilityMap.Configure((int)mobility.Scenario, mobilityZone, !mobility.IsDemoPaused);
        mobilityMap.ZoneClicked += SelectMobilityZone;
        for (int i = 0; i < 6; i++)
        {
            int zone = i;
            Vector2 pos = CampusMobilityMapGraphic.GetLabelPosition(i);
            var b = Button(map, mobilityZones[i], Mathf.Clamp(pos.x * 1034 - 65, 0, 902),
                Mathf.Clamp((1 - pos.y) * 246 - 15, 0, 217), 130, 29, () => SelectMobilityZone(zone),
                new Color32(18, 42, 54, 240), 13);
            mobilityMapLabels.Add(b.GetComponentInChildren<Text>());
        }
        Label(pageRoot, "● 通畅", 50, 725, 125, 28, 13, Accent);
        Label(pageRoot, "● 需留意", 180, 725, 145, 28, 13, Amber);
        Label(pageRoot, "● 压力较高", 327, 725, 162, 28, 13, Coral);
        Label(pageRoot, "示意图不提供实际驾驶路线", 729, 725, 345, 28, 12, Muted, FontStyle.Normal, TextAnchor.MiddleRight);

        Box(pageRoot, "Mobility Parking", 1116, 416, 550, 349, Panel);
        Label(pageRoot, "停车余量 · 概念服务区", 1138, 428, 500, 33, 21, White, FontStyle.Bold);
        Label(pageRoot, "容量、位置均为演示；实际停放服从现场指引", 1138, 467, 500, 25, 13, Muted);
        for (int i = 0; i < 3; i++)
        {
            var t = Label(pageRoot, "", 1138, 507 + i * 73, 500, 35, 16, White);
            mobilityParkingTexts.Add(t);
            Box(pageRoot, "Parking Track", 1138, 548 + i * 73, 497, 5, Line);
            mobilityParkingBars.Add(Box(pageRoot, "Parking Occupancy", 1138, 548 + i * 73, 180, 5, Accent));
        }

        Box(pageRoot, "Mobility Zone Detail", 30, 783, 522, 140, Panel);
        mobilityZoneTitle = Label(pageRoot, "", 50, 795, 477, 31, 20, Accent, FontStyle.Bold);
        mobilityZoneDetail = Label(pageRoot, "", 50, 835, 477, 68, 15, Muted);
        Box(pageRoot, "Mobility Event", 570, 783, 542, 140, Panel);
        mobilityEventTitle = Label(pageRoot, "", 590, 795, 497, 31, 20, Amber, FontStyle.Bold);
        mobilityEventDetail = Label(pageRoot, "", 590, 835, 497, 68, 15, Muted);
        Box(pageRoot, "Mobility Advice", 1130, 783, 536, 140, Panel);
        Label(pageRoot, "出行准备", 1150, 795, 487, 31, 20, White, FontStyle.Bold);
        mobilityAdvice = Label(pageRoot, "", 1150, 835, 487, 68, 15, Muted);
    }

    Text MobilityMetric(float x, string title, string value, string detail, Color color)
    {
        Box(pageRoot, title, x, 301, 391, 97, Panel);
        Box(pageRoot, "Metric Accent", x, 318, 3, 22, color);
        Label(pageRoot, title, x + 19, 308, 355, 25, 13, Muted);
        var result = Label(pageRoot, value, x + 19, 328, 355, 51, 28, color, FontStyle.Bold);
        Label(pageRoot, detail, x + 19, 377, 355, 19, 11, Muted);
        return result;
    }

    void BuildMobilityArrival()
    {
        Box(pageRoot, "Arrival Guidance", 30, 192, 534, 729, Panel);
        Label(pageRoot, "01  /  准入与办理", 54, 211, 481, 30, 15, Accent);
        string title, description;
        int role = (int)mobility.Role;
        if (role == 0)
        {
            title = "教职工车辆授权";
            description = "有工号教职工可通过智慧通大或今日校园中的“机动车辆授权”办理。\n\n填报后由所属单位审核，再由保卫处办理。无工号人员由所在单位工作人员代申请。";
        }
        else if (role == 1)
        {
            title = "来访前，先联系接待单位";
            description = "提前确认来访事由、预约流程、车辆入校资格和当日可用校门。\n\n人员预约与车辆通行条件可能不同；本页面不生成通行证，也不承诺访客车辆可以入校。";
        }
        else
        {
            title = "校园服务车辆，按安排通行";
            description = "联系业务主管或接待单位，核对车辆授权、作业时段、进出校门和停靠区域。\n\n配送、施工与保障任务以批准安排及现场管理为准，不在人员密集区域随意停靠。";
        }
        Label(pageRoot, title, 54, 260, 480, 72, 29, White, FontStyle.Bold);
        Label(pageRoot, description, 54, 354, 478, 216, 20, Muted);
        Button(pageRoot, "智慧通大 · 官方办理入口  ↗", 54, 598, 480, 52, () => Application.OpenURL("https://e.ntu.edu.cn/"), new Color32(37, 78, 80, 255), 18);
        Button(pageRoot, "车辆进出管理规定  ↗", 54, 662, 480, 44, () => Application.OpenURL(TrafficAccessUrl), Raised, 16);
        Label(pageRoot, "车辆授权咨询\n保卫处综合管理科  0513-85012114", 54, 736, 478, 72, 18, White);
        Button(pageRoot, "核对最新联系方式  ↗", 54, 829, 480, 43, () => Application.OpenURL(TrafficContactUrl), Raised, 15);

        Box(pageRoot, "Arrival Destination", 584, 192, 1082, 352, Panel);
        Label(pageRoot, "02  /  认识目的地", 608, 211, 990, 30, 15, Accent);
        Label(pageRoot, "先认清建筑，再准备到校", 608, 253, 990, 47, 29, White, FontStyle.Bold);
        for (int i = 0; i < 6; i++)
        {
            int dest = i;
            Button(pageRoot, mobilityDestinations[i], 608 + (i % 3) * 341, 321 + (i / 3) * 58, 326, 46,
                () => { mobilityDestination = dest; ShowPage(5); }, i == mobilityDestination ? new Color32(37, 78, 80, 255) : Raised, 18);
        }
        Label(pageRoot, "查看建筑外观与功能，便于到校后识别。地图定位不代表车辆入口或可停车位置。", 608, 442, 990, 39, 15, Muted);
        Button(pageRoot, "在三维校园查看 “" + mobilityDestinations[mobilityDestination] + "”  →", 608, 490, 1014, 38, OpenMobilityDestination, Raised, 16);

        Box(pageRoot, "Arrival Checklist", 584, 562, 1082, 359, Panel);
        Label(pageRoot, "03  /  出发前检查", 608, 580, 990, 30, 15, Accent);
        string[] checks = { role == 0 ? "已核对车辆授权与当前通行资格" : "已向接待 / 主管单位确认预约及车辆准入", "已了解当日校门、活动安排与停车要求", "已知晓 25 / 5 限速、礼让行人与关闭辅助驾驶" };
        for (int i = 0; i < 3; i++)
        {
            int item = i;
            var b = Button(pageRoot, "", 608, 628 + i * 58, 1014, 47, () => { mobilityReady[item] = !mobilityReady[item]; RefreshMobilityChecklist(); }, Raised, 18);
            mobilityChecklistLabels.Add(b.GetComponentInChildren<Text>());
        }
        mobilityChecklistResult = Label(pageRoot, "", 608, 813, 1014, 78, 17, Muted);
        for (int i = 0; i < 3; i++) mobilityChecklistLabels[i].gameObject.name = checks[i];
        RefreshMobilityChecklist();
    }

    void OpenMobilityDestination()
    {
        string id = mobilityDestinationIds[mobilityDestination];
        explorerQuery = ""; explorerCategory = "全部"; selectedPlaceId = id;
        ShowPage(1); navigation.FocusPlace(id);
    }
    void RefreshMobilityChecklist()
    {
        int complete = 0;
        for (int i = 0; i < mobilityChecklistLabels.Count; i++)
        {
            var label = mobilityChecklistLabels[i];
            label.text = (mobilityReady[i] ? "已确认   " : "待确认   ") + label.gameObject.name;
            label.color = mobilityReady[i] ? Accent : White;
            if (mobilityReady[i]) complete++;
        }
        if (mobilityChecklistResult != null) mobilityChecklistResult.text = complete == 3
            ? "出行准备已确认。此清单仅保存在本次界面，不代表车辆授权、预约成功或车位预留。"
            : "已确认 " + complete + " / 3 项。这里无需提交姓名、车牌或证件；审批与预约请通过校方正式渠道办理。";
    }

    void BuildMobilitySafety()
    {
        Box(pageRoot, "Official Rules", 30, 192, 790, 729, Panel);
        Label(pageRoot, "校方交通规则", 54, 211, 730, 43, 27, White, FontStyle.Bold);
        Label(pageRoot, "依据 2025 修订规定及 2026 机动车违规管理办法", 54, 262, 730, 30, 14, Muted);
        SafetyRule(54, 318, "25", "校园道路", "最高 25 km/h\n遇行人或恶劣天气需进一步减速。", Accent);
        SafetyRule(434, 318, "5", "校门 / 停车场", "出入校门和停车场，最高 5 km/h。", Amber);
        SafetyRule(54, 510, "停", "礼让行人", "人行横道、路口有行人通过时，停车让行。", Accent);
        SafetyRule(434, 510, "关", "关闭辅助驾驶", "机动车进校后，不允许使用辅助驾驶功能。", Coral);
        Label(pageRoot, "按标志标线行驶、有序停放；服从现场管理及临时交通安排。\n车路协同提醒用于帮助驾驶人判断，驾驶责任始终由驾驶人承担。", 54, 714, 730, 84, 17, Muted);
        Button(pageRoot, "校园交通管理规定  ↗", 54, 828, 350, 48, () => Application.OpenURL(TrafficRulesUrl), Raised, 16);
        Button(pageRoot, "机动车违规管理办法  ↗", 434, 828, 350, 48, () => Application.OpenURL(TrafficConductUrl), Raised, 16);

        Box(pageRoot, "Cooperative Safety Demonstration", 838, 192, 828, 729, Panel);
        Label(pageRoot, "车路协同 · 安全提醒体验", 862, 211, 776, 43, 27, White, FontStyle.Bold);
        Label(pageRoot, "交互演示 · 不读取真实车速，不连接或控制车辆", 862, 262, 776, 30, 14, Amber);
        mobilitySpeedText = Label(pageRoot, "", 862, 306, 730, 67, 40, Accent, FontStyle.Bold);
        MobilitySpeedSlider(pageRoot, 862, 391, 772, 28);
        Label(pageRoot, "拖动车速，切换路况，观察提醒优先级", 862, 431, 772, 27, 15, Muted);
        TrainingToggle("校门 / 停车场", 862, 478, 378, () => trainingAtGate, v => trainingAtGate = v);
        TrainingToggle("行人正在通过", 1256, 478, 378, () => trainingPedestrian, v => trainingPedestrian = v);
        TrainingToggle("雨天 / 低能见度", 862, 537, 378, () => trainingRain, v => trainingRain = v);
        TrainingToggle("应急车辆通行", 1256, 537, 378, () => trainingEmergency, v => trainingEmergency = v);
        Box(pageRoot, "Safety Feedback", 862, 617, 772, 194, new Color32(24, 44, 54, 255));
        mobilityTrainingTitle = Label(pageRoot, "", 886, 633, 724, 43, 25, Accent, FontStyle.Bold);
        mobilityTrainingDetail = Label(pageRoot, "", 886, 691, 724, 99, 19, White);
        Label(pageRoot, "体验重点：先识别风险，再主动减速与礼让。\n进入校园时，请在真实车辆上关闭辅助驾驶。", 862, 837, 772, 65, 16, Muted);
        RefreshMobilityTraining();
    }

    void SafetyRule(float x, float y, string symbol, string title, string detail, Color color)
    {
        Box(pageRoot, "Rule " + title, x, y, 350, 169, Raised);
        Label(pageRoot, symbol, x + 19, y + 12, 100, 61, 40, color, FontStyle.Bold);
        Label(pageRoot, title, x + 120, y + 20, 211, 48, 20, White, FontStyle.Bold);
        Label(pageRoot, detail, x + 19, y + 89, 312, 64, 17, Muted);
    }
    void TrainingToggle(string title, float x, float y, float width, Func<bool> value, Action<bool> set)
    {
        Button b = null;
        b = Button(pageRoot, (value() ? "已开启  " : "未开启  ") + title, x, y, width, 46,
            () => { set(!value()); b.image.color = value() ? new Color32(37, 78, 80, 255) : Raised;
                b.GetComponentInChildren<Text>().text = (value() ? "已开启  " : "未开启  ") + title; RefreshMobilityTraining(); },
            value() ? new Color32(37, 78, 80, 255) : Raised, 16);
    }
    void MobilitySpeedSlider(Transform parent, float x, float y, float width, float height)
    {
        var r = Rect(parent, "Demonstration Speed Slider", x, y, width, height);
        Box(r, "Track", 0, 9, width, 10, Line).GetComponent<Image>().raycastTarget = true;
        var fillArea = Rect(r, "Fill Area", 0, 9, width, 10);
        var fill = Box(fillArea, "Fill", 0, 0, width, 10, Accent);
        fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        var handleArea = Rect(r, "Handle Area", 9, 0, width - 18, height);
        var handle = Box(handleArea, "Handle", 0, 0, 20, height, White);
        handle.anchorMin = Vector2.zero; handle.anchorMax = Vector2.up;
        handle.pivot = new Vector2(0.5f, 0.5f); handle.anchoredPosition = Vector2.zero;
        handle.sizeDelta = new Vector2(20, 0);
        handle.GetComponent<Image>().raycastTarget = true;
        var slider = r.gameObject.AddComponent<Slider>();
        slider.fillRect = fill; slider.handleRect = handle; slider.targetGraphic = handle.GetComponent<Image>();
        slider.minValue = 0; slider.maxValue = 40; slider.wholeNumbers = true; slider.value = trainingSpeed;
        slider.onValueChanged.AddListener(v => { trainingSpeed = v; RefreshMobilityTraining(); });
    }
    void RefreshMobilityTraining()
    {
        if (mobilitySpeedText == null) return;
        int limit = trainingAtGate ? 5 : 25;
        mobilitySpeedText.text = Mathf.RoundToInt(trainingSpeed) + " km/h  /  演示车速";
        string title, message; Color color;
        if (trainingPedestrian)
        { title = "行人优先 · 停车让行"; message = "横道或路口有行人通过，请停车等待。低于限速也不能替代停车让行。"; color = Coral; }
        else if (trainingEmergency)
        { title = "主动避让 · 保持救援通道畅通"; message = "观察周围环境，安全让行，勿占用消防及应急通道。"; color = Amber; }
        else if (trainingSpeed > limit)
        { title = "请减速 · 超过当前区域限速"; message = (trainingAtGate ? "校门与停车场" : "校园道路") + "最高 " + limit + " km/h；演示车速已超过该限制。"; color = Coral; }
        else if (trainingRain)
        { title = "雨天提醒 · 提前减速并留足间距"; message = "限速不是目标速度。雨天、低能见度或湿滑路面，应结合现场情况进一步减速。"; color = Amber; }
        else
        { title = "速度范围内 · 继续观察周围环境"; message = "当前演示车速未超 " + limit + " km/h。仍需关注行人、转弯、路口及现场交通标志。"; color = Accent; }
        if ((trainingPedestrian || trainingEmergency) && trainingSpeed > limit) message += " 同时已超过 " + limit + " km/h 限速，请立即减速。";
        mobilityTrainingTitle.text = title; mobilityTrainingTitle.color = color; mobilityTrainingDetail.text = message;
    }

    void UpdateMobilityUI()
    {
        if (page != 5 || mobility == null || Time.unscaledTime < nextMobilityUpdate) return;
        nextMobilityUpdate = Time.unscaledTime + 0.5f;
        if (mobilityTab != 0) return;
        var snapshot = mobility.Snapshot;
        if (snapshot == null) return;
        if (mobilityConnection != null) mobilityConnection.text = snapshot.IsDemo ? "场景演示 · 未接入校园实时路况、车位或车端数据" : snapshot.Notice;
        if (mobilityClock != null) mobilityClock.text = snapshot.IsDemo ? "演示时钟  " + TimeSpan.FromSeconds(mobility.DemoElapsedSeconds).ToString(@"mm\:ss") + "  ·  " + (mobility.IsDemoPaused ? "已暂停" : "运行中") : snapshot.TimeLabel;
        if (mobilityMap != null) mobilityMap.SetAnimating(snapshot.IsDemo && !mobility.IsDemoPaused);
        if (mobilityPauseText != null) mobilityPauseText.text = mobility.IsDemoPaused ? "继续演示" : "暂停演示";
        float totalPressure = 0; foreach (var road in snapshot.Roads) totalPressure += road.PressurePercent;
        if (mobilityRoadValue != null) mobilityRoadValue.text = snapshot.Roads.Count > 0 ? Mathf.RoundToInt(totalPressure / snapshot.Roads.Count) + " / 100" : "暂无数据";
        int available = 0; foreach (var area in snapshot.ParkingAreas) available += area.AvailableSpaces;
        if (mobilityParkingValue != null) mobilityParkingValue.text = snapshot.ParkingAreas.Count > 0 ? available + " 个" : "暂无数据";
        if (mobilityEventValue != null) mobilityEventValue.text = snapshot.Events.Count + " 条";
        for (int i = 0; i < mobilityParkingTexts.Count; i++)
        {
            if (i >= snapshot.ParkingAreas.Count) { mobilityParkingTexts[i].text = "暂无数据"; mobilityParkingBars[i].sizeDelta = new Vector2(0, 5); continue; }
            var area = snapshot.ParkingAreas[i];
            mobilityParkingTexts[i].text = area.Name + "   ·   余 " + area.AvailableSpaces + " / " + area.Capacity;
            float ratio = area.Capacity > 0 ? (float)area.OccupiedSpaces / area.Capacity : 0;
            mobilityParkingBars[i].sizeDelta = new Vector2(497 * Mathf.Clamp01(ratio), 5);
            mobilityParkingBars[i].GetComponent<Image>().color = ratio > 0.9f ? Coral : ratio > 0.7f ? Amber : Accent;
        }
        if (snapshot.Roads.Count > 0 && mobilityZoneTitle != null)
        {
            var road = snapshot.Roads[Mathf.Min(mobilityZone, snapshot.Roads.Count - 1)];
            mobilityZoneTitle.text = mobilityZones[mobilityZone] + " · " + road.Status;
            mobilityZoneDetail.text = road.Detail;
        }
        if (mobilityEventTitle != null)
        {
            mobilityEventTitle.text = snapshot.Events.Count > 0 ? snapshot.Events[0].Title : "暂无场景事件";
            mobilityEventDetail.text = snapshot.Events.Count > 0 ? snapshot.Events[0].Detail : "出行前请查看校方临时通知。";
        }
        if (mobilityAdvice != null) mobilityAdvice.text = snapshot.Advice.Count > 0 ? snapshot.Advice[0].Detail : "遵守现场标志与临时交通安排。";
        for (int i = 0; i < mobilityMapLabels.Count; i++) mobilityMapLabels[i].color = i == mobilityZone ? Accent : White;
    }
}
