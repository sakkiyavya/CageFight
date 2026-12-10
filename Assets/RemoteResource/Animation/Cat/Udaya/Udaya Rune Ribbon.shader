Shader "CageFight/Udaya Rune Ribbon"
{
    Properties { _MainTex ("Rune flow", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            sampler2D _MainTex;
            v2f vert(appdata v) {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o;
            }
            fixed4 frag(v2f i) : SV_Target {
                float u=i.uv.x, t=_Time.y;
                float wave=0.045*sin(u*15.0+t*5.0)+0.025*sin(u*29.0-t*6.0);
                fixed4 ink=tex2D(_MainTex,float2(u*2.7+t*1.78, saturate(i.uv.y+wave)));
                float tails=smoothstep(0.0,0.085,u)*smoothstep(0.0,0.11,1.0-u);
                return fixed4(i.color.rgb*ink.rgb, i.color.a*ink.a*tails);
            }
            ENDCG
        }
    }
}
