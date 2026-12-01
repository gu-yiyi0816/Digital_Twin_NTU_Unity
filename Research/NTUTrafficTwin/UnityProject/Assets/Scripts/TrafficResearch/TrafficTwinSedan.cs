using System.Collections.Generic;
using UnityEngine;

// Local +Z is forward. Coordinates are metres relative to SUMO's front bumper.
// One shared opaque mesh keeps selection, pooled cars and instance masks in step.
internal sealed class TrafficTwinSedan
{
    static readonly Color32 Paint = new Color32(255,255,255,255);
    static readonly Color32 Glass = new Color32(65,94,109,0);
    static readonly Color32 Rubber = new Color32(36,41,46,0);
    static readonly Color32 Alloy = new Color32(154,166,173,0);
    static readonly Color32 Headlamp = new Color32(236,233,201,0);
    static readonly Color32 Taillamp = new Color32(174,50,45,0);
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Color32> colors = new List<Color32>();
    readonly List<int> indices = new List<int>();

    internal static Mesh Create()
    {
        var sedan = new TrafficTwinSedan();
        sedan.Body();
        sedan.Cabin();
        foreach (float side in new[] {-1f,1f})
        {
            sedan.Wheel(side,-0.93f);
            sedan.Wheel(side,-3.53f);
            sedan.Lamp(side,0f,Vector3.forward,Headlamp);
            sedan.Lamp(side,-4.5f,Vector3.back,Taillamp);
        }
        var mesh = new Mesh {name="Campus sedan · 4.50 × 1.80 × 1.50 m"};
        mesh.SetVertices(sedan.vertices);
        mesh.SetColors(sedan.colors);
        mesh.SetTriangles(sedan.indices,0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    void Panel(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 color,Vector3 outside)
    {
        int first=vertices.Count;
        if(Vector3.Dot(Vector3.Cross(b-a,c-a),outside)<0) {var swap=b;b=d;d=swap;}
        vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);
        for(int i=0;i<4;i++) colors.Add(color);
        indices.Add(first);indices.Add(first+1);indices.Add(first+2);
        indices.Add(first);indices.Add(first+2);indices.Add(first+3);
    }

    // Stations from bumper to tail. Narrow end sections bevel the nose and boot.
    void Body()
    {
        float[] z={-.002f,-.29f,-1.06f,-2.55f,-3.59f,-4.22f,-4.498f};
        float[] half={.73f,.845f,.875f,.875f,.875f,.84f,.74f};
        float[] deck={.18f,.32f,.43f,.43f,.40f,.32f,.24f};
        Vector3[] previous=null;
        for(int i=0;i<z.Length;i++)
        {
            var ring=new[] {
                new Vector3(-half[i]+.11f,-.27f,z[i]),new Vector3(-half[i],-.09f,z[i]),
                new Vector3(-half[i],deck[i]-.10f,z[i]),new Vector3(-half[i]+.09f,deck[i],z[i]),
                new Vector3(half[i]-.09f,deck[i],z[i]),new Vector3(half[i],deck[i]-.10f,z[i]),
                new Vector3(half[i],-.09f,z[i]),new Vector3(half[i]-.11f,-.27f,z[i])};
            if(previous!=null)
                for(int j=0;j<ring.Length;j++) {
                    int k=(j+1)%ring.Length;
                    Vector3 outward=(ring[j]+ring[k])*.5f-new Vector3(0,.025f,z[i]);
                    Panel(previous[j],previous[k],ring[k],ring[j],Paint,outward);
                }
            if(i==0||i==z.Length-1)
                for(int j=0;j<3;j++)
                    Panel(ring[j],ring[j+1],ring[6-j],ring[7-j],Paint,i==0?Vector3.forward:Vector3.back);
            previous=ring;
        }
    }

    void Cabin()
    {
        var frontFoot=new Vector3(.78f,.424f,-.99f);
        var frontRoof=new Vector3(.64f,.99f,-1.75f);
        var rearRoof=new Vector3(.63f,1.05f,-2.76f);
        var rearFoot=new Vector3(.76f,.40f,-3.62f);
        Vector3 left=new Vector3(-1,1,1);
        Panel(frontFoot,Vector3.Scale(frontFoot,left),Vector3.Scale(frontRoof,left),frontRoof,Glass,Vector3.forward+Vector3.up);
        Panel(frontRoof,Vector3.Scale(frontRoof,left),Vector3.Scale(rearRoof,left),rearRoof,Paint,Vector3.up);
        Panel(rearRoof,Vector3.Scale(rearRoof,left),Vector3.Scale(rearFoot,left),rearFoot,Glass,Vector3.back+Vector3.up);
        foreach(float side in new[]{-1f,1f})
        {
            var mirror=new Vector3(side,1,1);
            var a=Vector3.Scale(frontFoot,mirror);var b=Vector3.Scale(frontRoof,mirror);
            var c=Vector3.Scale(rearRoof,mirror);var d=Vector3.Scale(rearFoot,mirror);
            var outside=new Vector3(side,0,0);
            float[] bands={0,.07f,.50f,.55f,.91f,1};
            for(int i=0;i<bands.Length-1;i++)
                Panel(Vector3.Lerp(a,d,bands[i]),Vector3.Lerp(b,c,bands[i]),Vector3.Lerp(b,c,bands[i+1]),
                      Vector3.Lerp(a,d,bands[i+1]),i%2==0?Paint:Glass,outside);
        }
    }

    void Wheel(float side,float axle)
    {
        const int sides=12;
        var outward=new Vector3(side,0,0);
        var hub=new Vector3(.90f*side,-.14f,axle);
        var inner=hub-outward*.17f;
        for(int i=0;i<sides;i++)
        {
            float a=i*2*Mathf.PI/sides,b=(i+1)*2*Mathf.PI/sides;
            var ra=new Vector3(0,Mathf.Cos(a),Mathf.Sin(a));var rb=new Vector3(0,Mathf.Cos(b),Mathf.Sin(b));
            Panel(inner+ra*.31f,inner+rb*.31f,hub+rb*.31f,hub+ra*.31f,Rubber,ra+rb);
            Panel(hub+ra*.31f,hub+rb*.31f,hub+rb*.17f,hub+ra*.17f,Rubber,outward);
            // Disc uses a centre fan; alternating shades give the alloy hub five-metre-view detail.
            Panel(hub,hub+ra*.17f,hub+rb*.17f,hub,i%2==0?Alloy:Glass,outward);
        }
    }

    void Lamp(float side,float z,Vector3 outward,Color32 color)
    {
        // End faces sit two millimetres behind these lenses, inside the bumper extent.
        float face=z;
        Panel(new Vector3(.42f*side,.032f,face),new Vector3(.70f*side,.05f,face),
              new Vector3(.70f*side,.133f,face),new Vector3(.42f*side,.116f,face),color,outward);
    }
}
