using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Runtime presentation details anchored to the recovered CityEngine meshes.</summary>
public sealed class TrafficCampusAppearance : MonoBehaviour
{
    readonly List<Material> materials = new List<Material>();
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<GameObject> probes = new List<GameObject>();
    bool enhanced;
    TrafficCampusSportsGrounds sportsGrounds;

    public static TrafficCampusAppearance Install(Transform environment)
    {
        var appearance = environment.GetComponent<TrafficCampusAppearance>();
        if (appearance != null) return appearance;
        appearance = environment.gameObject.AddComponent<TrafficCampusAppearance>();
        appearance.ApplyFinishes();
        return appearance;
    }

    void ApplyFinishes()
    {
        Shader facadeShader = Resources.Load<Shader>("TrafficResearch/Campus/CampusBuilding");
        Shader lakeShader = Resources.Load<Shader>("TrafficResearch/Campus/CampusWater");
        if (facadeShader == null || lakeShader == null)
        {
            Debug.LogError("[TrafficCampus] Campus shaders missing.");
            return;
        }
        Material lake = new Material(lakeShader) { name = "Campus lake · static ripples" };
        materials.Add(lake);
        var facades = new Dictionary<int, Material>();
        var lawns = new Dictionary<string, Material>();
        int wallCount = 0, lakeCount = 0;
        foreach (var filter in GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (filter.sharedMesh == null || renderer == null) continue;
            string name = filter.sharedMesh.name.ToLowerInvariant();
            int layer = BuildingLayer(name);
            if (layer >= 4)
            {
                if (!facades.TryGetValue(layer, out Material facade))
                {
                    facade = new Material(facadeShader) { name = "Campus facade " + layer };
                    facade.SetColor("_Color", Color.Lerp(new Color(.67f,.65f,.59f), new Color(.83f,.81f,.75f), (layer - 4) / 4f));
                    facade.SetColor("_Glass",new Color(.17f,.25f,.27f));
                    facade.SetColor("_Roof",new Color(.43f,.46f,.44f));
                    facade.SetMatrix("_CampusMapFromWorld", TrafficCampusMap.FromWorld(transform));
                    facades.Add(layer, facade);
                    materials.Add(facade);
                }
                AssignMaterial(renderer, facade);
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                wallCount++;
            }
            else if (name.Contains("water"))
            {
                AssignMaterial(renderer,lake);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                lakeCount++;
            }
            else if (name.Contains("cityengine") || name.Contains("shapematerial"))
            {
                // One ground palette for lawns, paving, asphalt, courts and tracks, shared with
                // the campus interface project so both applications present the same model.
                if (!lawns.TryGetValue(name, out Material ground))
                {
                    ground = new Material(Shader.Find("Standard")) {name = "Campus ground · " + name, color = GroundColor(name)};
                    ground.SetFloat("_Glossiness",.12f);
                    lawns.Add(name,ground);
                    materials.Add(ground);
                }
                AssignMaterial(renderer,ground);
                renderer.receiveShadows = true;
            }
        }
        TrafficCampusArchitecture.ConfigureMaterials(facades.Values);
        TrafficCampusArchitecture.BuildReferenceGeometry(transform);
        sportsGrounds = TrafficCampusSportsGrounds.Create(transform);
        Debug.Log($"[TrafficCampus] Facade meshes={wallCount}; lake meshes={lakeCount}; map finishes in research coordinates.");
    }

    static Color GroundColor(string name)
    {
        if (name.Contains("shapematerial") || name.EndsWith("_11")) return new Color(.32f,.43f,.24f);
        if (name.EndsWith("_12")) return new Color(.30f,.44f,.27f);
        if (name.EndsWith("_15")) return new Color(.53f,.27f,.20f);
        if (name.EndsWith("_14")) return new Color(.25f,.27f,.27f);
        if (name.EndsWith("_9") || name.EndsWith("_10")) return new Color(.83f,.81f,.65f);
        if (name.EndsWith("_13")) return new Color(.63f,.42f,.31f);
        return new Color(.60f,.60f,.55f);
    }

