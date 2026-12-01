using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Debug=UnityEngine.Debug;

/// <summary>Explicit opt-in recorder. It drives the real workbench through its own buttons and records actual
/// research runtime frames, never fabricated observations. Tutorial clips follow narration beats from a timing
/// file; promotional shots reuse the same runtime with presentation cameras.
/// Usage: NTU_TrafficResearch.exe -showcase-capture -showcase-output dir -showcase-ffmpeg exe
///        [-showcase-mode all|tutorial|promo|vehicle] [-showcase-timing timing.json]
/// With the environment variable NTU_SUMO_GUI_FRAMES set, SUMO GUI screenshots are saved during sync clips.</summary>
[DefaultExecutionOrder(32000)]
public sealed class TrafficTwinShowcaseCapture : MonoBehaviour
{
    const int Width=1920,Height=1080,Fps=30;
    const int ViewUi=-1,ViewOrbit=0,ViewTop=1,ViewRoad=2,ViewFollow=3,ViewLibrary=4,ViewCampusEnd=5;
    [Serializable] sealed class Clip
    {
        public string file,name,runId,scenarioId,policy,notes,guiFrames;
        public int frames,duplicateFrames,view;
        public float videoSeconds,wallSeconds,simulationBegin,simulationEnd;
        public List<float> beats=new List<float>();
        public List<float> frameSim=new List<float>();
    }
    [Serializable] sealed class Manifest
    {
        public string startedUtc,finishedUtc,result,mode,datasetDirectory,source="Actual Unity/SUMO research rendering driven through the workbench buttons. Cursor and camera paths are presentation choices; traffic demand is synthetic.";
        public int width=Width,height=Height,fps=Fps;
        public List<Clip> clips=new List<Clip>();public List<string> errors=new List<string>();
        public List<string> runs=new List<string>();public List<string> reports=new List<string>();
    }
    [Serializable] sealed class StepTiming{public string id;public float[] beats;}
    [Serializable] sealed class TimingFile{public StepTiming[] steps;}
    [Serializable] sealed class ArchitectureRegion{public string id;public Vector3 min,max;}
    [Serializable] sealed class ArchitectureDocument{public ArchitectureRegion[] regions;}

    TrafficTwinClient client;TrafficTwinWorld world;TrafficTwinWorkbench ui;TrafficTwinSensors sensors;TrafficTwinPerception vision;
    Canvas canvas;Camera uiCamera;RenderTexture target;Texture2D readback;MethodInfo refresh;
    string output,ffmpeg,mode="all",guiFolder;Manifest manifest;Clip current;Process encoder;Stream pipe;System.Text.StringBuilder encoderLog;
    readonly Dictionary<string,float[]> timing=new Dictionary<string,float[]>();
    bool recording,finished;float nextFrame,clipWallStart,deadline,shotStart,shotLength=10;byte[] previousPixels;
    string focusVehicle,lastRun,lastReport;Vector3 roadFocus,libraryFocus;int view;
    readonly Dictionary<string,float> firstSeen=new Dictionary<string,float>();
    RectTransform cursor,ripple;RawImage rippleImage;Vector2 cursorPosition=new Vector2(1500,760);

