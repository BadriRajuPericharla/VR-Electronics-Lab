Shader "Custom/CapacitorChargeState"
{
    Properties
    {
        _MainTex ("Base Map", 2D) = "white" {}
        _Color ("Base Color", Color) = (1, 1, 1, 1)
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Glossiness ("Smoothness", Range(0, 1)) = 0.5
        _GlossMapScale ("Smoothness Map Scale", Range(0, 1)) = 1

        [Header(Charge Fill)]
        _ChargeLevel ("Charge Fill (0-1)", Range(0, 1)) = 0
        _FillColor ("Fill Color", Color) = (0.05, 0.78, 1, 1)
        _FillGlow ("Fill Glow", Float) = 1.25
        _FillTint ("Fill Tint Strength", Range(0, 1)) = 0.72
        _EdgeGlow ("Fill Edge Glow", Float) = 1.5
        _EdgeWidth ("Fill Edge Width", Range(0.005, 0.25)) = 0.06
        _Softness ("Fill Edge Softness", Range(0.001, 0.2)) = 0.012
        _FillMinY ("Fill Min Y (object)", Float) = -0.139
        _FillMaxY ("Fill Max Y (object)", Float) = 0.2
        _ClipBelowY ("Hide Mesh Below Y (object)", Float) = -0.1405
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _MetallicGlossMap;

        fixed4 _Color;
        fixed4 _FillColor;
        half _BumpScale;
        half _Metallic;
        half _Glossiness;
        half _GlossMapScale;
        half _ChargeLevel;
        half _FillGlow;
        half _FillTint;
        half _EdgeGlow;
        half _EdgeWidth;
        half _Softness;
        half _FillMinY;
        half _FillMaxY;
        half _ClipBelowY;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            fixed3 albedo = tex.rgb;

            fixed4 glossTex = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            half smoothness = _Glossiness * glossTex.a * _GlossMapScale;
            half metallic = _Metallic * glossTex.r;

            // The charge fill runs from the bottom of the can to its top in
            // object space, so the lower part of the capacitor lights first.
            float3 objPos = mul(unity_WorldToObject, float4(IN.worldPos, 1.0)).xyz;

            // The original source mesh has two short dummy lead stubs poking out
            // below the can. The extended runtime terminals replace them, so hide
            // the stubs below the can base to avoid double leads.
            clip(objPos.y - _ClipBelowY);

            half span = max(_FillMaxY - _FillMinY, 0.0001);
            half h = saturate((objPos.y - _FillMinY) / span);

            half level = saturate(_ChargeLevel);
            half soft = max(_Softness, 0.0005);
            half filled = 1.0 - smoothstep(level - soft, level + soft, h);
            filled *= step(0.0005, level) * step(_FillMinY - 0.001, objPos.y);
            filled = lerp(filled, 1.0, step(0.9995, level) * step(_FillMinY - 0.001, objPos.y));

            // The filled lower section takes a vivid tint; the unfilled can
            // keeps its original dark sleeve and printed lettering.
            half tint = _FillTint * filled;
            albedo = lerp(albedo, albedo * 0.35 + _FillColor.rgb * 0.55, tint);

            // A brighter meniscus line marks where the level currently sits.
            half edge = 0.0;
            if (level > 0.003 && level < 0.997)
            {
                half d = abs(h - level) / max(_EdgeWidth, 0.005);
                edge = saturate(1.0 - d);
                edge *= edge;
            }

            o.Albedo = albedo;
            o.Normal = UnpackNormalWithScale(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Metallic = metallic;
            o.Smoothness = smoothness * (1.0 - 0.35 * filled);
            o.Emission = _FillColor.rgb * (filled * _FillGlow + edge * _EdgeGlow);
            o.Occlusion = 1.0;
            o.Alpha = 1.0;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
