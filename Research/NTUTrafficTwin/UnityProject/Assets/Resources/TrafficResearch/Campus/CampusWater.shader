Shader "NTU Traffic Campus/Campus Water"
{
    Properties
    {
        _Color ("Water", Color) = (0.19,0.29,0.26,1)
        _Ripple ("Ripple highlight", Color) = (0.32,0.41,0.36,1)
    }
    SubShader
    {
        // Keep the original lake footprint opaque; no giant transparent plane crosses buildings.
        Tags { "RenderType"="Opaque" "Queue"="Geometry+1" }
        LOD 250
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        fixed4 _Color, _Ripple;
        struct Input { float3 worldPos; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.worldPos.xz;
            // Fixed ripple phase keeps a stationary sensor background repeatable.
            const float t = 0;
            float a = sin(p.x * 0.19 + p.y * 0.11 + t * 0.7);
            float b = sin(p.x * -0.13 + p.y * 0.23 - t * 0.5);
            float ripple = smoothstep(0.55,1.0,a*b) * 0.45;
            o.Albedo = lerp(_Color.rgb,_Ripple.rgb,ripple);
            o.Normal = normalize(float3(a * 0.09,b * 0.07,1));
            o.Metallic = 0.12;
            o.Smoothness = 0.72;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
