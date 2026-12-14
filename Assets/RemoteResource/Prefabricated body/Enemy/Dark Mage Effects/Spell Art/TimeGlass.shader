Shader "CageFight/DarkMagic/TimeGlass"
{
    Properties{ _MainTex ("Scene",2D)="white"{} } SubShader { Cull Off ZWrite Off ZTest Always Pass
    {
        CGPROGRAM
#pragma vertex vert_img
#pragma fragment frag
#pragma target 3.0
#include "UnityCG.cginc"
sampler2D _MainTex;float4 _MainTex_TexelSize,_Lens,_Gate,_Bolt;float4 _Clock;float _Aspect; float2 _BeamDirection;
float luma(float3 c){return dot(c,float3(.26,.61,.13));}
float4 frag(v2f_img i):SV_Target {
 float2 u=i.uv;
 // UVs from the camera are bottom-origin; use source texture orientation for the copy.
 float2 uv=u,asp=float2(_Aspect,1);
 float2 w=(u-_Clock.xy)*asp;float r=length(w),age=_Clock.z;
 float attack=saturate((age-.73)/.36);float release=saturate((age-3.68)/.39);
 float reach=max(2.12,length(max(abs(_Clock.xy),abs(1-_Clock.xy))*asp)+.08);
 float front=attack*reach, back=(1-release)*reach;
 float stop=(1-smoothstep(front-.045,front+.025,r))*smoothstep(.002,.04,attack);
 stop*=(1-smoothstep(back-.05,back+.02,r))*(1-smoothstep(.97,1.,release));
 float ring=exp(-abs(r-front)*40)*sin(attack*3.14159);
 float breakring=exp(-abs(r-back)*47)*sin(release*3.14159);
 float2 dir=w/max(r,.001);
 uv+=dir/asp*(ring*.046-breakring*.032);
 float2 s=(u-_Lens.xy)*asp;float d=length(s);
 float bend=exp(-pow((d-_Lens.z)/max(.010,_Lens.z*.37),2))*_Lens.w;
 uv+=float2(-s.y,s.x)/asp*bend*.17+s/asp*bend*.07;
 float2 g=(u-_Gate.xy)*asp;float gd=length(g);
 uv+=float2(-g.y,g.x)/asp*exp(-gd*gd*80)*_Gate.z*.33;
 float2 b=(u-_Bolt.xy)*asp;
 float2 normal=float2(-_BeamDirection.y,_BeamDirection.x);
 float along=dot(b,_BeamDirection);
 float sm=exp(-abs(dot(b,normal))*62)*smoothstep(-.02,.07,along)*_Bolt.z;
 uv+=normal*sm*.010*sin(along*53-_Bolt.w*22)/asp;
 float2 blur=(dir/asp*(ring+breakring)*.012)+(-.012*sm*_BeamDirection)+float2(-s.y,s.x)/asp*bend*.045;
 float3 col=tex2D(_MainTex,uv).rgb*.56;
 col+=tex2D(_MainTex,uv+blur).rgb*.27+tex2D(_MainTex,uv+blur*2).rgb*.17;
 float room=_Lens.w*.32+_Gate.z*.13;
 col*=lerp(float3(1,1,1),float3(.60,.74,.82),room*1.68);
 float pool=exp(-dot(s*float2(1.0,1.85),s*float2(1.0,1.85))*52);
 col+=float3(.012,.066,.050)*pool*_Lens.w;
 float lum=luma(col),gray=saturate((lum-.34)*1.29+.33);
 float2 px=abs(_MainTex_TexelSize.xy);
 float edge=abs(lum-luma(tex2D(_MainTex,uv+px*1.4).rgb));
 gray=saturate(gray-edge*.42);
 col=lerp(col,gray.xxx,stop);
 float lip=saturate(ring*1.4+breakring*1.3);
 col=lerp(col,lerp(float3(.86,.87,.84),1-col,.67),lip*.84);
 return float4(col,1);
}
ENDCG } } }
