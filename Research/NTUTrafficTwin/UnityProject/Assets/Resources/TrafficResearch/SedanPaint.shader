Shader "TrafficResearch/SedanPaint"
{
    Properties { _Color ("Traffic state paint", Color) = (0.35,0.7,0.65,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct Vertex { float4 vertex:POSITION; float3 normal:NORMAL; fixed4 color:COLOR; };
            struct Varying { float4 vertex:SV_POSITION; fixed3 rgb:COLOR; };
            Varying vert(Vertex v)
            {
                Varying o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                float3 n = UnityObjectToWorldNormal(v.normal);
                half sun = saturate(dot(n, normalize(float3(-0.38,0.84,-0.39))));
                o.rgb = lerp(v.color.rgb, _Color.rgb, v.color.a) * (0.69 + 0.31 * sun);
                return o;
            }
            fixed4 frag(Varying i):SV_Target { return fixed4(i.rgb,1); }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
