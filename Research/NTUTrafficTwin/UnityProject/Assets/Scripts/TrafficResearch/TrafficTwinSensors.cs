using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public sealed class TwinSensorSite
{
    public string id,name,legacyCameraId,junctionId;
    // SUMO XY; height above the research road reference plane. Heading is SUMO
    // degrees (0 = +Y, 90 = +X), and fieldOfView is the horizontal logical aperture.
    public float x,y,height=10,range=75,fieldOfView=360,heading;
}

[Serializable]
sealed class TwinSensorDocument { public TwinSensorSite[] sites=Array.Empty<TwinSensorSite>(); }

/// <summary>
/// Local, simulated roadside observation. Counts are geometric queries over the
/// latest SUMO ground-truth snapshot, not camera detections. Occlusion, recognition
/// accuracy, calibration error and real video streams are deliberately not modeled.
/// </summary>
public sealed class TrafficTwinSensors : MonoBehaviour
{
    public TwinSensorSite[] Sites { get; private set; }=Array.Empty<TwinSensorSite>();
    public int SelectedIndex { get; private set; }=-1;
    public TwinSensorSite SelectedSite=>SelectedIndex>=0&&SelectedIndex<Sites.Length?Sites[SelectedIndex]:null;
    public Texture Preview=>previewTexture;
    public Camera PreviewCamera=>previewCamera;
    public TwinVehicle[] InRangeVehicles { get; private set; }=Array.Empty<TwinVehicle>();
    public TwinVehicle[] VisibleVehicles { get; private set; }=Array.Empty<TwinVehicle>();
    public bool Active { get; private set; }
    public bool Ready=>poseReady&&SelectedSite!=null;
    public float PreviewHorizontalFieldOfView { get; private set; }=90;
    public float ViewYawDegrees { get; private set; }
    public float ViewPitchDegrees { get; private set; }
    public int PreviewFrameCount { get; private set; }
    public float LastPreviewAt { get; private set; }
    public string Status { get; private set; }="等待虚拟路侧站位配置";
    public event Action Changed;

    const float RoadHeight=5,VehicleHeight=TrafficTwinWorld.VehicleReferenceHeight;
    const int SensorLayer=2; // Visible in the research overview; excluded from its own preview.
    readonly List<Material> materials=new List<Material>();
    readonly List<TwinVehicle> inRange=new List<TwinVehicle>(),visible=new List<TwinVehicle>();
    TrafficTwinClient client;
    TrafficTwinWorld world;
    Transform stationRoot;
    Renderer[] indicators=Array.Empty<Renderer>();
    Transform[] cameraHeads=Array.Empty<Transform>();
    Material metalMaterial,caseMaterial,lensMaterial,selectedMaterial,idleMaterial;
    Camera previewCamera;
    RenderTexture previewTexture;
    Vector2 selectedForward=Vector2.up;
    bool started,poseReady,disposed;
    float nextPreviewAt;

    void Awake()
    {
        client=GetComponent<TrafficTwinClient>();world=GetComponent<TrafficTwinWorld>();
        if(client!=null){client.NetworkChanged+=NetworkReady;client.StateChanged+=RefreshDetections;}
    }

    void Start()
    {
        started=true;
        LoadSites();
        EnsurePreview();
        if(Sites.Length>0)SelectedIndex=0;
        NetworkReady();
    }

    void LoadSites()
    {
        string path=Path.Combine(Application.streamingAssetsPath,"TrafficResearch/sensors.json");
        try
        {
            if(!File.Exists(path)){Status="未找到虚拟站位配置";return;}
            var document=JsonUtility.FromJson<TwinSensorDocument>(File.ReadAllText(path));
            var accepted=new List<TwinSensorSite>();var ids=new HashSet<string>();
            foreach(var site in document?.sites??Array.Empty<TwinSensorSite>())
            {
                if(site==null||string.IsNullOrWhiteSpace(site.id)||!Finite(site.x)||!Finite(site.y)||!ids.Add(site.id))
                    continue;
                site.name=string.IsNullOrWhiteSpace(site.name)?site.id:site.name;
                site.height=Finite(site.height)&&site.height>0?Mathf.Clamp(site.height,1,50):10;
                site.range=Finite(site.range)&&site.range>0?Mathf.Clamp(site.range,5,1000):75;
                site.fieldOfView=Finite(site.fieldOfView)&&site.fieldOfView>0?Mathf.Clamp(site.fieldOfView,1,360):360;
                site.heading=Finite(site.heading)?Mathf.Repeat(site.heading,360):0;
                accepted.Add(site);
            }
            Sites=accepted.ToArray();
            Status=Sites.Length>0?"站位已加载 · 等待 SUMO 路网":"配置中没有有效虚拟站位";
            Debug.Log("[TrafficTwinSensors] Loaded "+Sites.Length+" virtual sites. Snapshot ground truth only; no occlusion or AI detection.");
        }
        catch(Exception e)
        {
            Status="虚拟站位配置读取失败";
            Debug.LogWarning("[TrafficTwinSensors] Configuration failed: "+e.GetType().Name);
        }
    }