    public bool Planted => enhanced;

    public void PlantAfterNetworkLoad(IEnumerable<LineRenderer> network, IReadOnlyList<Vector3> stations)
    {
        if (enhanced) return;
        var laneSegments = new List<Vector2[]>();
        foreach (var edge in network)
        {
            var points = new Vector3[edge.positionCount];
            edge.GetPositions(points);
            for (int i = 1; i < points.Length; i++)
                laneSegments.Add(new[]{new Vector2(points[i-1].x,points[i-1].z), new Vector2(points[i].x,points[i].z)});
        }
        PlantAvoiding(laneSegments, stations);
    }

    /// <summary>Plant vegetation clear of the given SUMO lane segments (world XZ) and camera stations.</summary>
    public void PlantAvoiding(List<Vector2[]> laneSegments, IReadOnlyList<Vector3> stations)
    {
        if (enhanced) return;
        if (laneSegments == null || laneSegments.Count == 0) return;
        var green = new List<MeshCollider>();
        var exclusions = new List<MeshCollider>();
        var roads = new List<MeshCollider>();
        var bounds = new Bounds();
        try
        {
            foreach (var filter in GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                string name = filter.sharedMesh.name.ToLowerInvariant();
                if (name.EndsWith("cityenginematerial_11", StringComparison.Ordinal))
                {
                    var probe = MakeProbe(filter);
                    var greenBounds = filter.GetComponent<Renderer>().bounds;
                    if (green.Count == 0) bounds = greenBounds; else bounds.Encapsulate(greenBounds);
                    green.Add(probe);
                }
                else if (IsExclusion(name))
                {
                    var probe = MakeProbe(filter);
                    exclusions.Add(probe);
                    if (name.EndsWith("cityenginematerial_14", StringComparison.Ordinal)) roads.Add(probe);
                }
            }
            var reference = transform.Find("Official-map reference architecture");
            if (reference != null) exclusions.AddRange(reference.GetComponentsInChildren<MeshCollider>());
            Physics.SyncTransforms();
            int count = green.Count == 0 ? 0 : PlantTrees(green, exclusions, roads, bounds, laneSegments, stations);
            enhanced = true;
            if (count == 0) Debug.LogError($"[TrafficCampus] No trees sampled from {green.Count} green surfaces in {bounds}.");
            else Debug.Log($"[TrafficCampus] Planted {count} trees in two combined meshes, outside SUMO lanes and camera clear zones.");
        }
        finally
        {
            foreach (var probe in probes)
                if (probe != null) { probe.SetActive(false); Destroy(probe); }
            probes.Clear();
        }
    }

    // The imported grass footprint and the simulation road graph were aligned separately.
    // Check both, including all directed segments, before placing any canopy.
    static bool ClearOfTraffic(Vector3 point, float crown, List<Vector2[]> segments, IReadOnlyList<Vector3> stations)
    {
        var p = new Vector2(point.x,point.z);
        foreach (var station in stations)
            if ((p - new Vector2(station.x,station.z)).sqrMagnitude < (20f+crown)*(20f+crown)) return false;
        float clearance = crown + 2.5f;
        foreach (var segment in segments)
        {
            Vector2 a = segment[0], ab = segment[1] - a;
            float fraction = Mathf.Clamp01(Vector2.Dot(p-a,ab) / Mathf.Max(ab.sqrMagnitude,.0001f));
            if ((p - (a+fraction*ab)).sqrMagnitude < clearance*clearance) return false;
        }
        return true;
    }

    static void AssignMaterial(Renderer renderer, Material material)
    {
        var replacement = new Material[renderer.sharedMaterials.Length];
        for (int i=0;i<replacement.Length;i++) replacement[i]=material;
        renderer.sharedMaterials=replacement;
    }

    static int BuildingLayer(string name)
    {
        for (int i=4;i<=8;i++)
            if (name.EndsWith("cityenginematerial_"+i,StringComparison.Ordinal)) return i;
        return -1;
    }

