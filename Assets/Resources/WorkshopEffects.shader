Shader "CageFight/Workshop Effects"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _BrushAtlas ("Painted effects", 2D) = "white" {}
        _Kind ("Brush", Float) = 0
        _Phase ("Progress", Float) = 0
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off Lighting Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnitySprites.cginc"
            sampler2D _BrushAtlas;
            float _Kind, _Phase;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.texcoord;
                float2 cell = float2(0,0);
                fixed4 tint = i.color;
                if (_Kind < .5) // ground shock
                {
                    uv.x += .008*sin(uv.y*13+_Phase*8);
                }
                else if (_Kind < 1.5) // furnace plume, pinned at its mouth
                {
                    cell.y = .5;
                    float wav = sin(uv.x*12-_Phase*21) + .48*sin(uv.x*22+uv.y*5-_Phase*34);
                    uv.y += .055*uv.x*wav;
                    uv.x += .026*uv.x*sin(uv.y*11+uv.x*7-_Phase*17);
                }
                else if (_Kind < 2.5) // air flows up the veil, the base stays rooted
                {
                    cell = .5;
                    float bend = sin(uv.y*9-_Phase*13)+.4*sin(uv.y*15-_Phase*21);
                    uv.x += .053*sin(uv.y*3.14159)*bend;
                    uv.y += .018*sin(uv.y*7-_Phase*12)*sin(uv.y*3.14159);
                    tint.rgb *= fixed3(.64,1,.92);
                }
                else if (_Kind < 3.5)
                {
                    float2 p = abs(uv*2-1);
                    float d = 1-p.x-p.y;
                    return fixed4(lerp(float3(1,.51,.12),float3(1,.96,.72),saturate(d*2))*tint.rgb,
                        saturate(d*16)*tint.a);
                }
                else cell.x = .5; // kicked earth
                return tex2D(_BrushAtlas, cell + .5*clamp(uv,.002,.998))*tint;
            }
            ENDCG
        }
    }
}
