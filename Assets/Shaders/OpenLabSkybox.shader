Shader "Custom/OpenLabSkybox"
{
    Properties
    {
        _TopColor ("Top Color", Color) = (0.01, 0.02, 0.05, 1)
        _HorizonColor ("Horizon Color", Color) = (0.05, 0.13, 0.22, 1)
        _BottomColor ("Bottom Color", Color) = (0.006, 0.01, 0.018, 1)
        _HorizonGlow ("Horizon Glow", Range(0.0, 12.0)) = 3.0
        _StarScale ("Star Scale", Range(20.0, 400.0)) = 160.0
        _StarThreshold ("Star Threshold", Range(0.80, 0.9999)) = 0.986
        _StarBrightness ("Star Brightness", Range(0.0, 5.0)) = 1.5
        _Exposure ("Exposure", Range(0.2, 3.0)) = 1.0
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            fixed4 _TopColor;
            fixed4 _HorizonColor;
            fixed4 _BottomColor;
            float _HorizonGlow;
            float _StarScale;
            float _StarThreshold;
            float _StarBrightness;
            float _Exposure;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float y = d.y;

                // Deep-space gradient: dark below, coloured horizon band, darker top.
                float3 col = lerp(_BottomColor.rgb, _HorizonColor.rgb, saturate((y + 0.22) / 0.22));
                col = lerp(col, _TopColor.rgb, saturate(y * 1.35));

                // Soft glow hugging the horizon.
                float band = exp(-abs(y - 0.02) * 5.5);
                col += _HorizonColor.rgb * band * _HorizonGlow * 0.5;

                // Sparse procedural stars projected on cube faces so density is even.
                float2 uv;
                float3 ad = abs(d);
                if (ad.y >= ad.x && ad.y >= ad.z) uv = d.xz / max(ad.y, 1e-4);
                else if (ad.x >= ad.z) uv = d.zy / max(ad.x, 1e-4);
                else uv = d.xy / max(ad.z, 1e-4);

                float2 grid = uv * _StarScale;
                float2 cell = floor(grid);
                float2 f = frac(grid) - 0.5;

                float rnd = hash21(cell);
                float2 offset = (float2(hash21(cell + 3.7), hash21(cell + 9.1)) - 0.5) * 0.62;
                float dist = length(f - offset);

                float star = step(_StarThreshold, rnd);
                float core = smoothstep(0.07, 0.0, dist);
                float halo = smoothstep(0.2, 0.0, dist) * 0.22;
                float twinkle = 0.55 + 0.45 * sin(rnd * 61.7);
                float3 starCol = lerp(float3(0.72, 0.86, 1.0), float3(1.0, 0.95, 0.85), frac(rnd * 17.3));

                col += (core + halo) * star * twinkle * _StarBrightness * starCol * saturate(y * 4.0 + 0.35);

                return fixed4(col * _Exposure, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