    static bool IsExclusion(string name)
    {
        if (BuildingLayer(name) >= 4 || name.Contains("water")) return true;
        // Original pavement, curbs, road markings, asphalt, sports court and parking meshes.
        foreach (int n in new[]{1,2,3,9,10,12,13,14,15,16})
            if (name.EndsWith("cityenginematerial_"+n,StringComparison.Ordinal)) return true;
        return name.EndsWith("cityenginematerial",StringComparison.Ordinal);
    }

    MeshCollider MakeProbe(MeshFilter filter)
    {
        // The campus ModelImporter retains readable geometry so the standalone player can cook these temporary probes.
        var go = new GameObject("Campus sampling surface");
        go.transform.SetParent(filter.transform,false);
        go.layer=2;
        var collider=go.AddComponent<MeshCollider>();
        collider.sharedMesh=filter.sharedMesh;
        probes.Add(go);
        return collider;
    }

    int PlantTrees(List<MeshCollider> green, List<MeshCollider> exclusions,List<MeshCollider> roads, Bounds bounds, List<Vector2[]> lanes, IReadOnlyList<Vector3> stations)
    {
        var random=new System.Random(19122004);
        var placed=new List<Vector3>();
        var trunks=new Geometry();
        var leaves=new Geometry();
        float rayY=bounds.max.y+100f;
        for (int attempt=0;attempt<17000 && placed.Count<420;attempt++)
        {
            float x=Mathf.Lerp(bounds.min.x,bounds.max.x,(float)random.NextDouble());
            float z=Mathf.Lerp(bounds.min.z,bounds.max.z,(float)random.NextDouble());
            Vector3 point;
            if (!GreenPoint(x,z,rayY,green,exclusions,out point)) continue;
            // Prefer genuine verges before filling wider lawns: no invented road spline.
            if(placed.Count<140&&attempt<5000&&roads.Count>0&&!NearRoad(x,z,rayY,roads))continue;
            float radius=Mathf.Lerp(3.2f,6.7f,(float)random.NextDouble());
            if(!ClearOfTraffic(point, radius, lanes, stations)) continue;
            if(sportsGrounds!=null&&sportsGrounds.ExcludesVegetation(x,z,radius))continue;
            bool allowed=true;
            foreach (var old in placed)
                if ((old-point).sqrMagnitude<18f*18f) { allowed=false; break; }
            if (!allowed) continue;
            // Entire crown must remain on vegetation, away from paving/water/building footprints.
            for (int side=0;side<4;side++)
            {
                float a=side*Mathf.PI*0.5f;
                Vector3 edge;
                if (!GreenPoint(x+Mathf.Cos(a)*(radius+1f),z+Mathf.Sin(a)*(radius+1f),rayY,green,exclusions,out edge))
                { allowed=false; break; }
            }
            if (!allowed) continue;
            float height=Mathf.Lerp(7.5f,16f,(float)random.NextDouble());
            float angle=(float)random.NextDouble()*Mathf.PI*2f;
            Color foliage=Color.Lerp(new Color(0.08f,0.24f,0.18f),new Color(0.19f,0.37f,0.24f),(float)random.NextDouble());
            AddTree(trunks,leaves,point,radius,height,angle,foliage,random.NextDouble()>0.72);
            placed.Add(point);
        }
        if (placed.Count==0) return 0;
        Shader vegetation=Resources.Load<Shader>("TrafficResearch/Campus/CampusVegetation");
        var canopyMaterial=new Material(vegetation!=null?vegetation:Shader.Find("Standard")) {name="Campus Tree Canopies"};
        canopyMaterial.color=Color.white;
        var trunkMaterial=new Material(Shader.Find("Standard")) {name="Campus Tree Trunks"};
        trunkMaterial.color=new Color(0.19f,0.15f,0.105f);
        trunkMaterial.SetFloat("_Glossiness",0.1f);
        materials.Add(canopyMaterial);materials.Add(trunkMaterial);
        BuildMesh("Campus Trees · Canopies",leaves,canopyMaterial);
        BuildMesh("Campus Trees · Trunks",trunks,trunkMaterial);
        return placed.Count;
    }