    void NetworkReady()
    {
        if(!started||disposed)return;
        poseReady=false;
        if(client?.Network==null||world==null){UpdateRenderState();return;}
        BuildStations();
        PositionPreview();
        RefreshDetections();
    }

    void EnsurePreview()
    {
        if(previewCamera!=null||disposed)return;
        previewTexture=new RenderTexture(960,540,24,RenderTextureFormat.ARGB32)
        {name="Virtual roadside preview · 960x540",antiAliasing=1,filterMode=FilterMode.Bilinear};
        previewTexture.Create();
        // A defined empty frame is preferable to uninitialized GPU memory before activation.
        var previous=RenderTexture.active;RenderTexture.active=previewTexture;
        GL.Clear(true,true,new Color32(12,25,36,255));RenderTexture.active=previous;
        var go=new GameObject("Virtual roadside camera",typeof(Camera));go.transform.SetParent(transform,false);
        previewCamera=go.GetComponent<Camera>();previewCamera.enabled=false;
        previewCamera.targetTexture=previewTexture;previewCamera.aspect=16f/9f;
        previewCamera.rect=new Rect(0,0,1,1);previewCamera.clearFlags=CameraClearFlags.SolidColor;
        previewCamera.backgroundColor=new Color32(170,198,214,255);previewCamera.nearClipPlane=.15f;
        previewCamera.cullingMask=~((1<<5)|(1<<SensorLayer));
        previewCamera.allowHDR=false;previewCamera.allowMSAA=false;previewCamera.depth=-10;
    }

    void BuildStations()
    {
        if(stationRoot!=null){stationRoot.gameObject.SetActive(false);Destroy(stationRoot.gameObject);}
        stationRoot=new GameObject("Virtual roadside sites · legacy reference positions").transform;
        stationRoot.SetParent(transform,false);
        EnsureMaterials();indicators=new Renderer[Sites.Length];cameraHeads=new Transform[Sites.Length];
        for(int i=0;i<Sites.Length;i++)
        {
            var site=Sites[i];var station=new GameObject(site.id+" · "+site.name).transform;
            station.SetParent(stationRoot,false);station.position=world.Convert(site.x,site.y,RoadHeight);
            Part(station,"Footing",PrimitiveType.Cube,new Vector3(0,.2f,0),new Vector3(1.1f,.4f,1.1f),caseMaterial);
            Part(station,"Pole",PrimitiveType.Cylinder,new Vector3(0,site.height*.5f,0),new Vector3(.3f,site.height*.5f,.3f),metalMaterial);
            var rotation=Quaternion.LookRotation(AimPoint(site)-world.Convert(site.x,site.y,RoadHeight+site.height),Vector3.up);
            var head=new GameObject("Virtual camera head").transform;head.SetParent(station,false);
            head.localPosition=new Vector3(0,site.height,0);head.rotation=rotation;
            cameraHeads[i]=head;
            Part(head,"Camera housing",PrimitiveType.Cube,Vector3.zero,new Vector3(.6f,.4f,.95f),caseMaterial);
            Part(head,"Sun hood",PrimitiveType.Cube,new Vector3(0,.25f,.07f),new Vector3(.75f,.09f,1.15f),metalMaterial);
            Part(head,"Lens",PrimitiveType.Cube,new Vector3(0,0,.49f),new Vector3(.35f,.25f,.03f),lensMaterial);
            // A modest marker makes a small pole discoverable in the campus-wide view.
            indicators[i]=Part(station,"Station indicator",PrimitiveType.Cylinder,new Vector3(0,.04f,0),new Vector3(5,.035f,5),idleMaterial);
        }
        UpdateIndicators();
    }

    Renderer Part(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material)
    {
        var go=GameObject.CreatePrimitive(type);go.name=name;go.layer=SensorLayer;
        go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
        var collider=go.GetComponent<Collider>();if(collider!=null){collider.enabled=false;Destroy(collider);}
        var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=material;return renderer;
    }

