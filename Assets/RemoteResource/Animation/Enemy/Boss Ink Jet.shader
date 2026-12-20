Shader "CageFight/Boss Ink Jet"
{
    Properties
    {
        [PerRendererData] _MainTex ("Ink", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Style ("Beam, crescent, eruption", Float) = 0
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment Jet
            #pragma target 3.0
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float _Style;
            half4 Jet(v2f i) : SV_Target
            {
                float2 uv = i.texcoord;
                float t = _Time.y;
                float u = uv.x;
                float v = uv.y;
                float wave = sin(22.0*u - 15.0*t);
                float rip = sin(51.0*u - 24.0*t + 1.3*wave);
                float2 scroll = uv;
                float alpha = 0., light = 0.;
                half3 ink = half3(.029,.24,.21);
                if (_Style < .5)
                {
                    float warp = .051*wave + .024*rip;
                    float along = smoothstep(0.,.021,u)*(1.-smoothstep(.82,1.,u));
                    scroll.y = (v-.5)*1.23 + .5 + warp;
                    scroll.x += .015*wave*along;
                    float f = v-.5 + warp*.62;
                    float pool = 1. - smoothstep(.06,.44,abs(f));
                    float bar = 1. - smoothstep(.007,.071,abs(f));
                    float twist = 1. - smoothstep(.002,.028,abs(f-.185*sin(14.*u-t*18.)));
                    float garnet = 1. - smoothstep(.003,.015,abs(f+.235*wave-.019*rip));
                    float stream = smoothstep(.18,.91,rip);
                    ink = lerp(half3(.016,.007,.03),half3(.013,.52,.31),pool);
                    ink = lerp(ink,half3(.57,1.,.79),saturate(bar+twist));
                    ink = lerp(ink,half3(.97,.76,.29),garnet);
                    light = (bar*.26 + twist*.37 + garnet*.3)*along;
                    alpha = saturate(pool*.53 + twist*.8 + garnet*.55 + bar*.67 + stream*pool*.24)*along;
                }
                else if (_Style < 1.5)
                {
                    scroll.x += .016*sin(18.*v + t*15.);
                    scroll.y += .012*wave;
                }
                else
                {
                    scroll.x += (.018*sin(12.*v-12.*t) + .012*sin(22.*v-15.*t+wave))*v;
                    scroll.y += (wave*.02+.013*rip)*v;
                    float width = .47 - .21*v;
                    float curl = sin(39.*u-t*6.62+v*7.+.86*sin(v*12.-t*9.3));
                    float veil = (1.-smoothstep(.08,width,abs(u-.5))) * (1.-smoothstep(.48,.96,v)) * smoothstep(.02,.27,v);
                    alpha = smoothstep(.39,.95,curl) * veil * .48;
                    ink = half3(.21,.95,.76);
                    light = .13 * alpha;
                }
                half4 art = SampleSpriteTexture(saturate(scroll));
                float edge = smoothstep(.0,.042,min(min(u,1.-u),min(v,1.-v)));
                float k = art.a * edge;
                float a = k + alpha*(1.-k);
                half3 rgb = art.rgb*k + ink*alpha*(1.-k) + light*ink;
                float veins = smoothstep(.21,.94,art.g) * k * (.54 + .46*rip);
                rgb += half3(.06,.28,.19) * veins;
                return half4(rgb*i.color.rgb*i.color.a,a*i.color.a);
            }
            ENDCG
        }
    }
}