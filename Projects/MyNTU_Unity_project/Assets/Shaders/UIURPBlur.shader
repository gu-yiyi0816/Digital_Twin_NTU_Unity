Shader "Custom/UI/URPBlur"
{
    Properties
    {
        [PerRendererData]_MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _BlurSize ("Blur Size", Range(0,4)) = 1.0
        _Iterations ("Iterations", Range(1,4)) = 1

        // UI Mask/Stencil properties (match Unity UI default)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
        _UIMaskSoftnessX("UI Mask Softness X", Float) = 0
        _UIMaskSoftnessY("UI Mask Softness Y", Float) = 0
        _ClipRect ("Clip Rect", Vector) = (-32767, -32767, 32767, 32767)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
            "RenderPipeline"="UniversalPipeline"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "UIBlur"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPos : TEXCOORD1; // for UI clipping
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;
            fixed4 _Color;

            float _BlurSize;
            float _Iterations;

            float4 _ClipRect;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color * _Color;
                o.worldPos = v.vertex;
                return o;
            }

            fixed4 Sample(float2 uv)
            {
                return tex2D(_MainTex, uv);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // UI clipping (rect mask & softness)
                #ifdef UNITY_UI_CLIP_RECT
                float2 pixelSize = 1.0 / abs(_MainTex_TexelSize.zw);
                float2 softness = float2(_UIMaskSoftnessX, _UIMaskSoftnessY) * pixelSize;
                float mask = UnityGet2DClipping(i.worldPos.xy, _ClipRect);
                if (softness.x > 0.0 || softness.y > 0.0)
                {
                    float2 delta = max(float2(0,0), min(_ClipRect.zw - i.worldPos.xy, i.worldPos.xy - _ClipRect.xy));
                    mask *= saturate(min(delta.x / softness.x, delta.y / softness.y));
                }
                #else
                float mask = 1.0;
                #endif

                float k = max(1.0, _Iterations);
                float2 texel = _MainTex_TexelSize.xy * max(0.0, _BlurSize) * k;

                // 9-tap approximate radial/box blur
                fixed4 col = Sample(i.texcoord) * 0.4;
                col += Sample(i.texcoord + float2( texel.x, 0)) * 0.08;
                col += Sample(i.texcoord + float2(-texel.x, 0)) * 0.08;
                col += Sample(i.texcoord + float2(0,  texel.y)) * 0.08;
                col += Sample(i.texcoord + float2(0, -texel.y)) * 0.08;
                float2 d = texel * 0.7071; // 1/sqrt(2)
                col += Sample(i.texcoord + float2( d.x,  d.y)) * 0.035;
                col += Sample(i.texcoord + float2(-d.x,  d.y)) * 0.035;
                col += Sample(i.texcoord + float2( d.x, -d.y)) * 0.035;
                col += Sample(i.texcoord + float2(-d.x, -d.y)) * 0.035;

                // Normalize (sum of weights ~0.83), scale up a bit to compensate
                col *= 1.2;

                fixed4 finalCol = col * i.color;

                #ifdef UNITY_UI_ALPHACLIP
                clip(finalCol.a - 0.001);
                #endif

                finalCol.a *= mask;
                finalCol.rgb *= mask;
                return finalCol;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/InternalErrorShader"
}
