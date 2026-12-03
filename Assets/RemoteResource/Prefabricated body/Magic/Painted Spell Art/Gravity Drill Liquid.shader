Shader "CageFight/Gravity Drill Liquid"
{
    Properties
    {
        [PerRendererData] _MainTex ("Vortex artwork", 2D) = "white" {}
        [PerRendererData] _PullProgress ("Pull progress", Range(0, 1)) = 0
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
            #pragma vertex SpriteVert
            #pragma fragment LiquidFrag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float _PullProgress;

            fixed4 LiquidFrag(v2f input) : SV_Target
            {
                const float2 paintedAxes = float2(.46, .30);
                float2 ground = (input.texcoord - .5) / paintedAxes;
                float radius = length(ground);
                float angle = atan2(ground.y, ground.x + .00001);
                float time = _PullProgress;
                float force = smoothstep(0, .18, time) * (1.0 - smoothstep(.68, 1, time));
                float interior = 1.0 - smoothstep(.28, 1.2, radius);

                // Inverse-map the wet strokes. The core turns faster and draws the inner edge in.
                float wave = sin(angle * 3.0 + radius * 15.0 - time * 22.0);
                float eddy = sin(angle * 5.0 - radius * 9.0 + time * 13.0);
                float twist = time * (1.1 + 1.3 * time) * (.46 + interior * 1.25);
                float sampleAngle = angle + twist + force * (.18 * wave + .09 * eddy);
                float intake = smoothstep(.04, .34, radius) * (1.0 - smoothstep(.82, 1.28, radius));
                float stretched = radius + .48 * time * intake + force * (.115 * wave + .057 * eddy) * intake;
                float sine, cosine;
                sincos(sampleAngle, sine, cosine);
                float2 uv = .5 + float2(cosine, sine) * stretched * paintedAxes;
                fixed4 color = SampleSpriteTexture(saturate(uv));

                float2 margin = min(uv, 1.0 - uv);
                color.a *= smoothstep(0, .055, min(margin.x, margin.y));
                float sheen = smoothstep(.24, .96, wave) * force;
                color.rgb = lerp(color.rgb * float3(.78, .63, 1.0), float3(.92, .66, 1.0), sheen * .40);
                color *= input.color;
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
