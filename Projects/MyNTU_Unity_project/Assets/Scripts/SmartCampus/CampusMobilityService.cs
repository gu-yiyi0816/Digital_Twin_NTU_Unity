using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public enum MobilityScenario { Daily, MorningPeak, EventExit, Rain }
public enum MobilityRole { Staff, Visitor, CampusService }

public sealed class MobilityRoad
{
    public string Id { get; } public string Name { get; } public string AreaNote { get; }
    public string Status { get; } public string ValueText { get; } public string Detail { get; }
    public int PressurePercent { get; } public int Severity { get; }
    public bool IsDemo { get; } public bool PositionVerified { get; }
    public MobilityRoad(string id, string name, string areaNote, string status, int pressurePercent,
        string valueText, string detail, int severity, bool isDemo, bool positionVerified)
    {
        Id=id??""; Name=name??""; AreaNote=areaNote??""; Status=status??"";
        PressurePercent=pressurePercent; ValueText=valueText??""; Detail=detail??"";
        Severity=severity; IsDemo=isDemo; PositionVerified=positionVerified;
    }
}
public sealed class MobilityParking
{
    public string Id { get; } public string Name { get; } public string AreaNote { get; }
    public int OccupiedSpaces { get; } public int Capacity { get; }
    public int AvailableSpaces => Math.Max(0,Capacity-OccupiedSpaces);
    public string ValueText { get; } public string Detail { get; } public int Severity { get; }
    public bool IsDemo { get; } public bool PositionVerified { get; }
    public MobilityParking(string id,string name,string areaNote,int occupiedSpaces,int capacity,
        string valueText,string detail,int severity,bool isDemo,bool positionVerified)
    {
        Id=id??"";Name=name??"";AreaNote=areaNote??"";OccupiedSpaces=occupiedSpaces;Capacity=capacity;
        ValueText=valueText??"";Detail=detail??"";Severity=severity;IsDemo=isDemo;PositionVerified=positionVerified;
    }
}
public sealed class MobilityMessage
{
    public string Id { get; } public string Title { get; } public string Detail { get; }
    public int Severity { get; } public bool IsDemo { get; }
    public MobilityMessage(string id,string title,string detail,int severity,bool isDemo)
    { Id=id??"";Title=title??"";Detail=detail??"";Severity=severity;IsDemo=isDemo; }
}

/// <summary>Provider payload. Timestamps refer to observations, never download time.</summary>
public sealed class MobilityFeed
{
    public string SourceName { get; } public DateTimeOffset ObservedAt { get; }
    public IReadOnlyList<MobilityRoad> Roads { get; }
    public IReadOnlyList<MobilityParking> ParkingAreas { get; }
    public IReadOnlyList<MobilityMessage> Events { get; }
    public IReadOnlyList<MobilityMessage> Advice { get; }
    public IReadOnlyList<MobilityMessage> CooperativeHints { get; }
    public MobilityFeed(string sourceName,DateTimeOffset observedAt,IEnumerable<MobilityRoad> roads,
        IEnumerable<MobilityParking> parking,IEnumerable<MobilityMessage> events,
        IEnumerable<MobilityMessage> advice,IEnumerable<MobilityMessage> hints)
    {
        SourceName=sourceName??"";ObservedAt=observedAt;Roads=Copy(roads);ParkingAreas=Copy(parking);
        Events=Copy(events);Advice=Copy(advice);CooperativeHints=Copy(hints);
    }
    internal static IReadOnlyList<T> Copy<T>(IEnumerable<T> items)
    { return new ReadOnlyCollection<T>(items==null?new List<T>():new List<T>(items)); }
}

/// <summary>A future authorized adapter supplies observations. No endpoint or identity is stored here.</summary>
public interface ICampusMobilityProvider
{
    string Name { get; }
    bool IsConfigured { get; }
    TimeSpan MaxAge { get; }
    Task<MobilityFeed> FetchAsync(CancellationToken cancellationToken);
}

