Shader "CageFight/Painted Weapon Stroke"
{
    Properties
    {
        [PerRendererData] _MainTex ("Paint", 2D) = "white" {}
        _BrushAtlas ("Stroke atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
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
            float4 _Ink;
            sampler2D _BrushAtlas;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 cell = frac(i.texcoord * 4);
                fixed4 paint = tex2D(_BrushAtlas, i.texcoord) * i.color;
                float pigment = dot(paint.rgb, float3(.28,.56,.16));
                float radius = length(cell - .5) * 1.45;
                float sweep = step(.5,_Ink.y) * (1-step(1.5,_Ink.y));
                float edge = lerp(radius, cell.x, sweep);
                float reveal = smoothstep(-.13,.02,.28+_Ink.x*4-edge);
                float broken = pigment*.28 + edge*.26;
                float tail = 1-smoothstep(.49+broken,.78+broken,_Ink.x);
                paint.a *= reveal * tail * (1-smoothstep(.83,1,_Ink.x));
                paint.rgb *= paint.a;
                return paint;
            }
            ENDCG
        }
    }
}
