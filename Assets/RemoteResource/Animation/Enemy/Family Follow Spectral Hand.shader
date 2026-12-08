Shader "CageFight/Spirit/SpectralHand"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _HandTex ("Spectral Hand Artwork", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        [PerRendererData] _HandUV ("Sprite UV Bounds", Vector) = (0,0,1,1)
        [PerRendererData] _HandPose ("Phase, Grip, Tension", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" }
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment HandFrag
            #pragma target 2.0
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            sampler2D _HandTex;
            float4 _HandUV;
            float4 _HandPose;

            fixed4 HandFrag(v2f input) : SV_Target
            {
                float2 span = _HandUV.zw - _HandUV.xy;
                float2 uv = (input.texcoord - _HandUV.xy) / max(span, float2(.0001, .0001));
                float grip = _HandPose.y;
                float toes = smoothstep(.52, .93, uv.x);
                float tail = 1.0 - smoothstep(.02, .57, uv.x);
                // Inverse sample: draw the fingertips inward toward the palm, not a squash of the whole sprite.
                uv.y += (uv.y - .50) * (.95 * grip + .14 * _HandPose.z) * toes;
                uv.x += .105 * grip * toes * (.70 + abs(uv.y - .50));
                uv.y += sin(_HandPose.x - 12.0 * uv.x) * (tail * (.056 - .032 * grip) + toes * .014 * (1.0 - grip));
                float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                // Use the explicitly bound hand texture, not SpriteRenderer's per-draw _MainTex.
                fixed4 color = tex2D(_HandTex, _HandUV.xy + saturate(uv) * span) * input.color;
                color.a *= inside;
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
    Fallback "Sprites/Default"
}
