Shader "SolarSys/EclipseOverlay"
{
    // Полупрозрачная оболочка поверх планеты: затмевает её тенью других тел (с полутенью по размеру Солнца).
    // У тел с атмосферой (Земля) тень красноватая: так выглядит лунное затмение.
    Properties { _Strength ("Strength", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Eclipse"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define ECL_MAX 12
            float4 _EclSph[ECL_MAX];   // xyz: центр относительно камеры, w: радиус (ед. сцены)
            float _EclAtm[ECL_MAX];    // 1 = у тела есть атмосфера
            float _EclCount;
            float _EclSunR;
            float3 _SunPositionWS;
            float _Strength;

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 pos : SV_POSITION; float3 posWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS);
                o.pos = TransformWorldToHClip(o.posWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 P = i.posWS;
                float3 toSun = _SunPositionWS - P;
                float D = max(length(toSun), 1e-3);
                float3 d = toSun / D;

                float lit = 1.0, red = 0.0;
                int n = (int)_EclCount;
                [loop] for (int k = 0; k < n; k++)
                {
                    float3 c = _EclSph[k].xyz;
                    float R = _EclSph[k].w;
                    float3 pc = c - P;
                    if (dot(pc, pc) < R * R * 1.04) continue;           // сама эта планета
                    float s = dot(pc, d);
                    if (s <= 0.0 || s >= D) continue;
                    float h = length(pc - s * d);
                    float w = s * (_EclSunR / D);                          // радиус диска Солнца на расстоянии тела
                    float cov = saturate((R + w - h) / (2.0 * w + 1e-6)) * min(1.0, (R * R) / (w * w + 1e-9));
                    lit *= (1.0 - cov);
                    red += cov * _EclAtm[k];
                }

                float shade = (1.0 - lit) * _Strength;
                if (shade < 0.002) return half4(0, 0, 0, 0);

                // красноватый свет, преломлённый атмосферой, только на освещённой Солнцем стороне
                float3 C = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float3 N = normalize(P - C);
                float ndl = saturate(dot(N, d) * 1.2);
                float3 glow = float3(0.60, 0.15, 0.04) * saturate(red) * ndl * 0.16 * _Strength * shade;
                float a = shade * 0.97;
                return half4(glow, a);
            }
            ENDHLSL
        }
    }
}