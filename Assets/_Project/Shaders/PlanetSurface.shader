Shader "SolarSys/PlanetSurface"
{
    Properties
    {
        _MainTex ("Albedo (equirectangular, sRGB)", 2D) = "gray" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _LonOffset ("Longitude Offset", Range(-0.5, 0.5)) = 0
        _Ambient ("Ambient", Range(0, 0.1)) = 0.015
        _Terminator ("Terminator softness", Range(0.0, 0.6)) = 0.1
        _Exposure ("Exposure", Range(0.2, 3)) = 1.2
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

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint;
                float4 _EmissionColor;
                float _LonOffset, _Ambient, _Terminator, _Exposure;
            CBUFFER_END

            float3 _SunPositionWS;   // глобальный, выставляет SimulationManager

            struct Attributes { float4 positionOS : POSITION; };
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
                o.normalWS = TransformObjectToWorldNormal(normalize(i.positionOS.xyz));
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 nOS = normalize(i.dirOS);
                float u = atan2(nOS.z, nOS.x) * (0.5 / PI) + _LonOffset;
                float v = asin(clamp(nOS.y, -1.0, 1.0)) / PI + 0.5;
                float u1 = frac(u);
                float dx = ddx(u), dy = ddy(u);
                dx = (abs(dx) > 0.5) ? 0.0 : dx;     // гасим скачок производной на шве
                dy = (abs(dy) > 0.5) ? 0.0 : dy;
                float2 gx = float2(dx, ddx(v));
                float2 gy = float2(dy, ddy(v));

                float3 albedo = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, float2(u1, v), gx, gy).rgb * _Tint.rgb;

                float3 N = normalize(i.normalWS);
                float3 L = normalize(_SunPositionWS - i.positionWS);
                float ndl = dot(N, L);
                float lit = saturate((ndl + _Terminator) / (1.0 + _Terminator));

                float3 col = albedo * (lit * _Exposure + _Ambient) + _EmissionColor.rgb;   // свечение раскалённых тел
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
}