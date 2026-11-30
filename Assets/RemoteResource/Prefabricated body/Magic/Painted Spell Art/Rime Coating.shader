Shader "CageFight/Rime Coating"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unit sprite", 2D) = "white" {}
        _FrostTex ("Baked rime", 2D) = "white" {}
        _Foot ("Foot and inverse height", Vector) = (0,0,1,0)
        _Cover ("Frost height", Float) = 0
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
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
            sampler2D _FrostTex;
            float4 _Foot;
            float _Cover;
            struct Interpolators { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 body : TEXCOORD1; };
            Interpolators vert(appdata_t v)
            {
                Interpolators o;
                float4 p = UnityFlipSprite(v.vertex, _Flip);
                o.pos = UnityObjectToClipPos(p);
                o.uv = v.texcoord;
                o.body = (p.xy - _Foot.xy) * _Foot.z;
                return o;
            }
            fixed4 frag(Interpolators i) : SV_Target
            {
                fixed4 sprite = SampleSpriteTexture(i.uv);
                float2 texel = (float2(124,384) + i.body * 150.0) / 512.0;
                fixed noise = tex2D(_FrostTex, clamp(texel, float2(.025,.53), float2(.47,.97))).a;
                float height = _Cover * .56 + (noise - .3) * .24;
                float fill = saturate((height - i.body.y) * 26.0);
                float lum = dot(sprite.rgb, fixed3(.27,.55,.18));
                fixed3 ice = lerp(fixed3(.13,.39,.49), fixed3(.80,.96,.97), saturate(lum * 1.2 + noise * .82));
                ice += fixed3(.09,.12,.12) * (1.0 - fill);
                fixed alpha = sprite.a * fill * saturate(_Cover * 7.0) * .94;
                return fixed4(ice * alpha,alpha);
            }
            ENDCG
        }
    }
}
