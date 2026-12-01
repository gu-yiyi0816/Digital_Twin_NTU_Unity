using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

[Serializable] public sealed class TwinVisionDetection {public float x,y,width,height,score;public int pixelArea;}
[Serializable] public sealed class TwinVisionTrack
{
    public int id,hits;public string crossing;public float x,y,width,height,centerX,centerY,ageSeconds,stationarySeconds;
    public bool confirmed;public TwinPoint[] path;
}
[Serializable] public sealed class TwinVisionStats
{
    public int detectionCount,activeTracks,confirmedTracks,totalTracks,crossedDown,crossedUp,crossedTotal,flowLast60SimSeconds,stoppedTracks;
    public float occupancyPercent,flowWindowSeconds,elapsedSimulationSeconds;
}
[Serializable] public sealed class TwinVisionEvent {public int trackId;public string direction;public long frame;public float simulationTime;}
[Serializable] public sealed class TwinVisionResult
{
    public bool ok,repeatedSimulationTime,trackingResetForGap;public string error,sessionId,outputDirectory,algorithm,service,runId,cameraId,epoch,inputSha256,backgroundSha256,warning;
    public long frame;public float simulationTime,lineY,lineX1,lineX2,processingMs,frameGapSimSeconds;public int width,height;
    public TwinVisionDetection[] detections;public TwinVisionTrack[] tracks;public TwinVisionEvent[] events;public TwinVisionStats stats;
}
[Serializable] sealed class TwinVisionHealth {public bool ok;public string service,version,instanceId;public int pid;}
[Serializable] sealed class TwinVisionRequest
{
    public string runId,cameraId,epoch,imageBase64;public int width,height;
    public long frame;public float simulationTime,lineY;
}

/// <summary>
/// RGB-only image transport. Only the reference calibration hides renderers; no
/// vehicle ID, position, speed, mask or count is sent to the image detector.
/// </summary>
public sealed class TrafficTwinPerception : MonoBehaviour
{
    public bool Enabled {get;private set;}
    public bool ServiceReady {get;private set;}
    public bool Busy {get;private set;}
    public TwinVisionResult LatestResult {get;private set;}
    public long LastFrameId=>LatestResult!=null?LatestResult.frame:-1;
    public float SampledSimulationTime=>LatestResult!=null?LatestResult.simulationTime:-1;
    public string BackgroundEpoch {get;private set;}="";
    public string LastExportDirectory {get;private set;}="";
    public Texture ResultImage=>resultImage;
    public float CountingLineY {get;private set;}=.55f;
    public float LastResultAt {get;private set;}
    public string Status {get;private set;}="图像分析尚未启动";
    public event Action ResultChanged;
    public bool ResultStale=>LatestResult!=null&&(client==null||client.Stale||!ServiceReady||
        (client.State!=null&&client.State.status=="running"&&Time.realtimeSinceStartup-LastResultAt>3));

    const int Width=640,Height=360,Port=8766;
    const string RootUrl="http://127.0.0.1:8766";
    TrafficTwinClient client;TrafficTwinWorld world;TrafficTwinSensors sensors;
    Texture2D resultImage;RenderTexture renderTexture;
    string poseKey="",serviceInstance="";int servicePid;
    bool calibrated,forceFrame,closing,shutdownSent,speedAdjusted;
    float nextFrame,nextHealth,nextLaunch;
    long frameSequence;
    Process ownedService;

