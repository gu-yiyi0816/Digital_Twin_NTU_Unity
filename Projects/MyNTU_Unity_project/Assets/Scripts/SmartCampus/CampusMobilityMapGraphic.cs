using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Lightweight, deliberately schematic mobility illustration. This is not a geographically
/// registered campus map, a SUMO output, a vehicle feed, or a measured congestion display.
/// The host UI must label it “概念路网 · 演示”. Coordinates use bottom-left (0,0), y upwards.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasRenderer))]
[AddComponentMenu("UI/Smart Campus/Mobility Concept Map")]
public sealed class CampusMobilityMapGraphic : MaskableGraphic, IPointerClickHandler
{
    // Index order is shared with the host's six parking/zone cards.
    // 0 西门, 1 北门, 2 教学核心, 3 图书馆, 4 生活区, 5 体育馆.
    static readonly Vector2[] Zones =
    {
        new Vector2(.085f,.48f), new Vector2(.35f,.84f),
        new Vector2(.35f,.43f), new Vector2(.55f,.50f),
        new Vector2(.72f,.78f), new Vector2(.86f,.31f)
    };
    static readonly Color32 Background = new Color32(10,23,35,255);
    static readonly Color32 RoadEdge = new Color32(44,65,79,255);
    static readonly Color32 RoadBed = new Color32(25,43,57,255);
    static readonly Color32 Teal = new Color32(73,210,187,255);
    static readonly Color32 Amber = new Color32(234,177,91,255);
    static readonly Color32 Coral = new Color32(225,106,108,255);
    static readonly Color32 White = new Color32(223,244,242,255);

    sealed class Road
    {
        public readonly Vector2[] points;
        public readonly int zone;
        public Road(int zone, params Vector2[] points) { this.zone=zone; this.points=points; }
    }
    // A purpose-designed schematic, not copied into unverified geographic coordinates.
    static readonly Road[] Roads =
    {
        new Road(0, P(.055f,.48f), P(.19f,.48f), P(.24f,.65f), P(.35f,.65f)),
        new Road(1, P(.35f,.91f), P(.35f,.65f)),
        new Road(2, P(.35f,.65f), P(.35f,.43f), P(.35f,.25f)),
        new Road(2, P(.19f,.48f), P(.25f,.43f), P(.35f,.43f), P(.44f,.43f), P(.49f,.50f), P(.55f,.50f)),
        new Road(3, P(.35f,.65f), P(.55f,.65f), P(.72f,.65f)),
        new Road(3, P(.55f,.65f), P(.55f,.50f), P(.55f,.27f)),
        new Road(4, P(.72f,.89f), P(.72f,.78f), P(.72f,.65f), P(.72f,.49f), P(.72f,.27f)),
        new Road(4, P(.72f,.78f), P(.82f,.78f), P(.86f,.65f), P(.86f,.49f)),
        new Road(5, P(.55f,.50f), P(.64f,.50f), P(.72f,.49f), P(.86f,.49f), P(.94f,.49f)),
        new Road(5, P(.86f,.65f), P(.86f,.49f), P(.86f,.31f), P(.86f,.20f)),
        new Road(0, P(.19f,.48f), P(.19f,.25f), P(.35f,.25f), P(.55f,.27f)),
        new Road(5, P(.55f,.27f), P(.72f,.27f), P(.86f,.31f))
    };
    // Synthetic zone pressure: 0 free, 1 busy, 2 constrained. No live data is represented.
    static readonly int[,] Pressure =
    {
        {0,0,1,0,1,0}, // 0 平峰示例
        {1,1,2,1,1,0}, // 1 上下课示例
        {1,1,0,0,1,2}, // 2 活动散场示例
        {1,1,2,1,2,1}  // 3 雨天出行示例
    };
    int scenario,selectedZone=-1;
    bool animate=true;
    float phase,motionTime,redrawElapsed;
    Rect canvasRect;
    float scale=1f;

    public event Action<int> ZoneClicked;
    public int Scenario { get { return scenario; } }
    public int SelectedZone { get { return selectedZone; } }
    public bool IsAnimating { get { return animate; } }
    public const int ZoneCount=6;