public sealed class MobilitySnapshot
{
    public IReadOnlyList<MobilityRoad> Roads { get; }
    public IReadOnlyList<MobilityParking> ParkingAreas { get; }
    public IReadOnlyList<MobilityMessage> Events { get; }
    public IReadOnlyList<MobilityMessage> Advice { get; }
    public IReadOnlyList<MobilityMessage> CooperativeHints { get; }
    public bool IsDemo { get; } public bool IsStale { get; } public bool IsOffline { get; }
    public string Status { get; } public string SourceName { get; } public string TimeLabel { get; } public string Notice { get; }
    public DateTimeOffset ObservedAt { get; }
    internal MobilitySnapshot(MobilityFeed feed,bool demo,bool stale,bool offline,string status,string timeLabel,string notice)
    {
        Roads=feed.Roads;ParkingAreas=feed.ParkingAreas;Events=feed.Events;Advice=feed.Advice;CooperativeHints=feed.CooperativeHints;
        ObservedAt=feed.ObservedAt;SourceName=feed.SourceName;IsDemo=demo;IsStale=stale;IsOffline=offline;
        Status=status;TimeLabel=timeLabel;Notice=notice;
    }
}

/// <summary>Public-facing mobility demonstration, independent of the SUMO research platform.</summary>
public sealed class CampusMobilityService : MonoBehaviour
{
    public const string DemoNotice="所有交通动态、压力指数及车位数量均为演示；未接入实时交通。区域为概念点位，位置与实际停车容量未核验。";
    static CampusMobilityService instance;
    public static CampusMobilityService Ensure()
    {
        if(instance!=null)return instance;
        instance=FindObjectOfType<CampusMobilityService>();
        if(instance==null)instance=new GameObject("Campus Mobility Service").AddComponent<CampusMobilityService>();
        return instance;
    }
    public MobilityScenario Scenario { get; private set; }=MobilityScenario.Daily;
    public MobilityRole Role { get; private set; }=MobilityRole.Staff;
    public MobilitySnapshot Snapshot { get; private set; }
    public bool IsDemoPaused { get; private set; }
    public double DemoElapsedSeconds { get; private set; }
    public string ConnectionStatus => Snapshot==null?"未接入实时交通":Snapshot.Status;
    public string UpdatedAt => Snapshot==null?"尚无更新时间":Snapshot.TimeLabel;
    public string DataNotice => Snapshot==null?DemoNotice:Snapshot.Notice;
    public bool IsDemoMode { get; private set; }=true;
    public event Action Changed;
    ICampusMobilityProvider provider;
    MobilityFeed lastLiveFeed;
    CancellationTokenSource cancellation;
    int requestVersion;
    bool fetching,liveOffline=true;
    string liveStatus="未接入实时交通";
    double nextPublish,nextFetch;

    void Awake()
    {
        if(instance!=null&&instance!=this){Destroy(gameObject);return;}
        instance=this;DontDestroyOnLoad(gameObject);PublishDemo();
    }
    void Update()
    {
        if(IsDemoMode)
        {
            if(!IsDemoPaused)DemoElapsedSeconds+=Time.unscaledDeltaTime;
            if(DemoElapsedSeconds>=nextPublish){nextPublish=Math.Floor(DemoElapsedSeconds)+1;PublishDemo();}
            return;
        }
        if(Time.unscaledTime>=nextPublish)
        { nextPublish=Time.unscaledTime+1;PublishLive(); }
        if(provider!=null&&provider.IsConfigured&&!fetching&&Time.unscaledTime>=nextFetch)RefreshLive();
    }
    public static string ScenarioName(MobilityScenario value)
    { switch(value){case MobilityScenario.MorningPeak:return "早高峰";case MobilityScenario.EventExit:return "活动散场";case MobilityScenario.Rain:return "雨天";default:return "日常";} }
    public static string RoleName(MobilityRole value)
    { switch(value){case MobilityRole.Visitor:return "来访车辆";case MobilityRole.CampusService:return "校园服务";default:return "教职工";} }
    public void SetScenario(MobilityScenario value)
    { if(!Enum.IsDefined(typeof(MobilityScenario),value))throw new ArgumentOutOfRangeException(nameof(value));Scenario=value;if(IsDemoMode)PublishDemo(); }
    public void SetRole(MobilityRole value)
    { if(!Enum.IsDefined(typeof(MobilityRole),value))throw new ArgumentOutOfRangeException(nameof(value));Role=value;if(IsDemoMode)PublishDemo(); }
    public void PauseDemo(){IsDemoPaused=true;if(IsDemoMode)PublishDemo();}
    public void ResumeDemo(){IsDemoPaused=false;if(IsDemoMode)PublishDemo();}
    public void ResetDemo(){DemoElapsedSeconds=0;nextPublish=0;if(IsDemoMode)PublishDemo();}
    public void UseDemo()
    { CancelRequest();provider=null;lastLiveFeed=null;IsDemoMode=true;IsDemoPaused=false;nextPublish=0;PublishDemo(); }
    void PublishDemo(){Snapshot=CreateDemoSnapshot(Scenario,Role,DemoElapsedSeconds,IsDemoPaused);Changed?.Invoke();}

