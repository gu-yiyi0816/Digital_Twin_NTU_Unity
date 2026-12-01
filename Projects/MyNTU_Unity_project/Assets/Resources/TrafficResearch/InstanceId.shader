Shader "Hidden/TrafficResearch/InstanceId"
{
    Properties { _IDColor ("Instance ID bytes", Vector) = (0,0,0,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            ZWrite On
            ZTest LEqual
            Cull Back
            Blend Off
            Fog { Mode Off }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _IDColor;
            struct VertexInput { float4 vertex : POSITION; };
            struct VertexOutput { float4 position : SV_POSITION; };
            VertexOutput vert(VertexInput input)
            {
                VertexOutput output;
                output.position=UnityObjectToClipPos(input.vertex);
                return output;
            }
            float4 frag(VertexOutput input) : SV_Target { return float4(_IDColor.rgb,1); }
            ENDCG
        }
    }
    Fallback Off
}
