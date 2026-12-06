Shader "CageFight/Cage Envoy Soul Fusion"
{
    Properties
    {
        [PerRendererData] _MainTex ("Soul sprite", 2D) = "white" {}
        [PerRendererData] _SoulBounds ("Sprite UV bounds", Vector) = (0,0,1,1)
        [PerRendererData] _SoulState ("Layer, opacity, attack", Vector) = (0,1,0,0)
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment Fragment
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float4 _SoulBounds, _SoulState;
            float4 _MainTex_TexelSize;

            half4 Fragment(v2f i) : SV_Target
            {
                float2 span = max(_SoulBounds.zw - _SoulBounds.xy, .0001);
                float2 q = saturate((i.texcoord - _SoulBounds.xy) / span);
                float2 texel = _MainTex_TexelSize.xy;
                float2 lo = _SoulBounds.xy + texel * .5;
                float2 hi = _SoulBounds.zw - texel * .5;
                half4 src = SampleSpriteTexture(clamp(i.texcoord, lo, hi));
                float2 stepUV = min(texel * 2.5, span * .02);
                half4 left = SampleSpriteTexture(clamp(i.texcoord - float2(stepUV.x,0), lo, hi));
                half4 right = SampleSpriteTexture(clamp(i.texcoord + float2(stepUV.x,0), lo, hi));
                half4 up = SampleSpriteTexture(clamp(i.texcoord + float2(0,stepUV.y), lo, hi));
                half4 down = SampleSpriteTexture(clamp(i.texcoord - float2(0,stepUV.y), lo, hi));
                half rim = saturate(src.a - min(min(left.a,right.a),min(up.a,down.a)));
                half luma = dot(src.rgb,half3(.29,.52,.19));
                half details = saturate(dot(abs(right.rgb-left.rgb) + abs(up.rgb-down.rgb), half3(.24,.50,.16)));
                half warm = smoothstep(.52,.90,q.x+.08*sin(q.y*5+_Time.y*1.7)) * (.59+.32*_SoulState.z);
                half3 edge = lerp(half3(.35,.80,1), half3(1,.23,.35), warm);
                half3 color = lerp(half3(.045,.17,.46),half3(.64,.89,1),saturate(luma*1.14));
                color += half3(.07,.23,.34)*details + edge * rim;
                half pulse = .95 + .05*sin(_Time.y*4.3+_SoulState.x);
                half alpha = src.a * i.color.a * saturate(_SoulState.y * (.65+.41*luma+.2*details)
                                  * lerp(.54,1,smoothstep(.0,.40,q.y))*pulse + .53*rim);
                return half4(color*i.color.rgb*alpha,alpha);
            }
            ENDCG
        }
    }
}
