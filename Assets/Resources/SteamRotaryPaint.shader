Shader "CageFight/Steam Rotary Paint"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Tube ("Tube brush", Float) = 0
        _Tension ("Belt tension", Float) = 0
        _Heat ("Heat", Float) = 0
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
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
            float _Tube, _Tension, _Heat;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.texcoord;
                float heat;
                if (_Tube < .5)
                {
                    // Original panel cutout is 200 x 132. Keep the collar in front
                    // of the separately orbiting tubes and lift only the feed belt.
                    float2 p = float2(uv.x*200, (1-uv.y)*132);
                    float dy = (p.y-60)/29;
                    float collar = 148 - 15*sqrt(saturate(1-dy*dy));
                    clip(collar-p.x);
                    float belt = smoothstep(69,94,p.y) * saturate(1-abs((p.x-48)/48));
                    uv.y -= belt*_Tension*.061;
                    heat = saturate(1-length((p-float2(99,11))/float2(16,6)));
                }
                else
                {
                    // Tip of the tube cut from the effects atlas, in source pixels.
                    float2 p = float2(uv.x*256, (1-uv.y)*128);
                    float rim = length((p-float2(47,13))/float2(5.4,8.0));
                    heat = saturate(1.4-abs(rim-.94)*2.5) + .16*saturate((p.x-30)/14);
                }
                fixed4 c = tex2D(_MainTex,uv)*i.color;
                c.rgb = lerp(c.rgb, fixed3(1,.27,.035), saturate(_Heat*heat)*.94);
                c.rgb *= c.a;
                return c;
            }
            ENDCG
        }
    }
}
