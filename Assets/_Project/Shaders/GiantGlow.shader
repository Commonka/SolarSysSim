Shader "SolarSys/GiantGlow"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float4> _Pos;
            StructuredBuffer<float4> _Col;
            float4 _Origin;

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 glow : TEXCOORD1; };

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
                float T = _Col[iid].w * 1000.0;
                float k = smoothstep(1200.0, 2500.0, T);             // ореол только у по-настоящему горячих
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float3 back = UNITY_MATRIX_V[2].xyz;
                float3 ctr = _Origin.xyz + p.xyz + back * p.w * 1.2;
                float2 c = float2((vid == 1 || vid == 4 || vid == 5) ? 1.0 : -1.0,
                                  (vid == 2 || vid == 3 || vid == 5) ? 1.0 : -1.0);
                float3 wp = ctr + (right * c.x + up * c.y) * (p.w * 3.5 * k);   // k = 0: вырожденный квад
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = c;
                o.glow = HeatRamp(T) * k;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float a = saturate(1.0 - length(i.uv));
                a *= a;
                return float4(i.glow * a * 0.5, 1.0);
            }
            ENDHLSL
        }
    }
}