    void Awake(){client=GetComponent<TrafficTwinClient>();world=GetComponent<TrafficTwinWorld>();sensors=GetComponent<TrafficTwinSensors>();}
    public void EnablePerception(bool enabled)
    {
        if(Enabled==enabled)return;Enabled=enabled;forceFrame=enabled;
        if(enabled)
        {
            Status="正在连接本机图像分析服务…";
            if(client!=null&&client.Connected&&!client.CommandPending&&client.State!=null&&client.State.speedMultiplier>1)
            {client.Send(new TwinCommand{action="speed",speedMultiplier=1});speedAdjusted=true;}
        }
        else {Status="图像分析已暂停 · 统计保留";ClearDisplayedFrame();}
    }
    public void SetCountingLine(float normalizedY)
    {
        float value=Mathf.Clamp(normalizedY,.15f,.85f);if(Mathf.Approximately(value,CountingLineY))return;
        CountingLineY=value;ResetStatistics();
    }
    public void ResetStatistics(){poseKey="";Invalidate();forceFrame=true;Status="统计已重置 · 重新采集静态背景";}
    public void CaptureNow(){forceFrame=true;nextFrame=0;}
    void Update()
    {
        if(closing||!Enabled)return;
        string key=CurrentPoseKey();
        if(key!=poseKey){poseKey=key;Invalidate();forceFrame=true;}
        if(!ServiceReady&&!Busy&&Time.realtimeSinceStartup>=nextHealth){StartCoroutine(Connect());return;}
        if(Busy||!ServiceReady||string.IsNullOrEmpty(key)||!sensors.Active||!client.Connected||client.Stale||client.CommandPending)return;
        if(Time.realtimeSinceStartup<nextFrame)return;
        var state=client.State;if(state==null||!state.ok||string.IsNullOrEmpty(state.runId))return;
        if(!forceFrame&&LatestResult!=null&&Mathf.Approximately(state.simulationTime,LatestResult.simulationTime))return;
        nextFrame=Time.realtimeSinceStartup+.2f;forceFrame=false;StartCoroutine(Sample(key));
    }
    string CurrentPoseKey()
    {
        if(client?.State==null||string.IsNullOrEmpty(client.State.runId)||sensors==null||!sensors.Active||!sensors.Ready||sensors.PreviewCamera==null)return "";
        var camera=sensors.PreviewCamera;var p=camera.transform.position;var q=camera.transform.rotation;
        return string.Join("|",client.State.runId,sensors.SelectedSite.id,p.x.ToString("R",CultureInfo.InvariantCulture),p.y.ToString("R",CultureInfo.InvariantCulture),p.z.ToString("R",CultureInfo.InvariantCulture),
            q.x.ToString("R",CultureInfo.InvariantCulture),q.y.ToString("R",CultureInfo.InvariantCulture),q.z.ToString("R",CultureInfo.InvariantCulture),q.w.ToString("R",CultureInfo.InvariantCulture),
            camera.fieldOfView.ToString("R",CultureInfo.InvariantCulture),camera.farClipPlane.ToString("R",CultureInfo.InvariantCulture),world.BuildingsVisible.ToString(),CountingLineY.ToString("R",CultureInfo.InvariantCulture));
    }
    void Invalidate()
    {calibrated=false;BackgroundEpoch=Guid.NewGuid().ToString("N");ClearDisplayedFrame();}
    void ClearDisplayedFrame(){LatestResult=null;if(resultImage!=null){Destroy(resultImage);resultImage=null;}ResultChanged?.Invoke();}

