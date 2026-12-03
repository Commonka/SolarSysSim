Shader "SolarSys/ImpactShell"
{
    Properties
    {
        _Dir ("Impact Dir (object space)", Vector) = (0,1,0,0)
        _Crater ("Crater angular radius", Float) = 0.02
        _Fire ("Fireball angular radius", Float) = 0.1
        _Age ("Age (s)", Float) = 0
        _SimDays ("Sim days", Float) = 0
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha   // premultiplied: rgb = свечение, a = затемнение
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Dir;
                float _Crater, _Fire, _Age, _SimDays, _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionHCS : SV_POSITION; float3 dirOS : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dirOS = i.positionOS.xyz;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 p = normalize(i.dirOS);
                float3 D = normalize(_Dir.xyz);
                float ang = acos(clamp(dot(p, D), -1.0, 1.0));

                float3 up = abs(D.y) < 0.99 ? float3(0,1,0) : float3(1,0,0);
                float3 t1 = normalize(cross(D, up));
                float3 t2 = cross(D, t1);
                float phi = atan2(dot(p, t2), dot(p, t1));
                float ray = saturate(0.5 + 0.35*sin(phi*7.0 + _Seed) + 0.25*sin(phi*17.0 - _Seed*2.3) + 0.15*sin(phi*41.0 + _Seed*3.1));

                // Шрам: яма + лучистое одеяло выбросов (остаётся навсегда)
                float appear = smoothstep(0.2, 1.5, _Age);
                float reach = _Crater * (2.2 + 3.0 * ray);
                float blanket = smoothstep(reach, _Crater * 0.9, ang);
                float pit = smoothstep(_Crater, _Crater * 0.75, ang);
                float alpha = saturate(max(blanket * 0.45, pit * 0.8)) * appear;

                // Расплав остывает за ~5 симулированных суток
                float cool = exp(-_SimDays / 5.0);
                float melt = smoothstep(_Crater * 1.8, _Crater * 0.2, ang) * (0.55 + 0.45 * ray) * cool;
                float3 col = float3(1.0, 0.32, 0.05) * melt * 3.0;

                // Вспышка
                float q = ang / max(_Fire, 1e-4);
                float flash = exp(-q * q) * exp(-_Age * 0.9);
                col += float3(1.0, 0.9, 0.7) * flash * 8.0;

                // Ударная волна
                float front = _Fire + 0.14 * _Age;
                float width = 0.015 + 0.02 * _Age;
                float q2 = (ang - front) / width;
                float ring = exp(-q2 * q2) * saturate(1.0 - _Age / 9.0);
                col += float3(1.0, 0.8, 0.6) * ring * 1.5;

                return float4(col, alpha);
            }
            ENDHLSL
        }
    }
}