Shader "CageFight/Cage Envoy Soul Fusion"
{
    Properties
    {
        [PerRendererData] _MainTex ("Soul sprite", 2D) = "white" {}
        [PerRendererData] _SoulBounds ("Sprite UV bounds", Vector) = (0,0,1,1)
        [PerRendererData] _SoulState ("Layer, opacity, attack", Vector) = (0,1,0,0)
        [PerRendererData] _WaveWarp ("Wave distortion", Float) = 0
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
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float4 _SoulBounds, _SoulState;
            float _WaveWarp;
            float4 _MainTex_TexelSize;

            v2f Vertex(appdata_t input)
            {
                float phase = _Time.y * 6.0 + _SoulState.x * 2.18;
                float height = saturate(input.vertex.y * .48);
                input.vertex.x += sin(phase + input.vertex.y * 5.0) * .16 * height * height;
                input.vertex.y += cos(phase + input.vertex.x * 3.0) * .068 * height;
                input.vertex.y += _WaveWarp * sin(_Time.y * 17.0 + input.vertex.x * 4.5) * (.07 + height * .22);
                return SpriteVert(input);
            }

            half4 Fragment(v2f i) : SV_Target
            {
                float2 span = max(_SoulBounds.zw - _SoulBounds.xy, .0001);
                float2 q = (i.texcoord - _SoulBounds.xy) / span;
                float phase = _Time.y * 5.0 + _SoulState.x * 1.9;
                float wavering = sin(q.y * 17.0 + phase) * sin(q.x * 8.0 - phase * .6);
                float2 shifted = i.texcoord + span * float2(wavering * .017, sin(q.x * 13.0 + phase) * .011);
                float ripple = sin(q.x * 28.0 + q.y * 17.0 + _Time.y * 16.0);
                float2 inset = saturate(q * (1.0 - q) * 12.0);
                shifted += span * _WaveWarp * float2(.025 * ripple, .053 * sin(q.x * 18.0 + _Time.y * 12.0)) * inset;
                float2 minimum = _SoulBounds.xy + _MainTex_TexelSize.xy * .5;
                float2 maximum = _SoulBounds.zw - _MainTex_TexelSize.xy * .5;
                half4 source = SampleSpriteTexture(clamp(shifted, minimum, maximum));
                half4 blur = SampleSpriteTexture(clamp(shifted + span * float2(.009, .005), minimum, maximum));
                half fog = (.94 + .06 * sin(q.x * 12.0 + q.y * 21.0 + phase));
                half a = (source.a * .79 + blur.a * .21) * _SoulState.y * i.color.a * fog;
                half value = dot(source.rgb, half3(.24, .55, .21));
                half3 ink = lerp(half3(.14, .20, .41), half3(.66, .89, 1.0), saturate(value * 1.32));
                ink = lerp(ink, source.rgb, .21);
                half edge = max(0., blur.a - source.a);
                ink += half3(.25, .50, .83) * (edge * .95 + _SoulState.z * .26);
                ink += _WaveWarp * half3(.10, .32, .56) * saturate(ripple) * value;
                return half4(ink * a * i.color.rgb, a);
            }
            ENDCG
        }
    }
}