    /// <param name="scenario">0 平峰, 1 上下课, 2 活动散场, 3 雨天; all illustrative.</param>
    /// <param name="selectedZone">0–5, or -1 to clear the highlight.</param>
    /// <param name="animate">False freezes the illustration in its current state.</param>
    public void Configure(int scenario,int selectedZone,bool animate)
    {
        int nextScenario=Mathf.Clamp(scenario,0,3), nextZone=Mathf.Clamp(selectedZone,-1,ZoneCount-1);
        if(this.scenario==nextScenario&&this.selectedZone==nextZone&&this.animate==animate)return;
        this.scenario=nextScenario;this.selectedZone=nextZone;this.animate=animate;SetVerticesDirty();
    }
    public void SetZone(int zone) { Configure(scenario,zone,animate); }
    public void SetScenario(int value) { Configure(value,selectedZone,animate); }
    public void SetAnimating(bool value) { Configure(scenario,selectedZone,value); }
    /// <summary>Zone centre, normalized to this RectTransform, bottom-left origin.</summary>
    public static Vector2 GetZonePosition(int zone) { return Zones[Mathf.Clamp(zone,0,ZoneCount-1)]; }
    /// <summary>Suggested external text anchor; the host owns text, fonts and translations.</summary>
    public static Vector2 GetLabelPosition(int zone)
    {
        var point=GetZonePosition(zone);
        return point+new Vector2(0,zone==1||zone==4?-.115f:.115f);
    }
    public int GetZonePressure(int zone) { return Pressure[scenario,Mathf.Clamp(zone,0,ZoneCount-1)]; }
    public static Color GetPressureColor(int pressure) { return pressure>=2?Coral:pressure==1?Amber:Teal; }

