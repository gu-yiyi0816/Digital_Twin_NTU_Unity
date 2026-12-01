using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>Research scene only; legacy file-polling components never get a Start call.</summary>
public static class TrafficTwinBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.name!="NTU_3D_SUMO"||UnityEngine.Object.FindObjectOfType<TrafficTwinWorkbench>()!=null)return;
        foreach(var root in scene.GetRootGameObjects())
        foreach(var old in root.GetComponentsInChildren<MonoBehaviour>(true))
            if(old!=null&&!(old is EventSystem)&&!(old is BaseInputModule))old.enabled=false;
        foreach(var camera in UnityEngine.Object.FindObjectsOfType<Camera>())camera.enabled=false;
        var go=new GameObject("NTU Traffic Research Workbench");
        go.AddComponent<TrafficTwinClient>();go.AddComponent<TrafficTwinWorld>();go.AddComponent<TrafficTwinSensors>();go.AddComponent<TrafficTwinCapture>();go.AddComponent<TrafficTwinPerception>();go.AddComponent<TrafficTwinWorkbench>();
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-showcase-capture")>=0)go.AddComponent<TrafficTwinShowcaseCapture>();
        Debug.Log("[TrafficTwin] Research workbench installed; legacy SUMO auto-start disabled.");
    }
}

public sealed class TwinVehicleView : MonoBehaviour
{
    public string VehicleId; public Renderer Body; public Vector3 Target; public Quaternion Heading;
}

