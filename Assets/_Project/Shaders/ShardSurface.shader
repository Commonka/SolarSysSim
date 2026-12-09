Shader "SolarSys/ShardSurface"
{
    Properties
    {
        _ContactDir ("Contact dir (planet local)", Vector) = (0,1,0,0)
        _CrackFront ("Crack front (rad)", Float) = -1
        _DarkFront ("Dark front (rad)", Float) = -1
        _Heat ("Heat", Float) = 1
        _InteriorOnly ("Interior only (core)", Float) = 0
        _RimMax ("Rim max width", Float) = 0.48
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha      // premultiplied: rgb = цвет и свечение, a = перекрытие того, что под плитой
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ContactDir;
                float _CrackFront, _DarkFront, _Heat, _InteriorOnly, _RimMax;
            CBUFFER_END

            float3 _SunPositionWS;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;        // r: 0 верх / 1 стенка и низ, g: глубина, b: расстояние до трещины (0 на ней, 1 в центре), a: случайный жар
                float3 dirT : TEXCOORD1;     // исходное направление на сфере (в системе планеты)
            };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 nWS : TEXCOORD1;
                float3 posOS : TEXCOORD2;
                float4 col : TEXCOORD3;
                float3 dirT : TEXCOORD4;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs vi = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionHCS = vi.positionCS;
                o.posWS = vi.positionWS;
                o.nWS = TransformObjectToWorldNormal(i.normalOS);
                o.posOS = i.positionOS.xyz;
                o.col = i.color;
                o.dirT = i.dirT;
                return o;
            }

            float SvHash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float SvNoise(float3 p)
            {
                float3 i = floor(p); float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = SvHash(i);
                float b = SvHash(i + float3(1,0,0));
                float c = SvHash(i + float3(0,1,0));
                float d = SvHash(i + float3(1,1,0));
                float e = SvHash(i + float3(0,0,1));
                float g = SvHash(i + float3(1,0,1));
                float h = SvHash(i + float3(0,1,1));
                float k = SvHash(i + float3(1,1,1));
                return lerp(lerp(lerp(a,b,f.x), lerp(c,d,f.x), f.y),
                            lerp(lerp(e,g,f.x), lerp(h,k,f.x), f.y), f.z);
            }

            float SvRidged(float3 p)
            {
                float amp = 0.5, s = 0.0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float n = 1.0 - abs(2.0 * SvNoise(p) - 1.0);
                    s += amp * n * n;
                    p *= 2.03; amp *= 0.5;
                }
                return s / 0.9375;
            }

            float3 MagmaRamp(float h)
            {
                float3 c = lerp(float3(0.55, 0.06, 0.0), float3(1.0, 0.45, 0.08), saturate(h * 1.4));
                return lerp(c, float3(1.0, 0.92, 0.7), saturate((h - 0.65) * 2.5));
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.nWS);
                float3 L = normalize(_SunPositionWS - i.posWS);
                float ndl = saturate(dot(N, L));

                float interior = max(i.col.r, _InteriorOnly);
                float depth = lerp(i.col.g, 1.0, _InteriorOnly);
                float fn = lerp(i.col.b, 1.0, _InteriorOnly);
                float rnd = lerp(i.col.a, 1.0, _InteriorOnly);
                float heat = saturate(_Heat * rnd);

                // фронты считаются от точки контакта по исходному направлению на сфере
                float3 dir = dot(i.dirT, i.dirT) > 0.01 ? normalize(i.dirT) : float3(0, 1, 0);
                float ang = acos(clamp(dot(dir, normalize(_ContactDir.xyz)), -1.0, 1.0));
                float crackVis = lerp(1.0 - smoothstep(_CrackFront - 0.14, _CrackFront, ang), 1.0, _InteriorOnly);
                float darkVis  = lerp(1.0 - smoothstep(_DarkFront - 0.35, _DarkFront, ang), 1.0, _InteriorOnly);
                if (crackVis < 0.002) discard;

                float sc = lerp(6.0, 12.0, _InteriorOnly);
                float3 p3 = i.posOS * sc;
                float n = SvNoise(p3);
                float rg = SvRidged(p3 * 0.8);

                float3 rgb;
                float a;
                if (interior < 0.5)
                {
                    // поверхность: пепел проявляется поверх планеты, а трещины светятся по краям плит
                    float ash = lerp(0.015, 0.075, n);
                    float3 ashCol = float3(ash, ash * 0.93, ash * 0.86) * (0.2 + ndl * 1.1);
                    float spark = smoothstep(0.80, 0.96, rg) * 0.45 * heat;

                    float rimW = lerp(0.05, _RimMax, darkVis);                 // сначала тонкие трещины, потом кайма             
                    float fnJ = saturate(fn + (rg - 0.5) * 0.30 * rimW);        // неровная граница
                    float rim = (1.0 - smoothstep(0.0, rimW, fnJ)) * crackVis * heat;

                    float3 ashLit = ashCol + MagmaRamp(spark) * spark;
                    float3 glowCol = MagmaRamp(rim * 0.9) * (1.1 + 1.6 * rim) * rim;
                    rgb = ashLit * darkVis + glowCol;
                    a = max(darkVis, saturate(rim * 1.2));
                }
                else
                {
                    // сколы и ядро: магма с остывающей коркой
                    float crust = smoothstep(0.35, 0.75, n + (1.0 - heat) * 0.4);
                    float deep = lerp(0.2, 1.0, depth);
                    float glow = saturate(((1.0 - crust) * 0.9 + smoothstep(0.62, 0.85, rg) * 0.6) * heat * deep);
                    float3 rockCol = lerp(float3(0.03, 0.025, 0.02), float3(0.14, 0.10, 0.07), n) * (0.1 + ndl * 1.1);
                    float3 col = rockCol + MagmaRamp(glow) * glow * 2.2;
                    rgb = col * crackVis;
                    a = crackVis;
                }
                return float4(rgb, a);
            }
            ENDHLSL
        }
    }
}