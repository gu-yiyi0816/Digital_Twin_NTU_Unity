using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable] public sealed class TwinPixelBox { public int x,y,width,height; }
[Serializable] public sealed class TwinCapturedVehicle
{
    public string sumoVehicleId,roadId,laneId,typeId;
    public int instanceId,visiblePixelCount;
    public int[] instanceRgb;
    public float sumoX,sumoY,angleDegrees,speedMetersPerSecond;
    public Vector3 worldPosition;
    public bool bboxValid;
    public TwinPixelBox bbox=new TwinPixelBox();
}
[Serializable] public sealed class TwinCaptureCamera
{
    public int width,height;
    public float nearClip,farClip,vehicleLayerDrawDistance,horizontalFieldOfView,verticalFieldOfView;
    public Vector3 worldPosition;
    public Quaternion worldRotation;
    public float[] K,worldToCamera,projection,cameraToWorld,openCvCameraFromWorld,gpuProjectionForRenderTexture;
    public string matrixLayout="row-major; 4x4 transforms multiply column vectors; K is 3x3";
    public string intrinsicConvention="OpenCV camera: +X right, +Y down, +Z forward. Pixel-center coordinates: center of top-left pixel is (0,0). K uses width/2-0.5 and height/2-0.5. No lens distortion.";
    public string unityViewConvention="Unity world: +Y up. Camera.worldToCameraMatrix uses +X right, +Y up, -Z forward. openCvCameraFromWorld = diag(1,-1,-1,1) * worldToCamera.";
}
[Serializable] public sealed class TwinCaptureAnnotation
{
    public int schemaVersion=1,revision,seed,unityFrame,vehicleCount,visibleVehicleCount,foregroundPixelCount;
    public string runId,scenarioId,strategy,status,capturedUtc,rgbFile="rgb.png",instanceFile="instance.png";
    public float simulationTime,vehiclesDisplayScale=1f,vehicleReferenceHeight=TrafficTwinWorld.VehicleReferenceHeight;
    public Vector3 proceduralVehicleDimensions=new Vector3(1.8f,1.5f,4.5f);
    public bool buildingsVisible;
    public TwinSensorSite site;
    public TwinCaptureCamera camera;
    public TwinCapturedVehicle[] vehicles;
    public string source="Synthetic Unity rendering of a frozen SUMO ground-truth snapshot. Legacy virtual camera sites matched to research network; not real CCTV, measured detections or image recognition.";
    public string sameFrame="World.SnapToSnapshot and both renders execute synchronously without a coroutine yield, with one camera pose and one snapshot reference. RGB and instance images have identical dimensions and frustum.";
    public string instanceEncoding="24-bit integer = R + (G<<8) + (B<<16); PNG bytes are exact IDs, not display colours. 0 is background/non-vehicle geometry. IDs are persistent per run for this capture component; use exported sumoVehicleId mapping across sessions.";
    public string bboxConvention="Top-left origin, integer pixel indices; x/y are inclusive minima, width/height include extrema. Boxes are visible-mask bounds, not amodal/projected boxes. All snapshot vehicles are listed; invisible vehicles have 0 pixels and bboxValid=false. Even one-pixel instances are retained.";
    public string occlusionConvention="Non-vehicle geometry writes black plus depth in the instance pass; nearer geometry occludes vehicles. Transparent surfaces are treated as opaque geometry, with no alpha cutout, shadows or antialiasing in the mask. Disabled/hidden scene geometry does not occlude.";
    public string geometryNotice="Simplified passenger-car visuals use a 4.5 m length, 1.8 m width and 1.5 m total height at scale 1. SUMO getPosition is the front-bumper-center reference: the body mesh extends backward 4.5 m from its visual pivot, with matching collider; body bottom is road Y=5 and roof Y=6.5. Masks describe these procedural shapes, not measured real vehicle silhouettes. Campus/network alignment and historical sites are research references, not survey calibration. One perspective image is not the legacy 360-degree logical detection region.";
    public string sumoWorldConvention="SUMO +X/+Y are local network coordinates; angle 0 points +Y, 90 points +X. Unity x/z = rotation(-177deg)*(SUMO XY - network boundary center) + (-35.5,33.2); vehicle reference Unity Y=5.45; roadside reference Y=5. worldPosition is the rendered front-bumper pivot, not the vehicle centroid.";
    public string maskRendering="ARGB32 linear RenderTexture; point filtering; MSAA=1; HDR=false; no blending, fog or lighting; depth test LEqual and depth writes enabled; no image postprocessing components on this generated camera. RGB uses the same non-MSAA dimensions/frustum.";
}

