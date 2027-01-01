Shader "BlastRun/Poster"
{
    Properties { [HideInInspector] _Front ("Heat front", Float) = -1.86 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float _Front;
            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
            };
            Varyings Vert(float3 position : POSITION, float3 normal : NORMAL, half4 tint : COLOR)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(position);
                if (tint.a < .5)
                {
                    float u = world.x * 7 + _Time.y * 6;
                    world.y += .055 * sin(u + world.z * 4);
                    world.z += .045 * cos(u - world.y * 5);
                }
                o.position = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.color = tint;
                o.world = world;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normal);
                half3 rgb = i.color.rgb;
                if (i.color.a < .5)
                {
                    // Backlit boiling clouds. The underside catches the fireball.
                    half light = saturate(.42 - n.y * .64 + n.z * .17);
                    rgb = lerp(rgb * half3(.82,.46,.59), rgb, smoothstep(.08,.53,light));
                    rgb = lerp(rgb, half3(1,.92,.43), .55 * smoothstep(.64,.9,light));
                }
                else
                {
                    rgb *= .82 + .18 * n.y + .085 * n.z;
                    float2 p = i.world.xz * float2(2.65,1.37);
                    float shade = 1 - smoothstep(.55,1.22,length(p));
                    rgb *= 1 - .48 * shade;
                    float heat = (1 - smoothstep(.01,.85,abs(i.world.z - _Front))) * saturate(n.y);
                    rgb = lerp(rgb, half3(1,.55,.12), .68 * heat * heat);
                    rgb = lerp(rgb, half3(1,.61,.42), .6 * smoothstep(6,19,length(i.world.xz)));
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(rgb);
                #endif
                return half4(rgb,1);
            }
            ENDHLSL
        }
    }
}