    void Start()
    {
        client=GetComponent<TrafficTwinClient>();world=GetComponent<TrafficTwinWorld>();ui=GetComponent<TrafficTwinWorkbench>();sensors=GetComponent<TrafficTwinSensors>();vision=GetComponent<TrafficTwinPerception>();
        output=Path.Combine(client.Config.workspace,"Showcase","Footage");string timingFile=null;
        var args=Environment.GetCommandLineArgs();
        for(int i=0;i+1<args.Length;i++)
        {
            if(args[i]=="-showcase-output")output=Path.GetFullPath(args[i+1]);
            else if(args[i]=="-showcase-ffmpeg")ffmpeg=Path.GetFullPath(args[i+1]);
            else if(args[i]=="-showcase-mode")mode=args[i+1];
            else if(args[i]=="-showcase-timing")timingFile=Path.GetFullPath(args[i+1]);
        }
        if(string.IsNullOrEmpty(ffmpeg)||!File.Exists(ffmpeg))foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator))
        {try{var candidate=Path.Combine(dir.Trim('"'),"ffmpeg.exe");if(File.Exists(candidate)){ffmpeg=candidate;break;}}catch(ArgumentException){}}
        guiFolder=Environment.GetEnvironmentVariable("NTU_SUMO_GUI_FRAMES");
        Directory.CreateDirectory(output);manifest=new Manifest{startedUtc=DateTime.UtcNow.ToString("O"),mode=mode};
        LoadTiming(timingFile);
        deadline=Time.realtimeSinceStartup+75*60;
        Application.runInBackground=true;Application.targetFrameRate=60;QualitySettings.vSyncCount=0;Application.logMessageReceived+=Observe;
        refresh=typeof(TrafficTwinWorkbench).GetMethod("Refresh",BindingFlags.Instance|BindingFlags.NonPublic);
        if(Screen.width!=Width||Screen.height!=Height)Screen.SetResolution(Width,Height,FullScreenMode.Windowed);
        world.InputEnabled=false;
        StartCoroutine(Journey());
    }
    void LoadTiming(string file)
    {
        if(string.IsNullOrEmpty(file)||!File.Exists(file)){manifest.errors.Add("Timing file unavailable; default beat lengths used.");return;}
        try
        {
            var doc=JsonUtility.FromJson<TimingFile>(File.ReadAllText(file));
            if(doc?.steps!=null)foreach(var step in doc.steps)if(!string.IsNullOrEmpty(step.id)&&step.beats!=null)timing[step.id]=step.beats;
        }
        catch(Exception e){manifest.errors.Add("Timing file unreadable: "+e.Message);}
    }
    void Update()
    {
        if(!finished&&Time.realtimeSinceStartup>deadline)Finish("Recording deadline exceeded.");
        var state=client.State;
        if(state!=null&&!string.IsNullOrEmpty(state.runId)&&state.runId!=lastRun){lastRun=state.runId;firstSeen.Clear();if(!manifest.runs.Contains(lastRun))manifest.runs.Add(lastRun);}
        if(state?.vehicles!=null)foreach(var v in state.vehicles)if(!string.IsNullOrEmpty(v.id)&&!firstSeen.ContainsKey(v.id))firstSeen[v.id]=state.simulationTime;
        var report=state?.pair?.reportDirectory;
        if(!string.IsNullOrEmpty(report)&&report!=lastReport){lastReport=report;if(!manifest.reports.Contains(report))manifest.reports.Add(report);}
    }

    // ------------------------------------------------------------------ journey

    IEnumerator Journey()
    {
        for(int i=0;i<30;i++)yield return null;
        if(!File.Exists(ffmpeg)){Finish("FFmpeg executable unavailable.");yield break;}
        foreach(var module in FindObjectsOfType<BaseInputModule>())module.enabled=false;
        canvas=ui.GetComponentInChildren<Canvas>();
        target=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32){antiAliasing=4};target.Create();
        readback=new Texture2D(Width,Height,TextureFormat.RGB24,false,false);
        var cameraGo=new GameObject("Showcase UI offscreen camera",typeof(Camera));uiCamera=cameraGo.GetComponent<Camera>();
        uiCamera.enabled=false;uiCamera.cullingMask=1<<5;uiCamera.clearFlags=CameraClearFlags.Depth;uiCamera.nearClipPlane=.1f;uiCamera.farClipPlane=10;uiCamera.targetTexture=target;
        BuildCursor();LocateLibrary();
        float wait=Time.realtimeSinceStartup+30;while(!world.CampusPlanted&&Time.realtimeSinceStartup<wait)yield return null;
        if(!world.CampusPlanted)manifest.errors.Add("Vegetation was not planted before recording.");
        if(mode=="all"||mode=="promo")yield return PromoCampus();
        if(mode=="all"||mode=="tutorial")yield return Tutorial();
        if(mode=="vehicle")yield return VehicleChapter();
        if(mode=="all"||mode=="promo")yield return PromoTraffic();
        Finish(null);
    }

    IEnumerator PromoCampus()
    {
        world.SetNetworkVisible(false);world.Overview();
        yield return Clean("p_campus_overview",ViewOrbit,"Campus model with the shared UI finishes; traffic not yet loaded.");
        yield return Clean("p_library",ViewLibrary,"Library orbit on the shared campus model.");
        world.SetNetworkVisible(true);
    }

    IEnumerator Tutorial()
    {
        world.Overview();
        yield return Step("t_launch",ViewUi,
            Idle,
            Seq(()=>Move(new Vector2(176,520),.9f),()=>Pause(.6f),()=>Move(new Vector2(1742,520),1.1f)),
            ()=>Move(new Vector2(956,946),.9f),
            ()=>Tap("Launch service"),
            Seq(()=>Move(new Vector2(1590,48),.8f),()=>Until(()=>client.Connected&&client.Network!=null,30)),
            ()=>Move(new Vector2(1180,560),1f));
        if(!client.Connected||client.Network==null){Finish("Experiment service did not connect.");yield break;}
        yield return Until(()=>client.Scenarios.Length>0,15);

        yield return Step("t_scenarios",ViewUi,
            ()=>Hover("Scenario daily"),
            ()=>Tap("Scenario daily"),
            ()=>Tap("Scenario event"),
            ()=>Tap("Scenario peak"));
        yield return Step("t_strategy",ViewUi,
            ()=>Hover("Baseline"),
            ()=>Tap("Reroute"),
            ()=>Tap("Baseline"));
        yield return Step("t_toggles",ViewUi,
            ()=>Tap("Trajectory recording"),
            ()=>Tap("Trajectory recording"),
            ()=>Tap("SUMO GUI"));
        yield return Step("t_seed_speed",ViewUi,
            ()=>TypeSeed("20261105"),
            ()=>Hover("Seed input"),
            Seq(()=>Hover("Speed 1"),()=>Pause(.4f),()=>Hover("Speed 30"),()=>Pause(.4f),()=>Hover("Speed 100")),
            ()=>Tap("Speed 10"));
        GuiWindowCapture(true);
        yield return Step("t_start",ViewUi,
            Seq(()=>Tap("Start experiment"),()=>Until(()=>Running,40)),
            ()=>Move(new Vector2(960,520),1f),
            ()=>Hover("Road legend"));
        if(!Running){Finish("Experiment did not start.");yield break;}
        yield return Step("t_monitor",ViewUi,
            ()=>Hover("Time"),
            ()=>Hover("Vehicle accounting"),
            ()=>Hover("Network indicators"),
            ()=>Hover("Quality counters"));
        yield return Step("t_pause_step",ViewUi,
            Seq(()=>Tap("Pause resume"),()=>Until(()=>client.State.status=="paused",10)),
            Seq(()=>Tap("Single step"),()=>Pause(.9f),()=>Tap("Single step")),
            ()=>Tap("Pause resume"));

        GuiFrames(true);
        yield return Step("t_sync_overview",ViewUi,
            ()=>Tap("Top view"),
            Idle,
            ()=>Move(new Vector2(960,500),1.2f));
        yield return Step("t_sync_follow",ViewUi,
            Seq(()=>Run(ChooseFollowVehicle),()=>Tap("Follow vehicle")),
            Idle,
            Idle);
        if(world.Following)yield return Tap("Follow vehicle");
        GuiFrames(false);GuiWindowCapture(false);

        yield return ViewsAndVehicle();
        world.Overview();

        int site=BestSite(-1);
        yield return Step("t_sensors",ViewUi,
            Seq(()=>Tap("Sensor shortcut "+site),()=>Run(()=>AimAtTraffic())),
            ()=>Until(()=>vision.ServiceReady,25),
            ()=>Hover("Preview source"),
            ()=>Hover("Sensor parameters"));
        yield return Step("t_sensor_controls",ViewUi,
            Seq(()=>Tap("Next sensor"),()=>Pause(1.2f),()=>Tap("Previous sensor")),
            Seq(()=>Tap("Counting line 0"),()=>Pause(1f),()=>Tap("Counting line 1")),
            Seq(()=>Tap("Camera left"),()=>Pause(.5f),()=>Tap("Camera up"),()=>Pause(.7f),()=>Tap("Camera reset")),
            ()=>Run(()=>AimAtTraffic()),
            ()=>Hover("Sensor vehicles"));
        yield return Step("t_export",ViewUi,
            Seq(()=>Tap("Pause resume"),()=>Until(()=>client.State.status=="paused",10)),
            Seq(()=>Tap("Export perception sample"),()=>Pause(1f)),
            ()=>Hover("Capture status"),
            Idle);
        manifest.datasetDirectory=ui.Capture.LastCaptureDirectory;
        yield return Step("t_records",ViewUi,
            Seq(()=>Tap("Overview"),()=>Pause(.5f),()=>Tap("Pause resume")),
            ()=>Tap("History tab"),
            ()=>Hover("Open output"));
        yield return Step("t_reset_stop",ViewUi,
            Seq(()=>Tap("New experiment"),()=>Until(()=>Running,40)),
            ()=>Hover("Vehicle accounting"),
            Seq(()=>Tap("Stop experiment"),()=>Until(()=>!Active,20)));
        yield return Step("t_pair",ViewUi,
            ()=>Tap("Comparison tab"),
            ()=>Tap("Run or cancel pair"),
            ()=>Hover("Evidence detail"),
            ()=>Until(()=>PairStatus!="running",240),
            ()=>Move(new Vector2(960,950),1f),
            ()=>Hover("Open pair report"));
        yield return Step("t_benchmark",ViewUi,
            ()=>Tap("Perception benchmark tab"),
            Idle);

        // Outro: an ordinary run in the background, filmed without the panels.
        ui.HideSensors();vision.EnablePerception(false);ui.Configure("peak","baseline",20261105,10);ui.Execute("start");
        yield return Until(()=>Running&&client.State.simulationTime>120,60);
        world.Overview();
        yield return Clean("t_outro",ViewCampusEnd,"Closing orbit over an ordinary run.");
        ui.Execute("stop");yield return Until(()=>!Active&&!client.CommandPending,20);
    }

    // Views and vehicle chapter. Following runs at 1x so that the selected vehicle stays in the network
    // for the whole shot; the perception chapter that follows also works at 1x.
    IEnumerator ViewsAndVehicle()
    {
        yield return Step("t_views",ViewUi,
            ()=>Tap("Top view"),
            ()=>Tap("Overview"),
            Seq(()=>Tap("Buildings"),()=>Pause(1.6f),()=>Tap("Buildings")),
            ()=>Gesture());
        var keep=cursorPosition;
        yield return Tap("Speed 1");yield return Until(()=>!client.CommandPending,10);yield return Pause(.6f);yield return Move(keep,.01f);
        yield return Step("t_vehicle",ViewUi,
            Seq(()=>Tap("Select vehicle"),()=>Run(SelectYoungMoving)),
            ()=>Hover("Selected vehicle"),
            Seq(()=>Run(KeepSelection),()=>Tap("Follow vehicle")),
            ()=>Tap("Follow vehicle"));
    }

    // Re-records only the views and vehicle chapter on a fresh peak run with the tutorial settings.
    IEnumerator VehicleChapter()
    {
        world.Overview();
        yield return Tap("Launch service");
        yield return Until(()=>client.Connected&&client.Network!=null,40);
        if(!client.Connected||client.Network==null){Finish("Experiment service did not connect.");yield break;}
        yield return Until(()=>client.Scenarios.Length>0,15);
        ui.Configure("peak","baseline",20261105,10);
        yield return Tap("SUMO GUI");
        yield return Tap("Start experiment");yield return Until(()=>Running,40);
        if(!Running){Finish("Experiment did not start.");yield break;}
        yield return Tap("Speed 100");
        yield return Until(()=>Running&&client.State.simulationTime>=380,180);
        yield return Tap("Speed 10");yield return Until(()=>Running,10);
        world.Overview();yield return Pause(1f);
        yield return ViewsAndVehicle();
        ui.Execute("stop");yield return Until(()=>!Active&&!client.CommandPending,30);
    }

    IEnumerator PromoTraffic()
    {
        // A promo-only recording has no tutorial before it: start the service and the SUMO GUI here.
        if(!client.Connected||client.Network==null)
        {
            yield return Tap("Launch service");
            yield return Until(()=>client.Connected&&client.Network!=null,40);
            if(!client.Connected||client.Network==null){Finish("Experiment service did not connect.");yield break;}
            yield return Until(()=>client.Scenarios.Length>0,15);
        }
        var guiToggle=Find("SUMO GUI");var guiLabel=guiToggle!=null?guiToggle.GetComponentInChildren<Text>():null;
        if(guiLabel!=null&&!guiLabel.text.Contains("开启"))yield return Tap("SUMO GUI");
        if(Active){ui.Execute("stop");yield return Until(()=>!Active&&!client.CommandPending,20);}
        ui.HideSensors();world.Overview();vision.EnablePerception(false);
        ui.Configure("event","baseline",20261105,10);
        yield return Step("p_event_config_start",ViewUi,
            Seq(()=>Tap("Scenario event"),()=>Pause(.3f),()=>Tap("Baseline"),()=>Pause(.3f),()=>Tap("Start experiment"),()=>Until(()=>Running,40)));
        yield return Until(()=>Running&&client.State.simulationTime>60,60);
        GuiFrames(true);
        yield return Clean("p_campus_orbit_sync",ViewOrbit,"Actual event-scenario traffic at 10x; SUMO GUI frames recorded at the same steps.");
        GuiFrames(false);
        yield return Until(()=>client.State.simulationTime>=165,90);
        client.Send(new TwinCommand{action="speed",speedMultiplier=2});yield return Until(()=>!client.CommandPending,10);
        FocusRestrictedEdge();
        yield return Clean("p_restricted_edge",ViewRoad,"Restricted lane --970#3 between 150 s and 450 s; colours from the live snapshot.");
        ChooseFollowVehicle();
        yield return Clean("p_follow",ViewFollow,"Camera follows an actual SUMO vehicle.");
        world.Overview();
        int site=BestSite(-1);ui.ShowSensors(site);yield return null;AimAtTraffic();
        yield return Until(()=>vision.ServiceReady&&vision.LatestResult!=null,30);
        yield return Step("p_camera_tracking",ViewUi,Idle);
        yield return Step("p_export",ViewUi,
            Seq(()=>Tap("Pause resume"),()=>Until(()=>client.State.status=="paused",10),()=>Tap("Export perception sample")));
        ui.HideSensors();vision.EnablePerception(false);world.Overview();
        ui.Execute("stop");yield return Until(()=>!Active&&!client.CommandPending,20);
        yield return Step("p_pair_start",ViewUi,
            Seq(()=>Tap("Comparison tab"),()=>Pause(.4f),()=>Tap("Run or cancel pair")));
        yield return Until(()=>PairStatus!="running",240);
        ui.ShowComparison();
        yield return Step("p_pair_result",ViewUi,()=>Move(new Vector2(950,960),1.4f));
        yield return Clean("p_campus_end",ViewCampusEnd,"Closing campus orbit.");
    }

    bool Active=>client.State!=null&&(client.State.status=="running"||client.State.status=="paused"||client.State.status=="starting");
    bool Running=>client.State!=null&&client.State.status=="running"&&!client.CommandPending;
    string PairStatus=>client.State?.pair?.status??"";

    // ------------------------------------------------------------------ shots and beats

    float[] Durations(string id,int count,float fallback=4f)
    {
        var result=new float[count];timing.TryGetValue(id,out var known);
        if(known==null||known.Length!=count)manifest.errors.Add("Timing for "+id+": expected "+count+" beats, found "+(known==null?0:known.Length));
        for(int i=0;i<count;i++)result[i]=known!=null&&i<known.Length?Mathf.Max(.5f,known[i]):fallback;
        return result;
    }
    IEnumerator Step(string id,int shotView,params Func<IEnumerator>[] beats)=>Shot(id,shotView,Beats(id,beats),"");
    IEnumerator Clean(string id,int shotView,string notes)=>Shot(id,shotView,Beats(id,new[]{Idle}),notes);
    IEnumerator Beats(string id,Func<IEnumerator>[] beats)
    {
        var durations=Durations(id,beats.Length);float total=0;foreach(var d in durations)total+=d;shotLength=Mathf.Max(1,total);
        for(int i=0;i<beats.Length&&!finished;i++)
        {
            float start=VideoTime;current.beats.Add(start);
            if(beats[i]!=null)yield return beats[i]();
            while(!finished&&VideoTime<start+durations[i])yield return null;
        }
    }
    float VideoTime=>current==null?0:current.frames/(float)Fps;
    IEnumerator Shot(string name,int shotView,IEnumerator body,string notes)
    {
        if(finished)yield break;
        view=shotView;
        var state=client.State;
        current=new Clip{name=name,view=shotView,file=Path.Combine(output,name+".mp4"),runId=state?.runId,scenarioId=state?.scenarioId,policy=state?.strategy,simulationBegin=state!=null?state.simulationTime:0,notes=notes};
        if(guiCapturing&&state!=null&&!string.IsNullOrEmpty(guiFolder))current.guiFrames=Path.Combine(guiFolder,state.runId??"");
        previousPixels=null;encoderLog=new System.Text.StringBuilder();
        string arguments="-hide_banner -loglevel warning -y -f rawvideo -pix_fmt rgb24 -video_size "+Width+"x"+Height+" -framerate "+Fps+" -i pipe:0 -an -vf vflip -c:v libx264 -preset veryfast -crf 17 -pix_fmt yuv420p -movflags +faststart \""+current.file+"\"";
        var info=new ProcessStartInfo(ffmpeg,arguments){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardInput=true,RedirectStandardError=true};
        encoder=new Process{StartInfo=info};encoder.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(encoderLog)encoderLog.AppendLine(e.Data);};encoder.Start();encoder.BeginErrorReadLine();pipe=encoder.StandardInput.BaseStream;
        shotStart=nextFrame=clipWallStart=Time.realtimeSinceStartup;recording=true;
        Debug.Log("[Showcase] Begin "+name+" sim="+current.simulationBegin);
        while(!finished)
        {
            object step;
            try{if(!body.MoveNext())break;step=body.Current;}
            catch(Exception e){manifest.errors.Add(name+": "+e.Message);break;}
            yield return step;
        }
        recording=false;
        if(finished)yield break;
        try{pipe.Close();}catch{}pipe=null;
        if(!encoder.WaitForExit(20000)){Finish("Encoder did not finish "+name);yield break;}
        int exit=encoder.ExitCode;encoder.Dispose();encoder=null;
        if(exit!=0){File.WriteAllText(Path.Combine(output,name+"_encoder.log"),encoderLog.ToString());Finish("Encoder failed "+name+" exit="+exit);yield break;}
        current.videoSeconds=current.frames/(float)Fps;current.wallSeconds=Time.realtimeSinceStartup-clipWallStart;current.simulationEnd=client.State!=null?client.State.simulationTime:0;
        File.WriteAllText(Path.Combine(output,name+".json"),JsonUtility.ToJson(current,true));
        manifest.clips.Add(current);WriteManifest();
        Debug.Log("[Showcase] Complete "+name+" frames="+current.frames+" duplicates="+current.duplicateFrames);
        yield return null;
    }

    // ------------------------------------------------------------------ pointer

    static IEnumerator Nothing(){yield break;}
    static readonly Func<IEnumerator> Idle=Nothing;
    Func<IEnumerator> Seq(params Func<IEnumerator>[] actions)=>()=>Sequence(actions);
    IEnumerator Sequence(Func<IEnumerator>[] actions){foreach(var action in actions)if(action!=null)yield return action();}
    IEnumerator Pause(float seconds){float end=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<end&&!finished)yield return null;}
    IEnumerator Until(Func<bool> condition,float timeout)
    {
        float end=Time.realtimeSinceStartup+timeout;
        while(!finished&&Time.realtimeSinceStartup<end)
        {
            bool done;try{done=condition();}catch{done=false;}
            if(done)yield break;
            yield return null;
        }
        manifest.errors.Add("Condition timed out in "+(current!=null&&recording?current.name:"setup"));
    }
    IEnumerator Run(Action action){try{action();}catch(Exception e){manifest.errors.Add("Action failed: "+e.Message);}yield break;}
    RectTransform Find(string name)
    {
        if(canvas==null)return null;
        foreach(var rect in canvas.GetComponentsInChildren<RectTransform>(false))if(rect.gameObject.name==name)return rect;
        return null;
    }
    Vector2 FramePoint(RectTransform rect)
    {
        var point=new Vector2(rect.rect.width*.5f,rect.rect.height*.5f);
        for(var t=rect;t!=null&&t.GetComponent<Canvas>()==null;t=t.parent as RectTransform)point+=new Vector2(t.anchoredPosition.x,-t.anchoredPosition.y);
        return point;
    }
    IEnumerator Move(Vector2 to,float seconds)
    {
        Vector2 from=cursorPosition;float start=Time.realtimeSinceStartup;
        while(!finished)
        {
            float k=Mathf.Clamp01((Time.realtimeSinceStartup-start)/seconds),e=k*k*(3-2*k);
            Vector2 lift=new Vector2(0,-Mathf.Sin(e*Mathf.PI)*Mathf.Min(50,(to-from).magnitude*.1f));
            Place(Vector2.Lerp(from,to,e)+lift);
            if(k>=1)break;
            yield return null;
        }
        Place(to);
    }
    IEnumerator Hover(string name)
    {
        var rect=Find(name);if(rect==null){manifest.errors.Add("Missing element "+name);yield break;}
        var size=rect.rect.size;
        yield return Move(FramePoint(rect)+new Vector2(Mathf.Min(size.x*.25f,90),Mathf.Min(size.y*.15f,10)),.8f);
    }
    IEnumerator Tap(string name)
    {
        var rect=Find(name);var button=rect!=null?rect.GetComponent<Button>():null;
        if(button==null){manifest.errors.Add("Missing button "+name);yield break;}
        Vector2 point=FramePoint(rect)+new Vector2(5,7);
        yield return Move(point,.6f);
        if(button==null)yield break;
        var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerEnterHandler);
        yield return Pause(.18f);
        if(button==null)yield break;
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerDownHandler);StartCoroutine(Ripple(point));
        yield return Pause(.12f);
        if(button==null)yield break;
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerUpHandler);
        if(button.interactable)ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerClickHandler);
        else manifest.errors.Add("Button not interactable: "+name);
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerExitHandler);
        yield return Pause(.15f);
    }
    IEnumerator TypeSeed(string value)
    {
        var rect=Find("Seed input");var field=rect!=null?rect.GetComponent<InputField>():null;
        if(field==null){manifest.errors.Add("Missing seed input");yield break;}
        Vector2 point=FramePoint(rect)+new Vector2(-30,6);
        yield return Move(point,.7f);StartCoroutine(Ripple(point));
        field.text="";yield return Pause(.35f);
        for(int i=1;i<=value.Length&&!finished;i++){field.text=value.Substring(0,i);yield return Pause(.14f);}
    }
    // Right-drag rotation and wheel zoom, shown with the pointer while the camera follows the same motion.
    IEnumerator Gesture()
    {
        Vector2 start=new Vector2(860,520);yield return Move(start,.7f);
        Vector3 focus=world.Focus;float distance=world.Distance,pitch=world.Pitch,yaw=world.Yaw;
        float t0=Time.realtimeSinceStartup;
        while(!finished)
        {
            float k=Mathf.Clamp01((Time.realtimeSinceStartup-t0)/2.4f),e=k*k*(3-2*k);
            Place(start+new Vector2(220*e,-40*e));world.SetView(focus,distance,Mathf.Lerp(pitch,pitch-8,e),Mathf.Lerp(yaw,yaw+28,e));
            if(k>=1)break;yield return null;
        }
        t0=Time.realtimeSinceStartup;
        while(!finished)
        {
            float k=Mathf.Clamp01((Time.realtimeSinceStartup-t0)/1.6f),e=k*k*(3-2*k);
            world.SetView(focus,Mathf.Lerp(distance,distance*.62f,e),pitch-8,yaw+28);
            if(k>=1)break;yield return null;
        }
    }
    void Place(Vector2 position){cursorPosition=position;if(cursor!=null)cursor.anchoredPosition=new Vector2(position.x-2,-(position.y-2));}
    IEnumerator Ripple(Vector2 at)
    {
        if(ripple==null)yield break;float start=Time.realtimeSinceStartup;
        while(true)
        {
            float k=(Time.realtimeSinceStartup-start)/.45f;if(k>=1)break;
            float size=Mathf.Lerp(14,70,k);ripple.sizeDelta=new Vector2(size,size);ripple.anchoredPosition=new Vector2(at.x,-at.y);
            rippleImage.color=new Color(.33f,.89f,.76f,(1-k)*.9f);yield return null;
        }
        rippleImage.color=Color.clear;
    }
    void BuildCursor()
    {
        var layer=canvas.transform;
        var rippleGo=new GameObject("Showcase ripple",typeof(RectTransform),typeof(RawImage));rippleGo.layer=5;rippleGo.transform.SetParent(layer,false);
        ripple=rippleGo.GetComponent<RectTransform>();ripple.anchorMin=ripple.anchorMax=new Vector2(0,1);ripple.pivot=new Vector2(.5f,.5f);ripple.sizeDelta=new Vector2(40,40);
        rippleImage=rippleGo.GetComponent<RawImage>();rippleImage.texture=RingTexture();rippleImage.color=Color.clear;rippleImage.raycastTarget=false;
        var cursorGo=new GameObject("Showcase pointer",typeof(RectTransform),typeof(RawImage));cursorGo.layer=5;cursorGo.transform.SetParent(layer,false);
        cursor=cursorGo.GetComponent<RectTransform>();cursor.anchorMin=cursor.anchorMax=new Vector2(0,1);cursor.pivot=new Vector2(0,1);cursor.sizeDelta=new Vector2(30,44);
        var image=cursorGo.GetComponent<RawImage>();image.texture=PointerTexture();image.raycastTarget=false;
        Place(cursorPosition);
    }

    // ------------------------------------------------------------------ SUMO GUI capture flags

    bool guiCapturing;
    void GuiFrames(bool on)
    {
        guiCapturing=on;if(string.IsNullOrEmpty(guiFolder))return;
        try{Directory.CreateDirectory(guiFolder);var flag=Path.Combine(guiFolder,"capture.on");if(on)File.WriteAllText(flag,DateTime.UtcNow.ToString("O"));else if(File.Exists(flag))File.Delete(flag);}
        catch(Exception e){manifest.errors.Add("GUI frame flag: "+e.Message);}
    }
    void GuiWindowCapture(bool on)
    {
        if(string.IsNullOrEmpty(guiFolder))return;
        try{Directory.CreateDirectory(guiFolder);var flag=Path.Combine(guiFolder,"window.on");if(on)File.WriteAllText(flag,DateTime.UtcNow.ToString("O"));else if(File.Exists(flag))File.Delete(flag);}
        catch(Exception e){manifest.errors.Add("GUI window flag: "+e.Message);}
    }

    // ------------------------------------------------------------------ frames

    void LateUpdate()
    {
        if(cursor!=null){ripple.SetAsLastSibling();cursor.SetAsLastSibling();}
        if(!recording||finished||Time.realtimeSinceStartup<nextFrame)return;
        try
        {
            float now=Time.realtimeSinceStartup;
            int due=Mathf.Clamp(1+Mathf.FloorToInt((now-nextFrame)*Fps),1,5);
            float sim=client.State!=null?client.State.simulationTime:-1;
            if(previousPixels!=null)for(int i=1;i<due;i++){pipe.Write(previousPixels,0,previousPixels.Length);current.frames++;current.duplicateFrames++;current.frameSim.Add(sim);}
            RenderFrame();var pixels=readback.GetRawTextureData();pipe.Write(pixels,0,pixels.Length);previousPixels=pixels;current.frames++;current.frameSim.Add(sim);nextFrame+=due/(float)Fps;
        }
        catch(Exception e){Finish(e.ToString());}
    }
    void RenderFrame()
    {
        bool clean=view>=0;float t=Mathf.Clamp01((Time.realtimeSinceStartup-shotStart)/shotLength);float ease=t*t*(3-2*t);
        var camera=world.ViewCamera;var oldTarget=camera.targetTexture;var oldRect=camera.rect;var oldMode=canvas.renderMode;var oldUICamera=canvas.worldCamera;bool oldCanvas=canvas.enabled;
        var oldActive=RenderTexture.active;var oldPosition=camera.transform.position;var oldRotation=camera.transform.rotation;float oldFov=camera.fieldOfView;
        try
        {
            canvas.enabled=!clean;RenderTexture.active=target;GL.Clear(true,true,new Color32(9,19,30,255));camera.targetTexture=target;
            if(clean)
            {
                camera.rect=new Rect(0,0,1,1);camera.fieldOfView=48;
                Vector3 focus=new Vector3(-35.5f,0,33.2f);Quaternion rotation;float distance;
                if(view==ViewOrbit){rotation=Quaternion.Euler(Mathf.Lerp(56,61,ease),Mathf.Lerp(-24,12,ease),0);distance=Mathf.Lerp(1860,1660,ease);camera.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*distance,rotation);}
                else if(view==ViewCampusEnd){rotation=Quaternion.Euler(Mathf.Lerp(48,55,ease),Mathf.Lerp(8,-14,ease),0);distance=Mathf.Lerp(1500,1760,ease);camera.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*distance,rotation);}
                else if(view==ViewTop){rotation=Quaternion.Euler(Mathf.Lerp(78,88,ease),Mathf.Lerp(-3,8,ease),0);distance=Mathf.Lerp(1800,1610,ease);camera.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*distance,rotation);}
                else if(view==ViewLibrary){rotation=Quaternion.Euler(Mathf.Lerp(34,27,ease),Mathf.Lerp(-40,30,ease),0);distance=Mathf.Lerp(330,250,ease);camera.transform.SetPositionAndRotation(libraryFocus-rotation*Vector3.forward*distance,rotation);}
                else if(view==ViewRoad){rotation=Quaternion.Euler(55,Mathf.Lerp(-27,3,ease),0);distance=Mathf.Lerp(165,133,ease);camera.transform.SetPositionAndRotation(roadFocus-rotation*Vector3.forward*distance,rotation);}
                else
                {
                    var vehicle=FindVehicle(focusVehicle);if(vehicle!=null)roadFocus=vehicle.transform.position;
                    Vector3 forward=vehicle!=null?vehicle.transform.forward:Vector3.forward;Vector3 offset=-forward*30+Vector3.up*20+Vector3.Cross(Vector3.up,forward)*15;
                    camera.transform.position=roadFocus+offset;camera.transform.rotation=Quaternion.LookRotation(roadFocus+forward*8-camera.transform.position,Vector3.up);camera.fieldOfView=56;
                }
            }
            else
            {
                refresh?.Invoke(ui,null);ui.RefreshSensorDisplay();camera.rect=new Rect(348f/Width,252f/Height,1216f/Width,664f/Height);
                canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=uiCamera;canvas.planeDistance=1;Canvas.ForceUpdateCanvases();
            }
            camera.Render();if(!clean)uiCamera.Render();RenderTexture.active=target;readback.ReadPixels(new Rect(0,0,Width,Height),0,0,false);
        }
        finally
        {camera.targetTexture=oldTarget;camera.rect=oldRect;camera.fieldOfView=oldFov;camera.transform.SetPositionAndRotation(oldPosition,oldRotation);canvas.renderMode=oldMode;canvas.worldCamera=oldUICamera;canvas.enabled=oldCanvas;RenderTexture.active=oldActive;}
    }

    // ------------------------------------------------------------------ scene helpers

    TwinVehicleView FindVehicle(string id){if(string.IsNullOrEmpty(id))return null;foreach(var v in world.GetComponentsInChildren<TwinVehicleView>(false))if(v.VehicleId==id)return v;return null;}
    void ChooseRoadFocus()
    {
        TwinVehicle best=null;float distance=float.MaxValue;
        foreach(var v in client.State?.vehicles??Array.Empty<TwinVehicle>())
        {
            float d=Vector2.Distance(new Vector2(v.x,v.y),new Vector2(950,570))+(v.speed<1?100:0);
            if(d<distance){best=v;distance=d;}
        }
        roadFocus=best!=null?world.Convert(best.x,best.y,TrafficTwinWorld.VehicleReferenceHeight):new Vector3(-35.5f,0,33.2f);focusVehicle=best?.id;
    }
    void ChooseFollowVehicle(){ChooseRoadFocus();if(!string.IsNullOrEmpty(focusVehicle))world.SelectVehicle(focusVehicle);}
    // The most recently departed moving vehicle near the campus centre has the longest trip ahead.
    void SelectYoungMoving()
    {
        TwinVehicle best=null;float bestScore=float.MinValue;
        foreach(var v in client.State?.vehicles??Array.Empty<TwinVehicle>())
        {
            if(v.speed<2||string.IsNullOrEmpty(v.id))continue;
            firstSeen.TryGetValue(v.id,out var seen);
            float score=seen-.05f*Vector2.Distance(new Vector2(v.x,v.y),new Vector2(950,570));
            if(score>bestScore){best=v;bestScore=score;}
        }
        if(best==null){ChooseFollowVehicle();return;}
        focusVehicle=best.id;roadFocus=world.Convert(best.x,best.y,TrafficTwinWorld.VehicleReferenceHeight);world.SelectVehicle(best.id);
    }
    void KeepSelection(){if(world.SelectedVehicle==null)SelectYoungMoving();}
    void FocusRestrictedEdge()
    {
        roadFocus=new Vector3(-35.5f,0,33.2f);
        foreach(var edge in client.Network?.edges??Array.Empty<TwinRoad>())
        {
            if(edge.id!="--970#3"||edge.points==null||edge.points.Length==0)continue;
            var middle=edge.points[edge.points.Length/2];roadFocus=world.Convert(middle.x,middle.y,TrafficTwinWorld.VehicleReferenceHeight);return;
        }
        manifest.errors.Add("Restricted edge not found; road focus uses the campus centre.");
    }
    void LocateLibrary()
    {
        libraryFocus=new Vector3(-35.5f,0,33.2f);
        try
        {
            var asset=Resources.Load<TextAsset>("TrafficResearch/Campus/campus-architecture");var model=world.CampusModel;
            var doc=asset!=null?JsonUtility.FromJson<ArchitectureDocument>(asset.text):null;
            if(doc?.regions==null||model==null)return;
            foreach(var region in doc.regions)
                if(region.id=="library"){libraryFocus=TrafficCampusMap.ToWorld(model,(region.min+region.max)*.5f);return;}
        }
        catch(Exception e){manifest.errors.Add("Library focus: "+e.Message);}
    }
    int BestSite(int exclude)
    {
        int best=exclude==0?1:0;int score=-1;
        var vehicles=client.State?.vehicles??Array.Empty<TwinVehicle>();
        for(int site=0;site<sensors.Sites.Length;site++)
        {
            if(site==exclude)continue;var s=sensors.Sites[site];int value=0;
            foreach(var v in vehicles)if(Vector2.Distance(new Vector2(v.x,v.y),new Vector2(s.x,s.y))<70)value+=v.speed>.5f?3:1;
            if(value>score){score=value;best=site;}
        }
        return Mathf.Clamp(best,0,5);
    }
    // Turn the selected roadside camera towards the nearest moving vehicle, keeping a road-level pitch.
    void AimAtTraffic()
    {
        var site=sensors.SelectedSite;if(site==null||sensors.PreviewCamera==null)return;
        TwinVehicle target=null;float bestDistance=float.MaxValue;
        foreach(var v in client.State?.vehicles??Array.Empty<TwinVehicle>())
        {
            float d=Mathf.Abs(Vector2.Distance(new Vector2(v.x,v.y),new Vector2(site.x,site.y))-35)+(v.speed<.5f?30:0);
            if(d<bestDistance){target=v;bestDistance=d;}
        }
        if(target==null)return;
        var direction=world.Convert(target.x,target.y,TrafficTwinWorld.VehicleReferenceHeight)-sensors.PreviewCamera.transform.position;
        float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,pitch=Mathf.Atan2(-direction.y,new Vector2(direction.x,direction.z).magnitude)*Mathf.Rad2Deg;
        sensors.AdjustView(Mathf.DeltaAngle(sensors.ViewYawDegrees,yaw),pitch-sensors.ViewPitchDegrees);
    }

    // ------------------------------------------------------------------ pointer art

    static Texture2D PointerTexture()
    {
        const int width=30,height=44,samples=4;
        var shape=new[]{new Vector2(2,2),new Vector2(2,36),new Vector2(10,29),new Vector2(15.5f,41),new Vector2(21,38.5f),new Vector2(15.5f,27),new Vector2(25.5f,27)};
        var pixels=new Color[width*height];
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            int inside=0,edge=0;
            for(int sy=0;sy<samples;sy++)
            for(int sx=0;sx<samples;sx++)
            {
                var p=new Vector2(x+(sx+.5f)/samples,y+(sy+.5f)/samples);
                if(InsidePolygon(p,shape))inside++;else if(EdgeDistance(p,shape)<1.7f)edge++;
            }
            float fill=inside/(float)(samples*samples),outline=edge/(float)(samples*samples),alpha=Mathf.Clamp01(fill+outline);
            Color color=Color.Lerp(new Color(.05f,.08f,.11f),Color.white,alpha>0?fill/alpha:0);color.a=alpha;
            pixels[(height-1-y)*width+x]=color;
        }
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
        texture.SetPixels(pixels);texture.Apply(false,true);return texture;
    }
    static Texture2D RingTexture()
    {
        const int size=96;var pixels=new Color[size*size];
        for(int y=0;y<size;y++)
        for(int x=0;x<size;x++)
        {
            float r=new Vector2(x+.5f-size/2f,y+.5f-size/2f).magnitude/(size/2f);
            pixels[y*size+x]=new Color(1,1,1,Mathf.Clamp01(1-Mathf.Abs(r-.82f)/.12f));
        }
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
        texture.SetPixels(pixels);texture.Apply(false,true);return texture;
    }
    static bool InsidePolygon(Vector2 p,Vector2[] polygon)
    {
        bool inside=false;
        for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++)
            if((polygon[i].y>p.y)!=(polygon[j].y>p.y)&&p.x<(polygon[j].x-polygon[i].x)*(p.y-polygon[i].y)/(polygon[j].y-polygon[i].y)+polygon[i].x)inside=!inside;
        return inside;
    }
    static float EdgeDistance(Vector2 p,Vector2[] polygon)
    {
        float best=float.MaxValue;
        for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++)
        {
            Vector2 a=polygon[j],b=polygon[i],ab=b-a;float k=Mathf.Clamp01(Vector2.Dot(p-a,ab)/Mathf.Max(1e-5f,ab.sqrMagnitude));
            best=Mathf.Min(best,(a+ab*k-p).magnitude);
        }
        return best;
    }

    // ------------------------------------------------------------------ lifecycle

    void WriteManifest(){try{File.WriteAllText(Path.Combine(output,"capture-manifest.json"),JsonUtility.ToJson(manifest,true));}catch(IOException){}}
    void Observe(string message,string stack,LogType type){if(manifest!=null&&(type==LogType.Error||type==LogType.Exception||type==LogType.Assert))manifest.errors.Add(message+"\n"+stack);}
    void Finish(string error)
    {
        if(finished)return;finished=true;recording=false;StopAllCoroutines();Application.logMessageReceived-=Observe;
        GuiFrames(false);GuiWindowCapture(false);
        if(error!=null)manifest.errors.Add(error);
        try{pipe?.Close();}catch{}pipe=null;
        try{if(encoder!=null&&!encoder.HasExited)encoder.WaitForExit(5000);}catch{}
        try{if(Active)client.Send(new TwinCommand{action="stop"});}catch{}
        manifest.finishedUtc=DateTime.UtcNow.ToString("O");manifest.result=error==null?"PASS":"FAIL";WriteManifest();
        Debug.Log("[Showcase] "+manifest.result+" clips="+manifest.clips.Count+" errors="+manifest.errors.Count);
        StartCoroutine(QuitSoon(error==null?0:1));
    }
    IEnumerator QuitSoon(int code){float end=Time.realtimeSinceStartup+4;while(Time.realtimeSinceStartup<end)yield return null;Application.Quit(code);}
    void OnDestroy(){try{pipe?.Close();}catch{}encoder?.Dispose();if(target!=null){target.Release();Destroy(target);}if(readback!=null)Destroy(readback);if(uiCamera!=null)Destroy(uiCamera.gameObject);}
}
