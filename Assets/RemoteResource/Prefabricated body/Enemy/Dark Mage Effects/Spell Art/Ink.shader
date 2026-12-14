Shader "CageFight/DarkMagic/Pigment"
{
    SubShader { Tags {"Queue"="Transparent" "RenderType"="Transparent"} Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha Pass
    {
        CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct Paint {float4 vertex:POSITION;float4 color:COLOR;};
struct Vary {float4 pos:SV_POSITION;float4 color:COLOR;float2 world:TEXCOORD0;};
Vary vert(Paint i){Vary o;o.pos=UnityObjectToClipPos(i.vertex);o.color=i.color;o.world=i.vertex.xy;return o;}
float grain(float2 p){float2 n=floor(p),f=frac(p); f=f*f*(3-2*f);
 float4 h=frac(sin(dot(n,float2(43.9,27.1))+float4(0,43.9,27.1,71))*3425.74);
 return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);}
float4 frag(Vary i):SV_Target{float g=grain(i.world*float2(10,74)), dry=grain(i.world*float2(18,103)+5.8);
  return float4(i.color.rgb*(.76+.30*g),i.color.a*(.78+.22*smoothstep(.12,.5,dry)));}
ENDCG } } }
