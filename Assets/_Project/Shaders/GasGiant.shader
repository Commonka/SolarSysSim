Shader "SolarSys/GasGiant"
{
    Properties
    {
        _MainTex ("Albedo (equirectangular, sRGB)", 2D) = "gray" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _LonOffset ("Longitude offset", Range(-0.5, 0.5)) = 0
        _UseTex ("Use texture", Float) = 1
        _ColA ("Band color A", Color) = (0.82, 0.72, 0.58, 1)
        _ColB ("Band color B", Color) = (0.55, 0.38, 0.27, 1)
        _Exposure ("Exposure", Float) = 1.15
        _Ambient ("Ambient", Float) = 0.012
        _Terminator ("Terminator softness", Float) = 0.18
        _LimbDark ("Limb darkening", Float) = 0.5
        _HazeColor ("Haze color", Color) = (0.8, 0.7, 0.55, 1)
        _HazeStrength ("Haze strength", Float) = 0.3
        _JetSpeed ("Jet speed (turns per cycle)", Float) = 0.012
        _JetBands ("Jet bands", Float) = 7
        _FlowCycle ("Flow cycle (s)", Float) = 40
        _Warp ("Turbulence warp (rad)", Float) = 0.012
        _WarpScale ("Turbulence scale", Float) = 9
        _StormOn ("Storm on", Float) = 0
        _StormLon ("Storm lon (texture u, 0..1)", Float) = 0.3
        _StormLat ("Storm lat (rad)", Float) = -0.38
        _StormSize ("Storm size (lon, lat rad)", Vector) = (0.13, 0.085, 0, 0)
        _StormSwirl ("Storm swirl (rad)", Float) = 3.0
        _StormColor ("Storm color", Color) = (0.78, 0.3, 0.18, 1)
        _Ovals ("White ovals", Float) = 0.4
        _Shear ("Shear vortices on jet borders", Float) = 0
        _Chevron ("Venus-like chevron shift (rad per rad lat)", Float) = 0
        _CloudDetail ("Cloud detail contrast", Float) = 0
        _DetailScale ("Cloud detail scale", Float) = 6
        _DetailSpeed ("Cloud detail drift (rad/s)", Float) = 0.02
        _RingOn ("Ring shadow on", Float) = 0
        _RingIn ("Ring inner (planet radii)", Float) = 1.24
        _RingOut ("Ring outer", Float) = 2.27
        _RingShadow ("Ring shadow strength", Range(0, 1)) = 0.6
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Project/Shaders/RingProfile.hlsl"

            #define TWO_PI 6.28318530718
            #define CELL_W 0.5235987756
            #define CELL_H 0.30

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint, _ColA, _ColB, _HazeColor, _StormColor, _StormSize, _EmissionColor;
                float _LonOffset, _UseTex, _Exposure, _Ambient, _Terminator, _LimbDark, _HazeStrength;
                float _JetSpeed, _JetBands, _FlowCycle, _Warp, _WarpScale;
                float _StormOn, _StormLon, _StormLat, _StormSwirl, _Ovals;
                float _Shear, _Chevron, _CloudDetail, _DetailScale, _DetailSpeed;
                float _RingOn, _RingIn, _RingOut, _RingShadow;
            CBUFFER_END

            float3 _SunPositionWS;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 dirOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs vi = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionHCS = vi.positionCS;
                o.positionWS = vi.positionWS;
                o.dirOS = i.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }

            float GHash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float GNoise(float3 p)
            {
                float3 i = floor(p); float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = GHash(i);
                float b = GHash(i + float3(1,0,0));
                float c = GHash(i + float3(0,1,0));
                float d = GHash(i + float3(1,1,0));
                float e = GHash(i + float3(0,0,1));
                float g = GHash(i + float3(1,0,1));
                float h = GHash(i + float3(0,1,1));
                float k = GHash(i + float3(1,1,1));
                return lerp(lerp(lerp(a,b,f.x), lerp(c,d,f.x), f.y),
                            lerp(lerp(e,g,f.x), lerp(h,k,f.x), f.y), f.z);
            }

            float GFbm(float3 p)
            {
                float a = 0.5, s = 0.0;
                [unroll] for (int o = 0; o < 4; o++) { s += a * GNoise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return s / 0.9375;
            }

            float GHash2(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // Зональные струи: чередующиеся пояса и экваториальная суперротация
            float Jet(float lat)
            {
                float j = sin(lat * _JetBands * 2.0) * 0.75 + sin(lat * _JetBands * 4.7 + 1.3) * 0.25;
                j += 0.8 * exp(-lat * lat / 0.05);
                return j;
            }

            // Закрутка (twirl) вокруг центра c в эллиптических координатах
            float2 Twirl(float2 ll, float2 c, float2 size, float swirl, float rot)
            {
                float cl = max(cos(c.y), 0.2);
                float dl = ll.x - c.x;
                dl -= TWO_PI * round(dl / TWO_PI);
                float2 d = float2(dl * cl / size.x, (ll.y - c.y) / size.y);
                float r = length(d);
                float f = saturate(1.0 - r / 1.9);
                f = f * f * (3.0 - 2.0 * f);
                float ang = (swirl + rot) * f;
                float s, co;
                sincos(ang, s, co);
                float2 dr = float2(co * d.x - s * d.y, s * d.x + co * d.y);
                return float2(c.x + dr.x * size.x / cl, c.y + dr.y * size.y);
            }

            // Искажение координат на фазе k (-0.5..0.5) цикла flow-map
            float2 Distort(float2 ll, float k, float3 dir, inout float oval)
            {
                ll.x -= Jet(ll.y) * _JetSpeed * TWO_PI * k;

                float3 p = dir * _WarpScale + float3(k * 2.3, k * 1.7, -k * 2.9);
                float wx = GNoise(p) - 0.5;
                float wy = GNoise(p + float3(31.4, 11.7, 5.3)) - 0.5;
                float mid = 1.0 - smoothstep(0.9, 1.45, abs(ll.y));
                ll.x += wx * _Warp * 4.0 * mid;
                ll.y += wy * _Warp * 2.0 * mid;

                // вихри на границах струй (сдвиговая неустойчивость): чем сильнее перепад скорости, тем больше завитков
                if (_Shear > 0.0001)
                {
                    float dj = abs(Jet(ll.y + 0.03) - Jet(ll.y - 0.03));
                    float3 p2 = dir * (_WarpScale * 2.6) + float3(k * 3.1, -k * 2.2, k * 1.3);
                    float sx = GNoise(p2) - 0.5;
                    float sy = GNoise(p2 + float3(7.7, 3.1, 9.4)) - 0.5;
                    float sh = saturate(dj * 0.9) * mid;
                    ll.x += sx * _Shear * 4.0 * sh;
                    ll.y += sy * _Shear * 1.6 * sh;
                }

                if (_Ovals > 0.001)
                {
                    float2 gi = floor(float2(ll.x / CELL_W, ll.y / CELL_H));
                    [unroll] for (int a = -1; a <= 1; a++)
                    {
                        [unroll] for (int b = -1; b <= 1; b++)
                        {
                            float2 id = gi + float2(a, b);
                            float ix = id.x - 12.0 * floor(id.x / 12.0);       // период по долготе: 12 клеток
                            float2 hid = float2(ix, id.y);
                            float h1 = GHash2(hid + 17.0);
                            if (h1 < 0.38)
                            {
                                float h2 = GHash2(hid + 71.0);
                                float h3 = GHash2(hid + 131.0);
                                float h4 = GHash2(hid + 211.0);
                                float2 c = float2((id.x + 0.25 + 0.5 * h2) * CELL_W, (id.y + 0.25 + 0.5 * h3) * CELL_H);
                                if (abs(c.y) < 1.0)
                                {
                                    float2 sz = float2(0.07 + 0.06 * h4, 0.045 + 0.035 * h4);
                                    float cl = max(cos(c.y), 0.25);
                                    float2 d = float2((ll.x - c.x) * cl / sz.x, (ll.y - c.y) / sz.y);
                                    oval = max(oval, 1.0 - smoothstep(0.6, 1.0, length(d)));
                                    float spin = h4 > 0.5 ? 1.0 : -1.0;
                                    ll = Twirl(ll, c, sz, 2.4 * spin, k * 1.2 * spin);
                                }
                            }
                        }
                    }
                }

                if (_StormOn > 0.5)
                    ll = Twirl(ll, float2(_StormLon * TWO_PI, _StormLat), _StormSize.xy, _StormSwirl, k * 1.4);
                return ll;
            }

            float3 DirFromLL(float2 ll)
            {
                float cl = cos(ll.y);
                return float3(cl * cos(ll.x), sin(ll.y), cl * sin(ll.x));
            }

            float3 ProcColor(float2 ll)
            {
                float3 d = DirFromLL(ll);
                float n1 = GNoise(d * 7.0) - 0.5;
                float n2 = GNoise(d * 24.0) - 0.5;
                float band = sin(ll.y * _JetBands * 2.0 + n1 * 3.0);
                float t = saturate(0.5 + 0.45 * band + 0.25 * n2);
                return lerp(_ColA.rgb, _ColB.rgb, t) * _Tint.rgb;
            }

            float3 SampleBase(float2 ll, float2 gx, float2 gy)
            {
                if (_UseTex > 0.5)
                {
                    float u = frac(ll.x / TWO_PI);
                    float v = clamp(ll.y / PI + 0.5, 0.001, 0.999);
                    return SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, float2(u, v), gx, gy).rgb * _Tint.rgb;
                }
                return ProcColor(ll);
            }

            // Тень колец на планете: луч к Солнцу пересекает плоскость экватора в пределах колец
            float RingShadowOnPlanet(float3 P)
            {
                if (_RingOn < 0.5) return 1.0;
                float3 C = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float3 Rn = normalize(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
                float Rw = 0.5 * length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
                float3 Ls = normalize(_SunPositionWS - P);
                float denom = dot(Ls, Rn);
                if (abs(denom) < 1e-4) return 1.0;
                float t = dot(C - P, Rn) / denom;
                if (t <= 0.0) return 1.0;
                float3 H = P + Ls * t;
                float rho = length(H - C) / max(Rw, 1e-5);
                // полутень: диск Солнца не точка, поэтому край тени размывается (5 отсчётов вдоль радиуса колец)
                float dr = 0.02;
                float dens = RingDensity(rho - 2.0 * dr) * 0.1 + RingDensity(rho - dr) * 0.2 + RingDensity(rho) * 0.4
                           + RingDensity(rho + dr) * 0.2 + RingDensity(rho + 2.0 * dr) * 0.1;
                return exp(-dens * 2.6 * _RingShadow);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 nOS = normalize(i.dirOS);
                float lon = atan2(nOS.z, nOS.x) + TWO_PI * _LonOffset;
                float lat = asin(clamp(nOS.y, -1.0, 1.0));
                float2 ll0 = float2(lon, lat);

                // производные без шва для выбора mip-уровня
                float u0 = lon / TWO_PI;
                float v0 = lat / PI + 0.5;
                float dx = ddx(u0), dy = ddy(u0);
                dx = abs(dx) > 0.5 ? 0.0 : dx;
                dy = abs(dy) > 0.5 ? 0.0 : dy;
                float2 gx = float2(dx, ddx(v0));
                float2 gy = float2(dy, ddy(v0));

                // двухфазная flow-map: две копии со сдвигом цикла на половину, смешанные треугольным весом
                float cyc = max(_FlowCycle, 1.0);
                float ph0 = frac(_Time.y / cyc);
                float ph1 = frac(_Time.y / cyc + 0.5);
                float w = abs(1.0 - 2.0 * ph0);
                float oval0 = 0.0, oval1 = 0.0;
                float2 llA = Distort(ll0, ph0 - 0.5, nOS, oval0);
                float2 llB = Distort(ll0, ph1 - 0.5, nOS, oval1);
                float3 albedo = lerp(SampleBase(llA, gx, gy), SampleBase(llB, gx, gy), w);
                float oval = lerp(oval0, oval1, w);
                // мелкая облачная фактура, которая дрейфует с поясами; у Венеры ещё V-образный сдвиг (хорошо виден в ультрафиолете)
                if (_CloudDetail > 0.001)
                {
                    float latv = ll0.y;
                    float lonv = ll0.x - Jet(latv) * _DetailSpeed * _Time.y + _Chevron * abs(latv);
                    float3 dd = DirFromLL(float2(lonv, latv));
                    float3 pp = float3(dd.x, dd.y * 2.4, dd.z) * _DetailScale + float3(0, 0, _Time.y * 0.02);
                    float st = GFbm(pp);
                    albedo *= 1.0 + _CloudDetail * (st - 0.5) * 2.0;
                }
                albedo = albedo * (1.0 + 0.30 * saturate(oval) * saturate(_Ovals));   // слегка светлее, но с цветом облаков (без белых «пятен»)

                // главный шторм: цвет ядра, спиральные рукава, светлый воротник
                if (_StormOn > 0.5)
                {
                    float2 c = float2(_StormLon * TWO_PI, _StormLat);
                    float cl = max(cos(c.y), 0.2);
                    float dl = ll0.x - c.x;
                    dl -= TWO_PI * round(dl / TWO_PI);
                    float2 d = float2(dl * cl / _StormSize.x, (ll0.y - c.y) / _StormSize.y);
                    float r = length(d);
                    float th = atan2(d.y, d.x);
                    float core = 1.0 - smoothstep(0.55, 1.0, r);
                    float arms = 0.5 + 0.5 * sin(th * 2.0 + r * 6.0 - _Time.y * 0.5);
                    float3 sc = _StormColor.rgb * (0.75 + 0.5 * arms);
                    float collar = smoothstep(0.95, 1.15, r) * (1.0 - smoothstep(1.2, 1.7, r));
                    albedo = lerp(albedo, sc, core * 0.85);
                    albedo = lerp(albedo, albedo * 1.25 + 0.05, collar * 0.35);
                }

                float3 N = normalize(i.normalWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float3 L = normalize(_SunPositionWS - i.positionWS);
                float ndl = dot(N, L);
                float lit = saturate((ndl + _Terminator) / (1.0 + _Terminator));
                float ndv = saturate(dot(N, V));
                float limb = lerp(1.0, pow(max(ndv, 0.001), 0.55), saturate(_LimbDark));
                float shadow = RingShadowOnPlanet(i.positionWS);

                float3 col = albedo * (lit * shadow * _Exposure + _Ambient) * limb;
                float rim = pow(1.0 - ndv, 3.0);
                col += _HazeColor.rgb * rim * _HazeStrength * (0.15 + 0.85 * lit * shadow);
                col += _EmissionColor.rgb;
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
}