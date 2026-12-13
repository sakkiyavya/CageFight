Shader "CageFight/Painted Weapon Stroke"
{
    Properties
    {
        [PerRendererData] _MainTex ("Paint", 2D) = "white" {}
        _BrushAtlas ("Stroke atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        _Grid ("Columns and rows", Vector) = (4,4,0,0)
        _Ink ("Age and motion", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment frag
            #include "UnitySprites.cginc"
            float4 _Ink, _Grid;
            sampler2D _BrushAtlas;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 cell = frac(i.texcoord * _Grid.xy);
                fixed4 paint = tex2D(_BrushAtlas, i.texcoord) * i.color;
                float pigment = dot(paint.rgb, float3(.28,.56,.16));
                float radius = length(cell - .5) * 1.45;
                float sweep = step(.5,_Ink.y) * (1-step(1.5,_Ink.y));
                float edge = lerp(radius, cell.x, sweep);
                // Let the rim read immediately on a pull. Outgoing strokes lose their
                // trailing edge first, keeping the painted tips for the last few frames.
                float inward = step(1.5, _Ink.y);
                float reveal = smoothstep(-.16,.04,.42+_Ink.x*4.8-edge+inward);
                float detail = pigment*.18 + lerp(edge,1-edge,inward)*.28;
                float fade = 1-smoothstep(.31+detail,.67+detail,_Ink.x);
                paint.a *= reveal * fade * (1-smoothstep(.77,1,_Ink.x));
                paint.rgb = lerp(paint.rgb, 1, .20 * pigment * (1-smoothstep(0,.32,_Ink.x)));
                paint.rgb *= paint.a;
                return paint;
            }
            ENDCG
        }
    }
}
