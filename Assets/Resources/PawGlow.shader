Shader "Demo/PawGlow"
{
    Properties { _MainTex ("Pads", 2D) = "black" {} }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            // R = lifted pad, G = safe footprint, B = invalid, A = contact flash.
            Blend One One
            BlendOp Max
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4x4 _PawClip;
            half4 _PawChannel;
            float4 vert(float3 p:POSITION):SV_POSITION {return mul(_PawClip,float4(p,1));}
            half4 frag():SV_Target {return _PawChannel;}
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
                half4 center=tex2D(_MainTex,uv);
                half4 edge=0;
                half halo=0;
                [unroll] for(int j=0;j<4;j++)
                {
                    float2 d=j==0?dx:j==1?dy:j==2?(dx+dy)*.707:(dx-dy)*.707;
                    edge=max(edge,abs(tex2D(_MainTex,uv+d)-tex2D(_MainTex,uv-d)));
                    halo=max(halo,abs(tex2D(_MainTex,uv+d*3).r-tex2D(_MainTex,uv-d*3).r));
                }
                half pink=saturate(edge.r+.28*halo+.36*center.r);
                half mint=saturate(.72*center.g+.84*edge.g);
                half red=saturate(.8*center.b+edge.b);
                half flash=max(center.a,edge.a);
                half3 color=lerp(half3(.018,1,.57),half3(1,.025,.035),red>0);
                color=lerp(color,half3(1,1,1),flash>0);
                color=lerp(color,half3(1,.085,.4),pink>0);
                return half4(color,max(pink,max(flash,max(mint,red))));
            }
            ENDHLSL
        }
    }
}
