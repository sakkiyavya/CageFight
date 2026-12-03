Shader "CageFight/DarkMagic/BeastFromInk" {
Properties { [PerRendererData]_MainTex ("Sprite",2D)="white"{} _Color("Tint",Color)=(1,1,1,1) }
SubShader { Tags{"Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True"} Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
Pass { CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _MainTex; float4 _Rise,_Color,_Shift;
struct In {float4 vertex:POSITION;float2 uv:TEXCOORD0;float4 color:COLOR;};
struct Out {float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;float2 wp:TEXCOORD1;float4 color:COLOR;};
Out vert(In i){Out o; float4 w=mul(unity_ObjectToWorld,i.vertex);o.wp=w.xy;float p=_Rise.x;
 float h=w.y-_Rise.y; w.y-=(1-p)*(.36+.22*h);w.x+=.09*(1-p)*sin(h*8+p*14);
 w.xy+=_Shift.xy;o.vertex=mul(UNITY_MATRIX_VP,w);o.uv=i.uv;o.color=i.color*_Color;return o;}
float hash(float2 p){return frac(sin(dot(p,float2(73.13,41.71)))*3519.57);}
float fog(float2 p){float2 n=floor(p),f=frac(p);f=f*f*(3-2*f);
 return lerp(lerp(hash(n),hash(n+float2(1,0)),f.x),lerp(hash(n+float2(0,1)),hash(n+1),f.x),f.y);}
fixed4 frag(Out i):SV_Target{float4 c=tex2D(_MainTex,i.uv)*i.color;
 float p=_Rise.x;float2 q=i.wp;float h=(q.y-_Rise.y)/max(_Rise.z,.1);
 float marbling=.75*fog(q*float2(2.2,1.5)+float2(0,-p*1.7))+.25*fog(q*float2(7.4,5.3)-3);
 float edge=p*1.48-.20-h+(marbling-.51)*.41;
 c.a*=smoothstep(-.008,.014,edge);
 float rim=exp(-abs(edge-.017)*55)*(1-smoothstep(.86,1.,p));
 c.rgb=lerp(lerp(c.rgb*.25,c.rgb,smoothstep(.025,.33,edge)),lerp(float3(.19,.64,.53),float3(.82,.97,.70),marbling),rim*.84);
 return c;}
ENDCG } } }