    protected override void OnEnable() { base.OnEnable(); raycastTarget=true; SetVerticesDirty(); }
    void Update()
    {
        if(!Application.isPlaying||!animate)return;
        float dt=Mathf.Min(Time.unscaledDeltaTime,.1f);
        motionTime+=dt;
        phase=Mathf.Repeat(phase+dt*.055f,1f);
        redrawElapsed+=dt;
        if(redrawElapsed>=1f/30f){redrawElapsed=0;SetVerticesDirty();}
    }
    public void OnPointerClick(PointerEventData eventData)
    {
        if(eventData.button!=PointerEventData.InputButton.Left)return;
        Vector2 point;
        if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,eventData.position,eventData.pressEventCamera,out point))return;
        Rect rect=rectTransform.rect;
        int nearest=-1;float best=float.MaxValue;
        for(int i=0;i<ZoneCount;i++)
        {
            Vector2 centre=new Vector2(rect.xMin+Zones[i].x*rect.width,rect.yMin+Zones[i].y*rect.height);
            float distance=(point-centre).sqrMagnitude;
            if(distance<best){best=distance;nearest=i;}
        }
        float radius=Mathf.Clamp(Mathf.Min(rect.width/1060f,rect.height/360f)*42f,26f,72f);
        if(nearest<0||best>radius*radius)return;
        SetZone(nearest);
        var handler=ZoneClicked;if(handler!=null)handler(nearest);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();canvasRect=rectTransform.rect;
        if(canvasRect.width<=1f||canvasRect.height<=1f)return;
        scale=Mathf.Clamp(Mathf.Min(canvasRect.width/1060f,canvasRect.height/360f),.5f,2f);
        Quad(vh,new Vector2(canvasRect.xMin,canvasRect.yMin),new Vector2(canvasRect.xMax,canvasRect.yMax),Background);
        DrawGrid(vh);DrawDistricts(vh);
        // Draw all beds before colored route strips, so junctions remain continuous.
        foreach(var road in Roads)RoadStroke(vh,road,15f*scale,RoadEdge);
        foreach(var road in Roads)RoadStroke(vh,road,11f*scale,RoadBed);
        for(int i=0;i<Roads.Length;i++)
        {
            var road=Roads[i];Color traffic=GetPressureColor(Pressure[scenario,road.zone]);
            traffic.a=road.zone==selectedZone?.94f:.60f;
            RoadStroke(vh,road,3.5f*scale,traffic);
            // Small neutral central separators keep roads legible without dense ornament.
            for(int marker=0;marker<4;marker++)
            {
                Vector2 tangent;Vector2 at=PointOnRoad(road,(marker+.45f)/4f,out tangent);
                Segment(vh,at-tangent*2f*scale,at+tangent*2f*scale,1f*scale,new Color(.64f,.77f,.80f,.23f));
            }
        }
        DrawVehicles(vh);
        for(int i=0;i<ZoneCount;i++)DrawZone(vh,i);
        DrawCorners(vh);
    }

    void DrawGrid(VertexHelper vh)
    {
        Color grid=new Color(.31f,.48f,.58f,.075f);
        for(int i=1;i<24;i++)
        {
            float x=i/24f;float edge=Mathf.Abs(x-.5f)*2f;
            var tint=grid;tint.a*=.40f+edge*.60f;
            Segment(vh,ToRect(P(x,.06f)),ToRect(P(x,.94f)),.7f*scale,tint);
        }
        for(int i=1;i<9;i++)Segment(vh,ToRect(P(.025f,i/9f)),ToRect(P(.975f,i/9f)),.7f*scale,grid);
    }
    void DrawDistricts(VertexHelper vh)
    {
        // Blocks are compositional placeholders; the UI does not assign them real building IDs.
        Block(vh,.255f,.73f,.047f,.10f,1);Block(vh,.425f,.77f,.075f,.08f,1);
        Block(vh,.255f,.30f,.043f,.06f,2);Block(vh,.425f,.32f,.065f,.08f,2);
        Block(vh,.416f,.53f,.065f,.055f,2);Block(vh,.455f,.58f,.042f,.055f,3);
        Block(vh,.625f,.37f,.075f,.105f,3);Block(vh,.625f,.57f,.058f,.055f,3);
        Block(vh,.635f,.80f,.064f,.055f,4);Block(vh,.635f,.89f,.064f,.036f,4);
        Block(vh,.79f,.85f,.057f,.048f,4);Block(vh,.79f,.58f,.048f,.052f,4);
        Block(vh,.92f,.62f,.044f,.08f,5);Block(vh,.925f,.34f,.045f,.12f,5);
        // A quiet open-space outline balances the denser teaching core.
        RectOutline(vh,ToRect(P(.765f,.14f)),ToRect(P(.815f,.39f)),1f*scale,new Color(.31f,.56f,.53f,.20f));
        for(int i=0;i<5;i++)Segment(vh,ToRect(P(.772f,.17f+i*.043f)),ToRect(P(.807f,.17f+i*.043f)),1f*scale,new Color(.31f,.56f,.53f,.11f));
    }
    void Block(VertexHelper vh,float x,float y,float width,float height,int zone)
    {
        Vector2 a=ToRect(P(x-width*.5f,y-height*.5f)),b=ToRect(P(x+width*.5f,y+height*.5f));
        Color fill=zone==selectedZone?new Color(.16f,.35f,.38f,.50f):new Color(.12f,.23f,.30f,.48f);
        Quad(vh,a,b,fill);RectOutline(vh,a,b,.8f*scale,new Color(.35f,.53f,.59f,.23f));
        Segment(vh,new Vector2(a.x,a.y+2f*scale),new Vector2(b.x,a.y+2f*scale),1f*scale,new Color(.29f,.52f,.56f,.25f));
    }
    void DrawVehicles(VertexHelper vh)
    {
        for(int i=0;i<Roads.Length;i++)
        {
            var road=Roads[i];int pressure=Pressure[scenario,road.zone];int count=pressure==2?3:2;
            for(int car=0;car<count;car++)
            {
                float speed=pressure==2?.38f:pressure==1?.68f:1f;
                float t=Mathf.Repeat(motionTime*.055f*speed+car/(float)count+i*.137f,1f);
                bool reverse=car%2==1;
                Vector2 tangent;Vector2 at=PointOnRoad(road,reverse?1-t:t,out tangent);
                Vector2 offset=new Vector2(-tangent.y,tangent.x)*(reverse?-2.6f:2.6f)*scale;
                if(reverse)tangent=-tangent;
                at+=offset;
                Segment(vh,at-tangent*3.4f*scale,at+tangent*3.4f*scale,3.1f*scale,new Color(.025f,.08f,.11f,.90f));
                Segment(vh,at-tangent*2.6f*scale,at+tangent*2.6f*scale,1.7f*scale,White);
            }
        }
    }
    void DrawZone(VertexHelper vh,int zone)
    {
        Vector2 at=ToRect(Zones[zone]);bool selected=zone==selectedZone;
        Color traffic=GetPressureColor(Pressure[scenario,zone]);
        float radius=(selected?13f:8.5f)*scale;
        if(selected)
        {
            float pulse=animate?.5f+.5f*Mathf.Sin(phase*Mathf.PI*8f):.55f;
            for(int ring=4;ring>=1;ring--)
            {
                Color halo=Teal;halo.a=(.025f+(.005f*pulse))*(5-ring);
                Disc(vh,at,(radius+ring*6f*scale),halo,32);
            }
            Ring(vh,at,radius+10f*scale,1.1f*scale,new Color(.36f,.88f,.79f,.56f),36);
        }
        Disc(vh,at,radius+3f*scale,new Color(.035f,.09f,.13f,.95f),24);
        Ring(vh,at,radius,selected?2f*scale:1.25f*scale,traffic,24);
        Disc(vh,at,selected?4.5f*scale:3f*scale,selected?(Color)White:traffic,16);
    }
    void DrawCorners(VertexHelper vh)
    {
        Color c=new Color(.34f,.64f,.65f,.38f);
        foreach(var p in new[]{P(.023f,.93f),P(.977f,.93f),P(.023f,.07f),P(.977f,.07f)})
        {
            Vector2 at=ToRect(p);float dx=p.x<.5f?1:-1,dy=p.y<.5f?1:-1;
            Segment(vh,at,at+new Vector2(dx*12f*scale,0),1.1f*scale,c);
            Segment(vh,at,at+new Vector2(0,dy*12f*scale),1.1f*scale,c);
        }
    }
    void RoadStroke(VertexHelper vh,Road road,float width,Color color)
    {
        for(int i=1;i<road.points.Length;i++)Segment(vh,ToRect(road.points[i-1]),ToRect(road.points[i]),width,color);
        foreach(var point in road.points)Disc(vh,ToRect(point),width*.5f,color,12);
    }
    Vector2 PointOnRoad(Road road,float t,out Vector2 tangent)
    {
        float length=0;
        for(int i=1;i<road.points.Length;i++)length+=Vector2.Distance(ToRect(road.points[i-1]),ToRect(road.points[i]));
        float target=Mathf.Clamp01(t)*length;
        for(int i=1;i<road.points.Length;i++)
        {
            Vector2 a=ToRect(road.points[i-1]),b=ToRect(road.points[i]);float part=(b-a).magnitude;
            if(target<=part||i==road.points.Length-1){tangent=(b-a).normalized;return Vector2.Lerp(a,b,part>.01f?target/part:0);}
            target-=part;
        }
        tangent=Vector2.right;return ToRect(road.points[0]);
    }
    static Vector2 P(float x,float y) { return new Vector2(x,y); }
    Vector2 ToRect(Vector2 p) { return new Vector2(canvasRect.xMin+p.x*canvasRect.width,canvasRect.yMin+p.y*canvasRect.height); }
    static void Quad(VertexHelper vh,Vector2 a,Vector2 b,Color color)
    {
        AddQuad(vh,a,new Vector2(a.x,b.y),b,new Vector2(b.x,a.y),color);
    }
    static void AddQuad(VertexHelper vh,Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color)
    {
        int n=vh.currentVertCount;
        vh.AddVert(a,color,Vector2.zero);vh.AddVert(b,color,Vector2.zero);vh.AddVert(c,color,Vector2.zero);vh.AddVert(d,color,Vector2.zero);
        vh.AddTriangle(n,n+1,n+2);vh.AddTriangle(n,n+2,n+3);
    }
    static void Segment(VertexHelper vh,Vector2 a,Vector2 b,float width,Color color)
    {
        Vector2 direction=b-a;if(direction.sqrMagnitude<.0001f)return;
        Vector2 normal=new Vector2(-direction.y,direction.x).normalized*width*.5f;
        AddQuad(vh,a-normal,a+normal,b+normal,b-normal,color);
    }
    static void RectOutline(VertexHelper vh,Vector2 a,Vector2 b,float width,Color color)
    {
        Segment(vh,a,new Vector2(a.x,b.y),width,color);Segment(vh,new Vector2(a.x,b.y),b,width,color);
        Segment(vh,b,new Vector2(b.x,a.y),width,color);Segment(vh,new Vector2(b.x,a.y),a,width,color);
    }
    static void Disc(VertexHelper vh,Vector2 centre,float radius,Color color,int sides)
    {
        int n=vh.currentVertCount;vh.AddVert(centre,color,Vector2.zero);
        for(int i=0;i<=sides;i++)
        {
            float angle=i*Mathf.PI*2f/sides;vh.AddVert(centre+P(Mathf.Cos(angle),Mathf.Sin(angle))*radius,color,Vector2.zero);
            if(i>0)vh.AddTriangle(n,n+i,n+i+1);
        }
    }
    static void Ring(VertexHelper vh,Vector2 centre,float radius,float width,Color color,int sides)
    {
        for(int i=0;i<sides;i++)
        {
            float a=i*Mathf.PI*2f/sides,b=(i+1)*Mathf.PI*2f/sides;
            AddQuad(vh,centre+P(Mathf.Cos(a),Mathf.Sin(a))*(radius-width*.5f),centre+P(Mathf.Cos(a),Mathf.Sin(a))*(radius+width*.5f),
                centre+P(Mathf.Cos(b),Mathf.Sin(b))*(radius+width*.5f),centre+P(Mathf.Cos(b),Mathf.Sin(b))*(radius-width*.5f),color);
        }
    }
}
