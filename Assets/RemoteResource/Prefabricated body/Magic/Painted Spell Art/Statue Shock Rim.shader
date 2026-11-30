Shader "CageFight/Statue Shock Rim"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unit sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _RimStep ("Edge sample offset", Vector) = (.01,.01,0,0)
        [HideInInspector] _RendererColor ("Renderer color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment frag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float4 _RimStep;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 x = float2(_RimStep.x,0), y = float2(0,_RimStep.y);
                fixed lo = min(min(SampleSpriteTexture(i.texcoord+x).a,SampleSpriteTexture(i.texcoord-x).a),
                               min(SampleSpriteTexture(i.texcoord+y).a,SampleSpriteTexture(i.texcoord-y).a));
                fixed edge = saturate(SampleSpriteTexture(i.texcoord).a-lo) * i.color.a;
                return fixed4(fixed3(.8,.97,1)*edge,edge);
            }
            ENDCG
        }
    }
}
