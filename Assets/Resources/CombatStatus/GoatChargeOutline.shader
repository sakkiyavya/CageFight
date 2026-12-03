Shader "CageFight/CombatStatus/Goat Charge Outline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _ChargeInk ("Body Alpha", 2D) = "black" {}
        [PerRendererData] _ChargeInkSize ("Body Texel Size", Vector) = (0,0,0,0)
        _Color ("Color", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnitySprites.cginc"

            sampler2D _ChargeInk;
            float4 _ChargeInkSize;

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float bodyHeight : TEXCOORD1;
            };

            Varyings Vert(appdata_t input)
            {
                v2f sprite = SpriteVert(input);
                Varyings output;
                output.vertex = sprite.vertex;
                output.color = sprite.color;
                output.texcoord = sprite.texcoord;
                output.bodyHeight = input.vertex.y;
                return output;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 t = _ChargeInkSize.xy * 2.8;
                float inside = tex2D(_ChargeInk, uv).a;
                float shell = max(tex2D(_ChargeInk, uv + float2(t.x, 0)).a, tex2D(_ChargeInk, uv - float2(t.x, 0)).a);
                shell = max(shell, max(tex2D(_ChargeInk, uv + float2(0, t.y)).a, tex2D(_ChargeInk, uv - float2(0, t.y)).a));
                float pulse = .71 + .22 * sin(_Time.y * 14.0 + uv.y * 21.0) + .07 * sin(_Time.y * 31.0);
                // The baked ground shadow stays unlit by the electrical contour.
                float alpha = saturate(shell - inside) * pulse * input.color.a * smoothstep(.08, .15, input.bodyHeight);
                return fixed4(input.color.rgb * alpha, alpha);
            }
            ENDCG
        }
    }
}
