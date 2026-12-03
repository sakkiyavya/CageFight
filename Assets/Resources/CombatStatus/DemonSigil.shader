Shader "CageFight/CombatStatus/Demon Sigil"
{
    Properties
    {
        [PerRendererData] _MainTex ("Engraving", 2D) = "white" {}
        [PerRendererData] _DemonInkTex ("Engraving mask", 2D) = "black" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("Renderer color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        [PerRendererData] _DemonDrawing ("Reveal, angle, opacity, time", Vector) = (0,0,0,0)
        [PerRendererData] _DemonFootprint ("Artwork width and height", Vector) = (.9,.84,0,0)
        [PerRendererData] _DemonSpriteBounds ("Sprite origin and inverse size", Vector) = (0,0,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            sampler2D _DemonInkTex;
            float4 _DemonDrawing, _DemonFootprint, _DemonSpriteBounds;

            v2f Vert(appdata_t input)
            {
                v2f output = SpriteVert(input);
                output.texcoord = (input.vertex.xy - _DemonSpriteBounds.xy) * _DemonSpriteBounds.zw;
                return output;
            }

            fixed4 Frag(v2f i) : SV_Target
            {
                // Rotate in circular ground coordinates, then reapply the ellipse projection.
                float2 footprint = max(float2(.01,.01), _DemonFootprint.xy);
                float2 p = (i.texcoord - .5) * (2. / footprint);
                float s, c;
                sincos(_DemonDrawing.y, s, c);
                float2 rotated = float2(p.x * c - p.y * s, p.x * s + p.y * c);
                float2 uv = .5 + .5 * rotated * footprint;
                float alphaInside = step(0., uv.x) * step(uv.x, 1.) * step(0., uv.y) * step(uv.y, 1.);
                fixed4 ink = tex2D(_DemonInkTex, saturate(uv));
                float d = length(p);
                float front = _DemonDrawing.x * 1.28;
                float traced = 1. - smoothstep(front - .072, front, d);
                float glow = (1. - smoothstep(.0, .093, abs(d - front))) * (1. - _DemonDrawing.x);
                float pulse = .85 + .15 * sin(_DemonDrawing.w * 6.28318 - d * 7.);
                // Use engraved ink highlights as a mask and drop the soft backing from the source art.
                float inkValue = dot(ink.rgb, float3(.3, .52, .18));
                float coverage = smoothstep(.42, .86, ink.a) * smoothstep(.57, .88, inkValue) * alphaInside;
                float alpha = coverage * traced * saturate(_DemonDrawing.z) * i.color.a;
                float3 core = lerp(i.color.rgb * (.50 + inkValue * .64),
                    float3(1., .86, .66), saturate(glow * .9 + inkValue * .14));
                return float4(core * alpha * pulse, alpha);
            }
            ENDCG
        }
    }
}
