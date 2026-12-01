using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Photo-informed finishes restricted to verified, existing building footprints.</summary>
public static class TrafficCampusArchitecture
{
    [Serializable] public sealed class Region
    {
        public string id, sourceUrl, note;
        public bool verified;
        public Vector3 min, max;
        public int[] geometryComponentIds;
    }
    [Serializable] public sealed class ReferenceBuilding
    {
        public string id, sourceUrl, note;
        public Vector3[] footprint;
        public float estimatedHeight, raisedBase, roofRise;
        public int style;
    }
    [Serializable] sealed class Document { public Region[] regions; public ReferenceBuilding[] referenceBuildings; }

    public static void ConfigureMaterials(IEnumerable<Material> materials)
    {
        var asset=Resources.Load<TextAsset>("TrafficResearch/Campus/campus-architecture");
        if(asset==null)return;
        Document doc;
        try{doc=JsonUtility.FromJson<Document>(asset.text);}catch(ArgumentException){return;}
        if(doc==null||doc.regions==null)return;
        foreach(var region in doc.regions)
        {
            if(!region.verified||region.max.x<=region.min.x||region.max.z<=region.min.z)continue;
            Uri uri;
            if(!Uri.TryCreate(region.sourceUrl,UriKind.Absolute,out uri)||!uri.Host.EndsWith(".ntu.edu.cn",StringComparison.OrdinalIgnoreCase))continue;
            string property=region.id=="library"?"_Library":region.id=="gymnasium"?"_Gym":region.id=="fanzeng_gallery"?"_Gallery":
                region.id=="canteen_1"?"_Canteen1":region.id=="canteen_2"?"_Canteen2":region.id=="canteen_3"?"_Canteen3":null;
            if(property==null)continue;
            foreach(var material in materials)
            {
                if(material==null||!material.HasProperty(property+"Min"))continue;
                material.SetVector(property+"Min",new Vector4(region.min.x,region.min.z,0,1));
                material.SetVector(property+"Max",new Vector4(region.max.x,region.max.z,0,1));
            }
            Debug.Log("[CampusArchitecture] Photo-informed finish assigned to verified model footprint: "+region.id);
        }
    }

