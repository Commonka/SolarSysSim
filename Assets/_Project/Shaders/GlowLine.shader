Shader "SolarSys/GlowLine"
{
    // Аддитивная линия с цветом вершин и множителем яркости (метеоры): годится для LineRenderer.
    Properties { _Intensity ("Intensity", Float) = 3 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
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
                o.pos = TransformObjectToHClip(v.positionOS);
                o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(i.color.rgb * _Intensity, i.color.a); }
            ENDHLSL
        }
    }
}