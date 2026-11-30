Shader "CageFight/Whale Surface"
{
    Properties
    {
        [PerRendererData] _MainTex ("Whale art", 2D) = "white" {}
        _HullPose ("Hull drawing index", Float) = -1
        _Pressure ("Traveling axle light", Float) = -2
        _SurfaceY ("Ground height", Float) = 0
        [HideInInspector] _RendererColor ("Renderer tint", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Use external alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" "DisableBatching"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float _SurfaceY, _Pressure, _HullPose;
            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float above:TEXCOORD1; fixed4 tint:COLOR; };
            Output vert(appdata_t v)
            {
                Output o;
                float4 p=UnityFlipSprite(v.vertex,_Flip);
                o.pos=UnityObjectToClipPos(p);
                o.above=mul(unity_ObjectToWorld,p).y-_SurfaceY;
                o.uv=v.texcoord;
                o.tint=v.color*_RendererColor;
                return o;
            }
            fixed4 frag(Output i):SV_Target
            {
                float2 uv=i.uv;
                float key=max(0.0,_HullPose);
                if(_HullPose>=0.0) uv.y=1.0-(4.0+floor(key)*682.0+(1.0-uv.y)*674.0)/2048.0;
                fixed4 c=SampleSpriteTexture(uv);
                if(_HullPose>=0.0 && frac(key)>.001)
                {
                    fixed4 next=SampleSpriteTexture(uv-float2(0,682.0/2048.0));
                    fixed blend=frac(key);
                    fixed a=lerp(c.a,next.a,blend);
                    c.rgb=lerp(c.rgb*c.a,next.rgb*next.a,blend)/max(.001,a);
                    c.a=a;
                }
                c*=i.tint;
                c.a*=saturate(i.above*14);
                fixed red=saturate((c.r-max(c.g,c.b)*1.12)*4);
                float band=saturate(1-abs(i.uv.x-_Pressure)*12);
                c.rgb+=fixed3(.59,.17,.09)*red*band;
                c.rgb=lerp(c.rgb,c.rgb*fixed3(.48,.83,.95)+fixed3(.012,.045,.062),saturate(1-i.above*5));
                return fixed4(c.rgb*c.a,c.a);
            }
            ENDCG
        }
    }
}
