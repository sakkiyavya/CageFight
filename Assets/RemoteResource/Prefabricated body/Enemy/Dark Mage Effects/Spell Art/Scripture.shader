Shader "CageFight/DarkMagic/GrowingScripture"
{
    Properties{_MainTex("Original sigil ink",2D)="white"{}} SubShader {Tags {"Queue"="Transparent"} Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha Pass
    {
        CGPROGRAM
#pragma vertex vert_img
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _MainTex;float4 _Story;
float4 frag(v2f_img i):SV_Target {
 float t=_Story.x,p=_Story.y;float2 q=i.uv*2-1;
 float r=length(q);float a=atan2(q.y,q.x)+t*.18;
 float phi=frac(a/6.28318+.5);float lane=abs(frac(phi*4+.1*r)-.5)*2;
 float reveal=smoothstep(-.04,.07,p-(.34*lane+.60*r));
 float2 uv=.5+.5*float2(cos(a),sin(a))*r;float4 ink=tex2D(_MainTex,uv);
 float front=exp(-abs(p-(.34*lane+.60*r))*27);
 ink.rgb=lerp(ink.rgb,float3(.98,.80,.43),front*.84);
 ink.a*=reveal*_Story.z;return ink;
}
ENDCG } } }
