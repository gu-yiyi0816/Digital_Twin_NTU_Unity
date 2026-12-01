using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

[Serializable] public class TwinComparisonRow
{
    public int seed,arrivalsDifference,unfinishedDifference,notDepartedDifference;
    public bool pairValid,completedCohortKnown,completedCohortsEqual,completedMeansComparable;
    public float durationDifference;
}
[Serializable] public class TwinComparison
{
    public string scenarioId;
    public float observationSeconds;
    public TwinResult baseline,candidate;
    public TwinComparisonRow[] items;
}

/// <summary>Research UI with separate SUMO truth and RGB image-analysis measurements.</summary>
public sealed class TrafficTwinWorkbench : MonoBehaviour
{
    static readonly Color Ink=new Color32(9,19,30,255),Panel=new Color32(17,32,46,255),Raised=new Color32(26,46,61,255);
    static readonly Color White=new Color32(229,239,246,255),Muted=new Color32(143,167,184,255),Accent=new Color32(85,224,192,255),Amber=new Color32(244,181,100,255);
    TrafficTwinClient client;TrafficTwinWorld world;TrafficTwinSensors sensors;Font font;RectTransform root,mapArea,sensorPanel,sensorBackdrop;
    RawImage sensorPreview;Text sensorTitle,sensorStats,sensorCars,captureStatus,sensorConnection;Button previousSensor,nextSensor,captureButton,openCaptureButton,perceptionToggle;TrafficTwinCapture capture;Button[] sensorShortcuts;
    TrafficTwinPerception perception;TwinVisionOverlay visionOverlay;Text[] trackLabels;Button[] countingLineButtons;Button openAnalysisButton;
    Text statusText,scenarioText,commandText,timeText,counterText,speedText,qualityText,selectionText,historyText,viewText,runText;
    Button launchButton,startButton,pauseButton,stepButton,resetButton,stopButton,followButton,sensorButton;
    Button[] scenarioButtons,strategyButtons,speedButtons;InputField seedInput;
    string scenario="daily",strategy="baseline";float speed=10,nextRefresh;int evidenceTab;bool recordTrajectories,sumoGui;Button trajectoryButton,sumoGuiButton;
    Button pairButton,pairReportButton;
    RectTransform pairPanel;
    Text pairStatus,pairFootnote;
    readonly Text[] pairValues=new Text[3];
    readonly RectTransform[] pairProgress=new RectTransform[2];
    TwinComparison archivedPair;
    string archivedPairFile;
    RectTransform benchmarkPanel,benchmarkCards;
    Text benchmarkSource;
    readonly Text[] benchmarkValues=new Text[4],benchmarkDetails=new Text[4];
    readonly Button[] evidenceTabs=new Button[4];
    // Unity fills these signed-off report fields from JSON.
#pragma warning disable 0649
    [Serializable] sealed class PublishedAssessment {public string state;public AssessmentChecks checks;}
    [Serializable] sealed class AssessmentChecks {public PassedImageAudit imageAudit;}
    [Serializable] sealed class PassedImageAudit {public string status,report,manifest;public int checks,errors;}
    [Serializable] sealed class SavedAssessment {public string status,manifest;public int schemaVersion,checks,errors;public AssessmentMetrics metrics;}
    [Serializable] sealed class AssessmentSequence {public string siteId;public SequenceFrame[] frames;}
    [Serializable] sealed class SequenceFrame {public float simulationTime;}
    [Serializable] sealed class AssessmentMetrics
    {
        public int frames,sessions,truePositives,falsePositives,falseNegatives,identitySwitches,consecutiveIdentityComparisons;
        public float precision,recall;
        public CrossingReference[] countComparison;
    }
    [Serializable] sealed class CrossingReference
    {
        public string sessionId;
        public int imageTrackerCrossedTotal,visibleInstanceCrossedTotal;
    }
#pragma warning restore 0649
    readonly string[] scenarioIds={"daily","peak","event"};
    readonly string[] scenarioNames={"日常通行","集中到校","局部道路受限"};
    readonly string[] scenarioDetails={"低流量合成需求\n检查同步、路径与车辆生命周期","较高流量合成需求\n观察积压、行程时间与排空过程","共同瓶颈条件\n150–450 秒施加相同的道路限速"};
    readonly float[] speeds={1,10,30,100};
    public TrafficTwinClient Client=>client;
    public TrafficTwinWorld World=>world;
    public TrafficTwinSensors Sensors=>sensors;
    public TrafficTwinCapture Capture=>capture;
    public TrafficTwinPerception Perception=>perception;
    void Start()
    {
        Application.targetFrameRate=60;
        client=GetComponent<TrafficTwinClient>();world=GetComponent<TrafficTwinWorld>();sensors=GetComponent<TrafficTwinSensors>();font=Resources.Load<Font>("SmartCampus/NotoSansCJKsc-Regular")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        capture=GetComponent<TrafficTwinCapture>();perception=GetComponent<TrafficTwinPerception>();
        if(FindObjectOfType<EventSystem>()==null)new GameObject("Research EventSystem",typeof(EventSystem),typeof(StandaloneInputModule));
        var go=new GameObject("Traffic Research UI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));go.layer=5;go.transform.SetParent(transform,false);
        var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=1100;
        var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
        root=go.GetComponent<RectTransform>();Build();if(perception!=null)perception.ResultChanged+=RefreshSensors;Refresh();
    }
    RectTransform Rect(Transform parent,string name,float x,float y,float w,float h)
    {
        var go=new GameObject(name,typeof(RectTransform));go.layer=5;go.transform.SetParent(parent,false);var rt=go.GetComponent<RectTransform>();
        rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=new Vector2(x,-y);rt.sizeDelta=new Vector2(w,h);return rt;
    }
    RectTransform Box(Transform parent,string name,float x,float y,float w,float h,Color color)
    {var rt=Rect(parent,name,x,y,w,h);rt.gameObject.AddComponent<Image>().color=color;return rt;}
    Text Label(Transform parent,string name,string value,float x,float y,float w,float h,int size,Color color)
    {
        var rt=Rect(parent,name,x,y,w,h);var text=rt.gameObject.AddComponent<Text>();text.font=font;text.text=value;text.fontSize=size;text.color=color;
        text.raycastTarget=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Truncate;text.supportRichText=false;return text;
    }
    Button Button(Transform parent,string name,string value,float x,float y,float w,float h,Action action,bool accent=false)
    {
        var rt=Box(parent,name,x,y,w,h,accent?Accent:Raised);var b=rt.gameObject.AddComponent<Button>();var colors=b.colors;
        colors.highlightedColor=new Color(.8f,1,1);colors.pressedColor=new Color(.6f,.85f,.85f);colors.disabledColor=new Color(.4f,.48f,.52f,.6f);b.colors=colors;
        var text=Label(rt,"Label",value,8,0,w-16,h,18,accent?Ink:White);text.alignment=TextAnchor.MiddleCenter;
        b.onClick.AddListener(()=>action());return b;
    }
    void Build()
    {
        // Background panels leave a genuine interactive 3D viewport in the centre.
        Box(root,"Header",0,0,1920,122,Ink);Box(root,"Left margin",0,122,348,958,Ink);Box(root,"Right margin",1564,122,356,958,Ink);
        Box(root,"View heading",348,122,1216,42,Ink);Box(root,"Footer",348,828,1216,252,Ink);
        Label(root,"Brand","NTU  /  MOBILITY LAB",26,18,690,29,20,Accent);
        Label(root,"Title","数字孪生交通研究平台",24,48,900,54,36,White);
        Label(root,"Subtitle","啬园校区试验场  ·  Unity × SUMO / TraCI  ·  可复现实验",680,59,660,38,19,Muted);
        statusText=Label(root,"Service status","本地服务未连接",1380,26,510,38,20,Accent);
        runText=Label(root,"Run ID","尚未开始实验",1380,65,510,32,15,Muted);
        var control=Box(root,"Experiment controls",24,140,300,906,Panel);
        Label(control,"Section","01  实验配置",20,14,260,36,22,White);
        Label(control,"Scenario label","情景 / 合成车流",20,57,260,30,16,Muted);
        scenarioButtons=new Button[3];
        for(int i=0;i<3;i++){int index=i;scenarioButtons[i]=Button(control,"Scenario "+scenarioIds[i],scenarioNames[i],20,95+i*46,260,38,()=>{scenario=scenarioIds[index];Refresh();});}
        scenarioText=Label(control,"Scenario detail","",20,238,260,108,16,Muted);
        Label(control,"Strategy label","路径策略 / 同输入配对比较",20,350,260,28,16,Muted);
        strategyButtons=new[]{Button(control,"Baseline","固定路径",20,387,125,40,()=>{strategy="baseline";Refresh();}),Button(control,"Reroute","旅行时间绕行",155,387,125,40,()=>{strategy="travel_time_reroute";Refresh();})};
        Label(control,"Strategy note","绕行每 30 秒更新；配置下轮生效",20,438,260,30,14,Muted);
        trajectoryButton=Button(control,"Trajectory recording","轨迹采样：关闭",20,470,125,30,()=>{recordTrajectories=!recordTrajectories;Refresh();});
        // Opens the official SUMO GUI for the next run; both views advance on the same TraCI steps.
        sumoGuiButton=Button(control,"SUMO GUI","SUMO 界面：关闭",155,470,125,30,()=>{sumoGui=!sumoGui;Refresh();});
        trajectoryButton.GetComponentInChildren<Text>().fontSize=sumoGuiButton.GetComponentInChildren<Text>().fontSize=13;
        Label(control,"Seed label","随机种子",20,510,102,38,17,White);
        var field=Box(control,"Seed input",130,505,150,42,Raised);seedInput=field.gameObject.AddComponent<InputField>();
        var seedText=Label(field,"Seed text","20261105",12,0,126,42,20,White);seedText.alignment=TextAnchor.MiddleLeft;seedInput.textComponent=seedText;seedInput.contentType=InputField.ContentType.IntegerNumber;seedInput.characterLimit=9;seedInput.text="20261105";
        Label(control,"Speed label","仿真倍率",20,560,260,28,16,Muted);speedButtons=new Button[4];
        for(int i=0;i<4;i++){int index=i;speedButtons[i]=Button(control,"Speed "+speeds[i],speeds[i]+"×",20+i*67,599,59,38,()=>{speed=speeds[index];if(IsActive())Command("speed");Refresh();});speedButtons[i].GetComponentInChildren<Text>().fontSize=16;}
        launchButton=Button(control,"Launch service","连接 / 启动实验服务",20,659,260,43,()=>client.LaunchService());
        startButton=Button(control,"Start experiment","开始实验",20,713,260,48,()=>Command("start"),true);
        pauseButton=Button(control,"Pause resume","暂停",20,774,125,42,()=>Command(client.State?.status=="paused"?"resume":"pause"));
        stepButton=Button(control,"Single step","单步 +1 秒",155,774,125,42,()=>Command("step"));
        resetButton=Button(control,"New experiment","重新实验",20,831,125,42,()=>Command("reset"));
        stopButton=Button(control,"Stop experiment","结束并保存",155,831,125,42,()=>Command("stop"));

        viewText=Label(root,"View title","02  路网与车辆 / 等待本地模型",348,126,760,32,18,White);
        Label(root,"Simulation source","模型计算 · 非实时监测",1278,127,286,30,16,Amber);
        mapArea=Rect(root,"Research viewport",348,164,1216,664);
        sensorBackdrop=Box(mapArea,"Control centre backdrop",0,0,1216,664,Ink);sensorBackdrop.gameObject.SetActive(false);
        // Only compact controls capture pointer events; the rest of the viewport remains usable.
        Button(mapArea,"Overview","总览",16,16,90,36,()=>{HideSensors();world.Overview();});Button(mapArea,"Top view","俯视",116,16,90,36,()=>{HideSensors();world.TopView();});
        Button(mapArea,"Buildings","建筑参考",216,16,112,36,()=>world.ToggleBuildings());
        sensorButton=Button(mapArea,"Roadside sensing","感知控制中心",340,16,152,36,()=>ShowSensors());
        sensorShortcuts=new Button[6];for(int i=0;i<sensorShortcuts.Length;i++){int index=i;sensorShortcuts[i]=Button(mapArea,"Sensor shortcut "+i,"镜头 "+(i+1).ToString("00"),504+i*114,16,106,36,()=>ShowSensors(index));}
        Label(mapArea,"Road legend","路段均速：橙 / 慢行  —  青 / 通畅   ·   灰 / 无车辆",16,576,790,27,16,White);
        Label(mapArea,"View controls","右键旋转 · 中键平移 · 滚轮缩放 · 点击车辆查看与跟随",16,609,850,27,15,Muted);
        Label(mapArea,"Model caution","建筑配准待校准 · 4.5 m 示意车体",798,613,400,28,14,Muted);
        BuildSensorPanel();

        var monitor=Box(root,"Live monitor",1588,140,308,906,Panel);
        Label(monitor,"Section","03  实验观测",20,14,268,36,22,White);
        timeText=Label(monitor,"Time","0 s",20,59,268,58,26,Accent);
        counterText=Label(monitor,"Vehicle accounting","计划需求  —\n已出发  —\n已到达  —\n仍在途  —\n未出发  —",20,125,268,205,21,White);
        Box(monitor,"Divider",20,344,268,1,Raised);
        speedText=Label(monitor,"Network indicators","当前均速  —\n当前平均停车等待  —",20,365,268,100,19,White);
        qualityText=Label(monitor,"Quality counters","异常传送  0\n碰撞事件  0",20,477,268,70,17,Muted);
        Box(monitor,"Divider 2",20,563,268,1,Raised);
        Label(monitor,"Selection title","车辆检查器",20,582,268,34,21,White);
        selectionText=Label(monitor,"Selected vehicle","点击地图中的车辆，或选择当前列表中的第一辆。",20,630,268,156,16,Muted);
        Button(monitor,"Select vehicle","选择一辆",20,801,126,40,()=>world.SelectFirst());
        followButton=Button(monitor,"Follow vehicle","跟随 / 解除",158,801,130,40,()=>{world.FollowSelected();FocusSumoGui();});
        Label(monitor,"Signals note","中性标记表示信号路口位置。\n方向相位请查看原始快照。",20,853,268,46,13,Muted);

        var evidence=Box(root,"Evidence and history",348,850,1216,196,Panel);
        evidenceTabs[0]=Button(evidence,"Protocol tab","实验说明",16,12,114,34,()=>{evidenceTab=0;Refresh();});
        evidenceTabs[1]=Button(evidence,"History tab","运行记录",142,12,114,34,()=>{evidenceTab=1;Refresh();});
        evidenceTabs[2]=Button(evidence,"Comparison tab","策略对照",268,12,114,34,ShowComparison);
        evidenceTabs[3]=Button(evidence,"Perception benchmark tab","感知评测",394,12,114,34,ShowPerceptionBenchmark);
        Button(evidence,"Open output","打开结果目录",1038,12,162,34,()=>OpenFolder(client.ResultsFolder));
        historyText=Label(evidence,"Evidence detail","",20,60,1176,101,16,Muted);
        BuildPairPanel(evidence);
        benchmarkPanel=Rect(evidence,"Saved perception benchmark",16,54,1184,132);
        benchmarkSource=Label(benchmarkPanel,"Sample scope","",0,0,1184,30,18,White);
        benchmarkCards=Rect(benchmarkPanel,"Metrics",0,35,1184,97);
        var titles=new[]{"检测精确率","检测召回率","过线次数","跟踪身份切换"};
        for(int i=0;i<titles.Length;i++)
        {
            var card=Box(benchmarkCards,titles[i],i*298,0,288,94,Raised);
            var title=Label(card,"Metric",titles[i],12,4,264,27,16,Muted);
            benchmarkValues[i]=Label(card,"Value","",12,30,264,36,24,Accent);
            benchmarkDetails[i]=Label(card,"Detail","",12,67,264,24,15,White);
            // The CJK font has tall line metrics. Keep single-line text centred in
            // each row even when the actual glyph is shorter than its line box.
            foreach(var row in new[]{title,benchmarkValues[i],benchmarkDetails[i]})
            {
                row.alignment=TextAnchor.MiddleLeft;
                row.horizontalOverflow=HorizontalWrapMode.Overflow;
                row.verticalOverflow=VerticalWrapMode.Overflow;
            }
        }
        benchmarkPanel.gameObject.SetActive(false);
        commandText=Label(root,"Command status","",348,1050,1540,28,15,Accent);
    }
    void Update(){if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.25f;Refresh();}}
    void LateUpdate()
    {if(mapArea==null||world==null)return;var corners=new Vector3[4];mapArea.GetWorldCorners(corners);world.SetViewport(new Rect(corners[0].x/Screen.width,corners[0].y/Screen.height,(corners[2].x-corners[0].x)/Screen.width,(corners[2].y-corners[0].y)/Screen.height));}
    bool IsActive()=>client.State!=null&&(client.State.status=="running"||client.State.status=="paused");
    bool PairActive=>client.State?.pair?.status=="running";
    void Command(string action)
    {
        if(PairActive)return;
        int seed;if(!int.TryParse(seedInput.text,out seed)||seed<0){commandText.text="随机种子需要为 0 至 999999999 的整数。";return;}
        client.Send(new TwinCommand{action=action,scenarioId=scenario,strategy=strategy,seed=seed,speedMultiplier=speed,steps=1,recordTrajectories=recordTrajectories,sumoGui=sumoGui});
    }
    // In SUMO GUI runs, the official view tracks the vehicle that the workbench follows.
    void FocusSumoGui()
    {
        if(client.State==null||!client.State.sumoGui||!IsActive())return;
        client.Send(new TwinCommand{action="gui_focus",vehicleId=world.Following?world.SelectedId:""});
    }
    public void Configure(string scenarioId,string policy,int seed,float multiplier)
    {scenario=scenarioId;strategy=policy;seedInput.text=seed.ToString();speed=multiplier;Refresh();}
    public void Execute(string action){Command(action);}
    void Refresh()
    {
        if(statusText==null)return;var state=client.State;bool active=IsActive(),ready=client.Connected&&!client.CommandPending;
        trajectoryButton.GetComponentInChildren<Text>().text=recordTrajectories?"轨迹采样：每 1 秒":"轨迹采样：关闭";
        sumoGuiButton.GetComponentInChildren<Text>().text=sumoGui?"SUMO 界面：开启":"SUMO 界面：关闭";
        statusText.text=(client.Stale?"数据已过期 · ":"")+client.ConnectionMessage;statusText.color=client.Stale?Amber:Accent;
        int currentScenario=state==null?-1:Array.IndexOf(scenarioIds,state.scenarioId);
        runText.text=state==null||string.IsNullOrEmpty(state.runId)?"尚未开始实验":(currentScenario<0?state.scenarioId:scenarioNames[currentScenario])+" / "+(state.strategy=="baseline"?"固定路径":"旅行时间绕行")+" / 种子 "+state.seed;
        bool manual=ready&&!PairActive;
        launchButton.interactable=!client.Connected;startButton.interactable=manual&&!active;pauseButton.interactable=manual&&active;
        pauseButton.GetComponentInChildren<Text>().text=state?.status=="paused"?"继续":"暂停";stepButton.interactable=manual&&state?.status=="paused";
        resetButton.interactable=manual&&state!=null&&!string.IsNullOrEmpty(state.runId);stopButton.interactable=manual&&active;followButton.interactable=world.SelectedVehicle!=null;
        seedInput.interactable=trajectoryButton.interactable=sumoGuiButton.interactable=!PairActive;
        foreach(var button in scenarioButtons)button.interactable=!PairActive;
        foreach(var button in strategyButtons)button.interactable=!PairActive;
        foreach(var button in speedButtons)button.interactable=!PairActive;
        for(int i=0;i<scenarioButtons.Length;i++)scenarioButtons[i].GetComponent<Image>().color=scenario==scenarioIds[i]?new Color32(34,95,93,255):Raised;
        string visibleStrategy=PairActive?state.strategy:strategy;
        float visibleSpeed=PairActive?state.speedMultiplier:speed;
        strategyButtons[0].GetComponent<Image>().color=visibleStrategy=="baseline"?new Color32(34,95,93,255):Raised;
        strategyButtons[1].GetComponent<Image>().color=visibleStrategy=="travel_time_reroute"?new Color32(34,95,93,255):Raised;
        for(int i=0;i<speeds.Length;i++)speedButtons[i].GetComponent<Image>().color=Mathf.Approximately(visibleSpeed,speeds[i])?new Color32(34,95,93,255):Raised;
        int index=Array.IndexOf(scenarioIds,scenario);if(index<0)index=0;
        var config=Array.Find(client.Scenarios,x=>x.id==scenario);
        scenarioText.text=scenarioDetails[index]+(config!=null?"\n"+config.plannedDemandCount+" 辆 · "+config.end.ToString("0")+" 秒":"\n等待读取情景参数");
        string stateLabel=state==null?"就绪":state.status=="running"?"运行中":state.status=="paused"?"已暂停":state.status=="completed"?"已完成":state.status=="stopped"?"已结束":state.status=="error"?"运行错误":state.status=="starting"?"正在准备":"就绪";
        timeText.text=(state?.simulationTime??0).ToString("0.0")+" s  /  "+stateLabel;
        if(state!=null)
        {
            counterText.text="计划需求  "+state.plannedDemandCount+"\n已出发      "+state.departedCount+"\n已到达      "+state.arrivedCount+"\n仍在途      "+state.activeVehicleCount+"\n未出发      "+state.notDepartedCount;
            speedText.text="当前均速  "+(state.activeVehicleCount>0?(state.meanSpeed*3.6f).ToString("0.0")+" km/h":"—")+"\n平均停车等待  "+(state.activeVehicleCount>0?state.currentMeanWaitingSeconds.ToString("0.0")+" s":"—")+"\n待插入  "+state.pendingInsertionCount;
            qualityText.text="异常传送  "+state.teleportStartedCount+"\n碰撞事件  "+state.collidingVehicleEvents;
        }
        viewText.text="02  "+(sensors!=null&&sensors.Active?"交通感知控制中心":world.ViewDescription)+"  /  "+(client.Network==null?"等待路网":client.Network.edges.Length+" 条道路边")+"  /  "+world.RenderedVehicleCount+" 辆可视车辆";
        sensorButton.interactable=!PairActive;
        for(int i=0;i<sensorShortcuts.Length;i++){sensorShortcuts[i].interactable=!PairActive&&sensors!=null&&sensors.Ready&&i<sensors.Sites.Length;sensorShortcuts[i].GetComponent<Image>().color=sensors!=null&&sensors.Active&&sensors.SelectedIndex==i?new Color32(34,95,93,255):Raised;}
        var selected=world.SelectedVehicle;
        selectionText.text=selected==null?"点击地图中的车辆，或选择当前列表中的第一辆。":"ID  "+selected.id+"\n路段  "+selected.roadId+"\n车道  "+selected.laneId+"\n速度  "+(selected.speed*3.6f).ToString("0.0")+" km/h\n累计停车等待  "+selected.accumulatedWaitingTime.ToString("0.0")+" s";
        historyText.gameObject.SetActive(evidenceTab<2);
        benchmarkPanel.gameObject.SetActive(evidenceTab==3);
        pairPanel.gameObject.SetActive(evidenceTab==2);
        pairButton.gameObject.SetActive(evidenceTab==2);
        pairReportButton.gameObject.SetActive(evidenceTab==2);
        if(evidenceTab==2)RefreshPair(state,ready);
        for(int tab=0;tab<evidenceTabs.Length;tab++)
            evidenceTabs[tab].GetComponent<Image>().color=tab==evidenceTab?new Color32(34,95,93,255):Raised;
        if(evidenceTab==0)historyText.text="实验输入：恢复路网 + 合成车辆需求。默认对比固定路径与旅行时间绕行；每次运行单独保存种子、输入哈希及结果。\n结果解释：同时查看到达、在途、未出发和异常；完成车辆的平均行程时间不能代表全部需求。\n当前边界：校园尺度研究原型，路网、信号与需求尚未按实测校准；未连接校方安保、停车或城市实时系统。";
        else if(evidenceTab==1)
        {
            string rows="最近完成 / 停止的实验    |    场景 · 策略 · 种子    |    已到达 / 在途 / 未出发    |    完成车辆平均行程";
            int count=Mathf.Min(3,client.Results.Length);
            for(int i=0;i<count;i++){var r=client.Results[i];rows+="\n"+r.runId+"   "+r.scenarioId+" · "+(r.strategy=="baseline"?"固定":"绕行")+" · "+r.seed+"   "+r.arrivedCount+" / "+r.activeVehicleCount+" / "+r.notDepartedCount+"   "+(r.completedMetricsValid?r.meanCompletedDuration.ToString("0.0")+" s":"—");}
            if(count==0)rows+="\n尚无已保存的实验。结束运行后将显示记录。";historyText.text=rows;
        }
        commandText.text=client.CommandPending?"正在执行实验命令…":client.CommandMessage;
        RefreshSensors();
    }
    void BuildSensorPanel()
    {
        sensorPanel=Box(mapArea,"Virtual roadside sensing",8,64,1200,586,Panel);
        previousSensor=Button(sensorPanel,"Previous sensor","上一站",12,12,98,36,()=>sensors.Select(sensors.SelectedIndex-1));
        nextSensor=Button(sensorPanel,"Next sensor","下一站",1090,12,98,36,()=>sensors.Select(sensors.SelectedIndex+1));
        sensorTitle=Label(sensorPanel,"Sensor title","等待研究观察点",126,12,816,38,19,White);
        openAnalysisButton=Button(sensorPanel,"Open image analysis records","分析记录",954,12,122,36,()=>OpenFolder(perception.LastExportDirectory));
        var preview=Rect(sensorPanel,"Camera preview",12,62,810,456);sensorPreview=preview.gameObject.AddComponent<RawImage>();sensorPreview.raycastTarget=false;sensorPreview.color=Ink;
        var overlay=Rect(preview,"Image analysis overlays",0,0,810,456);visionOverlay=overlay.gameObject.AddComponent<TwinVisionOverlay>();visionOverlay.raycastTarget=false;
        trackLabels=new Text[32];for(int i=0;i<trackLabels.Length;i++){trackLabels[i]=Label(preview,"Track identity "+i,"",0,0,105,22,14,Accent);trackLabels[i].gameObject.SetActive(false);}
        Box(sensorPanel,"Preview caption background",12,62,810,80,new Color(0.035f,.075f,.11f,.86f));
        Box(sensorPanel,"Capture caption background",12,478,810,40,new Color(0.035f,.075f,.11f,.86f));
        Label(sensorPanel,"Preview source","RGB 图像检测 / 局部轨迹 ID · 黄色虚线为双向计数线",26,76,740,30,16,Accent);
        sensorConnection=Label(sensorPanel,"Virtual camera link","",26,109,770,26,14,White);
        sensorStats=Label(sensorPanel,"Sensor parameters","",842,67,340,180,18,White);
        sensorCars=Label(sensorPanel,"Sensor vehicles","",842,251,340,105,15,Muted);
        countingLineButtons=new Button[3];float[] linePositions={.35f,.55f,.75f};string[] lineNames={"计数线 上","计数线 中","计数线 下"};
        for(int i=0;i<3;i++){float value=linePositions[i];countingLineButtons[i]=Button(sensorPanel,"Counting line "+i,lineNames[i],842+i*116,360,108,30,()=>perception.SetCountingLine(value));countingLineButtons[i].GetComponentInChildren<Text>().fontSize=14;}
        Button(sensorPanel,"Camera left","左",842,400,60,30,()=>sensors.AdjustView(-15,0));
        Button(sensorPanel,"Camera right","右",912,400,60,30,()=>sensors.AdjustView(15,0));
        Button(sensorPanel,"Camera up","抬",982,400,60,30,()=>sensors.AdjustView(0,-10));
        Button(sensorPanel,"Camera down","俯",1052,400,60,30,()=>sensors.AdjustView(0,10));
        Button(sensorPanel,"Camera reset","归位",1122,400,60,30,()=>sensors.ResetView());
        perceptionToggle=Button(sensorPanel,"Image analysis enabled","图像分析：开启",842,442,164,36,()=>{perception.EnablePerception(!perception.Enabled);if(perception.Enabled)speed=1;});
        Button(sensorPanel,"Reset image statistics","重置统计",1018,442,164,36,()=>perception.ResetStatistics());
        captureButton=Button(sensorPanel,"Export perception sample","导出 RGB + 实例标注",842,488,232,36,()=>world.WithStableCameraRoads(()=>capture.CaptureDataset()),true);
        openCaptureButton=Button(sensorPanel,"Open sample folder","打开",1082,488,100,36,()=>OpenFolder(capture.LastCaptureDirectory));
        captureStatus=Label(sensorPanel,"Capture status","暂停后可导出同帧图像与标注",26,486,780,28,15,White);
        Label(sensorPanel,"Sensor limitation","图像基线：静态背景差分 + 多目标关联；只分析 RGB 像素，不读取车辆真值。拥挤 / 遮挡可能合并目标；不是语义分类模型。\n计数按当前镜头与姿态会话累计，换镜头 / 调整视角或计数线会重置；ID 不跨镜头。建议 1× 验证，分析记录自动保存。",14,532,1170,48,15,Muted);
        sensorPanel.gameObject.SetActive(false);
    }
    public void ShowSensors(int index=-1)
    {if(sensors==null)return;sensors.SetActive(true);if(index>=0)sensors.Select(index);if(perception!=null&&!perception.Enabled){perception.EnablePerception(true);speed=1;}sensorBackdrop.gameObject.SetActive(true);sensorPanel.gameObject.SetActive(true);RefreshSensors();}
    public void HideSensors(){if(sensors!=null)sensors.SetActive(false);if(sensorPanel!=null)sensorPanel.gameObject.SetActive(false);if(sensorBackdrop!=null)sensorBackdrop.gameObject.SetActive(false);}
    public void RefreshSensorDisplay(){RefreshSensors();}
    void OnDestroy(){if(perception!=null)perception.ResultChanged-=RefreshSensors;}
    void RefreshSensors()
    {
        if(sensors==null||sensorPanel==null||!sensors.Active)return;
        var result=perception!=null&&perception.Enabled?perception.LatestResult:null;
        sensorPreview.texture=result!=null?perception.ResultImage:sensors.Preview;sensorPreview.color=sensorPreview.texture==null?Ink:Color.white;var site=sensors.SelectedSite;
        bool ready=site!=null;previousSensor.interactable=ready&&sensors.SelectedIndex>0;nextSensor.interactable=ready&&sensors.SelectedIndex+1<sensors.Sites.Length;
        sensorConnection.text=result!=null?(perception.ResultStale?"分析帧已过期 · ":result.trackingResetForGap?"采样跳跃 / 已重置轨迹 · ":"同帧图像与结果 · ")+"t="+result.simulationTime.ToString("0.0")+" s / #"+result.frame+" · "+result.processingMs.ToString("0.0")+" ms"+(client.State!=null&&client.State.speedMultiplier>1?" · 建议 1×":""):perception!=null?perception.Status:"图像分析组件尚未就绪";
        visionOverlay.SetResult(result);RefreshTrackLabels(result);
        perceptionToggle.GetComponentInChildren<Text>().text=perception!=null&&perception.Enabled?"图像分析：开启":"图像分析：关闭";
        openAnalysisButton.interactable=perception!=null&&!string.IsNullOrEmpty(perception.LastExportDirectory);
        captureButton.interactable=ready&&capture!=null&&!capture.Busy&&client.State!=null&&(client.State.status=="paused"||client.State.status=="stopped");
        openCaptureButton.interactable=capture!=null&&!string.IsNullOrEmpty(capture.LastCaptureDirectory);
        captureStatus.text=capture!=null&&!string.IsNullOrEmpty(capture.LastMessage)?capture.LastMessage:"暂停后可导出同帧图像与标注";
        if(!ready){sensorTitle.text="等待本地路网与观察点配置";sensorStats.text="连接本地服务后加载虚拟摄像头。";sensorCars.text="";return;}
        sensorTitle.text=(sensors.SelectedIndex+1)+" / "+sensors.Sites.Length+"  "+site.name+"   ·   路口 "+site.junctionId;
        if(result?.stats==null){sensorStats.text="图像检测 / 跟踪 / 计数\n\n"+(perception?.Status??"等待图像分析");sensorCars.text="模型真值（仅参照）\n范围内 "+sensors.InRangeVehicles.Length+" / 视锥内 "+sensors.VisibleVehicles.Length+"\n车辆外观为简化合成模型";return;}
        var stats=result.stats;
        sensorStats.text="图像检测  "+stats.detectionCount+"  / 稳定轨迹  "+stats.confirmedTracks+"\n累计轨迹  "+stats.totalTracks+"\n过线 ↑ "+stats.crossedUp+"  / ↓ "+stats.crossedDown+"\n近 "+stats.flowWindowSeconds.ToString("0")+" 仿真秒过线  "+stats.flowLast60SimSeconds+"\n目标画面占用  "+stats.occupancyPercent.ToString("0.0")+"%\n图像静止轨迹  "+stats.stoppedTracks;
        string values="局部轨迹 / 不关联 SUMO 身份";int count=Mathf.Min(2,result.tracks?.Length??0);
        for(int i=0;i<count;i++){var track=result.tracks[i];values+="\n#"+track.id+"  "+(track.confirmed?"稳定":"候选")+" · 持续 "+track.ageSeconds.ToString("0.0")+" s";}
        values+="\n真值参照：视锥内 "+sensors.VisibleVehicles.Length+"（含遮挡）";sensorCars.text=values;
    }
    void RefreshTrackLabels(TwinVisionResult result)
    {
        int count=Mathf.Min(trackLabels.Length,result?.tracks?.Length??0);
        for(int i=0;i<trackLabels.Length;i++)
        {
            var label=trackLabels[i];label.gameObject.SetActive(i<count);if(i>=count)continue;var track=result.tracks[i];
            label.text="#"+track.id+(track.confirmed?"":" · 候选");label.color=track.confirmed?Accent:Amber;
            label.rectTransform.anchoredPosition=new Vector2(Mathf.Clamp(track.x/result.width*810,0,705),-Mathf.Clamp(track.y/result.height*456-22,0,434));
        }
    }
    void BuildPairPanel(Transform evidence)
    {
        pairButton=Button(evidence,"Run or cancel pair","开始配对",544,12,158,34,TogglePair,true);
        pairReportButton=Button(evidence,"Open pair report","打开配对报告",716,12,173,34,OpenPairReport);
        pairPanel=Rect(evidence,"Strategy comparison",16,54,1184,132);
        pairStatus=PairLabel(pairPanel,"Pair status","",0,0,1184,28,18,White);
        var titles=new[]{"固定路径","旅行时间绕行","同窗差值 · 绕行减固定"};
        for(int i=0;i<titles.Length;i++)
        {
            var card=Box(pairPanel,titles[i],i*398,32,388,65,Raised);
            PairLabel(card,"Policy",titles[i],12,3,364,25,16,Muted);
            pairValues[i]=PairLabel(card,"Numbers","",12,30,364,28,17,i==2?Accent:White);
            if(i<2)pairProgress[i]=Box(card,"Progress",0,62,0,3,Accent);
        }
        pairFootnote=PairLabel(pairPanel,"Comparison scope","",0,103,1184,27,15,Muted);
    }

