Shader "CageFight/Broom Tailwind Flow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Field artwork", 2D) = "white" {}
        _FlowRate ("Arrows per second", Range(0, 4)) = 1.6
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable external alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 2.0
            #pragma vertex WindVert
            #pragma fragment WindFrag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float _FlowRate;
            struct WindVaryings
            {
                float4 position : SV_POSITION;
                fixed4 tint : COLOR;
                float3 uvAndPhase : TEXCOORD0;
            };

            WindVaryings WindVert(appdata_t input)
            {
                v2f sprite = SpriteVert(input);
                WindVaryings output;
                output.position = sprite.vertex;
                output.tint = sprite.color;
                output.uvAndPhase = float3(sprite.texcoord, sprite.texcoord.x * 4.5 - frac(_Time.y * _FlowRate));
                return output;
            }

            fixed4 WindFrag(WindVaryings input) : SV_Target
            {
                float2 uv = input.uvAndPhase.xy;
                // Repeat one painted chevron from the middle of the standalone field sprite.
                half phase = frac(input.uvAndPhase.z);
                float flowX = (230.0 + 167.0 * phase) / 768.0;
                fixed4 flow = SampleSpriteTexture(float2(flowX, uv.y));
                fixed4 frame = SampleSpriteTexture(uv);

                // Keep the outer rails and gilded corners still as wind crosses the interior.
                half2 edge = min(uv, 1.0 - uv);
                half interior = smoothstep(.025, .105, edge.x) * smoothstep(.065, .19, edge.y);
                half taper = smoothstep(0.0, .10, min(phase, 1.0 - phase));
                flow.a = lerp(.09, saturate((flow.a - .10) * 1.45), taper);
                fixed4 color = lerp(frame, flow, interior) * input.tint;
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
