Shader "SolarSys/MarsWeather"
{
    // Сезонные полярные шапки (размер зависит от положения Солнца относительно оси) и пылевые бури,
    // которые зарождаются, растут и затухают; изредка накрывает почти всю планету.
    Properties
    {
        _CapColor ("Cap color", Color) = (0.93, 0.95, 1.0, 1)
        _DustColor ("Dust color", Color) = (0.80, 0.56, 0.36, 1)
        _Exposure ("Exposure", Float) = 1.1
        _Caps ("Caps strength", Range(0,1)) = 1
        _Dust ("Dust storms", Range(0,2)) = 1
        _Cycle ("Storm cycle (s)", Float) = 70
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Weather"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _CapColor, _DustColor;
            float _Exposure, _Caps, _Dust, _Cycle;
            float3 _SunPositionWS;

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 pos : SV_POSITION; float3 dirOS : TEXCOORD0; float3 posWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.dirOS = v.positionOS;
                o.posWS = TransformObjectToWorld(v.positionOS);
                o.pos = TransformWorldToHClip(o.posWS);
                return o;
            }

            float H3(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }
            float N3(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(H3(i), H3(i + float3(1,0,0)), f.x), lerp(H3(i + float3(0,1,0)), H3(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(H3(i + float3(0,0,1)), H3(i + float3(1,0,1)), f.x), lerp(H3(i + float3(0,1,1)), H3(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float Fbm(float3 p)
            {
                float a = 0.5, s = 0.0;
                [unroll] for (int o = 0; o < 4; o++) { s += a * N3(p); p = p * 2.03 + 11.7; a *= 0.5; }
                return s / 0.9375;
            }
            float Hash1(float x) { return frac(sin(x * 127.1 + 311.7) * 43758.5453); }

            float3 DirLL(float lon, float lat)
            {
                float cl = cos(lat);
                return float3(cl * cos(lon), sin(lat), cl * sin(lon));
            }

            // плотность одной бури: центр дрейфует на восток, форма вытянута вдоль широты и рваная
            float Storm(float3 n, float id, float t, float size, float big)
            {
                float lon = Hash1(id) * 6.2831853 + t * 0.15;
                float lat = (Hash1(id + 7.3) - 0.5) * 1.5;
                float3 c = DirLL(lon, lat);
                float ang = acos(clamp(dot(n, c), -1.0, 1.0));
                float env = pow(sin(3.14159265 * saturate(t)), 1.4);
                float rad = size * (0.35 + 0.85 * env) * big;
                float ragged = Fbm(n * 7.0 + id * 3.1) - 0.5;
                float d = ang / max(rad, 1e-3) + ragged * 0.7;
                return smoothstep(1.05, 0.25, d) * env;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.dirOS);
                float lat = asin(clamp(n.y, -1.0, 1.0));
                float3 sunOS = normalize(mul(unity_WorldToObject, float4(_SunPositionWS, 1.0)).xyz);

                // ---- шапки: зимой шапка большая (до ~62°), летом сжимается ----
                float s = clamp(-sunOS.y / 0.43, -1.0, 1.0);          // +1: на севере зима
                float edgeN = lerp(1.50, 1.08, saturate(0.5 + 0.5 * s));
                float edgeS = lerp(1.50, 1.08, saturate(0.5 - 0.5 * s));
                float edge = lat > 0.0 ? edgeN : edgeS;
                float a = abs(lat) + (Fbm(n * 6.0 + 3.0) - 0.5) * 0.16;
                float cap = smoothstep(edge - 0.03, edge + 0.025, a) * _Caps;

                // ---- пыль ----
                float cyc = max(_Cycle, 5.0);
                float dust = 0.0;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    float tk = _Time.y / (cyc * (1.0 + 0.37 * k)) + 0.31 * k;
                    float cycleId = floor(tk);
                    float id = cycleId * 3.0 + k + 1.0;
                    float strong = step(0.35, Hash1(id + 90.0));        // не каждая буря состоится
                    dust = max(dust, Storm(n, id, frac(tk), 0.28 + 0.22 * Hash1(id + 5.0), 1.0) * strong * 0.75);
                }
                // глобальная буря: раз в несколько циклов накрывает почти весь шар
                float gT = _Time.y / (cyc * 4.0);
                float gId = floor(gT);
                float gOn = step(0.45, Hash1(gId + 400.0));
                float gEnv = pow(sin(3.14159265 * frac(gT)), 1.2) * gOn;
                float gDens = gEnv * smoothstep(1.35, 0.4, abs(lat)) * (0.55 + 0.6 * Fbm(n * 4.0 + _Time.y * 0.01));
                dust = max(dust, saturate(gDens) * 0.9);
                dust *= _Dust * (0.7 + 0.5 * Fbm(n * 14.0 + dust));

                // ---- освещение ----
                float3 C = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float3 N = normalize(i.posWS - C);
                float3 L = normalize(_SunPositionWS - i.posWS);
                float lit = saturate((dot(N, L) + 0.08) / 1.08);
                float light = lit * _Exposure + 0.004;

                float aCap = saturate(cap) * 0.92;
                float aDust = saturate(dust) * 0.85 * (1.0 - aCap);
                float3 col = (_CapColor.rgb * aCap + _DustColor.rgb * aDust) * light;
                float alpha = saturate(aCap + aDust);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}