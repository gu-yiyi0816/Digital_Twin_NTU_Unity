using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Runtime presentation details anchored to the recovered CityEngine meshes.</summary>
public sealed class CampusVisualEnhancer : MonoBehaviour
{
    readonly List<Material> materials = new List<Material>();
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<GameObject> probes = new List<GameObject>();
    bool enhanced;
    CampusSportsGrounds sportsGrounds;

    // Navigation sets its presentation light during initialization; apply the real-world
    // daylight treatment once that setup is complete, without changing the saved scene.
    void Start()
    {
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(0.67f,0.74f,0.80f);
        RenderSettings.ambientEquatorColor=new Color(0.45f,0.48f,0.43f);
        RenderSettings.ambientGroundColor=new Color(0.28f,0.28f,0.24f);
        RenderSettings.ambientIntensity=1f;
        RenderSettings.reflectionIntensity=0.22f;
        foreach(var light in FindObjectsOfType<Light>())
        {
            if(light.gameObject.scene!=gameObject.scene||light.type!=LightType.Directional)continue;
            light.transform.rotation=Quaternion.Euler(43f,-30f,0f);
            light.color=new Color(1f,0.96f,0.88f);light.intensity=1.12f;
            light.shadows=LightShadows.Soft;light.shadowStrength=0.65f;
        }
    }

    public static void Enhance(Transform environment)
    {
        if (environment == null) return;
        var enhancer = environment.GetComponent<CampusVisualEnhancer>();
        if (enhancer == null) enhancer = environment.gameObject.AddComponent<CampusVisualEnhancer>();
        enhancer.Apply();
    }

    void Apply()
    {
        if (enhanced) return;
        enhanced = true;
        var filters = GetComponentsInChildren<MeshFilter>();
        Shader buildingShader = Resources.Load<Shader>("SmartCampus/CampusBuilding");
        Shader waterShader = Resources.Load<Shader>("SmartCampus/CampusWater");
        var buildingMaterials = new Dictionary<int, Material>();
        var groundMaterials = new Dictionary<string, Material>();
        Material waterMaterial = null;
        var green = new List<MeshCollider>();
        var exclusions = new List<MeshCollider>();
        var roads = new List<MeshCollider>();
        Bounds greenBounds = new Bounds();
        bool hasGreenBounds = false;
        int facades = 0, lakes = 0;
        try
        {
            foreach (var filter in filters)
            {
                if (filter.sharedMesh == null) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                string name = filter.sharedMesh.name.ToLowerInvariant();
                int layer = BuildingLayer(name);
                if (layer >= 4 && buildingShader != null)
                {
                    Material material;
                    if (!buildingMaterials.TryGetValue(layer, out material))
                    {
                        material = new Material(buildingShader) { name = "Campus Facade " + layer };
                        float level = (layer - 4) / 4f;
                        material.SetColor("_Color", Color.Lerp(new Color(0.67f,0.65f,0.59f),new Color(0.83f,0.81f,0.75f),level));
                        material.SetColor("_Glass", new Color(0.17f,0.25f,0.27f));
                        material.SetColor("_Roof", new Color(0.43f,0.46f,0.44f));
                        buildingMaterials.Add(layer,material);
                        materials.Add(material);
                    }
                    AssignMaterial(renderer, material);
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                    facades++;
                }
                else if (name.Contains("water") && waterShader != null)
                {
                    if (waterMaterial == null)
                    {
                        waterMaterial = new Material(waterShader) { name = "Campus Lake Surface" };
                        materials.Add(waterMaterial);
                    }
                    AssignMaterial(renderer,waterMaterial);
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = true;
                    lakes++;
                }
                else if(name.Contains("cityengine"))
                {
                    Material groundMaterial;
                    if(!groundMaterials.TryGetValue(name,out groundMaterial))
                    {
                        Color color=new Color(0.60f,0.60f,0.55f);
                        if(name.Contains("shapematerial")||name.EndsWith("_11"))color=new Color(0.32f,0.43f,0.24f);
                        else if(name.EndsWith("_12"))color=new Color(0.30f,0.44f,0.27f);
                        else if(name.EndsWith("_15"))color=new Color(0.53f,0.27f,0.20f);
                        else if(name.EndsWith("_14"))color=new Color(0.25f,0.27f,0.27f);
                        else if(name.EndsWith("_9")||name.EndsWith("_10"))color=new Color(0.83f,0.81f,0.65f);
                        else if(name.EndsWith("_13"))color=new Color(0.63f,0.42f,0.31f);
                        groundMaterial=new Material(Shader.Find("Standard")){name="Campus Ground · "+name,color=color};
                        groundMaterial.SetFloat("_Glossiness",0.12f);
                        groundMaterials.Add(name,groundMaterial);materials.Add(groundMaterial);
                    }
                    AssignMaterial(renderer,groundMaterial);renderer.receiveShadows=true;
                }
                if (name.EndsWith("cityenginematerial_11",StringComparison.Ordinal))
                {
                    green.Add(MakeProbe(filter));
                    if (!hasGreenBounds) { greenBounds = renderer.bounds; hasGreenBounds = true; }
                    else greenBounds.Encapsulate(renderer.bounds);
                }
                else if (IsExclusion(name))
                {
                    var probe=MakeProbe(filter);exclusions.Add(probe);
                    if(name.EndsWith("cityenginematerial_14",StringComparison.Ordinal))roads.Add(probe);
                }
            }
            CampusArchitecturalDetails.ConfigureMaterials(buildingMaterials.Values);
            CampusArchitecturalDetails.BuildReferenceGeometry(transform);
            sportsGrounds=CampusSportsGrounds.Create(transform);
            var referenceRoot=transform.Find("Official-map reference architecture");
            if(referenceRoot!=null)exclusions.AddRange(referenceRoot.GetComponentsInChildren<MeshCollider>());
            Physics.SyncTransforms();
            int trees = hasGreenBounds ? PlantTrees(green,exclusions,roads,greenBounds) : 0;
            Debug.Log($"[CampusVisualEnhancer] Facade meshes={facades}; lake meshes={lakes}; trees={trees} in 2 combined meshes. Vegetation sampled only on recovered green geometry.");
        }
        finally
        {
            foreach (var probe in probes)
            {
                if (probe == null) continue;
                probe.SetActive(false);
                Destroy(probe);
            }
            probes.Clear();
        }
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
        // Collider.Raycast reads the cooked mesh; no permanent Read/Write CPU copy is needed.
        var go = new GameObject("Campus sampling surface");
        go.transform.SetParent(filter.transform,false);
        go.layer=2;
        var collider=go.AddComponent<MeshCollider>();
        collider.sharedMesh=filter.sharedMesh;
        probes.Add(go);
        return collider;
    }

    int PlantTrees(List<MeshCollider> green, List<MeshCollider> exclusions,List<MeshCollider> roads, Bounds bounds)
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
        Shader vegetation=Resources.Load<Shader>("SmartCampus/CampusVegetation");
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
