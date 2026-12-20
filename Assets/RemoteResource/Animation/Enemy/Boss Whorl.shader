Shader "CageFight/Boss Whorl"
{
    Properties
    {
        [PerRendererData] _MainTex ("Art", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Style ("Portal, echo, shadow or spark", Float) = 0
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment InkWave
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #pragma target 3.0
            #include "UnitySprites.cginc"

            float _Style;

            half4 InkWave(v2f input) : SV_Target
            {
                float time = _Time.y;
                float2 q = 2.0 * input.texcoord - 1.0;
                float radius = length(q);
                float border = 1.0 - smoothstep(.88, .998, radius);
                clip(1.0 - radius);
                float a = atan2(q.y, q.x + .000001);
                float fine = sin(13.0*a - 10.0*time + 17.0*radius);
                float fold = sin(6.0*a + 5.9*time - 7.0*radius + .46*fine);
                float r = radius * (1.0 + fold*.029 + fine*.012);
                float swish = 5.0*a - 17.0*radius + 5.36*time + .42*fold;
                float s = sin(swish);
                half3 color;
                half alpha, glow;
                // 掌心流火与牵引端点。保留镂空，让原有黑手的指节可见。
                if (_Style > 2.5)
                {
                    float v = sin(3.0*a + 7.7*time + 12.0*r + .7*fold);
                    float rune = 1.0 - smoothstep(.009,.054,abs(r-.54-.06*v));
                    float flame = smoothstep(.41,1.0,v) * (1.-smoothstep(.37,.86,r));
                    float lip = smoothstep(.97,1.0,s) * (1.-smoothstep(.65,.91,r));
                    float hot = (1.-smoothstep(0.,.21,r));
                    alpha = saturate(.13*border + rune*.76 + flame*.49 + lip*.59 + hot);
                    float ice = step(3.5,_Style);
                    color = lerp(half3(.022,.32,.26),half3(.24,.34,.93),ice);
                    color = lerp(color, lerp(half3(.49,1.,.8),half3(1.,.84,.4),ice),saturate(flame+rune+lip));
                    color = lerp(color, half3(1.,1.,.9),hot);
                    glow = .20 * (hot + rune + flame);
                }
                // 墨绿外焰只显露在角色外围。内圈留空，不会覆住原画脸部。
                else if (_Style > 1.5)
                {
                    float back = sin(4.*a + 9.*radius - time*3.25 + fold*.75);
                    float drag = sin(17.0*a+time*5.69+9.0*radius + 1.4*fold);
                    float v = (s*.44 + back*.33 + fine*.13 + .10*drag);
                    float soft = r-.08*v-.025*drag;
                    float smoke = smoothstep(.43,.67,soft)*(1.-smoothstep(.70,.93,soft));
                    float ridges = 5.*a - radius * 19. + time*4.7 + fold*.81 + .22*fine;
                    float ribbon = smoothstep(.54,.96,sin(ridges))*smoothstep(.46,.78,r)*(1.-smoothstep(.75,.99,soft));
                    float moon = smoothstep(.46,.84,v+.17*drag+.21*s);
                    float edge = .9*(1.-smoothstep(.002,.021,abs(soft-.724-.07*s)))*smoothstep(.22,.9,back);
                    float fire = smoothstep(.82,.995,drag) * smoothstep(.6,.85,r) * smoothstep(.08,.91,back);
                    float sparks = smoothstep(.982,.999,sin(26.*a + 13.*time))*smoothstep(.54,.89,v);
                    alpha = saturate(smoke*(.87+.14*v)+edge*.57+sparks*.72+ribbon*.72+fire*.39);
                    color = lerp(half3(.009,.005,.026),half3(.008,.21,.16),saturate(.32+.62*v));
                    color = lerp(color,half3(.054,.56,.39),saturate(.56*ribbon+moon*.64+fire*.56+edge));
                    color = lerp(color,half3(.26,.91,.68),saturate(edge*.73+sparks+.55*moon*fire));
                    glow = (edge+sparks+.21*ribbon)*.21;
                }
                else
                {
                    float isWave = step(.5,_Style);
                    float angle = time * lerp(.97,-.7,isWave) + (.17*s+.125*fold) * (1.3-r) + .28*r;
                    float2 rot;
                    sincos(angle,rot.x,rot.y);
                    float2 uv = float2(dot(q,float2(rot.y,-rot.x)),dot(q,rot.xy));
                    uv *= .542 + .011*fold + .008*fine;
                    half4 ink = SampleSpriteTexture(saturate(uv + .5));
                    half brightness = dot(ink.rgb,half3(.29,.61,.10));
                    float rim = 1.0 - smoothstep(.007,.029,abs(r-.86-.018*fold));
                    float rim2 = 1.0 - smoothstep(.004,.019,abs(r-.685+.015*fine));
                    float spray = smoothstep(.89,.996,sin(a*41.0 + r*11.0 - time*4.7)) * smoothstep(.24,.93,s);
                    if (isWave > .5)
                    {
                        // 沿半径分离两条声峰，并让薄金属蓝、青紫和钟铜金沿波前迁移。
                        float resonance = .5+.5*sin(4.0*a + time*2.31 + r*4.1 + .56*s);
                        float halo = (1.-smoothstep(.0,.23,abs(r-.78))) * (.75+.25*fold);
                        float trail = smoothstep(.34,.85,r)*(1.-smoothstep(.66,.937,r));
                        float dash = smoothstep(.3,.962,sin(8.*a - r*29. + time*6.9 + s));
                        float glyph = ink.a * smoothstep(.24,.53,r);
                        float shard = spray * smoothstep(.48,.86,r);
                        float sparkle = rim*.94 + rim2*(.39+.47*dash) + shard*.75;
                        color = lerp(half3(.33,.24,.77),half3(.21,.87,1.),smoothstep(.0,.59,resonance));
                        color = lerp(color,half3(1.,.69,.25),smoothstep(.58,.98,resonance));
                        color = lerp(color,ink.rgb,.39*glyph);
                        color = lerp(color,half3(1.,.98,.76),saturate(.72*sparkle + .34*brightness*glyph));
                        alpha = saturate(.36*halo + .22*trail*dash + .75*glyph + .74*sparkle) * .84;
                        glow = .49*sparkle + .26*glyph + .13*halo;
                    }
                    else
                    {
                        // 法阵边缘亮、中心深。负相位的绞纹向下收束。
                        float pool = 1.-smoothstep(.01,.83,r);
                        float spiral = smoothstep(.36,.97,sin(3.*a+18.*radius+time*6.4+.47*fold));
                        float band = 1.-smoothstep(.02,.12,abs(r-.69));
                        float arc = rim*.57 + rim2*.45 + spray*band;
                        half3 pigment = lerp(half3(.015,.008,.049),half3(.033,.40,.29),spiral*.82+.17*fold);
                        color = lerp(pigment,ink.rgb,ink.a*.88);
                        color = lerp(color,half3(.35,1.,.72),saturate(.16*brightness*ink.a+arc));
                        alpha = saturate(pool*.74 + spiral*(.27 + .3*band) + ink.a*.92 + arc);
                        glow = .24*arc + .13*ink.a;
                    }
                }
                half fade = input.color.a * border;
                return half4(color * input.color.rgb * (alpha + glow) * fade, alpha * fade);
            }
            ENDCG
        }
    }
}