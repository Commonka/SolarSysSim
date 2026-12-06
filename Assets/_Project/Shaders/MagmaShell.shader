Shader "SolarSys/MagmaShell"
{
    Properties
    {
        _OtherPos ("Other center + radius (world)", Vector) = (0,0,0,0)
        _Contact ("Contact", Float) = 0
        _Reach ("Reach (units)", Float) = 0.5
        _ScarDir ("Scar dir (object space)", Vector) = (0,1,0,0)
        _ScarAng ("Scar angular radius", Float) = 0.5
        _HeatAng ("Scar heat angular radius", Float) = 0.8
        _Scar ("Scar heat", Float) = 0
        _Char ("Char", Float) = 0
        _Seed ("Seed", Float) = 0
        _Dev ("Devastation 0..1", Float) = 0
        _Spread ("Crack front angle (rad)", Float) = 0
        _Extent ("Max crack angle (rad)", Float) = 0
        _Rate ("Front speed (rad/s)", Float) = 0.001
        _WidenT ("Widening time (s)", Float) = 1000000
        _Tau ("Cooling time (s)", Float) = 1000000
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha   // premultiplied: rgb = свечение, a = потемнение
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _OtherPos;
                float _Contact, _Reach;
                float4 _ScarDir;
                float _ScarAng, _HeatAng, _Scar, _Char, _Seed;
                float _Dev, _Spread, _Extent, _Rate, _WidenT, _Tau;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionHCS : SV_POSITION; float3 dirOS : TEXCOORD0; float3 posWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dirOS = i.positionOS.xyz;
                o.posWS = TransformObjectToWorld(i.positionOS.xyz);
                return o;
            }

            float MgHash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float MgNoise(float3 p)
            {
                float3 i = floor(p); float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = MgHash(i);
                float b = MgHash(i + float3(1,0,0));
                float c = MgHash(i + float3(0,1,0));
                float d = MgHash(i + float3(1,1,0));
                float e = MgHash(i + float3(0,0,1));
                float g = MgHash(i + float3(1,0,1));
                float h = MgHash(i + float3(0,1,1));
                float k = MgHash(i + float3(1,1,1));
                return lerp(lerp(lerp(a,b,f.x), lerp(c,d,f.x), f.y),
                            lerp(lerp(e,g,f.x), lerp(h,k,f.x), f.y), f.z);
            }

            // Хребтовый шум: яркие тонкие линии = сеть трещин
            float MgRidged(float3 p)
            {
                float amp = 0.5, s = 0.0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float n = 1.0 - abs(2.0 * MgNoise(p) - 1.0);
                    s += amp * n * n;
                    p *= 2.03; amp *= 0.5;
                }
                return s / 0.9375;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 nOS = normalize(i.dirOS);
                float3 sd = float3(_Seed, _Seed * 0.7, _Seed * 1.3);
                float3 D = normalize(_ScarDir.xyz);
                float ang = acos(clamp(dot(nOS, D), -1.0, 1.0));

                // ===== 1) жар от соседнего тела, пока оно входит в это =====
                float d = length(i.posWS - _OtherPos.xyz) - _OtherPos.w;
                float reach = max(_Reach, 1e-4);
                float heatC = _Contact * smoothstep(reach, 0.0, max(d, 0.0));
                float q = max(d, 0.0) / (reach * 0.12);
                float rim = _Contact * exp(-q * q);

                // ===== 2) локальный шрам вокруг места слияния =====
                float heatS = _Scar * smoothstep(_HeatAng * 1.15, _HeatAng * 0.2, ang);
                float charS = _Char * smoothstep(_ScarAng * 1.5, _ScarAng * 0.6, ang);
                float Hl = saturate(max(heatC, heatS));

                // ===== 3) трещины, расходящиеся по всей планете =====
                float edgeOut = (1.0 - smoothstep(_Extent - 0.15, _Extent, ang)) * step(0.001, _Dev);
                float reachMask = (1.0 - smoothstep(_Spread - 0.06, _Spread, ang)) * edgeOut;
                float age = max((_Spread - ang) / max(_Rate, 1e-9), 0.0);
                float w = saturate(age / max(_WidenT, 1.0)) * reachMask;
                float heatL = exp(-age / max(_Tau, 1.0));
                float heatQ = exp(-age / max(_Tau * 0.02, 1.0));
                float Hg = reachMask * (0.30 + 0.35 * heatL + 0.35 * heatQ);

                float H = saturate(max(Hl, Hg));

                float r1 = MgRidged(nOS * 3.5 + sd);
                float r2 = MgRidged(nOS * 9.0 + sd * 1.7);
                float r3 = MgRidged(nOS * 5.0 - sd);

                float lo1 = lerp(0.62, 0.45, w), hi1 = lerp(0.86, 0.72, w);
                float lo2 = lerp(0.70, 0.55, w), hi2 = lerp(0.90, 0.78, w);
                float cracks = saturate(smoothstep(lo1, hi1, r1) + 0.6 * smoothstep(lo2, hi2, r2));
                cracks *= smoothstep(0.03, 0.55, H);

                float molten = smoothstep(0.55, 1.0, Hl) * (0.55 + 0.45 * r3)
                             + w * smoothstep(0.72, 0.92, r3) * 0.6 * (0.3 + 0.7 * heatL);

                float flick = 0.85 + 0.15 * sin(_Time.y * 7.0 + r2 * 12.0);
                float3 cool = float3(0.55, 0.06, 0.0);
                float3 warm = float3(1.0, 0.45, 0.08);
                float3 white = float3(1.0, 0.92, 0.7);
                float3 mag = lerp(cool, warm, saturate(H * 1.4));
                mag = lerp(mag, white, saturate((H - 0.65) * 2.5));

                float gmul = lerp(1.0, 0.2 + 0.8 * heatL, reachMask);

                float qt = (ang - (_Spread - 0.03)) / 0.03;
                float tip = exp(-qt * qt) * edgeOut;

                float3 col = mag * (cracks * 3.0 + molten * 2.2) * gmul * flick
                           + white * rim * 3.5
                           + white * cracks * tip * 4.0;

                float alpha = saturate(0.55 * charS + 0.35 * Hl) * (0.65 + 0.35 * r2);

                float aG = _Dev * w * 0.7 * (0.65 + 0.35 * r2);
                alpha = 1.0 - (1.0 - alpha) * (1.0 - aG);

                return float4(col, alpha);
            }
            ENDHLSL
        }
    }
}