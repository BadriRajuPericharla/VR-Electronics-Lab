Shader "Custom/CapacitorBlown"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Metallic ("Metallic", Range(0, 1)) = 0.25
        _Smoothness ("Smoothness", Range(0, 1)) = 0.28
        _SootColor ("Soot Color", Color) = (0.022, 0.02, 0.018, 1)
        _SootStrength ("Soot Strength", Range(0, 1)) = 1
        _VentCenter ("Vent Center (object)", Vector) = (0, 0.2, 0, 0)
        _SootRadius ("Top Soot Radius", Float) = 0.085
        _NoiseScale ("Noise Scale", Float) = 55
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _BaseMap;
        fixed4 _BaseColor;
        fixed4 _SootColor;
        half _Metallic;
        half _Smoothness;
        half _SootStrength;
        float4 _VentCenter;
        half _SootRadius;
        half _NoiseScale;

        struct Input
        {
            float2 uv_BaseMap;
            float3 worldPos;
        };

        float hash13(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.yzx + 33.33);
            return frac((p.x + p.y) * p.z);
        }

        float valueNoise(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);

            float n000 = hash13(i + float3(0, 0, 0));
            float n100 = hash13(i + float3(1, 0, 0));
            float n010 = hash13(i + float3(0, 1, 0));
            float n110 = hash13(i + float3(1, 1, 0));
            float n001 = hash13(i + float3(0, 0, 1));
            float n101 = hash13(i + float3(1, 0, 1));
            float n011 = hash13(i + float3(0, 1, 1));
            float n111 = hash13(i + float3(1, 1, 1));

            float nx00 = lerp(n000, n100, f.x);
            float nx10 = lerp(n010, n110, f.x);
            float nx01 = lerp(n001, n101, f.x);
            float nx11 = lerp(n011, n111, f.x);
            float nxy0 = lerp(nx00, nx10, f.y);
            float nxy1 = lerp(nx01, nx11, f.y);
            return lerp(nxy0, nxy1, f.z);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 tex = tex2D(_BaseMap, IN.uv_BaseMap);
            fixed3 albedo = tex.rgb * _BaseColor.rgb;

            float3 objPos = mul(unity_WorldToObject, float4(IN.worldPos, 1.0)).xyz;
            float r = max(_SootRadius, 0.001);

            // The burst vent sits on the top of the can: everything around it
            // is scorched, with ragged soot streaks running down the sleeve.
            float ventDist = length(objPos - _VentCenter.xyz);
            float n1 = valueNoise(objPos * _NoiseScale);
            float n2 = valueNoise(objPos * _NoiseScale * 2.3 + 7.1);

            float topSoot = saturate(1.0 - ventDist / (r * 1.18));
            topSoot = pow(topSoot, 0.72);

            float streakBand = saturate(1.0 - abs(ventDist - r * 1.15) / (r * 1.35));
            float streaks = saturate((n1 * 0.65 + n2 * 0.35) * 1.7 - 0.62);
            streaks *= streakBand;

            float soot = saturate(topSoot * 1.18 + streaks * 0.85);
            soot *= _SootStrength;

            albedo = lerp(albedo, _SootColor.rgb, soot);

            // Exposed / scorched areas lose the glossy plastic finish.
            float clean = 1.0 - soot;
            o.Albedo = albedo;
            o.Metallic = _Metallic * (0.35 + 0.65 * clean);
            o.Smoothness = _Smoothness * (0.25 + 0.75 * clean);
            o.Occlusion = 0.75 + 0.25 * clean;
            o.Emission = fixed3(0, 0, 0);
            o.Alpha = 1.0;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
