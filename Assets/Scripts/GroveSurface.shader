Shader "TimberGrove/Daylight"
{
    Properties
    {
        _Wind("Wind", Range(0,1)) = 0
        _Water("Stream", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float _Wind;
        float _Water;
        CBUFFER_END
        struct Vertex { float3 position : POSITION; float3 normal : NORMAL; half4 color : COLOR; };
        float3 ToWorld(Vertex v)
        {
            float3 p = TransformObjectToWorld(v.position);
            float phase = p.x * 1.7 + p.z * .65 + _Time.y * 1.9;
            p.xz += float2(.038, .019) * (sin(phase) + .47*sin(phase*2.3)) * _Wind * v.color.a;
            return p;
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Data
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 color : COLOR;
                half3 normal : TEXCOORD1;
                float3 local : TEXCOORD2;
            };
            Data Vert(Vertex v)
            {
                Data o;
                o.world = ToWorld(v);
                o.local = v.position;
                o.position = TransformWorldToHClip(o.world);
                o.color = v.color.rgb;
                o.normal = TransformObjectToWorldNormal(v.normal);
                return o;
            }
            float hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float noise(float2 p)
            {
                float2 a = floor(p), b = frac(p);
                b = b*b*(3.0-2.0*b);
                return lerp(lerp(hash(a),hash(a+float2(1,0)),b.x),
                            lerp(hash(a+float2(0,1)),hash(a+1),b.x),b.y);
            }
            half4 Frag(Data i) : SV_Target
            {
                Light light = GetMainLight(TransformWorldToShadowCoord(i.world));
                float3 n = normalize(i.normal);
                if (dot(n,GetWorldSpaceViewDir(i.world)) < 0) n = -n;
                float lit = saturate(dot(n,light.direction)*.77+.23);
                float2 uv = i.local.xz + i.local.y * float2(.57, .29);
                float grain = .66 + .34*noise(uv*4.5) + .36*noise(uv*48);
                half3 base = i.color * i.color * grain;
                half3 sky = half3(.28,.36,.46) * (.75 + .25*n.y);
                half3 sun = light.color * (lit * light.shadowAttenuation);
                if (_Water > .5)
                {
                    float2 flow = uv * float2(3,19) + float2(0,_Time.y*3);
                    float wave = noise(flow + noise(uv*4 - _Time.y)*2);
                    base = lerp(i.color*i.color, half3(.81,.96,1), smoothstep(.69,.98,wave)*.73);
                }
                return half4(base*(sky+sun),1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 ShadowVert(Vertex v) : SV_POSITION
            {
                float3 n = TransformObjectToWorldNormal(v.normal);
                if (dot(n,_LightDirection) < 0) n = -n;
                float3 p = ApplyShadowBias(ToWorld(v), n, _LightDirection);
                return TransformWorldToHClip(p);
            }
            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
