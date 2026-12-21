Shader "CursorClash/Ink"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct OutData { float4 position : SV_POSITION; half4 color : COLOR; };
            OutData Vert(float3 position : POSITION, half4 color : COLOR)
            {
                OutData data;
                data.position = TransformObjectToHClip(position);
                data.color = color;
                return data;
            }
            half4 Frag(OutData data) : SV_Target { return data.color; }
            ENDHLSL
        }
    }
}
