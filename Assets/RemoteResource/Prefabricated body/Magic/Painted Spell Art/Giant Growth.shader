Shader "CageFight/Giant Growth"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Wave ("Bottom, height, progress, local center", Vector) = (0,1,0,0)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable external alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" "DisableBatching"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float4 _Wave;
            struct Varying { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float height : TEXCOORD1; };
            Varying vert(appdata_t v)
            {
                Varying o;
                float4 p = UnityFlipSprite(v.vertex,_Flip);
                o.height = (p.y-_Wave.x)*_Wave.y;
                p.x += (p.x-_Wave.w)*.065*sin(_Wave.z*3.14159);
                o.pos = UnityObjectToClipPos(p);
                o.uv = v.texcoord;
                return o;
            }
            fixed4 frag(Varying i) : SV_Target
            {
                fixed4 c = SampleSpriteTexture(i.uv);
                float traveled = lerp(-.18,1.24,_Wave.z)-i.height;
                float raised = saturate(traveled*8);
                float leading = saturate(1-abs(traveled-.085)*5.6);
                c.rgb = lerp(c.rgb, c.rgb*fixed3(1,.86,.63)+fixed3(.28,.105,.018), leading*.77);
                c.a *= raised*saturate((1-_Wave.z)*8);
                c.rgb *= c.a;
                return c;
            }
            ENDCG
        }
    }
}
