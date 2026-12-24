Shader "Custom/CapacitorChargeRing"
{
    Properties
    {
        _Color ("Fill Color", Color) = (0.2, 0.85, 1, 1)
        _TrackColor ("Empty Track Color", Color) = (0.22, 0.24, 0.27, 1)
        _TrackIntensity ("Empty Track Intensity", Float) = 0.35
        _Fill ("Fill (0-1)", Range(0, 1)) = 0
        _Intensity ("Fill Intensity", Float) = 1.4
        _EdgeBoost ("Leading Edge Boost", Float) = 0.6
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
        }

        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _Color;
            fixed4 _TrackColor;
            half _TrackIntensity;
            half _Fill;
            half _Intensity;
            half _EdgeBoost;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float f = frac(i.uv.x);
                float fill = saturate(_Fill);

                // Anti-aliased hard edge so the leading end of the arc is clean.
                float aa = max(fwidth(f), 0.0015);
                float filled = 1.0 - smoothstep(fill - aa, fill + aa, f);

                if (fill >= 0.9995) filled = 1.0;
                if (fill <= 0.0005) filled = 0.0;

                // A brighter tip marks where the charge level currently sits.
                float edge = 0.0;
                if (fill > 0.004 && fill < 0.996)
                    edge = saturate(1.0 - abs(f - fill) / 0.035);

                fixed3 fillCol = _Color.rgb * (_Intensity + edge * _EdgeBoost);
                fixed3 trackCol = _TrackColor.rgb * _TrackIntensity;
                fixed3 rgb = lerp(trackCol, fillCol, filled);

                return fixed4(rgb, 1.0);
            }
            ENDCG
        }
    }

    Fallback Off
}