    Text PairLabel(Transform parent,string name,string value,float x,float y,float w,float h,int size,Color color)
    {
        var label=Label(parent,name,value,x,y,w,h,size,color);
        label.alignment=TextAnchor.MiddleLeft;
        label.verticalOverflow=VerticalWrapMode.Overflow;
        return label;
    }

    public void ShowComparison()
    {
        evidenceTab=2;
        archivedPair=null;archivedPairFile=null;
        try
        {
            var reports=new DirectoryInfo(Path.Combine(client.Config.workspace,"reports"));
            if(reports.Exists)
            {
                var folders=reports.GetDirectories("paired_*");
                Array.Sort(folders,(a,b)=>string.CompareOrdinal(b.Name,a.Name));
                foreach(var directory in folders)
                {
                    var file=Path.Combine(directory.FullName,"comparison.json");
                    if(!File.Exists(file))continue;
                    var value=JsonUtility.FromJson<TwinComparison>(File.ReadAllText(ReportPath(reports.FullName,file)));
                    if(value?.items==null||value.items.Length==0)continue;
                    archivedPair=value;archivedPairFile=file;
                    break;
                }
            }
        }
        catch(Exception error) when(error is IOException||error is ArgumentException||error is UnauthorizedAccessException) { }
        Refresh();
    }

