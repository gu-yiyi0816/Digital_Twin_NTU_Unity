Shader "NTU Traffic Campus/Building Facade"
{
    Properties
    {
        _Color ("Facade", Color) = (0.42,0.53,0.59,1)
        _Glass ("Window Glass", Color) = (0.065,0.18,0.23,1)
        _Roof ("Roof", Color) = (0.38,0.46,0.48,1)
        _FloorHeight ("Floor Height", Float) = 3.8
        _WindowWidth ("Window Bay", Float) = 3.2
        _LibraryMin ("Library footprint min", Vector) = (0,0,0,0)
        _LibraryMax ("Library footprint max", Vector) = (0,0,0,0)
        _GymMin ("Gym footprint min", Vector) = (0,0,0,0)
        _GymMax ("Gym footprint max", Vector) = (0,0,0,0)
        _GalleryMin ("Gallery footprint min", Vector) = (0,0,0,0)
        _GalleryMax ("Gallery footprint max", Vector) = (0,0,0,0)
        _Canteen1Min ("Canteen 1 min", Vector)=(0,0,0,0)
        _Canteen1Max ("Canteen 1 max", Vector)=(0,0,0,0)
        _Canteen2Min ("Canteen 2 min", Vector)=(0,0,0,0)
        _Canteen2Max ("Canteen 2 max", Vector)=(0,0,0,0)
        _Canteen3Min ("Canteen 3 min", Vector)=(0,0,0,0)
        _Canteen3Max ("Canteen 3 max", Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 250
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        fixed4 _Color, _Glass, _Roof;
        float _FloorHeight, _WindowWidth;
        float4x4 _CampusMapFromWorld;
        float4 _LibraryMin,_LibraryMax,_GymMin,_GymMax,_GalleryMin,_GalleryMax;
        float4 _Canteen1Min,_Canteen1Max,_Canteen2Min,_Canteen2Max,_Canteen3Min,_Canteen3Max;
        struct Input { float3 localPos; float3 localNormal; float3 worldPos; };
        float inRegion(float2 uvPosition,float4 lo,float4 hi)
        {
            return lo.w * step(lo.x,uvPosition.x)*step(lo.y,uvPosition.y)*step(uvPosition.x,hi.x)*step(uvPosition.y,hi.y);
        }
        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.localPos = v.vertex.xyz;
            o.localNormal = v.normal;
        }
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = normalize(IN.localNormal);
            float side = 1.0 - smoothstep(0.25, 0.65, abs(n.y));
            float axis = abs(n.x) > abs(n.z) ? IN.localPos.z : IN.localPos.x;
            float2 cell = float2(axis / _WindowWidth, (IN.localPos.y - 5.0) / _FloorHeight);
            float2 grid = frac(cell);
            float2 aa = max(fwidth(cell), 0.008);
            float windowX = smoothstep(0.17-aa.x,0.17+aa.x,grid.x) * (1-smoothstep(0.83-aa.x,0.83+aa.x,grid.x));
            float windowY = smoothstep(0.23-aa.y,0.23+aa.y,grid.y) * (1-smoothstep(0.82-aa.y,0.82+aa.y,grid.y));
            float window = windowX * windowY * side;
            float floorLine = (1-smoothstep(0.035,0.075,grid.y)) * side;
            float mullion = 1-smoothstep(0.012,0.035,abs(grid.x-0.5));
            window *= 1 - mullion * 0.7;
            fixed3 wall = lerp(_Color.rgb, _Roof.rgb, 1-side);
            wall *= 1 - floorLine * 0.27;
            // Subtle fixed variation reads as glazing, never as live room occupancy.
            float pane = frac(sin(dot(floor(cell),float2(12.9898,78.233))) * 43758.5453);
            fixed3 glass = _Glass.rgb * lerp(0.78,1.25,pane);
            float2 mapPosition = mul(_CampusMapFromWorld, float4(IN.worldPos, 1)).xz;
            float library=inRegion(mapPosition,_LibraryMin,_LibraryMax);
            float gym=inRegion(mapPosition,_GymMin,_GymMax);
            float gallery=inRegion(mapPosition,_GalleryMin,_GalleryMax);
            // Finishes follow photographed materials. They do not replace or stretch the footprint.
            wall=lerp(wall,lerp(fixed3(0.81,0.80,0.74),fixed3(0.61,0.64,0.62),1-side),library);
            float libraryWindow=windowX*smoothstep(0.025,0.06,grid.y)*side;
            window=lerp(window,libraryWindow,library*0.80);
            float gymBay=frac(axis/8.0);
            float gymGlass=(1-smoothstep(0.11,0.17,abs(gymBay-0.5)))*side;
            wall=lerp(wall,lerp(fixed3(0.63,0.36,0.24),fixed3(0.25,0.29,0.28),1-side),gym);
            float roofRib=0.78+0.22*smoothstep(0.18,0.42,frac(IN.localPos.x/2.2));
            wall*=lerp(1,roofRib,gym*(1-side));
            window=lerp(window,gymGlass,gym);
            wall=lerp(wall,lerp(fixed3(0.59,0.54,0.43),fixed3(0.22,0.25,0.23),1-side),gallery);
            window=lerp(window,window*0.30,gallery);
            float canteen1=inRegion(mapPosition,_Canteen1Min,_Canteen1Max);
            float canteen2=inRegion(mapPosition,_Canteen2Min,_Canteen2Max);
            float canteen3=inRegion(mapPosition,_Canteen3Min,_Canteen3Max);
            wall=lerp(wall,lerp(fixed3(0.55,0.57,0.55),fixed3(0.35,0.39,0.38),1-side),canteen1);
            wall=lerp(wall,lerp(fixed3(0.81,0.79,0.72),fixed3(0.47,0.50,0.47),1-side),canteen2);
            wall=lerp(wall,lerp(fixed3(0.50,0.49,0.44),fixed3(0.32,0.35,0.34),1-side),canteen3);
            float broadGlass=windowY*side*(0.87+0.13*windowX);
            window=lerp(window,broadGlass,saturate(canteen1*0.65+canteen2*0.90+canteen3*0.78));
            o.Albedo = lerp(wall, glass, window);
            o.Metallic = window * 0.28;
            o.Smoothness = lerp(0.20,0.66,window);
            o.Occlusion = 1 - floorLine * 0.15;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
