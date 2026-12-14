Shader "Hidden/CageFight/MeteorScreen"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "AimShade"
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Focus;
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            #if SHADER_API_GLES
            Varyings Vert(float4 positionOS : POSITION)
            #else
            Varyings Vert(uint vertexID : SV_VertexID)
            #endif
            {
                Varyings output;
                #if SHADER_API_GLES
                output.positionCS = positionOS;
                #else
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                #endif
                output.uv = output.positionCS.xy * .5 + .5;
                return output;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 delta = (i.uv - _Focus.xy) / max(_Focus.zw, .02);
                float outside = smoothstep(.85, 1.3, length(delta));
                float2 edge = abs(i.uv * 2.0 - 1.0);
                float vignette = smoothstep(.40, 1.30, length(edge));
                return half4(.025, .014, .050, .27 + .21 * outside + .17 * vignette);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ImpactRefraction"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Shock;

            half4 Frag(v2f_img i) : SV_Target
            {
                float age = _Shock.z;
                float2 aspect = float2(_ScreenParams.x / _ScreenParams.y, 1.65);
                float2 delta = (i.uv - _Shock.xy) * aspect;
                float distance = length(delta);
                float life = saturate(age / .64);
                float front = _Shock.w * (.06 + 1.28 * (1.0 - pow(1.0 - life, 2.15)));
                float band = (distance - front) / (.038 + life * .047);
                float pulse = exp(-band * band);
                float backBand = band + 1.3;
                float warp = (.031 * pulse - .015 * exp(-backBand * backBand))
                    * (1.0 - life) * sin(band * 1.2 + 1.4);
                float2 direction = delta / max(distance, .001) / aspect;
                float2 uv = i.uv + direction * warp;
                half3 result = tex2D(_MainTex, saturate(uv)).rgb;
                float flash = 1.0 - smoothstep(.018, .18, age);
                float localFlash = exp(-distance * distance / max(.08, _Shock.w * _Shock.w));
                result = lerp(result, half3(1, .94, .78), flash * (.52 + .40 * localFlash));
                result += pulse * (1.0 - life) * half3(.16, .073, .14);
                return half4(saturate(result), 1);
            }
            ENDCG
        }
    }
}
