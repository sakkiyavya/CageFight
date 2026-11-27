Shader "CageFight/UI/Startup Cover"
{
    Properties
    {
        [PerRendererData] _MainTex ("Cover", 2D) = "white" {}
        _CoverPhase ("Loop phase", Range(0, 1)) = 0
        _MotionWeight ("Motion fade in", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _CoverPhase;
            float _MotionWeight;

            struct CoverVertex
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct CoverFragment
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CoverFragment vert(CoverVertex input)
            {
                CoverFragment output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                return output;
            }

            float Oval(float2 uv, float2 center, float2 radius)
            {
                float2 offset = (uv - center) / radius;
                float edge = saturate(1 - dot(offset, offset));
                return edge * edge;
            }

            float Hash(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(.1031, .1137, .1379));
                p += dot(p, p.yzx + 19.19);
                return frac((p.x + p.y) * p.z);
            }

            float Embers(float2 uv, float2 grid, float speed, float seed)
            {
                float2 gridUV = uv * grid;
                float column = floor(gridUV.x);
                float lift = gridUV.y - _CoverPhase * speed + Hash(float2(column, seed));
                float row = floor(lift);
                float2 cell = float2(column, row - floor(row / speed) * speed);
                float random = Hash(cell + seed);
                float phase = 6.2831853 * (_CoverPhase + random);
                float2 ember = float2(.2 + .62 * random + .12 * sin(phase), .2 + .6 * Hash(cell + 13));
                float2 offset = (float2(frac(gridUV.x), frac(lift)) - ember) * float2(1, .82);
                float distanceSquared = dot(offset, offset);
                float size = lerp(.006, .023, Hash(cell + 31));
                float speck = 1 - smoothstep(size * .28, size, distanceSquared);
                return speck * speck * step(.86, random) * (.5 + .5 * sin(phase));
            }

            half4 frag(CoverFragment input) : SV_Target
            {
                float2 uv = input.uv;
                float angle = 6.2831853 * _CoverPhase;
                half3 original = tex2D(_MainTex, uv).rgb;

                // Displace only the luminous paint inside the original spells.
                float warm = smoothstep(.10, .48, original.r - original.b) * smoothstep(.19, .62, original.r);
                float cool = smoothstep(.13, .55, original.b - original.r * .64) * smoothstep(.22, .70, original.b);
                // Fade out before the caster's hand so its warm highlights and face stay fixed.
                float flameEndsAtHand = 1 - smoothstep(.722, .739, uv.x);
                float fire = Oval(uv, float2(.706, .440), float2(.122, .145)) * warm * flameEndsAtHand;
                float violet = Oval(uv, float2(.960, .585), float2(.125, .174)) * cool;
                float lightning = Oval(uv, float2(.862, .287), float2(.089, .192)) * cool;
                float fireWave = sin(angle * 3 + uv.x * 116 + uv.y * 19);
                float magicWave = sin(angle * 2 - uv.y * 44 + uv.x * 19);
                float2 displacement = fire * float2(.007 * fireWave, .014 * sin(angle * 4 + uv.x * 83));
                displacement += (violet + lightning) * float2(.005 * magicWave, .010 * sin(angle * 3 - uv.y * 58));
                half3 color = tex2D(_MainTex, saturate(uv + displacement * _MotionWeight)).rgb;

                half3 light = fire * (.11 + .11 * fireWave) * half3(1, .39, .07);
                light += violet * (.12 + .12 * magicWave) * half3(.50, .16, 1);
                light += lightning * (.11 + .11 * sin(angle * 3 + uv.y * 27)) * half3(.13, .56, 1);
                light += Oval(uv, float2(.272, .777), float2(.043, .051)) * warm *
                    (.15 + .13 * sin(angle * 2)) * half3(1, .33, .07);
                light += Oval(uv, float2(.773, .828), float2(.059, .072)) * saturate((original.g - original.r) * 5) *
                    (.18 + .16 * sin(angle)) * half3(.17, .86, .45);

                float mist = .5 + .5 * sin(uv.x * 15 + uv.y * 29 - angle + .8 * sin(uv.x * 21 + uv.y * 24 + angle));
                mist *= .54 + .46 * sin(uv.x * 22 - uv.y * 38 - angle * 2);
                float mistArea = Oval(uv, float2(.492, .44), float2(.245, .421));
                light += mistArea * mist * half3(.052, .081, .108);

                float low = (1 - smoothstep(.08, .48, uv.y)) * (1 - smoothstep(.56, .87, uv.x));
                float sparks = Embers(uv, float2(54, 25), 3, 2) * .46 + Embers(uv, float2(34, 16), 3, 7) * .68;
                light += low * sparks * half3(1, .34, .09);
                return half4(color + light * _MotionWeight, 1);
            }
            ENDCG
        }
    }
}
