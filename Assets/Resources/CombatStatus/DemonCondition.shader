Shader "CageFight/CombatStatus/Demon Condition"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("Renderer color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        [PerRendererData] _DemonState ("Anger, furnace, chaos, phase", Vector) = (0,0,0,0)
        [PerRendererData] _DemonBounds ("Sprite local bounds", Vector) = (0,0,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float4 _DemonState, _DemonBounds;
            float4 _MainTex_TexelSize;

            struct DemonVertex
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 body : TEXCOORD1;
            };

            DemonVertex Vert(appdata_t v)
            {
                DemonVertex o;
                o.uv = v.texcoord;
                o.color = v.color * _Color * _RendererColor;
                o.body = saturate((v.vertex.xy - _DemonBounds.xy) / _DemonBounds.zw);

                float phase = _Time.y * 6.4 + _DemonState.w;
                float bend = sin(phase) * _DemonState.z;
                float wobble = sin(phase * .72 + 1.7) * _DemonState.z;
                float pivot = _DemonBounds.x + _DemonBounds.z * .5;
                v.vertex.x = pivot + (v.vertex.x - pivot) * (1 - bend * .37)
                    + _DemonBounds.z * o.body.y * o.body.y * wobble * .18;
                v.vertex.y = _DemonBounds.y + (v.vertex.y - _DemonBounds.y) * (1 + bend * .48);
                o.vertex = UnityObjectToClipPos(UnityFlipSprite(v.vertex.xyz, _Flip));
                return o;
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float Vein(float2 p, float2 a, float2 b, float width)
            {
                float2 ab = b - a;
                float t = saturate(dot(p - a, ab) / max(.001, dot(ab, ab)));
                return 1.0 - smoothstep(width * .25, width, length(p - a - ab * t));
            }

            fixed4 Frag(DemonVertex i) : SV_Target
            {
                fixed4 original = SampleSpriteTexture(i.uv);
                fixed4 color = original * i.color;
                float anger = _DemonState.x;
                float furnace = _DemonState.y;
                float chaos = _DemonState.z;
                float2 p = i.body;

                // Use the sprite alpha to find the painted edge, even on an animated atlas.
                float2 stepUV = _MainTex_TexelSize.xy * lerp(3., 12., anger);
                float innerAlpha = min(min(SampleSpriteTexture(i.uv + float2(stepUV.x, 0)).a,
                    SampleSpriteTexture(i.uv - float2(stepUV.x, 0)).a),
                    min(SampleSpriteTexture(i.uv + float2(0, stepUV.y)).a,
                    SampleSpriteTexture(i.uv - float2(0, stepUV.y)).a));
                float edge = saturate(original.a - innerAlpha);
                float radial = length((p - .5) * float2(1.10, 1.04));
                float creeping = smoothstep(.62 - anger * .67, .82 - anger * .55, radial);
                float heat = saturate(anger * (.24 + .82 * max(creeping, edge)));
                float luma = dot(color.rgb, float3(.25, .56, .19));
                float3 charred = float3(.035, .010, .016) + luma * float3(.46, .085, .064);
                color.rgb = lerp(color.rgb, charred, max(furnace * .9, heat));

                float phase = _DemonState.w * .13;
                float veins = 0.;
                [unroll] for (int n = 0; n < 3; n++)
                {
                    float shift = Hash(float2(n, phase)) * .2 - .1;
                    float2 a = float2(n == 1 ? 1. : 0., .22 + n * .26 + shift);
                    float2 b = float2(n == 1 ? .74 : .26, a.y + .065);
                    float2 c = lerp(b, float2(.51, a.y - .08), anger);
                    float presence = saturate(anger * 5. - n * .49);
                    float veinMask = max(Vein(p, a, b, .011), Vein(p, b, c, .010));
                    veinMask = max(veinMask, Vein(p, b, b + float2(n == 1 ? -.10 : .10, .09), .008));
                    veins = max(veins, veinMask * presence);
                }
                float pulse = .83 + .17 * sin(_Time.y * 5.7 + phase);
                color.rgb += float3(.76, .065, .047) * veins * (.35 + heat * .58) * pulse * i.color.a;
                color.rgb += float3(.44, .018, .020) * edge * anger * i.color.a;

                // Highlights follow the source sprite's bright details in the upper face.
                float face = (1 - smoothstep(.18, .35, abs(p.x - .57))) *
                    smoothstep(.51, .64, p.y) * (1 - smoothstep(.80, .92, p.y));
                float eye = face * smoothstep(.45, .78, dot(original.rgb, float3(.30, .51, .19)));
                float2 eyeLocal = (p - float2(.59, .72)) * float2(8., 26.);
                float ember = max(eye, (1 - smoothstep(.18, .83, length(eyeLocal))) * .82);
                color.rgb += float3(1., .40, .046) * ember * furnace * pulse * i.color.a;
                color.rgb = lerp(color.rgb, color.rgb * float3(.89, .74, 1.04) + edge * float3(.07, .035, .13), chaos * .38);
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
