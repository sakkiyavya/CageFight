Shader "CageFight/CombatStatus/RimeInk"
{
 Properties { _Ice("Split, release, opacity, age",Vector)=(0,0,1,0) }
 SubShader { Tags {"RenderType"="Transparent" "Queue"="Transparent" }
 Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
 Pass { CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #include "UnityCG.cginc"
 float4 _Ice;
 struct app {float4 p:POSITION;float2 uv:TEXCOORD0;};
 struct v2f {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
 v2f vert(app i){v2f o;o.p=UnityObjectToClipPos(i.p);o.uv=i.uv;return o;}
 float inkLine(float d,float w){return 1.-smoothstep(w*.35,w,abs(d));}
 float hash(float2 p){p=frac(p*.1031);p+=dot(p,p.yx+31.3);return frac((p.x+p.y)*p.x);}
 float segment(float2 p,float2 a,float2 b,float width){
    float2 v=b-a;float u=saturate(dot(p-a,v)/dot(v,v));
    return 1.-smoothstep(width*.23,width,length(p-a-u*v));
 }
 float fern(float2 p,float2 root,float2 v,float w){
    float2 n=float2(-v.y,v.x);float core=segment(p,root,root+v,w);
    [unroll]for(int j=1;j<=3;j++){
       float k=j*.21;float2 at=root+v*k;
       core=max(core,segment(p,at,at+v*(.18-.024*j)+n*(.20-.025*j),w*.65));
       core=max(core,segment(p,at+.07*v,at+v*(.22-.020*j)-n*(.17-.020*j),w*.58));
    } return core;
 }
 fixed4 frag(v2f i):SV_Target {
   float2 p=float2((i.uv.x-.5)*2.65,i.uv.y*1.26-.065);
   float split=_Ice.x;float seam=.055*sin(p.y*13.)+.024*sin(p.y*31.);
   float side=p.x>seam?1.:-1.;
   p.x-=side*split*(.27+p.y*.28);
   p.y+=split*.06-sin(split*3.14159)*.13;
   float radial=abs(p.x+.024*sin(8.*p.y)+.015);
   float sideWall=.73-.15*p.y-.14*smoothstep(.44,.84,p.y);
   float peak1=saturate(1.-abs((p.x+.46)/.24));
   float peak2=saturate(1.-abs((p.x-.41)/.23));
   float peak3=saturate(1.-abs((p.x+.03)/.19));
   float crown=.49+.27*peak1+.32*peak2+.15*peak3+.033*sin(p.x*18.);
   float bottom=.085+.088*pow(saturate(abs(p.x)/.76),2.)+.010*sin(p.x*19.);
   float sd=min(min(sideWall-radial,crown-p.y),p.y-bottom);
   sd=min(sd,side*(p.x-seam)+.019);
   float shape=smoothstep(-.009,.011,sd);
   float grain=hash(floor(p*float2(114.,106.)));
   float frost=1.-smoothstep(.11,.59,p.y+.095*sin(p.x*8.)+.07*sin(p.x*17.+p.y*5.)+.043*grain);
   float etched=max(fern(p,float2(-.46,.19),float2(.21,.38),.016),fern(p,float2(.45,.19),float2(-.24,.43),.014));
   etched=max(etched,fern(p,float2(-.03,.14),float2(.14,.27),.011));
   float rim=inkLine(crown-p.y-.014,.019)*(.48+.52*smoothstep(.1,.6,abs(p.x)));
   float bevel=inkLine(sideWall-radial-.018,.020)*smoothstep(.19,.52,p.y);
   float glaze=inkLine(p.x+.32-p.y*.57+.018*sin(p.y*13.),.047)*smoothstep(.30,.50,p.y);
   float fleck=smoothstep(.91,1.,grain)*(.21+.28*frost);
   float3 rgb=lerp(float3(.19,.48,.57),float3(.61,.83,.84),frost);
   rgb=lerp(rgb,float3(.88,.98,.95),saturate(.84*etched+rim+bevel+glaze*.45+fleck));
   float alpha=(.26+.48*frost+.34*etched+.42*rim+.32*bevel+.19*glaze+.11*fleck)*_Ice.z*shape;
   return float4(rgb,alpha);
 }
 ENDCG }
 }
}