    void EnsureMaterials()
    {
        if(metalMaterial!=null)return;
        metalMaterial=MakeMaterial(new Color32(193,208,214,255));
        caseMaterial=MakeMaterial(new Color32(45,67,78,255));
        lensMaterial=MakeMaterial(new Color32(58,199,202,255));
        selectedMaterial=MakeMaterial(new Color32(78,228,204,255));
        idleMaterial=MakeMaterial(new Color32(75,133,157,255));
    }

    Material MakeMaterial(Color color)
    {
        var shader=Shader.Find("Unlit/Color")??Shader.Find("Sprites/Default");
        if(shader==null)throw new InvalidOperationException("Virtual sensor runtime shader is missing.");
        var value=new Material(shader){name="Virtual roadside marker",color=color};materials.Add(value);return value;
    }

    Vector2 AimDirection(TwinSensorSite site)
    {
        if(client?.Network?.junctions!=null&&!string.IsNullOrEmpty(site.junctionId))
        {
            foreach(var junction in client.Network.junctions)
                if(junction.id==site.junctionId)
                {
                    var direction=new Vector2(junction.x-site.x,junction.y-site.y);
                    if(direction.sqrMagnitude>.25f)return direction.normalized;
                    break;
                }
        }
        float radians=site.heading*Mathf.Deg2Rad;return new Vector2(Mathf.Sin(radians),Mathf.Cos(radians));
    }

    Vector3 AimPoint(TwinSensorSite site)
    {
        // Aim at the associated junction when it is a usable distance from the pole.
        if(client?.Network?.junctions!=null&&!string.IsNullOrEmpty(site.junctionId))
            foreach(var junction in client.Network.junctions)
                if(junction.id==site.junctionId&&new Vector2(junction.x-site.x,junction.y-site.y).sqrMagnitude>1)
                    return world.Convert(junction.x,junction.y,VehicleHeight);
        var forward=AimDirection(site);float distance=Mathf.Max(10,site.range*.55f);
        return world.Convert(site.x+forward.x*distance,site.y+forward.y*distance,VehicleHeight);
    }

    void PositionPreview()
    {
        poseReady=false;
        var site=SelectedSite;
        if(site==null||world==null||client?.Network==null){UpdateRenderState();return;}
        EnsurePreview();
        var position=world.Convert(site.x,site.y,RoadHeight+site.height);
        var direction=AimPoint(site)-position;
        ViewYawDegrees=Mathf.Repeat(Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,360);
        ViewPitchDegrees=Mathf.Clamp(Mathf.Atan2(-direction.y,new Vector2(direction.x,direction.z).magnitude)*Mathf.Rad2Deg,10,85);
        previewCamera.transform.SetPositionAndRotation(position,Quaternion.Euler(ViewPitchDegrees,ViewYawDegrees,0));
        if(SelectedIndex<cameraHeads.Length&&cameraHeads[SelectedIndex]!=null)cameraHeads[SelectedIndex].rotation=previewCamera.transform.rotation;
        selectedForward=AimDirection(site);
        // A single perspective image cannot represent the legacy 360-degree logic.
        // Use a clearly separate 90-degree viewport for wide/panoramic logical sites.
        PreviewHorizontalFieldOfView=site.fieldOfView>=170?90:Mathf.Clamp(site.fieldOfView,20,120);
        previewCamera.fieldOfView=2*Mathf.Atan(Mathf.Tan(PreviewHorizontalFieldOfView*Mathf.Deg2Rad*.5f)/previewCamera.aspect)*Mathf.Rad2Deg;
        // The optical scene extends to the campus skyline. Limit the vehicle layer
        // separately so extending the static backdrop does not extend the observation range.
        var distances=previewCamera.layerCullDistances;
        distances[TrafficTwinWorld.VehicleRenderLayer]=Mathf.Sqrt(site.range*site.range+site.height*site.height)+20;
        previewCamera.farClipPlane=3500;
        previewCamera.layerCullSpherical=false;
        previewCamera.layerCullDistances=distances;
        previewCamera.ResetProjectionMatrix();poseReady=true;UpdateRenderState();
    }

    public void Select(int index)
    {
        if(index<0||index>=Sites.Length)return;
        SelectedIndex=index;UpdateIndicators();PositionPreview();RefreshDetections();nextPreviewAt=0;
    }