public sealed class TrafficTwinWorld : MonoBehaviour
{
    public const float VehicleReferenceHeight=5.45f;
    public const int VehicleRenderLayer=27;
    public Camera ViewCamera {get;private set;}
    public string SelectedId {get;private set;}
    public bool Following {get;private set;}
    public bool BuildingsVisible {get;private set;}=true;
    /// <summary>Recorders switch off physical mouse input so a stray pointer cannot move the camera.</summary>
    public bool InputEnabled=true;
    public Vector3 Focus=>focus; public float Distance=>distance; public float Pitch=>pitch; public float Yaw=>yaw;
    public bool CampusPlanted=>campusAppearance!=null&&campusAppearance.Planted;
    public Transform CampusModel=>buildingRoot;
    public int RenderedVehicleCount=>vehicles.Count;
    public string ViewDescription=>Following?"车辆跟随":topDown?"路网俯视":"三维研究视角";
    public TwinVehicle SelectedVehicle
    {get {if(client==null||client.State?.vehicles==null)return null;return Array.Find(client.State.vehicles,x=>x.id==SelectedId);}}
    readonly Dictionary<string,LineRenderer> roads=new Dictionary<string,LineRenderer>();
    readonly Dictionary<LineRenderer,Color> paintedRoads=new Dictionary<LineRenderer,Color>();
    readonly Dictionary<string,TwinVehicleView> vehicles=new Dictionary<string,TwinVehicleView>();
    readonly HashSet<string> seenVehicles=new HashSet<string>();
    readonly List<string> removedVehicles=new List<string>();
    readonly Dictionary<string,Renderer> signals=new Dictionary<string,Renderer>();
    readonly Stack<TwinVehicleView> pool=new Stack<TwinVehicleView>();
    readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
    TrafficTwinClient client; Transform roadRoot,vehicleRoot,buildingRoot;
    Material roadMaterial,slowMaterial,fastMaterial,selectedMaterial,glassMaterial,signalRed,signalGreen;
    Mesh vehicleBodyMesh;
    TrafficCampusAppearance campusAppearance;
    Vector3 focus=new Vector3(-35.5f,0,33.2f); float distance=1700,yaw=-3,pitch=58; bool topDown;
    string lastRun;
    bool stableCameraRoads;
    const float NetworkRotation=-177f;
    static readonly float NetworkSin=Mathf.Sin(NetworkRotation*Mathf.Deg2Rad);
    static readonly float NetworkCos=Mathf.Cos(NetworkRotation*Mathf.Deg2Rad);
    static readonly Color IdleRoad=new Color32(178,186,186,120);
    static readonly Color SlowRoad=new Color32(243,149,82,255), FastRoad=new Color32(49,175,166,255);
    void Start()
    {
        client=GetComponent<TrafficTwinClient>();
        var cameraGo=new GameObject("Research Camera",typeof(Camera));cameraGo.transform.SetParent(transform);
        ViewCamera=cameraGo.GetComponent<Camera>();ViewCamera.clearFlags=CameraClearFlags.SolidColor;
        ViewCamera.backgroundColor=new Color32(11,24,35,255);ViewCamera.nearClipPlane=.5f;ViewCamera.farClipPlane=6000;ViewCamera.fieldOfView=54;
        ViewCamera.cullingMask=~(1<<5);
        roadRoot=new GameObject("SUMO network · local coordinates").transform;roadRoot.SetParent(transform);
        vehicleRoot=new GameObject("SUMO vehicles · snapshot").transform;vehicleRoot.SetParent(transform);
        roadMaterial=Material(Color.white,"Sprites/Default");
        var paint=Resources.Load<Shader>("TrafficResearch/SedanPaint");
        fastMaterial=SedanPaint(paint,new Color32(83,226,193,255));slowMaterial=SedanPaint(paint,new Color32(247,180,88,255));
        selectedMaterial=SedanPaint(paint,new Color32(250,244,174,255));glassMaterial=Material(new Color32(31,55,71,255));
        signalRed=Material(new Color32(245,109,106,255));signalGreen=Material(new Color32(63,206,166,255));
        foreach(var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if(root==gameObject)continue;
            if(root.name.IndexOf("NTU 3D",StringComparison.OrdinalIgnoreCase)>=0)buildingRoot=root.transform;
            else if(root.GetComponentsInChildren<MeshRenderer>().Length>0&&root.name!="Directional Light")root.SetActive(false);
        }
        if (buildingRoot != null) campusAppearance = TrafficCampusAppearance.Install(buildingRoot);
        foreach(var light in FindObjectsOfType<Light>())light.enabled=false;
        var lightGo=new GameObject("Research daylight",typeof(Light));lightGo.transform.SetParent(transform);lightGo.transform.rotation=Quaternion.Euler(55,-35,0);
        var daylight=lightGo.GetComponent<Light>();daylight.type=LightType.Directional;daylight.intensity=1.12f;daylight.color=new Color(1f,.96f,.88f);daylight.shadowStrength=.65f;daylight.shadows=LightShadows.Soft;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.67f,.74f,.80f);
        RenderSettings.ambientEquatorColor=new Color(.45f,.48f,.43f);
        RenderSettings.ambientGroundColor=new Color(.28f,.28f,.24f);
        RenderSettings.ambientIntensity=1f;RenderSettings.reflectionIntensity=.22f;RenderSettings.fog=false;
        var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);ground.name="Research ground";ground.transform.SetParent(transform);
        ground.transform.position=new Vector3(-35.5f,-6,33.2f);ground.transform.localScale=new Vector3(2600,1,1700);
        ground.GetComponent<Renderer>().sharedMaterial=Material(new Color32(16,32,43,255));Destroy(ground.GetComponent<Collider>());
        client.NetworkChanged+=BuildNetwork;client.StateChanged+=ApplySnapshot;
        if(client.Network!=null)BuildNetwork();
        if(campusAppearance!=null)StartCoroutine(PlantFromLocalNetwork());
        // The recovered model uses a legacy visual transform, not surveyed control points.
    }
    // Vegetation uses the same SUMO network file that the bridge serves, so the campus is complete
    // before the experiment service connects and every canopy stays clear of the simulated lanes.
    System.Collections.IEnumerator PlantFromLocalNetwork()
    {
        yield return null;
        if(campusAppearance==null||campusAppearance.Planted)yield break;
        var segments=ReadLocalLaneSegments();
        if(segments==null||segments.Count==0)yield break;
        var stations=new List<Vector3>();
        var sensors=GetComponent<TrafficTwinSensors>();
        if(sensors!=null&&sensors.Sites!=null)foreach(var site in sensors.Sites)stations.Add(Convert(site.x,site.y));
        campusAppearance.PlantAvoiding(segments,stations);
    }
    List<Vector2[]> ReadLocalLaneSegments()
    {
        try
        {
            string folder=System.IO.Path.Combine(client.Config.workspace,"scenarios");
            string file=System.IO.Path.Combine(folder,"ntu_research.net.xml");
            if(!System.IO.File.Exists(file))
            {
                if(!System.IO.Directory.Exists(folder))return null;
                var candidates=System.IO.Directory.GetFiles(folder,"*.net.xml");
                if(candidates.Length==0)return null;
                file=candidates[0];
            }
            var invariant=System.Globalization.CultureInfo.InvariantCulture;
            var style=System.Globalization.NumberStyles.Float;
            float cx=1078.065f,cy=655.615f;
            var shapes=new List<string>();
            var settings=new System.Xml.XmlReaderSettings{IgnoreComments=true,IgnoreWhitespace=true,DtdProcessing=System.Xml.DtdProcessing.Ignore};
            using(var reader=System.Xml.XmlReader.Create(file,settings))
            {
                bool inEdge=false,taken=false;string edgeShape=null;
                while(reader.Read())
                {
                    if(reader.NodeType!=System.Xml.XmlNodeType.Element)continue;
                    if(reader.Name=="location")
                    {
                        var b=(reader.GetAttribute("convBoundary")??"").Split(',');
                        if(b.Length==4&&float.TryParse(b[0],style,invariant,out float x0)&&float.TryParse(b[1],style,invariant,out float y0)&&
                           float.TryParse(b[2],style,invariant,out float x1)&&float.TryParse(b[3],style,invariant,out float y1))
                        {cx=(x0+x1)/2;cy=(y0+y1)/2;}
                    }
                    else if(reader.Name=="edge")
                    {
                        string id=reader.GetAttribute("id")??"";
                        inEdge=reader.GetAttribute("function")!="internal"&&!id.StartsWith(":");taken=false;edgeShape=reader.GetAttribute("shape");
                    }
                    else if(reader.Name=="lane"&&inEdge&&!taken)
                    {
                        taken=true;string shape=reader.GetAttribute("shape")??edgeShape;
                        if(!string.IsNullOrEmpty(shape))shapes.Add(shape);
                    }
                    else if(reader.Name=="junction")inEdge=false;
                }
            }
            var segments=new List<Vector2[]>();
            foreach(var shape in shapes)
            {
                Vector2? previous=null;
                foreach(var pair in shape.Split(' '))
                {
                    var xy=pair.Split(',');
                    if(xy.Length<2||!float.TryParse(xy[0],style,invariant,out float x)||!float.TryParse(xy[1],style,invariant,out float y))continue;
                    float dx=x-cx,dy=y-cy;
                    var point=new Vector2(dx*NetworkCos-dy*NetworkSin-35.5f,dx*NetworkSin+dy*NetworkCos+33.2f);
                    if(previous.HasValue)segments.Add(new[]{previous.Value,point});
                    previous=point;
                }
            }
            return segments;
        }
        catch(Exception e){Debug.LogWarning("[TrafficTwin] Local SUMO network unavailable for vegetation: "+e.Message);return null;}
    }
    Material Material(Color color,string shader="Unlit/Color")
    {var m=new Material(Shader.Find(shader));m.color=color;owned.Add(m);return m;}
    Material SedanPaint(Shader shader,Color color)
    {var paint=new Material(shader){color=color,enableInstancing=true};owned.Add(paint);return paint;}
    public Vector3 Convert(float x,float y,float height=5f)
    {
        var net=client?.Network;float cx=net!=null?(net.minX+net.maxX)/2:1078.065f,cy=net!=null?(net.minY+net.maxY)/2:655.615f;
        float dx=x-cx,dy=y-cy;
        return new Vector3(dx*NetworkCos-dy*NetworkSin-35.5f,height,dx*NetworkSin+dy*NetworkCos+33.2f);
    }
    void BuildNetwork()
    {
        foreach(Transform child in roadRoot)Destroy(child.gameObject);roads.Clear();signals.Clear();
        paintedRoads.Clear();
        foreach(var edge in client.Network.edges)
        {
            if(edge.points==null||edge.points.Length<2)continue;
            var go=new GameObject("edge "+edge.id);go.transform.SetParent(roadRoot);
            var line=go.AddComponent<LineRenderer>();line.sharedMaterial=roadMaterial;line.useWorldSpace=true;
            // Road ribbons lie on the XZ road plane. Camera-facing strips turn
            // upright in low-angle views and can incorrectly occlude vehicles.
            go.transform.rotation=Quaternion.Euler(-90,0,0);line.alignment=LineAlignment.TransformZ;
            line.positionCount=edge.points.Length;line.widthMultiplier=2.6f;line.numCornerVertices=2;
            PaintRoad(line,IdleRoad);
            for(int i=0;i<edge.points.Length;i++)line.SetPosition(i,Convert(edge.points[i].x,edge.points[i].y));
            roads[edge.id]=line;
        }
        if(client.Network.junctions!=null)foreach(var node in client.Network.junctions)
        {
            if(node.type==null||!node.type.Contains("traffic_light"))continue;
            var go=GameObject.CreatePrimitive(PrimitiveType.Cylinder);go.name="signal "+node.id;go.transform.SetParent(roadRoot);
            go.transform.position=Convert(node.x,node.y,5.2f);go.transform.localScale=new Vector3(2.4f,.12f,2.4f);
            Destroy(go.GetComponent<Collider>());var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=glassMaterial;signals[node.id]=renderer;
        }
        if (campusAppearance != null)
        {
            var stations = new List<Vector3>();
            var sensors = GetComponent<TrafficTwinSensors>();
            if (sensors != null)
                foreach (var site in sensors.Sites) stations.Add(Convert(site.x,site.y));
            campusAppearance.PlantAfterNetworkLoad(roads.Values, stations);
        }
        ApplySnapshot();
    }
    void ApplySnapshot()
    {
        var state=client.State;if(state==null)return;
        bool changedRun=state.runId!=lastRun;
        if(changedRun){lastRun=state.runId;SelectedId=null;Following=false;}
        seenVehicles.Clear();
        foreach(var vehicle in state.vehicles??Array.Empty<TwinVehicle>())
        {
            seenVehicles.Add(vehicle.id);
            bool newView=!vehicles.TryGetValue(vehicle.id,out var view);
            if(newView)
            {
                view=pool.Count>0?pool.Pop():MakeVehicle();
                view.VehicleId=vehicle.id;
                vehicles.Add(vehicle.id,view);
            }
            view.Target=Convert(vehicle.x,vehicle.y,VehicleReferenceHeight);
            view.Heading=Quaternion.Euler(0,vehicle.angle-NetworkRotation,0);
            if(newView||changedRun)view.transform.SetPositionAndRotation(view.Target,view.Heading);
            var material=vehicle.id==SelectedId?selectedMaterial:vehicle.speed<.1f?slowMaterial:fastMaterial;
            if(view.Body.sharedMaterial!=material)view.Body.sharedMaterial=material;
            if(newView)view.gameObject.SetActive(true);
        }
        removedVehicles.Clear();
        foreach(var pair in vehicles)
            if(!seenVehicles.Contains(pair.Key))removedVehicles.Add(pair.Key);
        foreach(var id in removedVehicles){var view=vehicles[id];view.gameObject.SetActive(false);pool.Push(view);vehicles.Remove(id);}
        if(SelectedId!=null&&!vehicles.ContainsKey(SelectedId)){SelectedId=null;Following=false;}

        // Preserve dashboard colours while a synchronous camera render uses neutral roads.
        if(stableCameraRoads)return;
        foreach(var road in paintedRoads.Keys)PaintRoad(road,IdleRoad);
        paintedRoads.Clear();
        foreach(var edge in state.edges??Array.Empty<TwinEdgeState>())
        {
            if(edge.vehicleCount==0||!roads.TryGetValue(edge.id,out var line))continue;
            var color=Color.Lerp(SlowRoad,FastRoad,Mathf.Clamp01(edge.meanSpeed/6.94f));
            PaintRoad(line,color);
            paintedRoads[line]=color;
        }
        // A junction normally has mixed red/green approaches. Keep neutral markers;
        // a single junction-wide green would falsely imply every approach can proceed.
    }
    // Lanes without vehicles are a thin translucent grey trace so the shared campus model
    // (roads, paving, trees) reads as in the campus interface; occupied lanes carry the speed colour.
    static void PaintRoad(LineRenderer line,Color color)
    {
        line.widthMultiplier=color==IdleRoad?1.4f:2.6f;
        line.startColor=color;
        line.endColor=color;
    }
    TwinVehicleView MakeVehicle()
    {
        var body=new GameObject("Research vehicle",typeof(MeshFilter),typeof(MeshRenderer),typeof(BoxCollider));
        body.layer=VehicleRenderLayer;
        body.transform.SetParent(vehicleRoot,false);
        if(vehicleBodyMesh==null)
        {
            vehicleBodyMesh=TrafficTwinSedan.Create();
            owned.Add(vehicleBodyMesh);
        }
        body.GetComponent<MeshFilter>().sharedMesh=vehicleBodyMesh;
        var hitbox=body.GetComponent<BoxCollider>();
        hitbox.center=vehicleBodyMesh.bounds.center;hitbox.size=vehicleBodyMesh.bounds.size;
        var view=body.AddComponent<TwinVehicleView>();view.Body=body.GetComponent<Renderer>();return view;
    }
    public void SetViewport(Rect rect){if(ViewCamera!=null)ViewCamera.rect=rect;}
    public void Overview(){Following=false;topDown=false;focus=new Vector3(-35.5f,0,33.2f);distance=1700;pitch=58;yaw=-3;}
    public void TopView(){Following=false;topDown=true;focus=new Vector3(-35.5f,0,33.2f);distance=1800;pitch=89.8f;yaw=-3;}
    public void SetView(Vector3 newFocus,float newDistance,float newPitch,float newYaw)
    {Following=false;topDown=newPitch>89f;focus=newFocus;distance=Mathf.Clamp(newDistance,35,3000);pitch=Mathf.Clamp(newPitch,20,89.8f);yaw=newYaw;}
    public void SetNetworkVisible(bool visible){if(roadRoot!=null)roadRoot.gameObject.SetActive(visible);if(vehicleRoot!=null)vehicleRoot.gameObject.SetActive(visible);}
    public void ToggleBuildings(){BuildingsVisible=!BuildingsVisible;if(buildingRoot!=null)buildingRoot.gameObject.SetActive(BuildingsVisible);}
    public void FollowSelected(){if(SelectedVehicle!=null){Following=!Following;if(Following){distance=100;pitch=40;topDown=false;}}}
    public void SelectFirst(){if(client.State?.vehicles?.Length>0){SelectedId=client.State.vehicles[0].id;ApplySnapshot();}}
    public void SelectVehicle(string id){if(client.State?.vehicles!=null&&Array.Exists(client.State.vehicles,x=>x.id==id)){SelectedId=id;ApplySnapshot();}}
    public void SnapToSnapshot(){ApplySnapshot();foreach(var view in vehicles.Values){view.transform.SetPositionAndRotation(view.Target,view.Heading);}Physics.SyncTransforms();}
    /// <summary>Keep dashboard speed colours out of both background and RGB analysis images.</summary>
    public void WithStableCameraRoads(Action render)
    {
        if(stableCameraRoads){render();return;}
        stableCameraRoads=true;
        try
        {
            foreach(var road in paintedRoads.Keys)PaintRoad(road,IdleRoad);
            render();
        }
        finally
        {
            foreach(var entry in paintedRoads)PaintRoad(entry.Key,entry.Value);
            stableCameraRoads=false;
        }
    }
    void Update()
    {
        if(ViewCamera==null)return;
        bool over=InputEnabled&&ViewCamera.pixelRect.Contains(Input.mousePosition)&&(EventSystem.current==null||!EventSystem.current.IsPointerOverGameObject());
        if(over)
        {
            distance=Mathf.Clamp(distance*(1-Input.mouseScrollDelta.y*.1f),35,3000);
            if(Input.GetMouseButton(1)){Following=false;topDown=false;yaw+=Input.GetAxis("Mouse X")*3;pitch=Mathf.Clamp(pitch-Input.GetAxis("Mouse Y")*3,20,89.8f);}
            if(Input.GetMouseButton(2))
            {Following=false;focus-=ViewCamera.transform.right*Input.GetAxis("Mouse X")*distance*.004f;var forward=ViewCamera.transform.forward;forward.y=0;focus-=forward.normalized*Input.GetAxis("Mouse Y")*distance*.004f;}
            if(Input.GetMouseButtonDown(0))
            {
                RaycastHit hit;if(Physics.Raycast(ViewCamera.ScreenPointToRay(Input.mousePosition),out hit,6000))
                {var vehicle=hit.collider.GetComponent<TwinVehicleView>();if(vehicle!=null){SelectedId=vehicle.VehicleId;ApplySnapshot();}}
            }
        }
        // Bounded interpolation between received positions; never extrapolate a lost connection.
        float blend=client.Stale?0:1-Mathf.Exp(-Time.unscaledDeltaTime*14);
        foreach(var view in vehicles.Values)
        {
            view.transform.position=Vector3.Lerp(view.transform.position,view.Target,blend);view.transform.rotation=Quaternion.Slerp(view.transform.rotation,view.Heading,blend);
        }
        if(Following&&SelectedId!=null&&vehicles.ContainsKey(SelectedId))focus=vehicles[SelectedId].transform.position;
        var rotation=Quaternion.Euler(pitch,yaw,0);ViewCamera.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*distance,rotation);
    }
    void OnDestroy(){if(client!=null){client.NetworkChanged-=BuildNetwork;client.StateChanged-=ApplySnapshot;}foreach(var item in owned)if(item!=null)Destroy(item);}
}