    /// <summary>Map-footprint reference volumes. Heights are explicitly estimates, not measured BIM.</summary>
    public static void BuildReferenceGeometry(Transform environment)
    {
        var text=Resources.Load<TextAsset>("TrafficResearch/Campus/campus-architecture");
        if(text==null||environment.Find("Official-map reference architecture")!=null)return;
        Document doc;
        try{doc=JsonUtility.FromJson<Document>(text.text);}catch(ArgumentException){return;}
        if(doc==null||doc.referenceBuildings==null)return;
        var root=new GameObject("Official-map reference architecture");
        root.transform.SetParent(environment,false);
        var owner=root.AddComponent<TrafficCampusReferenceOwner>();
        var shader=Resources.Load<Shader>("TrafficResearch/Campus/CampusReferenceArchitecture");
        foreach(var entry in doc.referenceBuildings)
        {
            Uri uri;
            if(entry.footprint==null||entry.footprint.Length<3||entry.estimatedHeight<2f||entry.estimatedHeight>60f||
                !Uri.TryCreate(entry.sourceUrl,UriKind.Absolute,out uri)||!uri.Host.EndsWith(".ntu.edu.cn",StringComparison.OrdinalIgnoreCase))continue;
            for (int i = 0; i < entry.footprint.Length; i++)
                entry.footprint[i] = TrafficCampusMap.ToWorld(environment, entry.footprint[i]);
            var go=new GameObject(entry.id+" · map reference, estimated height");
            go.transform.SetParent(root.transform,false);
            var vertices=new List<Vector3>();var triangles=new List<int>();
            Vector3 centre=Vector3.zero;
            foreach(var point in entry.footprint)centre+=point;
            centre/=entry.footprint.Length;
            // Keep the recovered site's slight tilt at the ground; roofs remain horizontal.
            float ground=centre.y;
            Vector3 bottomCentre=centre+Vector3.up*entry.raisedBase;
            Vector3 topCentre=centre+Vector3.up*(entry.estimatedHeight+entry.roofRise);
            for(int i=0;i<entry.footprint.Length;i++)
            {
                Vector3 a=entry.footprint[i],b=entry.footprint[(i+1)%entry.footprint.Length];
                Vector3 lowA=a+Vector3.up*entry.raisedBase,lowB=b+Vector3.up*entry.raisedBase;
                Vector3 highA=new Vector3(a.x,ground+entry.estimatedHeight,a.z),highB=new Vector3(b.x,ground+entry.estimatedHeight,b.z);
                AddQuad(vertices,triangles,lowA,lowB,highB,highA,go.transform);
                AddTriangle(vertices,triangles,highA,highB,topCentre,go.transform);
                AddTriangle(vertices,triangles,lowB,lowA,bottomCentre,go.transform);
            }
            if(entry.id=="arts_center_bridge")
            {
                // The official photo shows inclined supports below the suspended link.
                // Their locations and dimensions are illustrative, like the estimated hall heights.
                Vector3 span=(entry.footprint[1]-entry.footprint[0]);span.y=0;span=span.normalized;
                Vector3 basePoint=centre-span*3f;
                AddBeam(vertices,triangles,basePoint-span*7f,bottomCentre-span*2f,1.4f,go.transform);
                AddBeam(vertices,triangles,basePoint+span*7f,bottomCentre+span*2f,1.4f,go.transform);
            }
            var mesh=new Mesh{name=entry.id+" reference footprint"};
            mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var material=new Material(shader!=null?shader:Shader.Find("Standard")){name=entry.id+" photo-informed reference finish"};
            material.SetFloat("_Style",entry.style);material.SetFloat("_GroundHeight",ground);
            go.AddComponent<MeshRenderer>().sharedMaterial=material;
            // Colliders participate in existing campus navigation and prevent walking through new volumes.
            go.AddComponent<MeshCollider>().sharedMesh=mesh;
            owner.meshes.Add(mesh);owner.materials.Add(material);
        }
        Debug.Log("[CampusArchitecture] Added "+owner.meshes.Count+" official-map reference volumes; all heights are documented estimates.");
    }

    static void AddQuad(List<Vector3> vertices,List<int> indices,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Transform transform)
    {
        AddTriangle(vertices,indices,a,b,c,transform);AddTriangle(vertices,indices,a,c,d,transform);
    }
    static void AddBeam(List<Vector3> vertices,List<int> indices,Vector3 a,Vector3 b,float width,Transform transform)
    {
        Vector3 axis=(b-a).normalized;
        Vector3 side=Vector3.Cross(axis,Vector3.forward).normalized*width*0.5f;
        Vector3 other=Vector3.Cross(axis,side).normalized*width*0.5f;
        Vector3[] ring={side+other,-side+other,-side-other,side-other};
        for(int i=0;i<4;i++)AddQuad(vertices,indices,a+ring[i],a+ring[(i+1)%4],b+ring[(i+1)%4],b+ring[i],transform);
    }
    static void AddTriangle(List<Vector3> vertices,List<int> indices,Vector3 a,Vector3 b,Vector3 c,Transform transform)
    {
        int first=vertices.Count;vertices.Add(transform.InverseTransformPoint(a));vertices.Add(transform.InverseTransformPoint(b));vertices.Add(transform.InverseTransformPoint(c));
        indices.Add(first);indices.Add(first+1);indices.Add(first+2);
    }
}

public sealed class TrafficCampusReferenceOwner:MonoBehaviour
{
    public readonly List<Mesh> meshes=new List<Mesh>();
    public readonly List<Material> materials=new List<Material>();
    void OnDestroy(){foreach(var mesh in meshes)if(mesh!=null)Destroy(mesh);foreach(var material in materials)if(material!=null)Destroy(material);}
}
