Shader "NTU Traffic Campus/Sports Reference Surface"
{
    Properties { _MainTex ("UV coordinates",2D)="white" {} _Dimensions ("Diagram width and length",Vector)=(110,190,0,0) }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        float4 _Dimensions;
        struct Input { float2 uv_MainTex; };
        sampler2D _MainTex;
        float paintLine(float distance,float thickness,float aa){return 1-smoothstep(thickness-aa,thickness+aa,abs(distance));}
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float2 p=(IN.uv_MainTex-.5)*_Dimensions.xy;
            float radius=_Dimensions.x*.5;
            float straightHalf=max(0,_Dimensions.y*.5-radius);
            float capsule=length(float2(p.x,max(abs(p.y)-straightHalf,0)));
            clip(radius-capsule);
            float edge=radius-capsule;
            float aa=max(fwidth(edge),0.06);
            float trackWidth=_Dimensions.x*.125;
            float track=1-smoothstep(trackWidth-aa,trackWidth+aa,edge);
            fixed3 grass=lerp(fixed3(.18,.35,.17),fixed3(.24,.42,.22),step(.5,frac((p.y+500)/14)));
            fixed3 color=lerp(grass,fixed3(.55,.23,.16),track);
            float laneStep=trackWidth/6;
            float laneDistance=abs(frac(edge/laneStep+.5)-.5)*laneStep;
            float paint=paintLine(laneDistance,.20,aa)*track;
            paint=max(paint,paintLine(edge-trackWidth,.24,aa));
            float fieldW=(radius-trackWidth)*.79;
            float fieldL=_Dimensions.y*.295;
            float inPitch=step(abs(p.x),fieldW+.5)*step(abs(p.y),fieldL+.5);
            paint=max(paint,max(paintLine(abs(p.x)-fieldW,.22,aa),paintLine(abs(p.y)-fieldL,.22,aa))*inPitch);
            paint=max(paint,paintLine(p.y,.22,aa)*step(abs(p.x),fieldW));
            paint=max(paint,paintLine(length(p)-fieldW*.25,.22,aa));
            float penaltyW=fieldW*.51,penaltyDepth=fieldL*.25;
            float penalty=max(paintLine(abs(p.x)-penaltyW,.22,aa)*step(fieldL-penaltyDepth,abs(p.y))*step(abs(p.y),fieldL),
                paintLine(abs(p.y)-(fieldL-penaltyDepth),.22,aa)*step(abs(p.x),penaltyW));
            paint=max(paint,penalty);
            o.Albedo=lerp(color,fixed3(.87,.87,.78),saturate(paint));o.Metallic=0;o.Smoothness=.08;o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
