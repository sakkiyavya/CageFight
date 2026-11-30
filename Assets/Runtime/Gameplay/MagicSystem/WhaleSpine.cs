using UnityEngine;

// Positions run from the fluke through the tailstock and chest to the nose.
// Units are fractions of the shot width and height, independent of texture resolution.
internal sealed class WhaleSpine
{
    static readonly float[] Times = {0f,.29f,.70f,1.05f,1.32f,1.62f,1.84f,2.00f,2.14f,2.38f};
    static readonly Vector2[,] Drawing =
    {
        {new(-.98f,-.25f),new(-.86f,-.25f),new(-.72f,-.24f),new(-.57f,-.24f),new(-.42f,-.19f),new(-.30f,-.15f),new(-.18f,-.10f)},
        {new(-.89f,-.18f),new(-.73f,-.18f),new(-.56f,-.15f),new(-.40f,-.10f),new(-.26f,-.015f),new(-.13f,.10f),new(.01f,.21f)},
        {new(-.52f,-.095f),new(-.40f,-.015f),new(-.24f,.12f),new(-.08f,.29f),new(.09f,.37f),new(.26f,.37f),new(.40f,.30f)},
        {new(-.46f,.01f),new(-.34f,.16f),new(-.18f,.36f),new(.005f,.46f),new(.19f,.42f),new(.33f,.24f),new(.42f,.065f)},
        {new(-.36f,.18f),new(-.24f,.345f),new(-.07f,.49f),new(.105f,.445f),new(.26f,.25f),new(.35f,.015f),new(.40f,-.22f)},
        {new(-.12f,.48f),new(.025f,.52f),new(.15f,.39f),new(.23f,.15f),new(.255f,-.10f),new(.29f,-.34f),new(.34f,-.55f)},
        {new(.09f,.46f),new(.19f,.40f),new(.235f,.20f),new(.23f,-.005f),new(.235f,-.26f),new(.245f,-.50f),new(.28f,-.70f)},
        {new(.13f,.06f),new(.19f,.085f),new(.21f,-.095f),new(.23f,-.27f),new(.24f,-.48f),new(.25f,-.65f),new(.28f,-.82f)},
        {new(.135f,.10f),new(.19f,.115f),new(.215f,-.10f),new(.23f,-.31f),new(.24f,-.53f),new(.25f,-.72f),new(.28f,-.88f)},
        {new(.16f,-.27f),new(.19f,-.22f),new(.215f,-.30f),new(.23f,-.43f),new(.24f,-.61f),new(.25f,-.80f),new(.28f,-.96f)}
    };
    const int Last = 6, Columns = 48;
    readonly Vector2[] joints = new Vector2[Last+1];
    readonly Vector3[] upper = new Vector3[Columns+1], lower = new Vector3[Columns+1];
    internal Vector3 Socket { get; private set; }
    internal Vector3 Shoulder { get; private set; }

    internal void Draw(SpellVfxMesh mesh, float age, float originX, float floor, float width,
        float height, float sign, float crossSection, float opening, float aspect)
    {
        int next = 1;
        while(next<Times.Length-1 && age>Times[next]) next++;
        int prev=next-1, before=Mathf.Max(0,prev-1), after=Mathf.Min(Times.Length-1,next+1);
        float dt=Times[next]-Times[prev], t=Mathf.Clamp01((age-Times[prev])/dt);
        for(int i=0;i<=Last;i++)
        {
            Vector2 a=Drawing[prev,i], b=Drawing[next,i];
            Vector2 m=(b-Drawing[before,i])*(dt/(Times[next]-Times[before]));
            Vector2 n=(Drawing[after,i]-a)*(dt/(Times[after]-Times[prev]));
            Vector2 p=Hermite(a,b,m,n,t);
            joints[i]=new Vector2(originX+sign*p.x*width,floor+p.y*height);
        }
        Socket=Sample(.128f);
        Shoulder=Sample(.67f);
        mesh.Begin();
        // Clip the side-view tail back to its bearing as the front-view flukes open on that same joint.
        float trim=.131f*opening, naturalHeight=width*crossSection*aspect;
        for(int i=0;i<=Columns;i++)
        {
            float u=Mathf.Lerp(trim,1f,i/(float)Columns);
            Vector2 p=Sample(u);
            Vector2 tangent=(Sample(Mathf.Min(1,u+.004f))-Sample(Mathf.Max(0,u-.004f))).normalized;
            Vector2 normal=new Vector2(-tangent.y,tangent.x)*sign;
            // Spine on the original side cel passes through both large visible axle bearings.
            float center=Mathf.Lerp(.617f,.52f,Mathf.Sin(Mathf.PI*u));
            lower[i]=p-normal*(naturalHeight*center);
            upper[i]=p+normal*(naturalHeight*(1-center));
        }
        Color ink=SpellVfxMesh.Alpha(Color.white,1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.93f,2.04f,age)));
        for(int i=0;i<Columns;i++)
        {
            float u=Mathf.Lerp(trim,1,i/(float)Columns), v=Mathf.Lerp(trim,1,(i+1f)/Columns);
            mesh.TexturedQuad(lower[i],upper[i],upper[i+1],lower[i+1],u,v,0,1,ink);
        }
        mesh.Submit();
    }
    Vector2 Sample(float u)
    {
        float f=u*Last;
        int a=Mathf.Min(Last-1,(int)f), b=a+1;
        Vector2 m=a==0 ? joints[b]-joints[a] : (joints[b]-joints[a-1])*.5f;
        Vector2 n=b==Last ? joints[b]-joints[a] : (joints[b+1]-joints[a])*.5f;
        return Hermite(joints[a],joints[b],m,n,f-a);
    }
    static Vector2 Hermite(Vector2 a,Vector2 b,Vector2 m,Vector2 n,float t)
    {
        float t2=t*t,t3=t2*t;
        return (2*t3-3*t2+1)*a+(t3-2*t2+t)*m+(-2*t3+3*t2)*b+(t3-t2)*n;
    }
}