/// <summary>Explicit one-shot synthetic perception capture; never starts or advances SUMO.</summary>
public sealed class TrafficTwinCapture : MonoBehaviour
{
    public string LastMessage { get; private set; }="暂停实验后，可采集当前观察点的 RGB、实例掩膜和标注。";
    public string LastCaptureDirectory { get; private set; }="";
    public bool Busy { get; private set; }
    TrafficTwinClient client;
    TrafficTwinWorld world;
    TrafficTwinSensors sensors;
    readonly Dictionary<string,int> ids=new Dictionary<string,int>(StringComparer.Ordinal);
    readonly HashSet<int> usedIds=new HashSet<int>();
    string idRun;
    static readonly int IdColor=Shader.PropertyToID("_IDColor");
    sealed class SavedBlock { public Renderer renderer; public int index; public MaterialPropertyBlock original; }
    sealed class PixelExtent
    {
        public int count,minX=int.MaxValue,minY=int.MaxValue,maxX=-1,maxY=-1;
        public void Add(int x,int y){count++;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}
    }
    void Awake(){ResolveComponents();}
    void ResolveComponents(){client=GetComponent<TrafficTwinClient>();world=GetComponent<TrafficTwinWorld>();sensors=GetComponent<TrafficTwinSensors>();}

    public void CaptureDataset()
    {
        if(Busy)return;
        ResolveComponents();
        var state=client!=null?client.State:null;
        if(client==null||world==null||sensors==null||!sensors.Active||!sensors.Ready||sensors.PreviewCamera==null)
        {LastMessage="请先打开就绪的虚拟摄像头观察画面。";return;}
        if(state==null||!state.ok||string.IsNullOrWhiteSpace(state.runId)||state.vehicles==null||
            (state.status!="paused"&&state.status!="stopped")||client.CommandPending||!client.Connected||client.Stale)
        {LastMessage="请等待本机连接正常，并暂停或停止实验后再采集。";return;}
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
        {LastMessage="当前没有图形设备，无法生成真实渲染图像。";return;}
        if(GraphicsSettings.currentRenderPipeline!=null)
        {LastMessage="当前实例采集使用内置渲染管线；其他管线尚未验证。";return;}
        var shader=Resources.Load<Shader>("TrafficResearch/InstanceId");
        if(shader==null||!shader.isSupported){LastMessage="实例掩膜着色器不可用，未保存无效数据。";return;}
        Busy=true;
        try
        {
            world.SnapToSnapshot();
            var camera=sensors.PreviewCamera;
            if(camera.orthographic)throw new InvalidOperationException("当前采集只支持透视相机。");
            var sourceTexture=camera.targetTexture;
            if(sourceTexture==null)throw new InvalidOperationException("观察画面尚未准备好。");
            int width=sourceTexture.width,height=sourceTexture.height;
            var observations=CreateObservations(state);
            var views=world.GetComponentsInChildren<TwinVehicleView>(false);
            var renderedIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var view in views)if(view!=null&&view.isActiveAndEnabled)renderedIds.Add(view.VehicleId);
            if(renderedIds.Count!=observations.Count)throw new InvalidOperationException("渲染车辆与快照不一致，请等待后重试。");
            foreach(var item in observations)if(!renderedIds.Contains(item.sumoVehicleId))throw new InvalidOperationException("渲染车辆缺失，未保存不完整标注。");
            var annotation=new TwinCaptureAnnotation
            {
                runId=state.runId,revision=state.revision,simulationTime=state.simulationTime,status=state.status,
                scenarioId=state.scenarioId,strategy=state.strategy,seed=state.seed,unityFrame=Time.frameCount,
                capturedUtc=DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture),site=sensors.SelectedSite,
                camera=Calibration(camera,width,height),vehicleCount=observations.Count,vehicles=observations.ToArray(),
                buildingsVisible=world.BuildingsVisible
            };
            byte[] rgbBytes,instanceBytes;Color32[] pixels;
            RenderPair(camera,shader,views,width,height,out rgbBytes,out instanceBytes,out pixels);
            if(!ReferenceEquals(state,client.State)||state.revision!=client.State.revision)
                throw new InvalidOperationException("采集期间快照变化，本次未保存。");
            CountVisiblePixels(pixels,width,height,annotation);
            string directory=CaptureDirectory(state,sensors.SelectedSite.id);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory,"rgb.png"),rgbBytes);
            File.WriteAllBytes(Path.Combine(directory,"instance.png"),instanceBytes);
            // Written last: annotations.json indicates a complete three-file capture.
            File.WriteAllText(Path.Combine(directory,"annotations.json"),JsonUtility.ToJson(annotation,true),new UTF8Encoding(false));
            LastCaptureDirectory=directory;
            LastMessage="已采集 RGB、实例掩膜与标注："+annotation.visibleVehicleCount+" 辆像素可见 / "+annotation.vehicleCount+" 辆快照车辆。";
            Debug.Log("[TrafficTwinCapture] Complete: "+directory);
        }
        catch(Exception e){LastMessage="采集未完成："+e.Message;Debug.LogWarning("[TrafficTwinCapture] "+e);}
        finally{Busy=false;}
    }

    List<TwinCapturedVehicle> CreateObservations(TwinState state)
    {
        if(idRun!=state.runId){idRun=state.runId;ids.Clear();usedIds.Clear();}
        var ordered=new List<TwinVehicle>(state.vehicles);
        ordered.Sort((a,b)=>StringComparer.Ordinal.Compare(a?.id,b?.id));
        var seen=new HashSet<string>(StringComparer.Ordinal);var result=new List<TwinCapturedVehicle>();
        foreach(var v in ordered)
        {
            if(v==null||string.IsNullOrWhiteSpace(v.id)||!seen.Add(v.id)||!Finite(v.x)||!Finite(v.y)||!Finite(v.angle)||!Finite(v.speed))
                throw new InvalidOperationException("快照含无效车辆数据。");
            int id;
            if(!ids.TryGetValue(v.id,out id))
            {
                uint hash=2166136261;foreach(byte b in Encoding.UTF8.GetBytes(v.id)){hash^=b;hash=unchecked(hash*16777619);}
                id=(int)(hash&0xFFFFFF);if(id==0)id=1;
                int start=id;while(usedIds.Contains(id)){id=id==0xFFFFFF?1:id+1;if(id==start)throw new InvalidOperationException("实例 ID 空间已用尽。");}
                ids.Add(v.id,id);usedIds.Add(id);
            }
            result.Add(new TwinCapturedVehicle{sumoVehicleId=v.id,instanceId=id,instanceRgb=new[]{id&255,(id>>8)&255,(id>>16)&255},
                sumoX=v.x,sumoY=v.y,angleDegrees=v.angle,speedMetersPerSecond=v.speed,roadId=v.roadId,laneId=v.laneId,typeId=v.typeId,
                worldPosition=world.Convert(v.x,v.y,TrafficTwinWorld.VehicleReferenceHeight)});
        }
        return result;
    }

    void RenderPair(Camera camera,Shader shader,TwinVehicleView[] views,int width,int height,
        out byte[] rgbBytes,out byte[] instanceBytes,out Color32[] pixels)
    {
        rgbBytes=null;instanceBytes=null;pixels=null;
        var oldTarget=camera.targetTexture;var oldActive=RenderTexture.active;
        bool oldHdr=camera.allowHDR,oldMsaa=camera.allowMSAA,oldOcclusion=camera.useOcclusionCulling,oldSrgb=GL.sRGBWrite;
        var oldFlags=camera.clearFlags;var oldBackground=camera.backgroundColor;var oldRect=camera.rect;
        var oldProjection=camera.projectionMatrix;float oldAspect=camera.aspect;
        RenderTexture rgb=null,mask=null;Texture2D rgbRead=null,maskRead=null;
        var saved=new List<SavedBlock>();
        try
        {
            rgb=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default)
                {name="One-shot dataset RGB",antiAliasing=1,filterMode=FilterMode.Point};
            mask=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear)
                {name="One-shot dataset instance IDs",antiAliasing=1,filterMode=FilterMode.Point};
            rgb.Create();mask.Create();
            if(!rgb.IsCreated()||!mask.IsCreated())throw new InvalidOperationException("无法分配采集画面。");
            camera.allowHDR=false;camera.allowMSAA=false;camera.useOcclusionCulling=false;camera.rect=new Rect(0,0,1,1);
            camera.targetTexture=rgb;camera.aspect=oldAspect;camera.projectionMatrix=oldProjection;
            if(!sensors.RenderPreviewNow())throw new InvalidOperationException("RGB 渲染没有执行。");
            rgbRead=ReadTexture(rgb,false);rgbBytes=rgbRead.EncodeToPNG();
            foreach(var view in views)
            {
                if(view==null||!view.isActiveAndEnabled)continue;
                int id=ids[view.VehicleId];var color=new Color((id&255)/255f,((id>>8)&255)/255f,((id>>16)&255)/255f,1);
                foreach(var renderer in view.GetComponentsInChildren<Renderer>(false))
                {
                    ApplyBlock(renderer,-1,color,saved);
                    // Per-material blocks take precedence over renderer-level blocks.
                    for(int index=0;index<renderer.sharedMaterials.Length;index++)ApplyBlock(renderer,index,color,saved);
                }
            }
            camera.targetTexture=mask;camera.aspect=oldAspect;camera.projectionMatrix=oldProjection;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;GL.sRGBWrite=false;
            camera.RenderWithShader(shader,"");
            maskRead=ReadTexture(mask,true);pixels=maskRead.GetPixels32();instanceBytes=maskRead.EncodeToPNG();
            if(rgbBytes==null||rgbBytes.Length==0||instanceBytes==null||instanceBytes.Length==0)
                throw new InvalidOperationException("PNG 编码失败。");
        }
        finally
        {
            for(int i=saved.Count-1;i>=0;i--)
            {
                var block=saved[i];if(block.renderer==null)continue;
                if(block.index<0)block.renderer.SetPropertyBlock(block.original.isEmpty?null:block.original);
                else block.renderer.SetPropertyBlock(block.original.isEmpty?null:block.original,block.index);
            }
            camera.targetTexture=oldTarget;camera.allowHDR=oldHdr;camera.allowMSAA=oldMsaa;camera.useOcclusionCulling=oldOcclusion;
            camera.clearFlags=oldFlags;camera.backgroundColor=oldBackground;camera.rect=oldRect;camera.aspect=oldAspect;camera.projectionMatrix=oldProjection;
            GL.sRGBWrite=oldSrgb;RenderTexture.active=oldActive;
            if(rgbRead!=null)Destroy(rgbRead);if(maskRead!=null)Destroy(maskRead);
            if(rgb!=null){rgb.Release();Destroy(rgb);}if(mask!=null){mask.Release();Destroy(mask);}
        }
    }
    static void ApplyBlock(Renderer renderer,int index,Color color,List<SavedBlock> saved)
    {
        var original=new MaterialPropertyBlock();var modified=new MaterialPropertyBlock();
        if(index<0){renderer.GetPropertyBlock(original);renderer.GetPropertyBlock(modified);}
        else{renderer.GetPropertyBlock(original,index);renderer.GetPropertyBlock(modified,index);}
        saved.Add(new SavedBlock{renderer=renderer,index=index,original=original});modified.SetVector(IdColor,color);
        if(index<0)renderer.SetPropertyBlock(modified);else renderer.SetPropertyBlock(modified,index);
    }
    static Texture2D ReadTexture(RenderTexture target,bool linear)
    {
        RenderTexture.active=target;
        var texture=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false,linear);
        texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);texture.Apply(false,false);return texture;
    }
    static void CountVisiblePixels(Color32[] pixels,int width,int height,TwinCaptureAnnotation annotation)
    {
        var extents=new Dictionary<int,PixelExtent>();foreach(var v in annotation.vehicles)extents.Add(v.instanceId,new PixelExtent());
        if(pixels.Length!=width*height)throw new InvalidOperationException("实例图像尺寸不匹配。");
        for(int i=0;i<pixels.Length;i++)
        {
            var p=pixels[i];int id=p.r|(p.g<<8)|(p.b<<16);if(id==0)continue;
            PixelExtent extent;if(!extents.TryGetValue(id,out extent))throw new InvalidOperationException("实例掩膜出现未知颜色，未保存无效标签。");
            extent.Add(i%width,height-1-i/width);annotation.foregroundPixelCount++;
        }
        foreach(var v in annotation.vehicles)
        {
            var e=extents[v.instanceId];v.visiblePixelCount=e.count;v.bboxValid=e.count>0;
            if(e.count==0)continue;
            annotation.visibleVehicleCount++;v.bbox=new TwinPixelBox{x=e.minX,y=e.minY,width=e.maxX-e.minX+1,height=e.maxY-e.minY+1};
        }
    }
    static TwinCaptureCamera Calibration(Camera camera,int width,int height)
    {
        var p=camera.projectionMatrix;var cv=Matrix4x4.Scale(new Vector3(1,-1,-1))*camera.worldToCameraMatrix;
        return new TwinCaptureCamera{width=width,height=height,nearClip=camera.nearClipPlane,farClip=camera.farClipPlane,
            vehicleLayerDrawDistance=camera.layerCullDistances[TrafficTwinWorld.VehicleRenderLayer],
            horizontalFieldOfView=2*Mathf.Atan(1/p.m00)*Mathf.Rad2Deg,verticalFieldOfView=camera.fieldOfView,
            worldPosition=camera.transform.position,worldRotation=camera.transform.rotation,
            K=new[]{p.m00*width*.5f,-p.m01*width*.5f,(1-p.m02)*width*.5f-.5f,
                -p.m10*height*.5f,p.m11*height*.5f,(1+p.m12)*height*.5f-.5f,0,0,1},
            worldToCamera=Matrix(camera.worldToCameraMatrix),projection=Matrix(p),cameraToWorld=Matrix(camera.cameraToWorldMatrix),
            openCvCameraFromWorld=Matrix(cv),gpuProjectionForRenderTexture=Matrix(GL.GetGPUProjectionMatrix(p,true))};
    }
    static float[] Matrix(Matrix4x4 m){var result=new float[16];for(int row=0;row<4;row++)for(int col=0;col<4;col++)result[row*4+col]=m[row,col];return result;}
    string CaptureDirectory(TwinState state,string site)
    {
        string root=Path.GetFullPath(Path.Combine(client.Config.workspace,"datasets"));
        string leaf="t_"+state.simulationTime.ToString("000000.000",CultureInfo.InvariantCulture)+"_r"+state.revision+"_"+
            DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff",CultureInfo.InvariantCulture)+"_"+Guid.NewGuid().ToString("N").Substring(0,8);
        string result=Path.GetFullPath(Path.Combine(root,SafeName(state.runId),SafeName(site),leaf));
        if(!result.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("采集目录超出工作区。");
        return result;
    }
    static string SafeName(string value)
    {
        var b=new StringBuilder();foreach(char c in value??"")if(char.IsLetterOrDigit(c)||c=='_'||c=='-')b.Append(c);
        if(b.Length==0)throw new InvalidOperationException("实验或观察点名称无效。");return b.ToString();
    }
    static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
}
