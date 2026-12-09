Shader "SolarSys/GiantParticle"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float4> _Pos;   // xyz = позиция относительно центра масс (ед.), w = радиус
            StructuredBuffer<float4> _Col;   // rgb = альбедо, w = нагрев (км/с)²
            float4 _Origin;                  // центр масс относительно камеры (ед.)
            float3 _SunPositionWS;

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 col : TEXCOORD1; float3 ctr : TEXCOORD2; };

            float3 HeatRamp(float T)
            {
                float t = saturate((T - 600.0) / 5400.0);
                float3 c = lerp(float3(0.5, 0.04, 0.0), float3(1.0, 0.4, 0.06), saturate(t * 3.0));
                c = lerp(c, float3(1.0, 0.85, 0.5), saturate(t * 3.0 - 1.0));
                c = lerp(c, float3(0.85, 0.92, 1.0), saturate(t * 3.0 - 2.0));
                return c * (0.3 + 6.0 * t);
            }

            Varyings vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                Varyings o;
                float4 p = _Pos[iid];
                float3 ctr = _Origin.xyz + p.xyz;
                float2 c = float2((vid == 1 || vid == 4 || vid == 5) ? 1.0 : -1.0,
                                  (vid == 2 || vid == 3 || vid == 5) ? 1.0 : -1.0);
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float3 wp = ctr + (right * c.x + up * c.y) * max(p.w, 0.0);
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = c;
                o.col = _Col[iid];
                o.ctr = ctr;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float r2 = dot(i.uv, i.uv);
                if (r2 > 1.0) discard;
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float3 back = UNITY_MATRIX_V[2].xyz;
                float3 n = right * i.uv.x + up * i.uv.y + back * sqrt(1.0 - r2);
                float3 L = normalize(_SunPositionWS - i.ctr);
                float ndl = saturate(dot(n, L));

                float T = i.col.w * 1000.0;
                float hot = smoothstep(600.0, 1500.0, T);
                float3 lit = i.col.rgb * (0.03 + 1.2 * ndl);
                return float4(lerp(lit, HeatRamp(T), hot), 1.0);   // раскалённое светится само
            }
            ENDHLSL
        }
    }
}