    static bool NearRoad(float x,float z,float y,List<MeshCollider> roads)
    {
        for(int i=0;i<8;i++)
        {
            float a=i*Mathf.PI/4f;
            var ray=new Ray(new Vector3(x+Mathf.Cos(a)*22f,y,z+Mathf.Sin(a)*22f),Vector3.down);
            foreach(var road in roads){RaycastHit hit;if(road.Raycast(ray,out hit,500f))return true;}
        }
        return false;
    }

    static bool GreenPoint(float x,float z,float top,List<MeshCollider> green,List<MeshCollider> exclusions,out Vector3 point)
    {
        var ray=new Ray(new Vector3(x,top,z),Vector3.down);
        point=Vector3.zero;
        bool found=false;
        foreach(var collider in green)
        {
            RaycastHit hit;
            if (collider.Raycast(ray,out hit,500f)) { point=hit.point; found=true; break; }
        }
        if (!found) return false;
        foreach(var collider in exclusions)
        {
            RaycastHit hit;
            if (collider.Raycast(ray,out hit,500f)) return false;
        }
        return true;
    }

    void AddTree(Geometry trunks,Geometry leaves,Vector3 position,float radius,float height,float angle,Color color,bool conifer)
    {
        AddRadial(trunks,position,angle,new[]{0f,height*0.5f},new[]{0.42f,0.25f},6,Color.white);
        if(conifer)
            AddRadial(leaves,position,angle,new[]{height*0.25f,height*0.37f,height*0.66f,height},new[]{radius*0.65f,radius,radius*0.62f,0.05f},8,color);
        else
            AddRadial(leaves,position,angle,new[]{height*0.31f,height*0.43f,height*0.7f,height*0.91f,height},new[]{radius*0.25f,radius*0.85f,radius,radius*0.6f,0.05f},8,color);
    }

    void AddRadial(Geometry geometry,Vector3 origin,float angle,float[] heights,float[] radii,int sides,Color color)
    {
        int start=geometry.vertices.Count;
        for(int ring=0;ring<heights.Length;ring++)
        for(int side=0;side<sides;side++)
        {
            float a=angle+side*Mathf.PI*2f/sides;
            float irregularity=1f+0.13f*Mathf.Sin(side*2.7f+angle*3.1f)+0.06f*Mathf.Cos(ring*2.3f+side);
            Vector3 world=origin+new Vector3(Mathf.Cos(a)*radii[ring]*irregularity,heights[ring],Mathf.Sin(a)*radii[ring]*(1f+0.09f*Mathf.Sin(angle))*irregularity);
            geometry.vertices.Add(transform.InverseTransformPoint(world));
            geometry.colors.Add(color*Mathf.Lerp(0.78f,1.08f,(float)ring/(heights.Length-1)));
        }
        for(int ring=0;ring<heights.Length-1;ring++)
        for(int side=0;side<sides;side++)
        {
            int a=start+ring*sides+side;
            int b=start+ring*sides+(side+1)%sides;
            int c=a+sides;
            int d=b+sides;
            geometry.triangles.Add(a);geometry.triangles.Add(c);geometry.triangles.Add(b);
            geometry.triangles.Add(b);geometry.triangles.Add(c);geometry.triangles.Add(d);
        }
    }

    void BuildMesh(string name,Geometry geometry,Material material)
    {
        var mesh=new Mesh {name=name,indexFormat=IndexFormat.UInt32};
        mesh.SetVertices(geometry.vertices);mesh.SetColors(geometry.colors);mesh.SetTriangles(geometry.triangles,0);
        mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.UploadMeshData(true);
        meshes.Add(mesh);
        var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
        go.transform.SetParent(transform,false);
        go.GetComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;
        renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
    }

    sealed class Geometry
    {
        public readonly List<Vector3> vertices=new List<Vector3>();
        public readonly List<Color> colors=new List<Color>();
        public readonly List<int> triangles=new List<int>();
    }

    void OnDestroy()
    {
        foreach(var material in materials)if(material!=null)Destroy(material);
        foreach(var mesh in meshes)if(mesh!=null)Destroy(mesh);
    }
}
