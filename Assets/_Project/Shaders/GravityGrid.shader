Shader "SolarSys/GravityGrid"
{
    Properties { _Intensity ("Intensity", Float) = 1.2 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Grid"
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _Intensity;

            struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; float4 color : COLOR; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.pos = TransformWorldToHClip(v.positionOS);   // вершины уже заданы относительно камеры (она в нуле)
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(i.color.rgb * _Intensity, i.color.a);
            }
            ENDHLSL
        }
    }
}