Shader "NTU Traffic Campus/Reference Architecture"
{
    Properties { _Style ("Reference style",Float)=1 _GroundHeight ("Ground elevation",Float)=0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        float _Style,_GroundHeight;
        struct Input { float3 worldPos; float3 worldNormal; };
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float3 n=normalize(IN.worldNormal);
            float side=1-smoothstep(0.35,0.7,abs(n.y));
            float axis=abs(n.x)>abs(n.z)?IN.worldPos.z:IN.worldPos.x;
            float height=IN.worldPos.y-_GroundHeight;
            float fin=frac(axis/1.65);
            float narrowWindow=smoothstep(0.28,0.38,fin)*(1-smoothstep(0.66,0.76,fin));
            float floorBand=1-smoothstep(0.08,0.18,frac(height/4.2));
            float window=narrowWindow*(1-floorBand)*side;
            fixed3 wall=fixed3(0.78,0.79,0.76);
            if(_Style>1.5)
            {
                // Silver folded upper halls and transparent base, as visible in official photographs.
                float rib=0.84+0.16*smoothstep(0.2,0.4,frac(axis/0.9));
                wall=fixed3(0.59,0.62,0.61)*rib;
                window=side*(1-smoothstep(5.7,6.3,height));
            }
            wall=lerp(wall,fixed3(0.54,0.57,0.55),1-side);
            o.Albedo=lerp(wall,fixed3(0.13,0.23,0.24),window);
            o.Smoothness=lerp(0.23,0.67,window);o.Metallic=0.12+window*0.18;o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