    IEnumerator Connect()
    {
        Busy=true;nextHealth=Time.realtimeSinceStartup+1;
        using(var request=UnityWebRequest.Get(RootUrl+"/health"))
        {
            request.timeout=2;yield return request.SendWebRequest();
            TwinVisionHealth health=null;
            if(request.result==UnityWebRequest.Result.Success)try{health=JsonUtility.FromJson<TwinVisionHealth>(request.downloadHandler.text);}catch{}
            ServiceReady=health!=null&&health.ok&&health.service=="NTUTrafficVision"&&health.version=="1.0";
            if(ServiceReady)
            {
                if(serviceInstance!=health.instanceId){Invalidate();serviceInstance=health.instanceId;}
                servicePid=health.pid;Status="RGB 图像分析已连接"+(speedAdjusted?" · 已切换 1× 验证":"");
            }
            else if(request.result==UnityWebRequest.Result.Success)Status="本机图像端口不是匹配服务，未发送图像";
            else if(Time.realtimeSinceStartup>=nextLaunch)Launch();
        }
        Busy=false;
    }
    void Launch()
    {
        nextLaunch=Time.realtimeSinceStartup+5;
        try
        {
            if(ownedService!=null&&!ownedService.HasExited){Status="本机图像分析服务正在启动…";return;}
            string workspace=client.Config.workspace,python=Path.Combine(workspace,".venv-perception","Scripts","python.exe"),script=Path.Combine(workspace,"perception.py");
            if(!File.Exists(python)||!File.Exists(script)){Status="图像分析组件未安装，请查看使用说明";return;}
            var info=new ProcessStartInfo(python,"\""+script+"\" --port "+Port+" --parent-pid "+Process.GetCurrentProcess().Id)
            {WorkingDirectory=workspace,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
            ownedService=Process.Start(info);Status="正在启动本机 RGB 图像分析…";
        }
        catch(Exception e){Status="图像服务启动失败："+e.Message;}
    }
    IEnumerator Sample(string requestPose)
    {
        Busy=true;string epoch=BackgroundEpoch;Texture2D sampled=null;TwinVisionRequest body=null;byte[] reference=null;
        try
        {
            world.SnapToSnapshot();
            body=new TwinVisionRequest{runId=client.State.runId,cameraId=sensors.SelectedSite.id,epoch=epoch,width=Width,height=Height,
                frame=++frameSequence,simulationTime=client.State.simulationTime,lineY=CountingLineY};
            if(!calibrated){var clean=RenderRgb(true);try{reference=clean.EncodeToPNG();}finally{Destroy(clean);}}
            sampled=RenderRgb(false);body.imageBase64=Convert.ToBase64String(sampled.EncodeToPNG());
        }
        catch(Exception e){Status="图像采样失败："+e.Message;Busy=false;if(sampled!=null)Destroy(sampled);yield break;}
        if(reference!=null)
        {
            var calibration=new TwinVisionRequest{runId=body.runId,cameraId=body.cameraId,epoch=body.epoch,width=Width,height=Height,
                imageBase64=Convert.ToBase64String(reference),lineY=CountingLineY,frame=0,simulationTime=body.simulationTime};
            using(var request=Post("/background",calibration))
            {
                yield return request.SendWebRequest();
                if(request.result!=UnityWebRequest.Result.Success)
                {Failure(request);Busy=false;Destroy(sampled);yield break;}
                TwinVisionResult response=null;try{response=JsonUtility.FromJson<TwinVisionResult>(request.downloadHandler.text);}catch{}
                if(response==null||!response.ok){Status="静态背景注册失败";Busy=false;Destroy(sampled);yield break;}
                if(epoch==BackgroundEpoch&&requestPose==CurrentPoseKey())calibrated=true;
            }
        }
        if(!Enabled||epoch!=BackgroundEpoch||requestPose!=CurrentPoseKey()){Busy=false;Destroy(sampled);yield break;}
        using(var request=Post("/frame",body))
        {
            yield return request.SendWebRequest();
            if(request.result!=UnityWebRequest.Result.Success)Failure(request);
            else
            {
                TwinVisionResult response=null;try{response=JsonUtility.FromJson<TwinVisionResult>(request.downloadHandler.text);}catch{}
                if(response!=null&&response.ok&&response.frame==body.frame&&response.width==Width&&response.height==Height&&
                    response.runId==body.runId&&response.cameraId==body.cameraId&&response.epoch==body.epoch&&Mathf.Abs(response.simulationTime-body.simulationTime)<.001f&&
                    Enabled&&epoch==BackgroundEpoch&&requestPose==CurrentPoseKey())
                {
                    if(resultImage!=null)Destroy(resultImage);resultImage=sampled;sampled=null;LatestResult=response;LastResultAt=Time.realtimeSinceStartup;
                    if(!string.IsNullOrEmpty(response.outputDirectory))LastExportDirectory=response.outputDirectory;
                    Status="RGB 背景差分 + 多目标跟踪"+(response.trackingResetForGap?" · 采样间隔过大，轨迹已重置":client.State.speedMultiplier>1?" · 高倍率可能漏检 / 断轨":" · 1× 图像验证");
                    ResultChanged?.Invoke();
                }
                else if(response!=null&&!response.ok)Status="图像分析未完成："+response.error;
            }
        }
        if(sampled!=null)Destroy(sampled);Busy=false;
    }
    UnityWebRequest Post(string route,TwinVisionRequest body)
    {
        var request=new UnityWebRequest(RootUrl+route,"POST");request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
        request.downloadHandler=new DownloadHandlerBuffer();request.SetRequestHeader("Content-Type","application/json");request.timeout=8;return request;
    }
    void Failure(UnityWebRequest request)
    {Status="图像链路中断，保留上次分析帧："+request.error;ServiceReady=false;nextHealth=Time.realtimeSinceStartup+1;calibrated=false;}
    Texture2D RenderRgb(bool reference)
    {
        var camera=sensors.PreviewCamera;if(camera==null)throw new InvalidOperationException("镜头尚未就绪");
        if(renderTexture==null){renderTexture=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32){antiAliasing=1,name="RGB-only perception input"};renderTexture.Create();}
        var previousTarget=camera.targetTexture;var previousActive=RenderTexture.active;var oldRect=camera.rect;float oldAspect=camera.aspect;
        bool oldHdr=camera.allowHDR,oldMsaa=camera.allowMSAA;var disabled=new List<Renderer>();Texture2D read=null;
        try
        {
            if(reference)foreach(var view in world.GetComponentsInChildren<TwinVehicleView>(false))
                foreach(var renderer in view.GetComponentsInChildren<Renderer>(false))if(renderer.enabled){disabled.Add(renderer);renderer.enabled=false;}
            camera.targetTexture=renderTexture;camera.rect=new Rect(0,0,1,1);camera.aspect=Width/(float)Height;camera.allowHDR=false;camera.allowMSAA=false;
            // Fixed road appearance removes the dashboard heatmap from image inputs.
            // Both reference and current RGB pass through this identical normalization.
            world.WithStableCameraRoads(()=>camera.Render());
            RenderTexture.active=renderTexture;read=new Texture2D(Width,Height,TextureFormat.RGB24,false,false);
            read.ReadPixels(new Rect(0,0,Width,Height),0,0,false);read.Apply(false,false);return read;
        }
        catch{if(read!=null)Destroy(read);throw;}
        finally
        {
            foreach(var renderer in disabled)if(renderer!=null)renderer.enabled=true;
            camera.targetTexture=previousTarget;camera.rect=oldRect;camera.aspect=oldAspect;camera.allowHDR=oldHdr;camera.allowMSAA=oldMsaa;RenderTexture.active=previousActive;
        }
    }
    void OnApplicationQuit(){ShutdownOwned();}
    void OnDestroy(){ShutdownOwned();ClearDisplayedFrame();if(renderTexture!=null){renderTexture.Release();Destroy(renderTexture);}}
    void ShutdownOwned()
    {
        if(shutdownSent)return;shutdownSent=true;closing=true;
        bool owned=false;try{owned=ownedService!=null&&!ownedService.HasExited&&ownedService.Id==servicePid;}catch{}
        if(owned&&!string.IsNullOrEmpty(serviceInstance))try
        {
            var request=(HttpWebRequest)WebRequest.Create(RootUrl+"/shutdown");request.Method="POST";request.ContentType="application/json";request.Timeout=1200;request.ReadWriteTimeout=1200;
            byte[] bytes=Encoding.UTF8.GetBytes("{\"instanceId\":\""+serviceInstance+"\"}");request.ContentLength=bytes.Length;
            using(var stream=request.GetRequestStream())stream.Write(bytes,0,bytes.Length);using(var response=request.GetResponse()){}
        }catch(Exception e){UnityEngine.Debug.LogWarning("[TrafficTwinPerception] Own service shutdown: "+e.GetType().Name);}
        if(ownedService!=null)ownedService.Dispose();
    }
}

