Shader "CageFight/CombatStatus/InkStroke"
{
 SubShader {
 Tags { "Queue"="Transparent" "RenderType"="Transparent" }
 Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #include "UnityCG.cginc"
 struct vtx { float4 p:POSITION; fixed4 c:COLOR; float2 uv:TEXCOORD0; };
 struct pix { float4 p:SV_POSITION; fixed4 c:COLOR; float2 uv:TEXCOORD0; };
 pix vert(vtx v){pix o;o.p=UnityObjectToClipPos(v.p);o.c=v.c;o.uv=v.uv;return o;}
 fixed4 frag(pix i):SV_Target {
   float d=min(i.uv.y,1.-i.uv.y);
   i.c.a*=smoothstep(-.001,min(.25,max(.007,fwidth(i.uv.y)*.66)),d);
   return i.c;
 }
 ENDCG
 }
 }
}
