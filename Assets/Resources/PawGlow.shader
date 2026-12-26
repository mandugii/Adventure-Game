Shader "Demo/PawGlow"
{
    Properties { _MainTex ("Silhouette", 2D) = "black" {} }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4x4 _LegClip;
            float4 vert(float3 p:POSITION):SV_POSITION {return mul(_LegClip,float4(p,1));}
            half4 frag():SV_Target {return 1;}
            ENDHLSL
        }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            half4 frag(v2f_img i):SV_Target
            {
                float2 uv=i.uv;
                float2 dx=float2(_MainTex_TexelSize.x,0);
                float2 dy=float2(0,_MainTex_TexelSize.y);
                half center=tex2D(_MainTex,uv).r;
                half edge=0, halo=0;
                [unroll] for(int j=0;j<4;j++)
                {
                    float2 d=j==0?dx:j==1?dy:j==2?(dx+dy)*.707:(dx-dy)*.707;
                    edge=max(edge,abs(tex2D(_MainTex,uv+d).r-tex2D(_MainTex,uv-d).r));
                    halo=max(halo,abs(tex2D(_MainTex,uv+d*3).r-tex2D(_MainTex,uv-d*3).r));
                }
                return half4(lerp(half3(0,.76,1),half3(.78,1,1),edge),
                    saturate(edge+.32*halo+.09*center));
            }
            ENDHLSL
        }
    }
}