    public static MobilitySnapshot CreateDemoSnapshot(MobilityScenario scenario,MobilityRole role,double elapsedSeconds,bool paused=false)
    {
        double seconds=double.IsNaN(elapsedSeconds)||double.IsInfinity(elapsedSeconds)?0:Math.Max(0,Math.Min(elapsedSeconds,8640000));
        int wave=(int)Math.Abs(Math.Floor(seconds/10)%12-6)-3;
        int[] baseline;
        switch(scenario)
        {
            case MobilityScenario.MorningPeak:baseline=new[]{60,57,82,55,58,24};break;
            case MobilityScenario.EventExit:baseline=new[]{55,60,30,28,58,85};break;
            case MobilityScenario.Rain:baseline=new[]{60,55,82,55,82,55};break;
            default:baseline=new[]{25,21,55,29,55,18};break;
        }
        string[] ids={"west_gate","north_gate","teaching_core","library_area","living_area","gym_area"};
        string[] names={"西门周边","北门周边","教学核心","图书馆周边","生活区","体育馆周边"};
        var roads=new List<MobilityRoad>();
        for(int i=0;i<ids.Length;i++)
        {
            int pressure=Math.Max(5,Math.Min(96,baseline[i]+wave*(i%3+1)));
            string state=pressure>=70?"演示：压力较高":pressure>=45?"演示：通行放缓":"演示：通行平稳";
            roads.Add(new MobilityRoad(ids[i],names[i]+"（概念区域）","位置未核验 · 非道路实测点",state,pressure,
                "演示压力 "+pressure+" / 100","按固定情景与演示时钟生成；不代表实测流量、真实拥堵或路权。",pressure>=70?2:pressure>=45?1:0,true,false));
        }
        var parking=new List<MobilityParking>();
        int[] capacity={80,60,100};
        string[] parkingNames={"教学服务区","来访服务区","文体服务区"};
        for(int i=0;i<3;i++)
        {
            int ratio=scenario==MobilityScenario.MorningPeak?75:scenario==MobilityScenario.EventExit?(i==2?92:64):scenario==MobilityScenario.Rain?70:43;
            int occupied=Math.Max(0,Math.Min(capacity[i],(ratio+wave)*capacity[i]/100));
            parking.Add(new MobilityParking("parking_"+i,parkingNames[i]+"（概念停车区域）","点位与容量均未核验",occupied,capacity[i],
                "演示余位 "+(capacity[i]-occupied)+" / "+capacity[i],"演示容量 "+capacity[i]+" 个；不表示真实停车场、可预约车位或实际剩余数量。",occupied>=capacity[i]*0.85?2:occupied>=capacity[i]*0.65?1:0,true,false));
        }
        var events=new List<MobilityMessage>();
        if(scenario==MobilityScenario.MorningPeak)events.Add(Message("morning","演示事件 · 集中到达","模拟上班、上课时段车辆集中到达，用于展示分区提醒；并非现场检测。",2));
        else if(scenario==MobilityScenario.EventExit)events.Add(Message("event","演示事件 · 文体活动散场","假设体育馆周边人车短时交织；活动、人数、时刻均为演示设定。",2));
        else if(scenario==MobilityScenario.Rain)events.Add(Message("rain","演示事件 · 雨天出行","假设降雨造成视距与路面条件变化；此情景不读取实时天气或传感器。",1));
        else events.Add(Message("daily","演示事件 · 日常通行","基础演示情景，无实时事件接入；“日常”不表示当前校园无事件。",0));
        var advice=new List<MobilityMessage>();
        if(role==MobilityRole.Staff)advice.Add(Message("staff","教职工 · 出行准备","演示建议：预留通勤时间，停车安排以现场标识和校方管理要求为准。",0));
        else if(role==MobilityRole.Visitor)advice.Add(Message("visitor","来访车辆 · 先核实入校安排","演示建议：联系接待单位确认入校与停车安排；此页面不提供预约、通行授权或空位保证。",0));
        else advice.Add(Message("service","校园服务 · 作业协调","演示建议：提前与服务对象协调作业时段，保持消防通道畅通；不模拟优先通行权限。",0));
        advice.Add(Message("scenario_advice","演示建议 · "+ScenarioName(scenario),scenario==MobilityScenario.EventExit?"等候人群疏散后再起步；路线与入口应服从现场安排。":scenario==MobilityScenario.Rain?"谨慎观察行人和积水，适当预留出行时间；页面不判断道路是否可通行。":scenario==MobilityScenario.MorningPeak?"可提前规划错峰时间；所示区域压力不用于真实路线导航。":"先确认目的地和现场停车标识；概念区域不能作为驾驶导航终点。",1));
        var hints=new List<MobilityMessage>{
            Message("awareness","协同提醒演示 · 人车交汇","展示行人优先与周边观察提醒；没有路侧设备、车辆或摄像头接入。",1),
            Message("manual","提醒服务 · 全程由驾驶员控制","不控制车辆、道闸或信号灯；不提供自动驾驶、辅助驾驶接管或优先通行。",0),
            Message("privacy","无需身份采集","角色只是演示偏好，不读取车牌、姓名、位置或车辆轨迹。",0)
        };
        int hour=scenario==MobilityScenario.MorningPeak?7:scenario==MobilityScenario.EventExit?17:scenario==MobilityScenario.Rain?8:10;
        var clock=new DateTimeOffset(2026,1,1,hour,scenario==MobilityScenario.MorningPeak?30:0,0,TimeSpan.FromHours(8)).AddSeconds(Math.Floor(seconds));
        var feed=new MobilityFeed("本地确定性演示",clock,roads,parking,events,advice,hints);
        return new MobilitySnapshot(feed,true,false,true,"演示模式 · 未接入实时交通"+(paused?" · 已暂停":""),
            "演示时钟 "+clock.ToString("HH:mm:ss")+(paused?" · 已暂停":""),DemoNotice);
    }
    static MobilityMessage Message(string id,string title,string detail,int severity)
    { return new MobilityMessage(id,title,detail,severity,true); }

