using UnityEngine;

// All geometry here is flat ink. The two sides of a stroke meet at both ends;
// moving the start and end independently lets a painted shape pull into threads.
internal sealed class CelBrush
{
    readonly SpellVfxMesh mesh;
    Vector3 basePoint;
    float height, direction;
    internal float opacity;
    internal CelBrush(SpellVfxMesh mesh){this.mesh=mesh;}
    internal void Place(Vector3 foot,float h,float face,float alpha=1){basePoint=foot;height=h;direction=face;opacity=alpha;}
    static Vector2 V(float x,float y)=>new Vector2(x,y);
    static Vector2 Normal(Vector2 p)=>new Vector2(-p.y,p.x).normalized;
    Vector3 W(Vector2 p)=>basePoint+new Vector3(p.x*height*direction,p.y*height,0);
    internal static Color ColorOf(int c)=>new Color((c>>16&255)/255f,(c>>8&255)/255f,(c&255)/255f);
    internal static float Hash(float n)=>Mathf.Repeat(Mathf.Sin(n*47.43f+8.27f)*635.73f,1f);
    internal static Vector2 Polar(float a)=>V(Mathf.Cos(a),Mathf.Sin(a));
    static Vector2 Cubic(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float t)
    {float u=1-t;return u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;}
    internal void Cel(int id,Vector2 at,float width,float tall,float angle,float warp,float phase,
        Color shadow,Color mid,Color light,float alpha=1)
    {
        if(Mathf.Abs(width)<.001f||Mathf.Abs(tall)<.001f||alpha<.005f)return;
        Vector2 x=Polar(angle)*width,y=Polar(angle+Mathf.PI*.5f)*tall;
        Vector3 origin=W(at);
        foreach(var part in DrawnContour.Get(id)){
            Color col=part.tone==0?shadow:part.tone==1?mid:light;col.a=alpha*opacity;
            mesh.DrawCel(part,origin,new Vector3(x.x*direction,x.y)*height,
                new Vector3(y.x*direction,y.y)*height,warp,phase,col);
        }
    }
    internal void Plate(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
    {
        tint.a *= opacity;
        mesh.TexturedQuad(W(a), W(b), W(c), W(d), 0, 1, 0, 1, tint);
    }

    internal void Chip(Vector2 center, Vector2 right, Vector2 up, Color tint) =>
        Plate(center - right, center + up, center + right, center - up, tint);

    internal void RibbonSegment(Vector2 from, Vector2 to, float fromWidth, float toWidth, Color start, Color end)
    {
        start.a *= opacity;
        end.a *= opacity;
        mesh.Strip(W(from), W(to), height * fromWidth, height * toWidth, start, end);
    }

    internal void Light(Vector2 p,float radius,Color tint,float alpha)
    {
        tint.a=alpha*opacity;
        mesh.Glow(W(p),height*radius,height*radius*.82f,tint);
    }
    internal void Stroke(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float thick,Color tint,
        float alpha=1,float head=.46f,float start=0,float end=1,int steps=12,float bias=.16f)
    {
        if(end-start<.001f||thick<.0001f||alpha<=0)return;
        tint.a=alpha*opacity;
        Vector2 prevL=default,prevR=default;
        for(int j=0;j<=steps;j++){
            float q=j/(float)steps,t=Mathf.Lerp(start,end,q),u=1-t;
            Vector2 center=Cubic(a,b,c,d,t);
            Vector2 normal=Normal((b-a)*(u*u)+(c-b)*(2*u*t)+(d-c)*(t*t));
            float k=q<head?q/head:(1-q)/(1-head);
            float size=thick*k*(2-k);
            Vector2 left=center+normal*(size*(1+bias)),right=center-normal*(size*(1-bias));
            if(j>0)mesh.TexturedQuad(W(prevL),W(prevR),W(right),W(left),0,1,0,1,tint);
            prevL=left;prevR=right;
        }
    }
    internal void Dart(Vector2 a,Vector2 v,float bend,float w,Color c,float alpha=1)
    {
        Vector2 n=Normal(v)*bend;
        Stroke(a,a+v*.32f+n,a+v*.75f+n*.5f,a+v,w,c,alpha,.24f,0,1,7);
    }
    internal void Flash(Vector2 p,float s,float ang,Color hot, Color pale,float alpha)
    {
        if(s<=.002f||alpha<=0)return;
        for(int j=0;j<4;j++){
            Vector2 v=Polar(ang+j*Mathf.PI*.5f)*s*(j==0?1:j==2?.72f:.43f);
            Dart(p-v*.10f,v,j%2==0?s*.045f:0,s*.108f,hot,alpha);
            Dart(p,v*.73f,0,s*.042f,pale,alpha);
        }
    }
    // An open spiral with a fat crest and a torn tip (never a shaded sphere).
    internal void Roll(Vector2 at,float radius,float angle,float coiling,float thick,Color c,float alpha,float flatten=1f)
    {
        if(radius<=.001f||alpha<=0)return;
        Vector2 prevL=default,prevR=default;
        c.a=opacity*alpha;
        const int steps=22;
        for(int j=0;j<=steps;j++){
            float t=j/(float)steps,theta=angle+coiling*t, r=radius*(1f-.78f*t);
            Vector2 dir=Polar(theta);
            float scallop=1f+.10f*Mathf.Sin(t*18.6f+angle)*Mathf.Sin(t*Mathf.PI);
            Vector2 center=at+V(dir.x,dir.y*flatten)*r*scallop;
            float sw=thick*Mathf.Pow(Mathf.Max(0,Mathf.Sin(t*Mathf.PI)),.82f)*(1.28f-.72f*t);
            Vector2 span=V(dir.x,dir.y*flatten)*sw;
            Vector2 left=center+span,right=center-span*.72f;
            if(j>0)mesh.TexturedQuad(W(prevL),W(prevR),W(right),W(left),0,1,0,1,c);
            prevL=left;prevR=right;
        }
    }
    internal void Fork(Vector2 root,float x,float y,float phase,float a,Color under,Color light)
    {
        Vector2 v1=root+V(x*.54f+.035f*Mathf.Sin(phase),y*.36f);
        Vector2 v2=v1+V(-x*.33f,y*.03f);
        Vector2 v3=root+V(x,y);
        for(int layer=0;layer<2;layer++){
            float w=layer==0?.019f:.0065f;
            Color ink=layer==0?under:light;
            Stroke(root,root+V(x*.25f,y*.08f),v1+V(-.02f,-.005f),v1,w,ink,a,.61f);
            Stroke(v1,v1+V(-x*.15f,.015f),v2,v2,w*.82f,ink,a);
            Stroke(v2,v2+V(x*.21f,y*.08f),v3+V(-x*.24f,-y*.02f),v3,w*.78f,ink,a,.31f);
        }
        Stroke(v1,v1+V(.09f,-.014f),v1+V(.075f,.08f),v1+V(.14f,.057f),.005f,light,a*.82f);
    }
}
