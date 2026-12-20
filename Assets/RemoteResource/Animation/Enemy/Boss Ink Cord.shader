Shader "CageFight/Boss Ink Cord"
{
    Properties { _Tail ("Trail", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            struct Vertex { float4 p : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Out { float4 p : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            float _Tail;
            Out Vert(Vertex v)
            {
                Out o;
                o.p = UnityObjectToClipPos(v.p);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 Frag(Out i) : SV_Target
            {
                float u = i.uv.x;
                float y = i.uv.y * 2.0 - 1.0;
                float t = _Time.y;
                float frequency = lerp(23.,10.,_Tail);
                float twist = sin(frequency*u-7.8*t);
                float p = y + (.32*twist + .14*sin(32.*u+10.1*t))*(1.-_Tail*.69);
                float curl = .45*sin(26.*u+9.*t);
                float sparkle = smoothstep(.78,.997,sin(14.*u-6.8*t));
                float core = 1. - smoothstep(.02,.21+_Tail*.12,abs(p));
                float shadow = 1. - smoothstep(.28,.51,abs(p));
                float arc = 1. - smoothstep(.025,.124,abs(y-curl));
                float glow = 1. - smoothstep(.02,.95,abs(y));
                float tail = lerp(.95,1.-smoothstep(.0,.997,u),_Tail)*i.color.a;
                float alpha = saturate(.25*glow+.77*shadow+.56*arc);
                half3 pigment = lerp(half3(.009,.028,.051),half3(.015,.23,.14),shadow*.59);
                pigment = lerp(pigment,half3(.05,.7,.4),saturate(.78*core + .52*arc));
                pigment = lerp(pigment,half3(.56,.98,.77),saturate(core*sparkle+.31*arc*core));
                return half4((alpha + core*.22 + glow*.11) * pigment * tail, alpha*tail);
            }
            ENDCG
        }
    }
}