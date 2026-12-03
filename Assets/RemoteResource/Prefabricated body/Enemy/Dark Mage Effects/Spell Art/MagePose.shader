Shader "CageFight/DarkMagic/MageContourMotion" {
Properties { _MainTex ("Paint",2D)="white"{} _Flow ("Motion",2D)="gray"{} }
SubShader { Tags{"Queue"="Transparent" "RenderType"="Transparent"} Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
Pass { CGPROGRAM
#pragma vertex vert_img
#pragma fragment frag
#pragma target 3.0
#include "UnityCG.cginc"
sampler2D _MainTex,_Flow;
float4 _Passage; float4 _Keys; float4 _Act; float _Rows; float4 _BodyTint;
float2 tile(float2 uv,float n,float2 grid){ return (float2(fmod(n,grid.x),grid.y-1-floor(n/grid.x))+clamp(uv,.001,.999))/grid; }
float4 sampleArt(float2 uv,float n){return tex2D(_MainTex,tile(uv,n,float2(7,10)));}
float4 frag(v2f_img i):SV_Target {
 float2 u=i.uv; float ritual=_Act.x,t=_Act.y,p=_Act.z,end=_Act.w;
 if(ritual>0){
   // Independently roll the two wrists around the sphere, lift the hood, and drag the hem.
   float left=exp(-dot((u-float2(.434,.313))*float2(15,12),(u-float2(.434,.313))*float2(15,12)));
   float right=exp(-dot((u-float2(.548,.313))*float2(15,12),(u-float2(.548,.313))*float2(15,12)));
   float cloth=smoothstep(.34,.06,u.y)*smoothstep(.335,.40,u.x);
   float shoulders=exp(-dot((u-float2(.489,.39))*float2(8,6),(u-float2(.489,.39))*float2(8,6)));
   float spin=t*2.05+.6*sin(t*.79);
   u.x-=ritual*((right-left)*(.018+.025*p+.010*cos(spin)+.022*end)+cloth*(.010+.011*p)*sin(t*2.1+u.y*14)+.006*shoulders*sin(t*1.5));
   u.y-=ritual*((left-right)*.022*sin(spin)+shoulders*(.008*sin(t*2)+.010*p)+cloth*.007*sin(t*2.3+u.x*13));
 }
 float2 rest=u;
 float liquid=_Passage.x, cut=_Passage.y, age=_Passage.z, facing=_Passage.w;
 if(liquid>0){
   float hem=1-smoothstep(.18,.76,u.y);
   float drift=sin(u.y*16.5-age*10.2+sin(u.x*12+age*3.6));
   float twist=sin(u.y*9+age*7.5+u.x*3.0);
   u.x+=liquid*((.025+.040*hem)*drift+.024*twist+facing*.055*(u.y-.32));
   u.y+=liquid*(.018*sin(13*u.x+u.y*8-age*7)+.018*hem*twist);
 }
 float s=saturate(_Keys.z); float4 f=0;
 if(_Keys.w>=0) f=(tex2D(_Flow,tile(u,_Keys.w,float2(8,_Rows)))*255-128)*(120.0/255/160);
 float4 a=sampleArt(u-f.xy*s,_Keys.x), b=sampleArt(u-f.zw*(1-s),_Keys.y);
 float alpha=lerp(a.a,b.a,s);
 float3 col=lerp(a.rgb*a.a,b.rgb*b.a,s)/max(alpha,.001);
 if(liquid>0){
   float ripples=sin(rest.y*27+rest.x*17-age*11+.9*sin(rest.y*18-age*4));
   float strand=pow(saturate(.5+.5*ripples),6);
   col=lerp(col,col*float3(.66,1.08,1.13)+float3(.035,.145,.13)*strand,liquid*.77);
   float edge=rest.y+.035*sin(rest.x*32+age*5)+.025*sin(rest.y*12+rest.x*21)-lerp(-.12,1.16,cut);
   alpha*=smoothstep(-.012,.021,edge);
   col+=float3(.47,.85,.62)*exp(-abs(edge-.024)*42)*liquid;
 }
 return float4(col,alpha)*_BodyTint;
}
ENDCG } } }
