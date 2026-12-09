Shader "SolarSys/PlanetRing"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _Brightness ("Brightness", Float) = 1.0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Ring"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Project/Shaders/RingProfile.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Brightness;
            CBUFFER_END

            float3 _SunPositionWS;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionHCS : SV_POSITION; float3 posOS : TEXCOORD0; float3 posWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(i.positionOS.xyz);
                o.posOS = i.positionOS.xyz;
                o.posWS = TransformObjectToWorld(i.positionOS.xyz);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float rho = length(i.posOS.xz) / 0.5;                  // радиус в радиусах планеты
                float dens = RingDensity(rho);
                if (dens < 0.004) discard;

                float3 C = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float3 Rn = normalize(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
                float Rw = 0.5 * length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));

                float3 L = normalize(_SunPositionWS - i.posWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                float cs = dot(Rn, L);
                float cv = dot(Rn, V);
                float sameSide = step(0.0, cs * cv);
                float cosS = abs(cs);
                float tau = dens * 2.2;

                float3 alb = lerp(float3(0.42, 0.37, 0.32), float3(0.82, 0.72, 0.55), smoothstep(1.45, 1.6, rho));
                alb = lerp(alb, float3(0.70, 0.62, 0.50), smoothstep(1.97, 2.06, rho));
                alb *= _Tint.rgb * (0.9 + 0.2 * RingNoise1(rho * 150.0));

                float refl = (1.0 - exp(-tau * 1.4)) * cosS;                       // свет рассеивается назад
                float trans = (1.0 - exp(-tau)) * exp(-tau * 1.6) * 2.2 * cosS;     // пропускание вперёд: плотное кольцо тёмное, разреженное светлее
                float I = lerp(trans, refl, sameSide);

                // тень планеты: луч от точки кольца к Солнцу сквозь сферу планеты
                float3 oc = i.posWS - C;
                float tm = -dot(oc, L);
                float dd = length(oc + L * tm);
                float shadowP = tm > 0.0 ? smoothstep(Rw * 0.985, Rw * 1.015, dd) : 1.0;

                float3 col = alb * (I * shadowP * 1.6 * _Brightness + 0.01);
                float alpha = saturate(1.0 - exp(-tau * 1.7)) * smoothstep(0.0, 0.08, abs(cv));
                return float4(col, alpha);
            }
            ENDHLSL
        }
    }
}