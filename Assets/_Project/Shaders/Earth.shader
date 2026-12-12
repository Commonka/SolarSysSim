Shader "SolarSys/Earth"
{
    Properties
    {
        _DayMap   ("Day Map (sRGB)", 2D)   = "white" {}
        _NightMap ("Night Map (sRGB)", 2D) = "black" {}
        _CloudMap ("Cloud Map", 2D)        = "black" {}
        _NormalMap ("Relief Normal Map", 2D) = "bump" {}
        _BumpStrength ("Relief Strength", Range(0, 2)) = 1.0
        _BumpNear ("Relief Fade Near (units)", Float) = 15
        _BumpFar  ("Relief Fade Far (units)", Float) = 80
        _CloudThreshold ("Cloud Threshold", Range(0, 1)) = 0.35
        _CloudBrightness ("Cloud Brightness", Range(0, 2)) = 1.0
        _SpecPower ("Ocean Specular Power", Range(1, 256)) = 60
        _SpecIntensity ("Ocean Specular", Range(0, 1)) = 0.6
        _AtmoColor ("Atmosphere Color", Color) = (0.35, 0.6, 1.0, 1.0)
        _AtmoIntensity ("Atmosphere Intensity", Range(0, 2)) = 0.5
        _AtmoPower ("Atmosphere Power", Range(1, 8)) = 3.0
        _Ambient ("Ambient", Range(0, 0.1)) = 0.015
        _LonOffset ("Longitude Offset", Range(-0.5, 0.5)) = 0.0
        _HeatGlow ("Heat Glow", Color) = (0,0,0,1)
        [Header(Juicy extras)]
        _CloudShadow ("Cloud Shadow Strength", Range(0, 1)) = 0.5
        _CloudShadowOffset ("Cloud Shadow Offset", Range(0, 0.03)) = 0.008
        _TwilightColor ("Twilight Color", Color) = (1.0, 0.45, 0.2, 1)
        _TwilightStrength ("Twilight Strength", Range(0, 2)) = 1.0
        _GlintBoost ("Ocean Sun Glint (HDR)", Range(0, 12)) = 4.0
        _CityBoost ("City Lights (HDR)", Range(0, 6)) = 2.4
        _AuroraStrength ("Aurora Strength", Range(0, 4)) = 0.5
        _AuroraLat ("Aurora Latitude (deg)", Range(45, 80)) = 67
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DayMap);   SAMPLER(sampler_DayMap);
            TEXTURE2D(_NightMap); SAMPLER(sampler_NightMap);
            TEXTURE2D(_CloudMap); SAMPLER(sampler_CloudMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _DayMap_ST, _NightMap_ST, _CloudMap_ST, _NormalMap_ST;
                float _BumpStrength, _BumpNear, _BumpFar;
                float _CloudThreshold, _CloudBrightness;
                float _SpecPower, _SpecIntensity;
                float4 _AtmoColor;
                float _AtmoIntensity, _AtmoPower;
                float _Ambient, _LonOffset;
                float4 _HeatGlow;
                float _CloudShadow, _CloudShadowOffset;
                float4 _TwilightColor;
                float _TwilightStrength, _GlintBoost, _CityBoost, _AuroraStrength, _AuroraLat;
            CBUFFER_END

            float3 _SunPositionWS;

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
            struct Varyings {
                float4 positionHCS:SV_POSITION;
                float3 dirOS:TEXCOORD0;
                float3 positionWS:TEXCOORD1;
                float3 normalWS:TEXCOORD2;
                float3 viewDirWS:TEXCOORD3;
            };

            float AHash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float ANoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(AHash(i), AHash(i + float2(1, 0)), f.x),
                            lerp(AHash(i + float2(0, 1)), AHash(i + float2(1, 1)), f.x), f.y);
            }
            float AFbm(float2 p) { return 0.5 * ANoise(p) + 0.25 * ANoise(p * 2.03 + 7.1) + 0.125 * ANoise(p * 4.1 + 3.7); }

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs vi = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionHCS = vi.positionCS;
                o.positionWS  = vi.positionWS;
                o.dirOS = i.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.viewDirWS = _WorldSpaceCameraPos.xyz - vi.positionWS;
                return o;
            }

            float4 frag(Varyings i):SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 Ng = N;   // геометрическая нормаль (без рельефа)
                float3 V = normalize(i.viewDirWS);
                float3 nOS = normalize(i.dirOS);

                // Сферические UV + анти-шов
                float u = atan2(nOS.z, nOS.x) * (0.5 / PI) + _LonOffset;
                float v = asin(clamp(nOS.y, -1.0, 1.0)) / PI + 0.5;
                float u1 = frac(u);
                float dx = ddx(u);
                float dy = ddy(u);
                dx = (abs(dx) > 0.5) ? 0.0 : dx;
                dy = (abs(dy) > 0.5) ? 0.0 : dy;
                float2 gx = float2(dx, ddx(v));
                float2 gy = float2(dy, ddy(v));

                float3 albedo = SAMPLE_TEXTURE2D_GRAD(_DayMap, sampler_DayMap, float2(u1, v), gx, gy).rgb;

                // ===== рельеф по normal map =====
                float3 tsn = SAMPLE_TEXTURE2D_GRAD(_NormalMap, sampler_NormalMap, float2(u1, v), gx, gy).rgb * 2.0 - 1.0;
                float lon = atan2(nOS.z, nOS.x);
                float lat = asin(clamp(nOS.y, -1.0, 1.0));
                float3 T_os = float3(-sin(lon), 0.0, cos(lon));                 // восток
                float3 B_os = float3(-sin(lat)*cos(lon), cos(lat), -sin(lat)*sin(lon)); // север
                float3 T = TransformObjectToWorldDir(T_os);
                float3 B = TransformObjectToWorldDir(B_os);
                float dist = length(i.viewDirWS);
                float fade = (1.0 - smoothstep(_BumpNear, _BumpFar, dist)) * _BumpStrength;
                float3 Nrelief = normalize(T * tsn.x + B * tsn.y + N * saturate(tsn.z));
                N = normalize(lerp(N, Nrelief, saturate(fade)));
                // ===== конец блока рельефа =====

                // Облака
                float t = _Time.y * 0.002;
                float uc = frac(u + t);
                float cloudRaw = SAMPLE_TEXTURE2D_GRAD(_CloudMap, sampler_CloudMap, float2(uc, v), gx, gy).r;
                float cloud = smoothstep(_CloudThreshold, _CloudThreshold + 0.25, cloudRaw);

                // Свет от Солнца
                float3 sunDir = normalize(_SunPositionWS - i.positionWS);
                float ndl = dot(N, sunDir);
                float ndlG = dot(Ng, sunDir);
                float day = smoothstep(-0.15, 0.25, ndl);
                float ndv = saturate(dot(Ng, V));

                // Тени от облаков
                float2 sunTan = float2(dot(sunDir, T), dot(sunDir, B));
                float2 shUV = float2(sunTan.x * 0.5 / max(cos(lat), 0.25), sunTan.y) * _CloudShadowOffset / max(ndlG, 0.2);
                float cShRaw = SAMPLE_TEXTURE2D_GRAD(_CloudMap, sampler_CloudMap,
                                   float2(frac(uc + shUV.x), clamp(v + shUV.y, 0.001, 0.999)), gx, gy).r;
                float cloudShadow = smoothstep(_CloudThreshold, _CloudThreshold + 0.25, cShRaw) * _CloudShadow;

                // Сумеречная полоса на терминаторе
                float twx = (ndlG - 0.04) * 6.0;
                float twi = exp(-twx * twx) * _TwilightStrength;

                // Ночные огни: тёплые, мерцающие, HDR (ловит bloom)
                float3 nightLights = SAMPLE_TEXTURE2D_GRAD(_NightMap, sampler_NightMap, float2(u1, v), gx, gy).rgb;
                float flick = 1.0 + 0.10 * sin(_Time.y * 2.7 + dot(nOS, float3(91.0, 57.0, 33.0)));
                float3 cityGlow = nightLights * flick * (1.0 - day) * _CityBoost * (1.0 - 0.85 * cloud);

                float3 surface = albedo * (day * (1.0 - cloudShadow * 0.85) + _Ambient) + cityGlow;
                surface = lerp(surface, surface * _TwilightColor.rgb * 2.2, saturate(twi * 0.45));

                // Облака: у терминатора окрашиваются закатом
                float3 cloudTint = lerp(float3(1, 1, 1), _TwilightColor.rgb * 1.5, saturate(twi));
                float3 cloudCol = cloudTint * (day * _CloudBrightness + _Ambient) + _TwilightColor.rgb * twi * 0.25;
                surface = lerp(surface, cloudCol, cloud * 0.9);

                float waterMask = saturate((albedo.b - albedo.r) * 2.0 + 2.0 * 0.1);
                surface = min(surface, 1.0);

                // Блик Солнца на океане (HDR), без блика сквозь облака
                float3 H = normalize(sunDir + V);
                float ndh = saturate(dot(N, H));
                float glint = pow(ndh, _SpecPower) * _GlintBoost + pow(ndh, _SpecPower * 0.12) * 0.25;
                float openWater = waterMask * (1.0 - cloud);
                surface += float3(1.0, 0.93, 0.8) * glint * openWater * _SpecIntensity * day;

                // Френель: у лимба океан отражает небо
                float fres = pow(1.0 - ndv, 5.0);
                surface += _AtmoColor.rgb * fres * openWater * day * 0.45;

                // Полярные сияния (приглушённые, только на ночной стороне)
                float latDeg = abs(lat) * 57.29578;
                float lx = (latDeg - _AuroraLat) / 3.0;
                float oval = exp(-lx * lx);
                float aflow = AFbm(float2(lon * 3.0 + sign(lat) * 11.0, _Time.y * 0.07));
                float cur = AFbm(float2(lon * 9.0 + aflow * 5.0, _Time.y * 0.11 + sign(lat) * 3.0));
                float streak = 0.75 + 0.25 * sin(lon * 60.0 + cur * 9.0 + _Time.y * 0.9);
                float curtain = pow(saturate(cur * 2.2 - 0.7), 1.6) * streak;
                float nightMask = 1.0 - smoothstep(-0.35, -0.02, ndlG);
                float limbLift = 1.0 + 1.5 * pow(1.0 - ndv, 2.0);
                float3 auroraCol = lerp(float3(0.55, 0.18, 0.95), float3(0.15, 1.0, 0.45), smoothstep(0.15, 0.75, oval));
                surface += auroraCol * oval * curtain * nightMask * limbLift * _AuroraStrength;

                float rim = pow(1.0 - ndv, _AtmoPower);
                float term = exp(-pow(ndl * 3.5, 2.0));
                float3 atmo = _AtmoColor.rgb * rim * _AtmoIntensity * (1.0 + term * 1.5);

                float land = 1.0 - waterMask;
                float3 heat = _HeatGlow.rgb * (0.35 + 0.65 * land);
                return float4(surface + atmo + heat, 1.0);
            }
            ENDHLSL
        }
    }
}