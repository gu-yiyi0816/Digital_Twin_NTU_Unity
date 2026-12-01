using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

[Serializable] public class TwinVehicle { public string id,laneId,roadId,typeId; public float x,y,angle,speed,waitingTime,accumulatedWaitingTime; }
[Serializable] public class TwinSignal { public string id,state; public int phase; public float remaining; }
[Serializable] public class TwinEdgeState { public string id; public int vehicleCount; public float meanSpeed,occupancy,travelTime; }
[Serializable] public class TwinState
{
    public bool ok,plannedDemandKnown,sumoGui;
    public string status,message,runId,scenarioId,strategy;
    public int revision,seed,stepIndex,plannedDemandCount,departedCount,arrivedCount,activeVehicleCount,notDepartedCount,pendingInsertionCount,teleportStartedCount,collidingVehicleEvents;
    public float speedMultiplier,stepLength,simulationTime,wallElapsedSeconds,meanSpeed,currentMeanWaitingSeconds,activeAccumulatedWaitingSeconds;
    public TwinVehicle[] vehicles; public TwinSignal[] signals; public TwinEdgeState[] edges;
    public TwinPairState pair;
}
[Serializable] public class TwinPairState
{
    public string id,status,phase,scenarioId,scenarioHash,message,reportDirectory;
    public int seed;
    public float observationStart,observationSeconds;
    public TwinResult baseline,candidate;
    public TwinComparisonRow comparison;
}
[Serializable] public class TwinPoint { public float x,y; }
[Serializable] public class TwinRoad { public string id,fromNode,toNode; public float length,speedLimit; public TwinPoint[] points; }
[Serializable] public class TwinJunction { public string id,type; public float x,y; }
[Serializable] public class TwinNetwork { public bool ok; public string networkId; public float netOffsetX,netOffsetY,minX,minY,maxX,maxY; public TwinRoad[] edges; public TwinJunction[] junctions; }
[Serializable] public class TwinResult
{
    public string runId,scenarioId,strategy,status,runDirectory;
    public int seed,arrivedCount,activeVehicleCount,notDepartedCount,departedCount,plannedDemandCount;
    public float simulationTime,meanCompletedDuration,meanCompletedWaiting,meanCompletedTimeLoss;
    public bool completedMetricsValid;
}
[Serializable] public class TwinResults { public bool ok; public TwinResult[] items; }
[Serializable] public class TwinCommand
{
    public string action,scenarioId,strategy,pairId,vehicleId; public int seed=42,steps=1; public float speedMultiplier=1;
    public bool recordTrajectories,sumoGui;public float trajectoryInterval=1;
}
[Serializable] public class TwinCommandResponse { public bool ok; public string error,message; public TwinState state; }
[Serializable] public class TwinHealth { public string service,version,status; public int bridgePid; }
[Serializable] public class TwinScenario { public string id,name,description; public int plannedDemandCount; public float duration,begin,end,stepLength; }
[Serializable] public class TwinScenarios { public bool ok; public TwinScenario[] items; }
[Serializable] public class TwinClientConfig
{
    public string workspace="F:/Unity/Research/NTUTrafficTwin";
    public string pythonExecutable="C:/Users/ThinkPad/AppData/Local/Programs/Python/Python312/python.exe";
    public int port=8765;
}

/// <summary>Local transport only. A complete SUMO snapshot replaces each prior snapshot atomically.</summary>
public sealed class TrafficTwinClient : MonoBehaviour
{
    public TwinState State { get; private set; }
    public TwinNetwork Network { get; private set; }
    public TwinResult[] Results { get; private set; }=Array.Empty<TwinResult>();
    public TwinScenario[] Scenarios { get; private set; }=Array.Empty<TwinScenario>();
    public TwinClientConfig Config { get; private set; }
    public bool Connected { get; private set; }
    public bool CommandPending { get; private set; }
    public string ConnectionMessage { get; private set; }="等待本地实验服务";
    public string CommandMessage { get; private set; }="选择情景与策略后，开始一次可复现实验。";
    public float LastStateAt { get; private set; }
    public event Action StateChanged,NetworkChanged;
    public bool Stale => State!=null&&Time.realtimeSinceStartup-LastStateAt>3f;
    string rootUrl,ownedRunId,ownedPairId;
    Process ownedBridge;
    float nextResults;
    int lastAcceptedRevision=-1;
    int verifiedBridgePid;
    bool closing,shutdownSent,verifiedService;

