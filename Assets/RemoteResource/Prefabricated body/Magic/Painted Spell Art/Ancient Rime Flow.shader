Shader "CageFight/Ancient Rime Flow"
{
    Properties
    {
        _MainTex ("Ice Atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 _Color;
            struct Varyings { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color * _Color;
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                // Only the spreading frost tile flows. Other tiles share this mesh material.
                const float2 origin = float2(3.5, 261.5) / 512.0;
                const float tile = 247.0 / 512.0;
                float2 p = (uv - origin) / tile;
                float mistMask = 1.0;
                if (all(p >= 0.0) && all(p <= 1.0))
                {
                    float2 d = p - 0.5;
                    // Measure the original quad coordinates, not the moving sample UV.
                    mistMask = 1.0 - smoothstep(0.78, 1.0, length(d * 2.0));
                    float2 edge = min(p, 1.0 - p);
                    float fade = saturate(min(edge.x, edge.y) * 9.0);
                    float t = _Time.y;
                    float swirl = sin(dot(d,d) * 34.0 - t * 2.3);
                    float2 drift = sin(float2(p.y * 12.0 + t * 1.7, p.x * 11.0 - t * 1.4));
                    uv += tile * fade * (0.105 * swirl * float2(-d.y, d.x) + 0.016 * drift);
                    uv = clamp(uv, origin, origin + tile);
                }
                fixed4 c = tex2D(_MainTex, uv) * i.color;
                c.a *= mistMask;
                c.rgb *= c.a;
                return c;
            }
            ENDCG
        }
    }
}
