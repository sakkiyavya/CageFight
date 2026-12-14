Shader "CageFight/DarkMagic/FlowingSoulInk"
{
    SubShader { Tags {"Queue"="Transparent" "RenderType"="Transparent"} Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha Pass
    {
        CGPROGRAM
#pragma vertex vert_img
#pragma fragment frag
#pragma target 3.0
#include "UnityCG.cginc"
float4 _Story;
float hash(float2 q){return frac(sin(dot(q,float2(127.13,311.71)))*43758.54);}
float noise(float2 p){float2 n=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(n),hash(n+float2(1,0)),f.x),lerp(hash(n+float2(0,1)),hash(n+1),f.x),f.y);}
float fb(float2 p){float a=noise(p);p=mul(float2x2(1.63,-1.21,1.21,1.63),p)+13.5;
  return .52*a+.29*noise(p)+.14*noise(p*2.12)+.05*noise(p*4.37);}
float4 frag(v2f_img i):SV_Target{
 float2 q=i.uv*2-1;float t=_Story.x,k=_Story.y;float alpha=_Story.z;float r=length(q);float a=atan2(q.y,q.x);
 if(_Story.w<.5){
   // Moving contour lines wind through a domain-warped core. The outer tongues carry torn dry-brush edges.
   float swirl=a+2.7*r+.65*sin(t*1.13-5*r);
   float2 z=float2(cos(swirl),sin(swirl))*r*3.6;
   float fog=fb(z+float2(.36*t,-.51*t));
   float lace=fb(z*1.82+float2(-t*.59,t*.39)+fog*3.5);
   float band=abs(sin(8.1*r-2.3*swirl+4.5*fog-t*2.2));
   float inner=.44+.06*sin(a*3-t*2.9)+.12*(fog-.5);
   float silhouette=1-smoothstep(inner-.015,inner+.016,r);
   float filament=pow(1-band,2.2)*smoothstep(.16,.40,fog);
   float swirlLight=smoothstep(.46,.69,lace)+.70*filament;
   float3 base=lerp(float3(.018,.030,.086),float3(.12,.46,.40),saturate(swirlLight));
   base=lerp(base,float3(.25,.94,.74),smoothstep(.68,1.05,swirlLight));
   base=lerp(base,float3(.96,.99,.80),smoothstep(.93,1.26,swirlLight));
   float lip=exp(-abs(r-inner)*68)*(.43+.57*lace);
   base+=float3(.55,.94,.65)*lip;
   float plume=exp(-max(0,r-inner)*5.7)*smoothstep(.12,.44,r);
   float wisps=plume*pow(saturate(.47+.55*cos(4*a-8*r+2.8*fog+t*1.22)),2.8);
   wisps*=smoothstep(.28,.58,lace)*(1-smoothstep(.78,.99,r));
   float core=exp(-dot(q-float2(.035*sin(t*2),.026*cos(t*2)),q-float2(.035*sin(t*2),.026*cos(t*2)))*84);
   base=lerp(base,float3(1,.95,.70),core*.93);
   float3 smoke=lerp(float3(.12,.08,.22),float3(.68,1,.77),smoothstep(.21,.74,wisps));
   float opacity=max(silhouette*.98,wisps*.91)+exp(-r*r*4.5)*.11;
   return float4(lerp(smoke,base,silhouette),saturate(opacity)*alpha);
 }
 float2 z=q; z.x+=.12*sin(q.y*4.0+t*1.6)+.05*sin(q.y*13-t*2.4);
 float fil=fb(float2(z.x*2.9,z.y*4.1-t*.65));float veins=fb(float2(z.x*5.4+fil*3,z.y*6-t*1.05));
 float width=(.46+.065*sin(q.y*9+t)+.22*(fil-.50))*pow(saturate(1-q.y*q.y),.80);
 float signedEdge=width-abs(z.x);float shape=smoothstep(-.023,.025,signedEdge)*(1-smoothstep(.86,.99,abs(q.y)));
 float rim=exp(-abs(signedEdge)*24);
 float ribbons=pow(saturate(1-abs(sin(z.x*19+q.y*4+8*fil-t*1.26))),4);
 float gas=pow(saturate(veins+.42*ribbons),2);
 float3 abyss=lerp(float3(.025,.018,.064),float3(.25,.12,.33),smoothstep(.12,.67,gas));
 abyss=lerp(abyss,float3(.13,.65,.55),ribbons*.68*veins);
 abyss+=float3(.36,.98,.68)*rim*(.5+.6*veins);
 float fringe=exp(-max(0,-signedEdge)*7)*smoothstep(.37,.65,veins)*(1-smoothstep(.79,1,abs(q.y)));
 float3 flame=lerp(float3(.12,.07,.2),float3(.47,.93,.75),rim*.7+veins*.25);
 return float4(lerp(flame,abyss,shape),alpha*saturate(shape*.95+fringe*.73));
}
ENDCG } } }