    public void ConfigureProvider(ICampusMobilityProvider value)
    {
        CancelRequest();provider=value;lastLiveFeed=null;IsDemoMode=false;liveOffline=true;nextPublish=0;nextFetch=0;
        liveStatus=value==null||!value.IsConfigured?"未配置交通数据源 · 尚未连接":"交通数据源已配置 · 等待有效数据";
        PublishLive();
    }
    public void RefreshLive(){if(!IsDemoMode)_=RefreshLiveAsync();}
    async Task RefreshLiveAsync()
    {
        if(fetching||provider==null||!provider.IsConfigured)return;
        fetching=true;int version=requestVersion;var active=provider;
        cancellation=new CancellationTokenSource();
        try
        {
            // Adapters must honor cancellation; service generations also discard late responses.
            cancellation.CancelAfter(TimeSpan.FromSeconds(15));
            Task<MobilityFeed> request=active.FetchAsync(cancellation.Token);
            if(request==null)throw new InvalidOperationException("Provider returned no request");
            // A misbehaving adapter cannot leave the service stuck in fetching forever.
            Task completed=await Task.WhenAny(request,Task.Delay(15000,cancellation.Token));
            if(completed!=request)
            {
                _=request.ContinueWith(late=>{var observed=late.Exception;},TaskContinuationOptions.OnlyOnFaulted);
                throw new OperationCanceledException();
            }
            var feed=await request;
            if(version!=requestVersion||IsDemoMode)return;
            string reason;
            if(!ValidateFeed(feed,DateTimeOffset.UtcNow,out reason))throw new InvalidOperationException(reason);
            lastLiveFeed=feed;liveOffline=false;liveStatus="交通数据已接入 · "+feed.SourceName;
        }
        catch(OperationCanceledException)
        {if(version==requestVersion){liveOffline=true;liveStatus="交通数据请求超时或取消 · 未获取新数据";}}
        catch(Exception exception)
        {if(version==requestVersion){liveOffline=true;liveStatus="交通数据不可用 · 保留最后已核验数据";Debug.LogWarning("[CampusMobilityService] Provider unavailable: "+exception.GetType().Name);}}
        finally
        {
            if(version==requestVersion)
            {
                fetching=false;cancellation?.Dispose();cancellation=null;
                nextFetch=Time.unscaledTime+(float)Math.Max(5,Math.Min(60,ProviderMaxAge().TotalSeconds/2));PublishLive();
            }
        }
    }
    TimeSpan ProviderMaxAge()
    {
        double age=provider==null?120:provider.MaxAge.TotalSeconds;
        return TimeSpan.FromSeconds(double.IsNaN(age)||double.IsInfinity(age)||age<=0?120:Math.Max(5,Math.Min(3600,age)));
    }
    void PublishLive()
    {Snapshot=CreateLiveSnapshot(lastLiveFeed,DateTimeOffset.UtcNow,ProviderMaxAge(),liveOffline,liveStatus);Changed?.Invoke();}
    public static bool ValidateFeed(MobilityFeed feed,DateTimeOffset now,out string reason)
    {
        reason="";
        if(feed==null||string.IsNullOrWhiteSpace(feed.SourceName)||feed.ObservedAt==DateTimeOffset.MinValue)
        {reason="缺少数据来源或观测时间";return false;}
        if(feed.ObservedAt>now.AddMinutes(1)){reason="观测时间异常超前";return false;}
        var ids=new HashSet<string>();
        foreach(var item in feed.Roads)
            if(item==null||item.IsDemo||string.IsNullOrWhiteSpace(item.Id)||!ids.Add(item.Id)||item.PressurePercent<0||item.PressurePercent>100||item.Severity<0||item.Severity>2)
            {reason="道路数据无效或混入演示数据";return false;}
        ids.Clear();
        foreach(var item in feed.ParkingAreas)
            if(item==null||item.IsDemo||string.IsNullOrWhiteSpace(item.Id)||!ids.Add(item.Id)||item.Capacity<0||item.OccupiedSpaces<0||item.OccupiedSpaces>item.Capacity||item.Severity<0||item.Severity>2)
            {reason="停车数据无效或混入演示数据";return false;}
        foreach(var list in new[]{feed.Events,feed.Advice,feed.CooperativeHints})
            foreach(var item in list)
                if(item==null||item.IsDemo||string.IsNullOrWhiteSpace(item.Id)||item.Severity<0||item.Severity>2)
                {reason="提醒数据无效或混入演示数据";return false;}
        if(feed.Roads.Count+feed.ParkingAreas.Count+feed.Events.Count==0){reason="未提供有效观测条目";return false;}
        return true;
    }
    public static MobilitySnapshot CreateLiveSnapshot(MobilityFeed feed,DateTimeOffset now,TimeSpan maxAge,bool offline,string status)
    {
        string reason;
        if(!ValidateFeed(feed,now,out reason))
        {
            var empty=new MobilityFeed("尚无有效交通数据",DateTimeOffset.MinValue,null,null,null,null,null);
            return new MobilitySnapshot(empty,false,true,true,string.IsNullOrEmpty(status)?"交通数据不可用":status,"尚无有效观测时间",
                "未显示实时交通值："+reason+"。不会用演示数据代替真实观测。");
        }
        bool stale=offline||now-feed.ObservedAt>(maxAge>TimeSpan.Zero?maxAge:TimeSpan.FromMinutes(2));
        string connection=offline?"交通数据离线 · 最后数据仅供回顾":stale?"交通数据已过期 · 等待更新":status;
        return new MobilitySnapshot(feed,false,stale,offline,connection,"观测时间 "+feed.ObservedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz"),
            stale?"当前为历史观测，不能据此判断实时空位、拥堵或可通行路线。":"交通观测来自已配置的数据提供方；通行与停车应遵循现场管理。");
    }
    void CancelRequest()
    {requestVersion++;cancellation?.Cancel();cancellation?.Dispose();cancellation=null;fetching=false;}
    void OnDestroy(){CancelRequest();if(instance==this)instance=null;}
}
