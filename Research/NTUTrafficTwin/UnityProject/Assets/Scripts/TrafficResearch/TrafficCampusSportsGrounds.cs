using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Official-plan sports field surfaces. Diagram dimensions are not certified track lengths.</summary>
public sealed class TrafficCampusSportsGrounds:MonoBehaviour
{
    [Serializable] public sealed class Field
    {
        public string id,sourceUrl,note;
        public Vector3 centre,axis;
        public float width,length;
    }
    [Serializable] sealed class Document { public Field[] fields; }
    Field[] fields=new Field[0];
    readonly List<Mesh> meshes=new List<Mesh>();
    readonly List<Material> materials=new List<Material>();
    public static TrafficCampusSportsGrounds Create(Transform environment)
    {
        var existing=environment.GetComponent<TrafficCampusSportsGrounds>();if(existing!=null)return existing;
        var component=environment.gameObject.AddComponent<TrafficCampusSportsGrounds>();component.Build();return component;
    }
    void Build()
    {
        var asset=Resources.Load<TextAsset>("TrafficResearch/Campus/campus-sports");if(asset==null)return;
        Document doc;try{doc=JsonUtility.FromJson<Document>(asset.text);}catch(ArgumentException){return;}
        if(doc==null||doc.fields==null)return;fields=doc.fields;
        var shader=Resources.Load<Shader>("TrafficResearch/Campus/CampusSportsSurface");
        if(shader==null){Debug.LogError("[CampusSports] Reference field shader missing.");return;}
        foreach(var field in fields)
        {
            Uri uri;
            if(field.width<10||field.length<field.width||!Uri.TryCreate(field.sourceUrl,UriKind.Absolute,out uri)||!uri.Host.EndsWith(".ntu.edu.cn",StringComparison.OrdinalIgnoreCase))continue;
            var go=new GameObject(field.id+" · official-plan sports reference");go.transform.SetParent(transform,false);
            Vector3 axis=field.axis;axis.y=0;axis.Normalize();Vector3 side=Vector3.Cross(Vector3.up,axis);
            var vertices=new Vector3[4];var uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
            for(int i=0;i<4;i++)
            {
                Vector3 p=field.centre+side*((uv[i].x-.5f)*field.width)+axis*((uv[i].y-.5f)*field.length);
                // Follow the recovered tilted campus plane with a small anti-z-fighting offset.
                p.y=4.952f-.029028f*(p.z+1f)+.42f;
                vertices[i]=go.transform.InverseTransformPoint(TrafficCampusMap.ToWorld(transform,p));
            }
            var mesh=new Mesh{name=field.id+" reference ground"};mesh.vertices=vertices;mesh.uv=uv;
            mesh.triangles=new[]{0,2,1,0,3,2};mesh.RecalculateNormals();mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var material=new Material(shader){name=field.id+" running track and pitch"};
            material.SetVector("_Dimensions",new Vector4(field.width,field.length,0,0));
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=true;
            go.AddComponent<MeshCollider>().sharedMesh=mesh;meshes.Add(mesh);materials.Add(material);
            // From here on the field is tested against candidate trees in traffic-world space.
            Vector3 centreWorld = TrafficCampusMap.ToWorld(transform, field.centre);
            field.axis = (TrafficCampusMap.ToWorld(transform, field.centre + field.axis) - centreWorld).normalized;
            field.centre = centreWorld;
        }
        Debug.Log("[CampusSports] Added "+meshes.Count+" official-plan running-track/pitch references; vegetation excluded from the complete sports boundaries. Track lengths are not surveyed.");
    }
    public bool ExcludesVegetation(float x,float z,float crownRadius)
    {
        foreach(var field in fields)
        {
            Vector3 axis=field.axis;axis.y=0;axis.Normalize();Vector3 side=Vector3.Cross(Vector3.up,axis);
            Vector3 d=new Vector3(x-field.centre.x,0,z-field.centre.z);
            // Include the rectangular apron as well as the oval: trees never appear on a pitch or track.
            if(Mathf.Abs(Vector3.Dot(d,side))<field.width*.5f+crownRadius+3f&&
               Mathf.Abs(Vector3.Dot(d,axis))<field.length*.5f+crownRadius+3f)return true;
        }
        return false;
    }
    void OnDestroy(){foreach(var m in meshes)if(m!=null)Destroy(m);foreach(var m in materials)if(m!=null)Destroy(m);}
}
