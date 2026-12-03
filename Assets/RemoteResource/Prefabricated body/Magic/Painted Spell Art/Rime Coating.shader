Shader "CageFight/Rime Coating"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unit sprite", 2D) = "white" {}
        _Foot ("Foot and inverse height", Vector) = (0,0,1,0)
        _Cover ("Frost height", Float) = 0
        [PerRendererData] _ExcludeFootShadow ("Exclude painted foot shadow", Float) = 0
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
            float4 _Foot;
            float _Cover;
            float _ExcludeFootShadow;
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
            float ridge(float2 p,float2 a,float2 b,float w)
            {
                float2 v=b-a;
                float u=saturate(dot(p-a,v)/dot(v,v));
                return 1.-smoothstep(w*.23,w,length(p-a-u*v));
            }
            float frond(float2 p,float2 root,float2 v)
            {
                float2 n=float2(-v.y,v.x);
                float a=ridge(p,root,root+v,.008);
                [unroll]for(int j=1;j<=3;j++){
                    float k=j*.20;
                    float2 branch=root+v*k;
                    a=max(a,ridge(p,branch,branch+(.24-.023*j)*v+n*(.17-.02*j),.005));
                    a=max(a,ridge(p,branch+.04*v,branch+(.22-.02*j)*v-n*(.17-.023*j),.005));
                }
                return a;
            }
            fixed4 frag(Interpolators i) : SV_Target
            {
                fixed4 sprite=SampleSpriteTexture(i.uv);
                float2 p=i.body;
                float crest=_Cover*.56+.035*sin(p.x*23.+1.2)+.019*sin(p.x*41.);
                float fill=smoothstep(-.008,.043,crest-p.y);
                float grain=frac(sin(dot(floor(p*246.),float2(19.731,12.971)))*14375.39);
                float veins=frond(p,float2(-.14,.028),float2(.20,.39));
                veins=max(veins,frond(p,float2(.18,.045),float2(-.13,.48)));
                float pearl=smoothstep(.935,1.,grain)*.37;
                float front=saturate(1.-abs(crest-p.y-.023)/.035);
                float lum=dot(sprite.rgb,fixed3(.27,.55,.18));
                fixed3 ice=lerp(fixed3(.18,.46,.53),fixed3(.76,.94,.92),
                    saturate(.24+.37*lum+.61*veins+pearl+.29*front));
                float a=sprite.a*fill*saturate(_Cover*8.)*saturate(.44+.37*veins+.20*pearl+.17*front);
                // Y-3's black contact shadow is opaque in the sprite, just like its feet.
                float ink=1.-smoothstep(.035,.11,max(sprite.r,max(sprite.g,sprite.b)));
                a*=1.-_ExcludeFootShadow*ink*(1.-smoothstep(.18,.30,p.y));
                return fixed4(ice*a,a);
            }
            ENDCG
        }
    }
}
