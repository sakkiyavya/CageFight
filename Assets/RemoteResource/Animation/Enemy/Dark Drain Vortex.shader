Shader "CageFight/Dark Drain Vortex"
{
    Properties { [PerRendererData] _VortexProgress ("Age, contraction, absorption", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _VortexProgress;
            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position.xyz);
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float age = _VortexProgress.x;
                float turn = atan2(input.uv.y, input.uv.x + 0.00001);
                float radius = length(input.uv);
                float ripple = sin(8.0 * turn - radius * 12.0 + age * 6.0);
                float liquidRadius = radius + ripple * .046 * smoothstep(.05, .28, radius);
                float rim = 1.0 - smoothstep(.015, .058, abs(liquidRadius - .88));
                float innerRim = 1.0 - smoothstep(.008, .03, abs(liquidRadius - .71));
                float runeArc = smoothstep(.35, .88, sin(turn * 20.0 + age * 2.0));
                float runeBand = smoothstep(.76, .79, liquidRadius) * (1.0 - smoothstep(.81, .83, liquidRadius));
                float spiral = sin(turn * 4.0 + age * 7.2 + 15.0 * liquidRadius + ripple * .42);
                float streams = smoothstep(.18, .94, spiral) * (1.0 - smoothstep(.64, .88, radius));
                float fineStreams = smoothstep(.86, .98, sin(turn * 9.0 + 23.0 * liquidRadius + age * 8.0));
                float pool = 1.0 - smoothstep(.2, .93, liquidRadius);
                float core = 1.0 - smoothstep(.05, .4, radius);
                float gather = smoothstep(.76, 1.0, _VortexProgress.y);
                float boundary = smoothstep(.95, .975, radius) * (1.0 - smoothstep(.98, 1.0, radius));
                float light = rim * .76 + innerRim * .34 + runeBand * runeArc * .77 + streams * .94 + fineStreams * pool * .3;
                light += core * gather * (.9 + _VortexProgress.z * .32);
                float alpha = saturate(pool * .70 + light * .83) * (1.0 - smoothstep(.9, .99, radius));
                half3 color = lerp(half3(.045, .012, .12), half3(.58, .16, .96), saturate(light));
                color = lerp(color, half3(.99, .83, 1.0), saturate(core * gather + max(0.0, light - .84) * .53));
                color = lerp(color, half3(.78, .35, 1.0), boundary);
                alpha = max(alpha, boundary * .78);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
