Shader "SolarSys/PlanetDevastation"
{
    Properties
    {
        _ScarDir ("Impact dir (object space)", Vector) = (0,1,0,0)
        _Front ("Front angle (rad)", Float) = 0
        _Extent ("Max angle (rad)", Float) = 0
        _Rate ("Front speed (rad/s)", Float) = 0.001
        _Tau ("Cooling time (s)", Float) = 100000000
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ScarDir;
                float _Front, _Extent, _Rate, _Tau, _Seed;
            CBUFFER_END

            float3 _SunPositionWS;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionHCS : SV_POSITION; float3 dirOS : TEXCOORD0; float3 posWS : TEXCOORD1; float3 nWS : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dirOS = i.positionOS.xyz;
                o.posWS = TransformObjectToWorld(i.positionOS.xyz);
                o.nWS = TransformObjectToWorldNormal(i.positionOS.xyz);
                return o;
            }

            float DvHash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float DvNoise(float3 p)
            {
                float3 i = floor(p); float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = DvHash(i);
                float b = DvHash(i + float3(1,0,0));
                float c = DvHash(i + float3(0,1,0));
                float d = DvHash(i + float3(1,1,0));
                float e = DvHash(i + float3(0,0,1));
                float g = DvHash(i + float3(1,0,1));
                float h = DvHash(i + float3(0,1,1));
                float k = DvHash(i + float3(1,1,1));
                return lerp(lerp(lerp(a,b,f.x), lerp(c,d,f.x), f.y),
                            lerp(lerp(e,g,f.x), lerp(h,k,f.x), f.y), f.z);
            }

            float DvRidged(float3 p)
            {
                float amp = 0.5, s = 0.0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float n = 1.0 - abs(2.0 * DvNoise(p) - 1.0);
                    s += amp * n * n;
                    p *= 2.03; amp *= 0.5;
                }
                return s / 0.9375;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 nOS = normalize(i.dirOS);
                float3 D = normalize(_ScarDir.xyz);
                float ang = acos(clamp(dot(nOS, D), -1.0, 1.0));
                if (ang > _Front + 0.2) return float4(0, 0, 0, 0);

                float3 sd = float3(_Seed, _Seed * 0.7, _Seed * 1.3);
                float edgeIn = 1.0 - smoothstep(_Front - 0.10, _Front + 0.02, ang);
                float edgeOut = 1.0 - smoothstep(_Extent - 0.10, _Extent, ang);
                float inside = edgeIn * edgeOut;

                float age = max((_Front - ang) / max(_Rate, 0.000000001), 0.0);   // секунд с прихода фронта
                float heat = exp(-age / max(_Tau, 1.0));

                float n2 = DvNoise(nOS * 4.0 + sd * 0.5);
                float rg1 = DvRidged(nOS * 2.5 + sd);
                float rg2 = DvRidged(nOS * 7.0 - sd);
                float moltenG = smoothstep(0.0, 0.25, heat * 1.3 - n2);
                float crackG = saturate(smoothstep(0.58, 0.85, rg1) + 0.5 * smoothstep(0.68, 0.90, rg2))
                               * smoothstep(0.02, 0.30, heat);

                float3 N = normalize(i.nWS);
                float3 L = normalize(_SunPositionWS - i.posWS);
                float ndl = saturate(dot(N, L));
                float3 rock = lerp(float3(0.012, 0.010, 0.009), float3(0.09, 0.07, 0.055), n2);
                float3 crust = rock * (0.12 + 1.1 * ndl);

                float3 magma = lerp(float3(0.55, 0.07, 0.0), float3(1.0, 0.5, 0.1), saturate(heat * 1.4));
                magma = lerp(magma, float3(1.0, 0.85, 0.55), saturate((heat - 0.75) * 3.0));
                float flick = 0.85 + 0.15 * sin(_Time.y * 6.0 + rg2 * 12.0);
                float glow = (moltenG * (0.5 + 0.5 * rg1) + crackG * 0.8) * (0.4 + 2.2 * heat);

                float q3 = (ang - _Front) / 0.035;
                float frontLine = exp(-q3 * q3) * edgeOut;

                float aG = inside * 0.97;       // перекрывает океаны, облака и огни городов
                float3 col = crust * aG + magma * glow * inside * flick + float3(1.0, 0.82, 0.5) * frontLine * 4.0;
                return float4(col, aG);
            }
            ENDHLSL
        }
    }
}