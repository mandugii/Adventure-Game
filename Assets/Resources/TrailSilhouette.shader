Shader "PawTrail/TrailSilhouette"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _AlongCat;
                float _Reveal, _Opacity, _OutlinePixels;
            CBUFFER_END
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float lengthwise : TEXCOORD1;
            };
            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                float3 world=TransformObjectToWorld(positionOS);
                o.positionCS=TransformWorldToHClip(world);
                o.normalWS=TransformObjectToWorldNormal(normalOS);
                o.lengthwise=dot(float4(world,1),_AlongCat);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n=normalize(i.normalWS);
                float face=saturate(dot(n,GetWorldToViewMatrix()[2].xyz));
                // On a rounded surface the squared cosine grows approximately
                // linearly with distance from the contour, in screen pixels.
                float c=face*face;
                float dist=c/max(length(float2(ddx(c),ddy(c))),.0001);
                float rim=1-smoothstep(_OutlinePixels-.5,_OutlinePixels+.5,dist);
                float head=smoothstep(.19,.34,i.lengthwise);
                float opacity=lerp(1,_Opacity,_Reveal*(1-head));
                half3 coat=half3(.006,.009,.016)+.018*saturate(n.y);
                half3 edge=half3(.84,1,.94);
                return half4(lerp(coat,edge,rim*_Reveal),lerp(opacity,1,rim));
            }
            ENDHLSL
        }
    }
}