    void Awake()
    {
        Config=new TwinClientConfig();
        string file=Path.Combine(Application.streamingAssetsPath,"TrafficResearch/research-config.json");
        try { if(File.Exists(file))Config=JsonUtility.FromJson<TwinClientConfig>(File.ReadAllText(file)); }
        catch(Exception e){ UnityEngine.Debug.LogWarning("[TrafficTwin] 配置读取失败："+e.GetType().Name); }
        if(Config==null)Config=new TwinClientConfig();
        Config.port=Mathf.Clamp(Config.port,1024,65535);
        rootUrl="http://127.0.0.1:"+Config.port;
    }
    void Start(){StartCoroutine(Poll());}

    public void LaunchService()
    {
        if(Connected){ConnectionMessage="已连接本机 SUMO 实验服务";return;}
        try
        {
            if(ownedBridge!=null&&!ownedBridge.HasExited){ConnectionMessage="本地服务正在启动，请稍候";return;}
            string script=Path.Combine(Config.workspace,"bridge.py");
            if(!File.Exists(script)||!File.Exists(Config.pythonExecutable))
            {ConnectionMessage="找不到实验服务或 Python，请检查本地配置文件";return;}
            // Explicit executable, no shell. Only this process may later receive shutdown.
            var info=new ProcessStartInfo(Config.pythonExecutable,"\""+script+"\" --port "+Config.port+" --parent-pid "+Process.GetCurrentProcess().Id)
            {WorkingDirectory=Config.workspace,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
            ownedBridge=Process.Start(info);ConnectionMessage="正在启动本地实验服务…";
        }
        catch(Exception e){ConnectionMessage="服务启动失败："+e.Message;}
    }
    IEnumerator Poll()
    {
        while(!closing)
        {
            if(!Connected)
            {
                using(var request=UnityWebRequest.Get(rootUrl+"/api/health"))
                {
                    request.timeout=2;yield return request.SendWebRequest();
                    if(request.result==UnityWebRequest.Result.Success)
                    {
                        TwinHealth health=null;try{health=JsonUtility.FromJson<TwinHealth>(request.downloadHandler.text);}catch{}
                        Connected=health!=null&&health.service=="NTUTrafficTwin"&&health.version=="1.0";
                        verifiedService=Connected;
                        if(Connected&&verifiedBridgePid!=health.bridgePid){lastAcceptedRevision=-1;Network=null;Scenarios=Array.Empty<TwinScenario>();}
                        if(Connected)verifiedBridgePid=health.bridgePid;
                        ConnectionMessage=Connected?"本机 SUMO 服务已连接":"本地端口不是匹配的研究服务，未发送控制命令";
                    }
                }
                if(!Connected){yield return new WaitForSecondsRealtime(1);continue;}
            }
            if(Network==null)
            {
                using(var request=UnityWebRequest.Get(rootUrl+"/api/network"))
                {
                    request.timeout=8;yield return request.SendWebRequest();
                    if(request.result==UnityWebRequest.Result.Success)
                    {
                        TwinNetwork value=null;try{value=JsonUtility.FromJson<TwinNetwork>(request.downloadHandler.text);}catch{}
                        if(value!=null&&value.ok&&value.edges!=null&&value.edges.Length>0)
                        {Network=value;NetworkChanged?.Invoke();}
                    }
                }
            }
            if(Scenarios.Length==0)
            {
                using(var request=UnityWebRequest.Get(rootUrl+"/api/scenarios"))
                {
                    request.timeout=3;yield return request.SendWebRequest();
                    if(request.result==UnityWebRequest.Result.Success)
                    {try{var value=JsonUtility.FromJson<TwinScenarios>(request.downloadHandler.text);if(value!=null&&value.ok)Scenarios=value.items??Array.Empty<TwinScenario>();}catch{}}
                }
            }
            using(var request=UnityWebRequest.Get(rootUrl+"/api/state"))
            {
                request.timeout=2;yield return request.SendWebRequest();
                if(request.result==UnityWebRequest.Result.Success)
                {
                    TwinState value=null;try{value=JsonUtility.FromJson<TwinState>(request.downloadHandler.text);}catch{}
                    if(AcceptState(value))ConnectionMessage="本机 SUMO 服务已连接";
                }
                else {Connected=false;ConnectionMessage="本地连接中断 · 画面停留上一帧，仿真可能仍在运行";}
            }
            if(Connected&&Time.realtimeSinceStartup>=nextResults)
            {
                nextResults=Time.realtimeSinceStartup+3;
                using(var request=UnityWebRequest.Get(rootUrl+"/api/results"))
                {
                    request.timeout=3;yield return request.SendWebRequest();
                    if(request.result==UnityWebRequest.Result.Success)
                    {try{var value=JsonUtility.FromJson<TwinResults>(request.downloadHandler.text);if(value!=null&&value.ok)Results=value.items??Array.Empty<TwinResult>();}catch{}}
                }
            }
            yield return new WaitForSecondsRealtime(.2f);
        }
    }
    bool AcceptState(TwinState value)
    {
        if(value==null||!value.ok||value.revision<lastAcceptedRevision)return false;
        bool changed=value.revision!=lastAcceptedRevision;
        State=value;
        lastAcceptedRevision=value.revision;
        LastStateAt=Time.realtimeSinceStartup;
        if(changed)StateChanged?.Invoke();
        return true;
    }
    public void Send(TwinCommand command)
    {
        if(CommandPending)return;
        if(!Connected){ConnectionMessage="请先连接本地实验服务";return;}
        StartCoroutine(Command(command));
    }
    IEnumerator Command(TwinCommand command)
    {
        CommandPending=true;
        using(var request=new UnityWebRequest(rootUrl+"/api/command","POST"))
        {
            request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(command)));
            request.downloadHandler=new DownloadHandlerBuffer();request.SetRequestHeader("Content-Type","application/json");request.timeout=20;
            yield return request.SendWebRequest();
            TwinCommandResponse response=null;try{response=JsonUtility.FromJson<TwinCommandResponse>(request.downloadHandler.text);}catch{}
            if(response!=null&&response.ok)
            {
                CommandMessage=string.IsNullOrEmpty(response.message)?"命令已执行":response.message;
                if(response.state!=null&&response.state.ok)
                {
                    if(command.action=="start"||command.action=="reset")ownedRunId=response.state.runId;
                    if(command.action=="pair_start")ownedPairId=response.state.pair?.id;
                    AcceptState(response.state);
                }
                nextResults=0;
            }
            else CommandMessage=response!=null&&!string.IsNullOrEmpty(response.error)?response.error:"命令未完成："+request.error;
        }
        CommandPending=false;
    }
    public string ResultsFolder=>Path.Combine(Config.workspace,"runs");
    void OnApplicationQuit(){ShutdownOwned();}
    void OnDestroy(){ShutdownOwned();}
    void ShutdownOwned()
    {
        if(shutdownSent)return;shutdownSent=true;closing=true;
        bool ownProcess=false;try{ownProcess=ownedBridge!=null&&!ownedBridge.HasExited&&ownedBridge.Id==verifiedBridgePid;}catch{}
        if(!Connected&&!(ownProcess&&verifiedService))return;
        // No name-based kill; an independently launched bridge is never shut down.
        bool ownsPair=State?.pair?.status=="running"&&!string.IsNullOrEmpty(ownedPairId)&&State.pair.id==ownedPairId;
        string action=ownProcess?"shutdown":ownsPair?"pair_cancel":State!=null&&!string.IsNullOrEmpty(ownedRunId)&&State.runId==ownedRunId?"stop":null;
        if(action==null)return;
        try
        {
            var request=(HttpWebRequest)WebRequest.Create(rootUrl+"/api/command");request.Method="POST";
            request.ContentType="application/json";request.Timeout=1800;request.ReadWriteTimeout=1800;
            byte[] body=Encoding.UTF8.GetBytes(JsonUtility.ToJson(new TwinCommand{action=action,pairId=ownedPairId}));request.ContentLength=body.Length;
            using(var stream=request.GetRequestStream())stream.Write(body,0,body.Length);
            using(var response=request.GetResponse()){}
        }
        catch(Exception e){UnityEngine.Debug.LogWarning("[TrafficTwin] 本次实验服务的退出确认未收到："+e.GetType().Name);}
        if(ownedBridge!=null)ownedBridge.Dispose();
    }
}