    void TogglePair()
    {
        if(PairActive)
        {
            client.Send(new TwinCommand{action="pair_cancel",pairId=client.State.pair.id});
            return;
        }
        if(IsActive()||!int.TryParse(seedInput.text,out int seed)||seed<0)return;
        HideSensors();
        if(perception.Enabled)perception.EnablePerception(false);
        client.Send(new TwinCommand{action="pair_start",scenarioId=scenario,seed=seed,recordTrajectories=recordTrajectories});
    }

    void RefreshPair(TwinState state,bool ready)
    {
        var pair=state?.pair;
        if(string.IsNullOrEmpty(pair?.id))pair=null;
        bool running=pair?.status=="running";
        pairButton.GetComponentInChildren<Text>().text=running?"取消配对":"开始配对";
        pairButton.interactable=ready&&(running||(!IsActive()&&int.TryParse(seedInput.text,out int seed)&&seed>=0));
        pairReportButton.interactable=PairReportFile()!=null;
        var archived=pair==null?archivedPair:null;
        var baseline=RunWithId(pair?.baseline??archived?.baseline);
        var candidate=RunWithId(pair?.candidate??archived?.candidate);
        bool detailedArchive=archived!=null&&baseline!=null&&candidate!=null;
        var row=pair?.status=="completed"?pair.comparison:detailedArchive?archived.items[0]:null;
        string selectedScenario=pair?.scenarioId??archived?.scenarioId??scenario;
        int nameIndex=Array.IndexOf(scenarioIds,selectedScenario);
        string scenarioName=nameIndex>=0?scenarioNames[nameIndex]:selectedScenario;
        if(pair!=null||detailedArchive)
        {
            int shownSeed=pair?.seed??archived.baseline.seed;
            float seconds=pair?.observationSeconds??archived.observationSeconds;
            pairStatus.text=scenarioName+"  ·  种子 "+shownSeed+"  ·  每轮 "+seconds.ToString("0")+" 秒  ·  "+(pair?.message??"已保存配对");
        }
        else pairStatus.text="按左侧情景与种子，连续运行固定路径和旅行时间绕行（100×）";
        pairStatus.color=pair?.status=="failed"?Amber:White;
        pairValues[0].text=PolicyCounts(baseline);
        pairValues[1].text=PolicyCounts(candidate);
        pairValues[2].text=row!=null&&row.pairValid?PairDelta(row):"—";
        pairProgress[0].SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,baseline!=null?388:0);
        pairProgress[1].SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,candidate!=null?388:0);
        pairFootnote.text="到达、在途与未出发按共同观察窗结算，采用合成车流。";
        if(running)
        {
            int phase=pair.phase=="candidate"?1:0;
            string policy=phase==0?"baseline":"travel_time_reroute";
            float elapsed=state.strategy==policy?Mathf.Clamp(state.simulationTime-pair.observationStart,0,pair.observationSeconds):0;
            float progress=Mathf.Clamp01(elapsed/Mathf.Max(pair.observationSeconds,1));
            pairProgress[phase].SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,388*progress);
            pairValues[phase].text="阶段 "+(phase+1)+" / 2  ·  "+elapsed.ToString("0")+" / "+pair.observationSeconds.ToString("0")+" 秒";
            if(phase==0)pairValues[1].text="等待固定路径完成";
            pairFootnote.text="锁定输入指纹、种子与观察窗。取消后保留已经生成的单次运行记录。";
        }
        else if(row!=null)
        {
            pairFootnote.text=!row.pairValid?"配对质量检查未通过。请结合两次原始记录复核。":row.completedMeansComparable
                ?"完成车辆集合一致，平均行程时间差 "+row.durationDifference.ToString("+0.0;-0.0;0.0")+" 秒（绕行减固定）。"
                :row.completedCohortKnown&&!row.completedCohortsEqual?"完成车辆集合不同。结论以共同观察窗内的到达、在途和未出发为准。"
                :"完成车辆的平均行程时间当前不可配对比较。";
        }
        else if(archived?.items!=null)
        {
            var rows=Array.ConvertAll(archived.items,item=>"种子 "+item.seed+" "+(item.pairValid?PairDelta(item):"无效"));
            pairFootnote.text="历史配对 · "+scenarioName+"   "+string.Join("   /   ",rows);
        }
    }

    static TwinResult RunWithId(TwinResult result)=>string.IsNullOrEmpty(result?.runId)?null:result;
    static string PolicyCounts(TwinResult result)=>result==null?"—":"到达 "+result.arrivedCount+"  ·  在途 "+result.activeVehicleCount+"  ·  未出发 "+result.notDepartedCount;
    static string PairDelta(TwinComparisonRow row)=>"到达 "+row.arrivalsDifference.ToString("+0;-0;0")+"  ·  在途 "+row.unfinishedDifference.ToString("+0;-0;0")+"  ·  未出发 "+row.notDepartedDifference.ToString("+0;-0;0");

    string PairReportFile()
    {
        var pair=client.State?.pair;
        if(string.IsNullOrEmpty(pair?.id))return archivedPairFile;
        return string.IsNullOrEmpty(pair.reportDirectory)?null:Path.Combine(pair.reportDirectory,"comparison.json");
    }

    void OpenPairReport()
    {
        string file=PairReportFile();
        if(string.IsNullOrEmpty(file))return;
        try {OpenFolder(Path.GetDirectoryName(ReportPath(Path.GetFullPath(Path.Combine(client.Config.workspace,"reports")),file)));}
        catch(Exception error) when(error is IOException||error is ArgumentException||error is UnauthorizedAccessException)
        {Debug.LogWarning("[TrafficTwin] Paired report unavailable: "+error.GetType().Name);}
    }

    static string ReportPath(string rootDirectory,string file)
    {
        if(string.IsNullOrWhiteSpace(file))throw new InvalidDataException("Missing report path.");
        var path=Path.GetFullPath(Path.Combine(rootDirectory,file));
        var rootPrefix=rootDirectory.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!path.StartsWith(rootPrefix,StringComparison.OrdinalIgnoreCase) ||
           !string.Equals(Path.GetExtension(path),".json",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Report outside local report directory.");
        // Reject directory junctions and file symlinks as well as .. path traversal.
        for(string current=path;current!=null;current=Path.GetDirectoryName(current))
        {
            if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked report path.");
            if(string.Equals(current,rootDirectory,StringComparison.OrdinalIgnoreCase))break;
        }
        return path;
    }

    void ShowPerceptionBenchmark()
    {
        evidenceTab=3;
        benchmarkCards.gameObject.SetActive(false);
        benchmarkSource.text="暂无可读取的已验证感知评测。";
        try
        {
            string reports=Path.GetFullPath(Path.Combine(client.Config.workspace,"reports"));
            string indexPath=ReportPath(reports,"campus-art-validation.json");
            var publication=JsonUtility.FromJson<PublishedAssessment>(File.ReadAllText(indexPath));
            var audit=publication?.checks?.imageAudit;
            if(publication?.state=="PASS" && audit?.status=="PASS" && audit.checks>0 && audit.errors==0)
            {
                var report=JsonUtility.FromJson<SavedAssessment>(File.ReadAllText(ReportPath(reports,audit.report)));
                if(report?.status=="PASS" && report.schemaVersion==1 && report.checks==audit.checks && report.errors==0)
                {
                    string manifestPath=ReportPath(reports,report.manifest);
                    if(!string.Equals(manifestPath,ReportPath(reports,audit.manifest),StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Different sample manifest.");
                    var sequence=JsonUtility.FromJson<AssessmentSequence>(File.ReadAllText(manifestPath));
                    DisplayBenchmark(report.metrics,sequence);
                }
            }
        }
        catch(Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException ||
                                 e is NotSupportedException || e is System.Security.SecurityException) { }
        Refresh();
    }

    void DisplayBenchmark(AssessmentMetrics m,AssessmentSequence sample)
    {
        if(m==null || sample?.frames==null || m.frames<=0 || m.frames!=sample.frames.Length ||
           string.IsNullOrWhiteSpace(sample.siteId) || sample.siteId.Length>32 ||
           m.sessions<=0 || m.countComparison?.Length!=m.sessions ||
           m.truePositives<0 || m.falsePositives<0 || m.falseNegatives<0 || m.identitySwitches<0 ||
           m.identitySwitches>m.consecutiveIdentityComparisons)return;
        long predicted=(long)m.truePositives+m.falsePositives, actual=(long)m.truePositives+m.falseNegatives;
        if(predicted==0 || actual==0 || !Mathf.Approximately(m.precision,(float)m.truePositives/predicted) ||
           !Mathf.Approximately(m.recall,(float)m.truePositives/actual))return;
        long counted=0,reference=0;
        foreach(var row in m.countComparison)
        {
            if(row==null || string.IsNullOrEmpty(row.sessionId) || row.imageTrackerCrossedTotal<0 || row.visibleInstanceCrossedTotal<0)return;
            counted+=row.imageTrackerCrossedTotal;reference+=row.visibleInstanceCrossedTotal;
        }
        benchmarkSource.text="已保存合成测试    "+sample.siteId+"   ·   "+m.frames+" 帧   ·   单镜头可见车辆，对照独立实例标注";
        benchmarkValues[0].text=m.precision.ToString("P1");benchmarkDetails[0].text="命中 TP "+m.truePositives+"   ·   误检 FP "+m.falsePositives;
        benchmarkValues[1].text=m.recall.ToString("P1");benchmarkDetails[1].text="命中 TP "+m.truePositives+"   ·   漏检 FN "+m.falseNegatives;
        benchmarkValues[2].text=counted+" / "+reference;benchmarkDetails[2].text="图像跟踪计数 / 可见实例标注";
        benchmarkValues[3].text=m.identitySwitches+" 次";benchmarkDetails[3].text=m.consecutiveIdentityComparisons+" 次相邻帧身份比较";
        benchmarkCards.gameObject.SetActive(true);
    }

    static void OpenFolder(string path)
    {try{Directory.CreateDirectory(path);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true});}catch(Exception e){Debug.LogWarning("[TrafficTwin] 无法打开结果目录："+e.Message);}}
}
