Shader "SolarSys/PlanetSurface"
{
    Properties
    {
        _MainTex ("Albedo (equirectangular, sRGB)", 2D) = "gray" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _LonOffset ("Longitude Offset", Range(-0.5, 0.5)) = 0
        _Ambient ("Ambient", Range(0, 0.1)) = 0.02
        _Terminator ("Terminator softness", Range(0.0, 0.6)) = 0.06
        _Exposure ("Exposure", Range(0.2, 3)) = 1.2
        _Rough ("Roughness (Oren-Nayar sigma)", Range(0, 1.5)) = 0.7
        _BumpStrength ("Relief from albedo", Range(0, 6)) = 1.5
        _DetailStrength ("Detail relief", Range(0, 1)) = 0.35
        _DetailScale ("Detail scale", Float) = 220
        _BumpNear ("Relief fade near (units)", Float) = 20
        _BumpFar ("Relief fade far (units)", Float) = 400
        _HazeColor ("Haze color", Color) = (0.9, 0.55, 0.35, 1)
        _HazeStrength ("Haze strength", Range(0, 1.5)) = 0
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
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint, _HazeColor, _EmissionColor;
                float _LonOffset, _Ambient, _Terminator, _Exposure, _Rough;
                float _BumpStrength, _DetailStrength, _DetailScale, _BumpNear, _BumpFar, _HazeStrength;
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

            float PHash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float PNoise(float3 p)
            {
                float3 i = floor(p); float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = PHash(i);
                float b = PHash(i + float3(1,0,0));
                float c = PHash(i + float3(0,1,0));
                float d = PHash(i + float3(1,1,0));
                float e = PHash(i + float3(0,0,1));
                float g = PHash(i + float3(1,0,1));
                float h = PHash(i + float3(0,1,1));
                float k = PHash(i + float3(1,1,1));
                return lerp(lerp(lerp(a,b,f.x), lerp(c,d,f.x), f.y),
                            lerp(lerp(e,g,f.x), lerp(h,k,f.x), f.y), f.z);
            }

            float Lum(float2 uv, float2 gx, float2 gy)
            {
                float3 c = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, uv, gx, gy).rgb;
                return dot(c, float3(0.299, 0.587, 0.114));
            }

            // Диффузная модель Орена-Наяра (шероховатая поверхность: Луна, Меркурий)
            float OrenNayar(float3 N, float3 L, float3 V, float sigma, float ndlw)
            {
                float s2 = sigma * sigma;
                float A = 1.0 - 0.5 * s2 / (s2 + 0.33);
                float B = 0.45 * s2 / (s2 + 0.09);
                float ndv = saturate(dot(N, V));
                float thetaI = acos(clamp(ndlw, 0.0, 1.0));
                float thetaR = acos(clamp(ndv, 0.0, 1.0));
                float alpha = max(thetaI, thetaR);
                float beta = min(thetaI, thetaR);
                float3 Lp = L - N * dot(L, N);
                float3 Vp = V - N * dot(V, N);
                float cosPhi = max(0.0, dot(Lp, Vp) / max(length(Lp) * length(Vp), 1e-4));
                return ndlw * (A + B * cosPhi * sin(alpha) * tan(min(beta, 1.5)));
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 nOS = normalize(i.dirOS);
                float lon = atan2(nOS.z, nOS.x);
                float lat = asin(clamp(nOS.y, -1.0, 1.0));
                float u = lon * (0.5 / PI) + _LonOffset;
                float v = lat / PI + 0.5;
                float u1 = frac(u);
                float dx = ddx(u), dy = ddy(u);
                dx = abs(dx) > 0.5 ? 0.0 : dx;
                dy = abs(dy) > 0.5 ? 0.0 : dy;
                float2 gx = float2(dx, ddx(v));
                float2 gy = float2(dy, ddy(v));

                float3 albedo = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, float2(u1, v), gx, gy).rgb * _Tint.rgb;

                float3 N = normalize(i.normalWS);
                float dist = length(_WorldSpaceCameraPos - i.positionWS);
                float Rw = 0.5 * length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));

                // рельеф из яркости альбедо (оператор Собеля по соседним текселям)
                if (_BumpStrength > 0.001)
                {
                    uint tw, th;
                    _MainTex.GetDimensions(tw, th);
                    float2 tx = 1.0 / float2(tw, th) * 1.5;
                    float hL = Lum(float2(u1 - tx.x, v), gx, gy);
                    float hR = Lum(float2(u1 + tx.x, v), gx, gy);
                    float hD = Lum(float2(u1, v - tx.y), gx, gy);
                    float hU = Lum(float2(u1, v + tx.y), gx, gy);
                    float3 T = normalize(TransformObjectToWorldDir(float3(-sin(lon), 0.0, cos(lon))));
                    float3 B = normalize(TransformObjectToWorldDir(float3(-sin(lat) * cos(lon), cos(lat), -sin(lat) * sin(lon))));
                    float fade = 1.0 - smoothstep(_BumpNear, _BumpFar, dist);
                    float k = _BumpStrength * fade * 4.0;
                    N = normalize(N - (T * (hR - hL) + B * (hU - hD)) * k);
                }

                // мелкий рельеф из градиента 3D-шума (с band-limiting по размеру пикселя, без мерцания вдали)
                if (_DetailStrength > 0.001)
                {
                    float3 p = nOS * _DetailScale;
                    float fw = length(fwidth(p));
                    float df = 1.0 - smoothstep(0.35, 1.0, fw);
                    if (df > 0.01)
                    {
                        float e = 0.35;
                        float n0 = PNoise(p);
                        float3 g = float3(PNoise(p + float3(e, 0, 0)) - n0, PNoise(p + float3(0, e, 0)) - n0, PNoise(p + float3(0, 0, e)) - n0) / e;
                        float3 gW = mul((float3x3)unity_ObjectToWorld, g) / max(2.0 * Rw, 1e-4);
                        gW -= N * dot(gW, N);
                        N = normalize(N - gW * _DetailStrength * 0.35 * df);
                    }
                }

                float3 L = normalize(_SunPositionWS - i.positionWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float ndl = dot(N, L);
                float ndlw = saturate((ndl + _Terminator) / (1.0 + _Terminator));
                float diff = OrenNayar(N, L, V, _Rough, ndlw);
                float ndv = saturate(dot(N, V));

                float3 col = albedo * (diff * _Exposure + _Ambient) + _EmissionColor.rgb;
                float rim = pow(1.0 - ndv, 3.5);
                col += _HazeColor.rgb * rim * _HazeStrength * (0.08 + saturate(ndl + 0.2));
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
}