Shader "Custom/ResistorCharred"
{
    Properties
    {
        _TintColor ("Tint", Color) = (1, 1, 1, 1)
        _EmberGlow ("Ember Glow", Range(0, 2)) = 0
        _EmberStrength ("Ember Emission Strength", Float) = 3.5
        _Smoothness ("Smoothness", Range(0, 1)) = 0.16
        _NoiseScale ("Noise Scale", Float) = 120
        _NoiseStrength ("Noise Strength", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        fixed4 _TintColor;
        half _EmberGlow;
        half _EmberStrength;
        half _Smoothness;
        half _NoiseScale;
        half _NoiseStrength;

        struct Input
        {
            float4 color : COLOR;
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

        // Hot ember colour ramp driven by the vertex-alpha ember mask.
        float3 EmberRamp(float t)
        {
            t = saturate(t);
            float3 dark = float3(0.20, 0.010, 0.000);
            float3 cherry = float3(1.00, 0.100, 0.010);
            float3 orange = float3(1.00, 0.420, 0.050);
            float3 yellow = float3(1.00, 0.780, 0.320);

            if (t < 0.30) return lerp(dark, cherry, t / 0.30);
            if (t < 0.65) return lerp(cherry, orange, (t - 0.30) / 0.35);
            return lerp(orange, yellow, (t - 0.65) / 0.35);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // The burnt mesh carries its char / ash / scorch colours in the
            // vertex colour channel and the ember mask in alpha.
            float3 objPos = mul(unity_WorldToObject, float4(IN.worldPos, 1.0)).xyz;
            float n = valueNoise(objPos * _NoiseScale);
            float nFine = valueNoise(objPos * _NoiseScale * 2.7 + 13.1);

            fixed3 albedo = IN.color.rgb * _TintColor.rgb;
            // Subtle soot grain so the surface does not look flat-shaded.
            float grain = lerp(1.0, 0.72 + 0.56 * n, _NoiseStrength);
            albedo *= grain;

            float ash = saturate((n - 0.62) * 2.2) * _NoiseStrength;
            albedo = lerp(albedo, float3(0.20, 0.19, 0.175) * _TintColor.rgb, ash * 0.45);

            float emberMask = saturate(IN.color.a) * saturate(_EmberGlow);
            float flicker = 0.78 + 0.22 * valueNoise(objPos * _NoiseScale * 0.9 + float3(0.0, 17.0, 0.0));
            float ember = saturate(emberMask * (0.55 + 0.60 * nFine)) * flicker;
            float3 emission = EmberRamp(ember) * (ember * _EmberStrength);
            emission = emission / (1.0 + emission * 0.35);

            o.Albedo = albedo;
            o.Metallic = 0.0;
            o.Smoothness = saturate(_Smoothness + (nFine - 0.5) * 0.12);
            o.Occlusion = saturate(0.72 + 0.28 * n);
            o.Emission = emission;
            o.Alpha = 1.0;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
