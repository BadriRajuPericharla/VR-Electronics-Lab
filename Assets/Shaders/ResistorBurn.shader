Shader "Custom/ResistorBurn"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.906, 0.700, 0.451, 1)
        _OverheatRatio ("Overheat Ratio", Range(0,1)) = 0
        _CharAmount ("Permanent Char", Range(0,1)) = 0
        _HeatFocus ("Heat Focus", Range(0.1, 8)) = 2.5
        _HeatLength ("Heat Half-Length", Float) = 0.13
        _HeatRadius ("Heat Radius", Float) = 0.055
        _HeatAxis ("Heat Axis", Vector) = (0, 0, 1, 0)
        _CharColor ("Char Color", Color) = (0.03, 0.022, 0.015, 1)
        _GlowIntensity ("Glow Intensity", Float) = 6
        _NoiseScale ("Noise Scale", Float) = 18
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _BaseMap;
        fixed4 _BaseColor;
        fixed4 _CharColor;
        half _OverheatRatio;
        half _CharAmount;
        half _HeatFocus;
        half _HeatLength;
        half _HeatRadius;
        float4 _HeatAxis;
        half _GlowIntensity;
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

        // Blackbody ramp anchored at 0.35 / 0.55 / 0.75 / 1.0.
        float3 BlackbodyRamp(float t)
        {
            t = saturate(t);

            float3 black   = float3(0.010, 0.000, 0.000);
            float3 cherry  = float3(0.450, 0.020, 0.008);
            float3 orange  = float3(1.000, 0.300, 0.020);
            float3 yellow  = float3(1.000, 0.850, 0.450);

            if (t < 0.35) return black;
            if (t < 0.55) return lerp(black,  cherry, (t - 0.35) / 0.20);
            if (t < 0.75) return lerp(cherry, orange, (t - 0.55) / 0.20);
            return lerp(orange, yellow, (t - 0.75) / 0.25);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 tex = tex2D(_BaseMap, IN.uv_BaseMap);
            fixed3 albedo = tex.rgb * _BaseColor.rgb;

            // Surface shaders do not hand object space to surf directly, so we
            // recover it from the auto-populated world position.
            float3 objPos = mul(unity_WorldToObject, float4(IN.worldPos, 1.0)).xyz;

            // Longitudinal mask: the middle of the body gets hot first, the
            // epoxy near the leads and the metal stay cooler. Only distance
            // along the chosen axis counts, so the whole circumference glows.
            // The radial term keeps the legs (which run along the other axes)
            // from inheriting the body heat.
            float3 axis = normalize(_HeatAxis.xyz + float3(0.0001, 0.0001, 0.0001));
            float halfLength = max(_HeatLength, 0.001);
            float heatRadius = max(_HeatRadius, 0.0005);
            float along = dot(objPos, axis);
            float3 perpVec = objPos - along * axis;
            float perp = length(perpVec);
            float d2 = (along * along) / (halfLength * halfLength)
                     + (perp * perp) / (heatRadius * heatRadius);
            float heatMask = saturate(1.0 - d2);
            heatMask = pow(heatMask, max(_HeatFocus, 0.01));

            float n1 = valueNoise(objPos * _NoiseScale);
            float n2 = valueNoise(objPos * _NoiseScale * 2.37 + 11.7);

            // Char grows from the hot centre outward. _CharAmount is the
            // permanent coat that is left behind after a burnout.
            float charEdge = lerp(0.55, 0.95, n2);
            float charMask = saturate(
                (_OverheatRatio * heatMask * 1.15 + _CharAmount * 1.10)
                + n1 * 0.35 - charEdge);
            charMask = saturate(charMask * 1.6);

            // Small dark pits once the epoxy starts to char.
            float blister = smoothstep(0.62, 0.95, n1 * 0.6 + n2 * 0.4) * charMask;

            fixed3 body = lerp(albedo, _CharColor.rgb, charMask);
            body *= (1.0 - blister * 0.45);

            float glow = saturate(_OverheatRatio * heatMask * 1.25);
            float3 emission = BlackbodyRamp(glow) * _GlowIntensity;

            // Compress the HDR emission so the hue survives without bloom.
            emission = emission / (1.0 + emission);

            o.Albedo = body;
            o.Metallic = 0.0;
            o.Smoothness = lerp(0.28, 0.04, charMask);
            o.Occlusion = 1.0 - blister * 0.30;
            o.Emission = emission;
            o.Alpha = 1.0;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