/// <summary>Pixel-coordinate overlays over the exact RGB frame that produced them.</summary>
public sealed class TwinVisionOverlay : MaskableGraphic
{
    TwinVisionResult result;
    public void SetResult(TwinVisionResult value){result=value;SetVerticesDirty();}
    protected override void OnPopulateMesh(VertexHelper helper)
    {
        helper.Clear();if(result==null||result.width<=0||result.height<=0)return;
        float width=rectTransform.rect.width,height=rectTransform.rect.height;
        float lineY=result.lineY*height;
        for(float x=0;x<width;x+=24)Line(helper,new Vector2(x,-lineY),new Vector2(Mathf.Min(width,x+14),-lineY),new Color32(246,190,102,255),2);
        foreach(var track in result.tracks??Array.Empty<TwinVisionTrack>())
        {
            var color=track.confirmed?new Color32(87,239,195,255):new Color32(246,190,102,255);
            var a=Pixel(track.x,track.y,width,height);var b=Pixel(track.x+track.width,track.y+track.height,width,height);
            Line(helper,a,new Vector2(b.x,a.y),color,2);Line(helper,new Vector2(b.x,a.y),b,color,2);
            Line(helper,b,new Vector2(a.x,b.y),color,2);Line(helper,new Vector2(a.x,b.y),a,color,2);
            var path=track.path??Array.Empty<TwinPoint>();for(int i=1;i<path.Length;i++)Line(helper,Pixel(path[i-1].x,path[i-1].y,width,height),Pixel(path[i].x,path[i].y,width,height),color,2);
        }
    }
    Vector2 Pixel(float x,float y,float w,float h)=>new Vector2(x/result.width*w,-y/result.height*h);
    static void Line(VertexHelper helper,Vector2 a,Vector2 b,Color32 color,float thickness)
    {
        var delta=b-a;if(delta.sqrMagnitude<.0001f)return;var normal=new Vector2(-delta.y,delta.x).normalized*thickness*.5f;int start=helper.currentVertCount;
        helper.AddVert(a-normal,color,Vector2.zero);helper.AddVert(a+normal,color,Vector2.zero);helper.AddVert(b+normal,color,Vector2.zero);helper.AddVert(b-normal,color,Vector2.zero);
        helper.AddTriangle(start,start+1,start+2);helper.AddTriangle(start,start+2,start+3);
    }
}