    /// <summary>Transient pan/tilt in degrees; positive yaw turns right, positive pitch looks down.</summary>
    public void AdjustView(float yawDelta,float pitchDelta)
    {
        if(!poseReady||previewCamera==null||!Finite(yawDelta)||!Finite(pitchDelta))return;
        ViewYawDegrees=Mathf.Repeat(ViewYawDegrees+yawDelta,360);
        ViewPitchDegrees=Mathf.Clamp(ViewPitchDegrees+pitchDelta,10,85);
        previewCamera.transform.rotation=Quaternion.Euler(ViewPitchDegrees,ViewYawDegrees,0);
        if(SelectedIndex<cameraHeads.Length&&cameraHeads[SelectedIndex]!=null)cameraHeads[SelectedIndex].rotation=previewCamera.transform.rotation;
        RefreshDetections();nextPreviewAt=0;
    }

    /// <summary>Return to the junction-oriented default without modifying the site configuration.</summary>
    public void ResetView(){PositionPreview();RefreshDetections();nextPreviewAt=0;}

    public void SetActive(bool active)
    {
        Active=active;
        if(active&&started&&!poseReady)PositionPreview();
        UpdateRenderState();RefreshDetections();nextPreviewAt=0;
    }

    void UpdateIndicators()
    {
        for(int i=0;i<indicators.Length;i++)if(indicators[i]!=null)
            indicators[i].sharedMaterial=i==SelectedIndex?selectedMaterial:idleMaterial;
    }

    void UpdateRenderState()
    {
        // Manual rendering also works for graphical -batchmode acceptance runs;
        // never let the camera add an automatic screen/texture render on top.
        if(previewCamera!=null)previewCamera.enabled=false;
        if(Sites.Length>0)Status=!poseReady?"等待 SUMO 路网":!Active?"虚拟观察画面已暂停":
            client!=null&&client.Stale?"连接过期 · 保留上一帧仿真真值":"虚拟观察 · SUMO 真值几何筛选";
    }

    void RefreshDetections()
    {
        inRange.Clear();visible.Clear();UpdateRenderState();
        var site=SelectedSite;
        if(Active&&poseReady&&site!=null&&previewCamera!=null)
        {
            float radiusSquared=site.range*site.range;
            float angularThreshold=Mathf.Cos(site.fieldOfView*.5f*Mathf.Deg2Rad);
            foreach(var vehicle in client?.State?.vehicles??Array.Empty<TwinVehicle>())
            {
                if(vehicle==null||!Finite(vehicle.x)||!Finite(vehicle.y))continue;
                var offset=new Vector2(vehicle.x-site.x,vehicle.y-site.y);
                float distanceSquared=offset.sqrMagnitude;
                if(distanceSquared>radiusSquared)continue;
                if(site.fieldOfView<359.99f&&distanceSquared>.0001f&&Vector2.Dot(offset.normalized,selectedForward)<angularThreshold)continue;
                inRange.Add(vehicle);
                var viewport=previewCamera.WorldToViewportPoint(world.Convert(vehicle.x,vehicle.y,VehicleHeight));
                if(viewport.z>=previewCamera.nearClipPlane&&viewport.z<=previewCamera.farClipPlane&&
                    viewport.x>=0&&viewport.x<=1&&viewport.y>=0&&viewport.y<=1)visible.Add(vehicle);
            }
        }
        InRangeVehicles=inRange.Count==0?Array.Empty<TwinVehicle>():inRange.ToArray();
        VisibleVehicles=visible.Count==0?Array.Empty<TwinVehicle>():visible.ToArray();
        Changed?.Invoke();
    }

    // This also updates stale/connection text without pretending that an old snapshot is new.
    void Update(){UpdateRenderState();}
    void LateUpdate()
    {
        if(Active&&Time.realtimeSinceStartup>=nextPreviewAt)
        {nextPreviewAt=Time.realtimeSinceStartup+1f/15f;RenderPreviewNow();}
    }
    public bool RenderPreviewNow()
    {
        if(!Active||!poseReady||!isActiveAndEnabled||previewCamera==null||previewTexture==null||
            SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return false;
        if(!previewTexture.IsCreated())previewTexture.Create();
        previewCamera.Render();PreviewFrameCount++;LastPreviewAt=Time.realtimeSinceStartup;return true;
    }
    void OnDisable(){if(previewCamera!=null)previewCamera.enabled=false;}
    static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    void OnDestroy()
    {
        disposed=true;
        if(client!=null){client.NetworkChanged-=NetworkReady;client.StateChanged-=RefreshDetections;}
        if(previewCamera!=null){previewCamera.enabled=false;previewCamera.targetTexture=null;Destroy(previewCamera.gameObject);}
        if(previewTexture!=null){previewTexture.Release();Destroy(previewTexture);}
        if(stationRoot!=null)Destroy(stationRoot.gameObject);
        foreach(var material in materials)if(material!=null)Destroy(material);
    }
}
