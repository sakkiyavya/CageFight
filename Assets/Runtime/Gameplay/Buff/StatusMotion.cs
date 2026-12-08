using UnityEngine;
using Mark=StatusEngravings.Mark;

// Motifs are drawn in body space. Skill logic supplies reapplication, hit and release times.
internal sealed partial class StatusMotion
{
    readonly CelBrush pen;
    static Vector2 V(float x,float y)=>new Vector2(x,y);
    static Color C(int value)=>CelBrush.ColorOf(value);
    static readonly Color red=C(0xc23731), flame=C(0xff8037), gold=C(0xffca5b), paper=C(0xfff2cf),
        iron=C(0x3c5971),blue=C(0x85c5df),ice=C(0xd5fcf4),turq=C(0x48d4c8),
        charcoal=C(0x302738),plum=C(0x594365),violet=C(0x9460cc),orchid=C(0xe4a2ed),
        green=C(0x40b379),mint=C(0xbafbb1),ochre=C(0x99713d),amber=C(0xf7b64b),
        wine=C(0x6f2438),coral=C(0xfc6d5e),dusk=C(0x68634b);
    float age,t,impact,drag;
    static float Loop(float a)=>Mathf.Repeat(a,1);
    static float Sat(float a)=>Mathf.Clamp01(a);
    static float Env(float p)=>Sat(p*10)*Sat((1-p)*5);
    static float R(float i)=>CelBrush.Hash(i);
    static Vector2 D(float a)=>CelBrush.Polar(a);
    static float Sin(float a)=>Mathf.Sin(a);
    static float Ease(float a)=>a*a*(3-2*a);
    public StatusMotion(SpellVfxMesh m){pen=new CelBrush(m);}
    public void Draw(Mark m,float pulse,float now,float alpha,Bounds b,float h,float face,float lag,float contact,int guardLayers)
    {
        age=pulse;t=now;impact=contact;drag=lag;
        pen.Place(new Vector3(b.center.x,b.min.y,b.center.z),h,face,alpha);
        switch(m){
        case Mark.Anger:Fire();break;
        case Mark.Rage:Wind();break;
        case Mark.Precision:Focus();break;
        case Mark.Concentration:Spiral(false);break;
        case Mark.Courage:Lift(false);break;
        case Mark.Guard:Guard(guardLayers);break;
        case Mark.Heal:Lift(true);break;
        case Mark.Nightmare:Siphon();break;
        case Mark.Force:Push();break;
        case Mark.BorrowedLife:Souls();break;
        case Mark.Resin:Tar();break;
        case Mark.Decay:Decay();break;
        case Mark.Fear:Fear();break;
        case Mark.Wound:Scar(false);break;
        case Mark.Trauma:Scar(true);break;
        case Mark.Crystal:Amethyst();break;
        case Mark.Growth:Dust();break;
        }
    }
    void Fire()
    {
        float flare=Sat(1-age/.5f);
        for(int i=0;i<3;i++){
            float side=i==1?1:-1, p=Loop(t*(.87f+.16f*i)+i*.39f);
            float rise=Ease(p), lift=.115f+rise*rise*(i==0?.20f:.29f);
            float mass=Env(p)*(.65f+.35f*Sin(p*Mathf.PI))*(i==0?1.12f:i==1?.55f:.32f);
            float width=(.47f+.11f*flare)*mass;
            Vector2 root=V(side*(.15f+rise*.09f)+.042f*Sin(6*p+i),lift);
            if(i==0){
                float end=Sat(p*1.88f+.10f),start=Sat(p*1.85f-.83f);
                pen.Stroke(V(.14f,.105f),V(.02f,.035f),root+V(-.11f,.06f),root+V(-.08f,.20f),
                    .040f*mass,red,.89f,.72f,start,end,16);
                pen.Stroke(V(.09f,.115f),V(-.02f,.07f),root+V(-.10f,.07f),root+V(-.09f,.20f),
                    .017f*mass,flame,.91f,.72f,start,end,16);
            }
            pen.Light(root+V(0,.12f*mass),width*.64f,flame,mass*.26f);
            pen.Cel(p<.55f?0:1,root,side*width,(.41f+.33f*p)*mass,
                side*(.20f-p*.34f),.28f,8*p+i,red,flame,gold);
            if(p>.53f){float q=(p-.53f)/.47f;Vector2 tip=root+V(.13f*side,.23f+.20f*q);
                pen.Dart(tip,V(.047f*side,.09f*(1-q)),.02f,.015f*(1-q),gold,Env(q));}
        }
        float snap=Sat(1-age/.16f);
        pen.Cel(4,V(-.18f,.21f),-.36f*snap,.32f*snap,-.23f,.11f,age*15,blue,ice,paper,snap);
    }
    void Wind()
    {
        for(int i=0;i<5;i++){
            float p=Loop(t*(1.55f+.16f*i)+R(i)),y=.18f+R(i+6)*.60f;
            Vector2 a=V(.24f,y+.06f),d=V(-.69f,y-.12f);
            float st=Sat(p*1.72f-.61f),end=Sat(p*1.80f+.08f);
            pen.Stroke(a,V(.06f,y+.09f),V(-.35f,y-.17f),d,i==0?.036f:.018f,i%2==0?coral:gold,Env(p),.76f,st,end);
        }
    }
    void Focus()
    {
        float p=Loop(age*.98f),q=Ease(p);Vector2 aim=V(.24f,.64f);
        for(int j=0;j<4;j++){
            float ang=j*1.57f+.30f;
            Vector2 dir=D(ang),n=D(ang+1.57f),a=aim+dir*.48f+n*.12f;
            float st=Sat(q*1.20f-.20f),end=Sat(q*1.35f+.09f);
            pen.Stroke(a,aim+dir*.31f+n*.16f,aim+dir*.11f,aim,.015f,j%2==0?turq:ice,Env(p),.74f,st,end);
        }
        float glint=Sat(1-Mathf.Abs(p-.77f)/.21f);
        pen.Flash(aim,.15f*glint,.13f,turq,ice,glint);
    }
    void Spiral(bool phantom)
    {
        for(int j=0;j<3;j++){
            float p=Loop(t*(phantom?.82f:1.04f)+j*.333f);
            float r=(1-Ease(p))*.28f+.085f,ang=j*2.1f+p*2.7f;
            pen.Roll(V(0,.46f),r,ang,phantom?-3.65f:4.3f,.016f+.018f*(1-p),j==0?orchid:violet,Env(p),.86f);
        }
    }
    internal const int ArmorIndicesPerTrail = 120;
    internal const int GuardIndicesPerSpike = 12;
    static readonly Color OrbitTail = C(0x307dff), OrbitHead = C(0xc6f7ff);

    internal void DrawArmor(Bounds bounds, float height, float now, int layers, float contactAge)
    {
        if (layers <= 0) return;
        pen.Place(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), height, 1f);
        const int steps = 10;
        const float turn = Mathf.PI * 2f;
        float baseRadius = Mathf.Max(.38f, bounds.extents.x / height + .10f);
        float pitch = turn / layers;
        float sweep = Mathf.Min(2.12f, pitch * .78f);
        float flash = Sat(1f - contactAge / .18f);
        float width = Mathf.Lerp(.021f, .010f, Sat((layers - 3f) / 12f));

        for (int i = 0; i < layers; i++)
        {
            float angle = now * 2.45f + i * pitch;
            // A slight radial stagger keeps the bright heads separated in dense stacks.
            float band = layers > 4 ? (i % 3) * .032f : 0f;
            float radius = baseRadius + band;
            Vector2 last = ArmorOrbitPoint(angle - sweep, radius, band);
            Color previous = SpellVfxMesh.Alpha(OrbitTail, 0f);
            float lastWidth = 0f;
            for (int j = 1; j <= steps; j++)
            {
                float u = j / (float)steps;
                Vector2 point = ArmorOrbitPoint(angle - sweep * (1f - u), radius, band);
                float glow = u * u;
                Color tint = SpellVfxMesh.Alpha(Color.Lerp(OrbitTail, OrbitHead, glow), glow * (.86f + .14f * flash));
                float currentWidth = width * u;
                pen.RibbonSegment(last, point, lastWidth, currentWidth, previous, tint);
                last = point;
                previous = tint;
                lastWidth = currentWidth;
            }
            pen.Light(last, width * 3.2f, OrbitTail, .54f + .36f * flash);
            pen.Chip(last, V(width * .92f, 0f), V(0f, width * .92f), OrbitHead);
        }
    }

    static Vector2 ArmorOrbitPoint(float angle, float radius, float band) =>
        V(radius * Mathf.Cos(angle), .50f + (.33f + band * .58f) * Sin(angle));

    void Guard(int layers)
    {
        float z = Sat(impact / .4f), impactFlash = 1 - z;
        float p = Loop(t * .61f);
        float a = .40f + .56f * impactFlash;
        Vector2 low = V(-.01f, .045f), high = V(-.035f, 1.02f);
        Vector2 knee = V(.55f, .14f), shoulder = V(.52f, .85f);
        pen.Stroke(low,knee,shoulder,high,.023f+.032f*impactFlash,iron,a,.46f,.06f,.92f,23);
        pen.Stroke(low,V(.56f,.15f),V(.51f,.84f),high,.011f+.017f*impactFlash,blue,a,.54f,0,.86f,23);
        pen.Stroke(low,V(.57f,.16f),V(.50f,.85f),high,.013f,ice,.85f,.75f,Sat(p-.30f),p,15);
        DrawGuardSpikes(low, knee, shoulder, high, Mathf.Max(0, layers - 1), impactFlash);

        if (impactFlash <= 0f) return;
        pen.Roll(V(.28f,.49f),.08f+.16f*z,-.6f+z*2f,4.6f,.031f*impactFlash,ice,impactFlash,.83f);
        float snap = Sat(1 - impact / .15f);
        pen.Cel(4,V(.25f,.49f),.50f*snap,.46f*snap,-.26f,.15f,impact*22,blue,ice,paper,snap);
        pen.Light(V(.29f,.52f),.22f*snap,blue,.53f*snap);
        Vector2 center = V(.28f,.51f);
        pen.Flash(center,.31f*impactFlash,-.72f,turq,paper,impactFlash);
        for (int i = 0; i < 8; i++)
        {
            Vector2 dir = D((R(i+3)-.45f)*3.1f);
            Vector2 at = center + dir*(.05f+z*(.15f+.34f*R(i))) + V(0,-.17f*z*z);
            pen.Dart(at,dir*(.035f+.12f*impactFlash),.016f,.012f*impactFlash,ice,impactFlash);
        }
    }

    void DrawGuardSpikes(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int count, float flash)
    {
        for (int i = 0; i < count; i++)
        {
            float u = Mathf.Lerp(.19f, .81f, (i + 1f) / (count + 1f)), v = 1f - u;
            Vector2 root = v*v*v*a + 3f*v*v*u*b + 3f*v*u*u*c + u*u*u*d;
            Vector2 tangent = (v*v*(b-a) + 2f*v*u*(c-b) + u*u*(d-c)).normalized;
            Vector2 outward = V(tangent.y, -tangent.x);
            float halfBase = Mathf.Min(.060f, .24f / (count + 1f));
            float length = Mathf.Max(.046f, Mathf.Min(.16f, .58f / (count + 1f)));
            Vector2 tip = root + outward * length;
            Vector2 ridge = root + outward * (length * .29f);
            Vector2 back = root - outward * .013f;
            Color dark = SpellVfxMesh.Alpha(iron, .87f + .13f * flash);
            Color light = SpellVfxMesh.Alpha(Color.Lerp(blue, ice, .52f + flash * .35f), .94f);
            pen.Plate(back - tangent * halfBase, tip, ridge, back, dark);
            pen.Plate(back, ridge, tip, back + tangent * halfBase, light);
        }
    }
    void Lift(bool heal)
    {
        float hot=Sat(1-age/.55f);
        Vector2 meet=V(.035f,.49f);
        for(int i=0;i<4;i++){
            float side=i%2==0?-1:1,p=Loop(t*(heal?1.22f:.78f)+R(i));
            Vector2 a=V(side*(.30f+.09f*R(i)),.075f),b=V(side*.40f,.22f),c=V(side*.13f,.46f);
            Vector2 d=heal?meet:V(side*(.19f+.07f*R(i)),.83f+.15f*R(i));
            Color dark=heal?green:ochre, light=heal?mint:gold;
            float start=Sat(p*1.42f-.41f),end=Sat(p*1.67f+.12f);
            pen.Stroke(a,b,c,d,.030f,dark,.90f,.66f,start,end,15);
            pen.Stroke(a,b+V(.012f,0),c,d,.014f,light,1,.51f,start,end,15);
        }
        if(heal){pen.Light(meet,.20f*hot,mint,.40f*hot);pen.Flash(meet,.245f*hot,.86f,mint,paper,hot);}
    }
    internal void DrawBlind(Bounds bounds, float height, int layers)
    {
        if (layers <= 0) return;
        int outlines = Mathf.Min(layers, 8);
        float size = Mathf.Clamp(height, 1.15f, 2.3f);
        float clearance = (.18f + .027f * outlines) * size;
        pen.Place(new Vector3(bounds.center.x, bounds.max.y + clearance, bounds.center.z), size, 1f);
        for (int i = outlines; i > 0; i--)
        {
            Color line = Color.Lerp(violet, orchid, (i - 1) / 7f);
            EyeContour(.225f + i * .032f, .15f + i * .030f, .010f, line);
        }
        EyeContour(.225f, .15f, .027f, charcoal);
        EyeContour(.225f, .15f, .014f, paper);
        pen.Light(Vector2.zero, .072f, violet, 1f);
        Cross(.031f, charcoal);
        Cross(.017f, ice);
    }

    void EyeContour(float width, float arch, float stroke, Color tint)
    {
        Vector2 left = V(-width, 0), right = V(width, 0);
        pen.Stroke(left, V(-width * .4f, arch), V(width * .4f, arch), right, stroke, tint);
        pen.Stroke(left, V(-width * .4f, -arch), V(width * .4f, -arch), right, stroke, tint);
    }

    void Cross(float width, Color tint)
    {
        pen.Dart(V(-.095f, -.095f), V(.19f, .19f), 0f, width, tint);
        pen.Dart(V(-.095f, .095f), V(.19f, -.19f), 0f, width, tint);
    }

    void Siphon()
    {
        Spiral(true);
        float phase=Loop(t*.89f);float size=.26f*Env(phase);
        pen.Cel(3,V(-.29f+phase*.15f,.34f+.22f*phase),size,size,.55f-phase,.24f,phase*5,plum,violet,orchid);
        for(int i=0;i<3;i++){
            float p=Loop(t*(.78f+.27f*R(i))+R(i+2)),side=i%2==0?-1:1;
            Vector2 end=V(.008f,.46f),a=V(side*(.53f+.13f*R(i)),.27f+R(i)*.55f);
            Vector2 b=a+V(-side*.13f,.18f),c=end+V(side*.18f,-.19f);
            float st=Sat(p*1.42f-.41f),en=Sat(p*1.56f+.12f);
            pen.Stroke(a,b,c,end,.034f,plum,.98f,.80f,st,en,16);
            pen.Stroke(a,b,c+V(0,.012f),end,.012f,orchid,1,.81f,st,en,16);
        }
    }
    void Push()
    {
        float p=Mathf.Min(1,age/.48f);float a=Env(p);
        pen.Cel(5,V(.03f+p*.53f,.46f),(.56f-.28f*p)*a,.24f*a,-.46f,.20f,p*7,ochre,gold,paper,a);
        for(int i=0;i<4;i++){
            float y=.37f+i*.078f;Vector2 from=V(-.11f,y),to=V(.67f+.11f*R(i),y+(i-1.5f)*.075f);
            pen.Stroke(from,V(.15f,y-.08f),V(.44f,y+.042f),to,.019f+.018f*R(i),i==2?paper:amber,a,.70f,Sat(p*1.63f-.61f),Sat(p*1.8f+.06f));
        }
        float idle=Loop(t*.75f);pen.Dart(V(.17f,.48f),V(.12f,.052f),.035f,.013f,amber,Env(idle)*.67f);
    }
    void Souls()
    {
        for(int i=0;i<4;i++){
            float p=Loop(t*(.56f+.15f*R(i))+R(i+3)),side=i%2==0?-1:1;
            Vector2 a=V(side*.13f,.20f),b=V(-side*.29f,.52f),c=V(side*(.34f+.1f*p),.70f);
            Vector2 tip=V(side*.20f,1.06f+.1f*p);
            pen.Stroke(a,b,c,tip,.041f,i%2==0?plum:violet,.84f,.65f,Sat(p*1.4f-.4f),Sat(p*1.5f+.10f),18);
            pen.Stroke(a,b,c+V(.018f,0),tip,.011f,orchid,.91f,.62f,Sat(p*1.4f-.25f),Sat(p*1.5f+.08f),18);
        }
    }
    void Tar()
    {
        for(int i=0;i<4;i++){
            float p=Loop(t*.74f+R(i+6)),x=(i-1.5f)*.099f;
            Vector2 a=V(x-drag*.7f-.08f,.035f),d=V(x+.032f,.10f+.13f*Sin(p*3.14f));
            Vector2 b=a+V(.095f,-.024f),c=d+V(-.053f,-.12f);
            pen.Stroke(a,b,c,d,.026f,ochre,1,.24f,0,1,14);
            pen.Stroke(a,b+V(0,.009f),c,d,.011f,amber,1,.61f,0,1,14);
        }
        pen.Stroke(V(-.43f,.045f),V(-.22f,-.036f),V(.15f,.085f),V(.36f,.008f),.024f,ochre,.91f,.41f);
    }
    void Decay()
    {
        for(int i=0;i<8;i++){
            float p=Loop(t*(.48f+.21f*R(i))+R(i+3));
            Vector2 at=V((R(i+8)-.5f)*.33f-.23f*p+Sin(p*7+i)*.078f,.75f-.68f*p);
            Vector2 v=V(.045f*Sin(p*8+i),-.091f);
            pen.Dart(at,v,.041f*Sin(p*6+i),.018f,i%3==0?ochre:dusk,Env(p));
        }
    }
    void Fear()
    {
        float q=Loop(t*.93f);
        pen.Stroke(V(-.085f,.57f),V(-.28f,.51f),V(-.38f,.87f),V(-.62f,.72f),
            .033f,plum,.82f,.40f,Sat(q*1.47f-.46f),Sat(q*1.67f+.09f),18);
        for(int i=0;i<4;i++){
            float p=Loop(t*.72f+R(i+9)),side=i%2==0?-1:1;
            Vector2 at=V(side*(.13f+.33f*p),.47f+.35f*p);
            float r=.34f*(.44f+.78f*Sin(p*Mathf.PI));
            pen.Cel(p<.60f?2:3,at,r*side,r*.84f,side*(p-.45f)*.7f,
                .27f,p*5f,plum,violet,orchid,Env(p)*.94f);
        }
    }
    void Scar(bool magic)
    {
        Color deep=magic?C(0x234c39):wine,lit=magic?mint:coral;
        float z=Sat(1-impact/.24f);Vector2 a=V(-.13f,.65f),d=V(.04f,.29f);
        pen.Stroke(a,V(.02f,.59f),V(-.085f,.44f),d,.026f,deep,1,.34f);
        pen.Stroke(a,V(.018f,.57f),V(-.067f,.44f),d,.009f+.008f*z,lit,.73f+.27f*z,.51f);
        pen.Stroke(V(-.04f,.48f),V(.02f,.49f),V(.06f,.48f),V(.087f,.53f),.009f,lit,.83f,.31f);
        for(int i=0;i<3;i++){
            float p=Loop(t*(magic?.71f:.57f)+R(i));
            Vector2 q=d+V(Sin(p*4+i)*.045f,magic?p*.18f:-.19f*p*p);
            pen.Dart(q,V(.015f,(magic?.07f:.05f)*(1-.45f*p)),.017f,.013f,magic?green:wine,Env(p));
        }
        if(z>0)pen.Light(V(-.04f,.50f),.12f*z,lit,.35f*z);
        if(z>0)pen.Flash(V(-.044f,.49f),.15f*z,-.71f,lit,paper,z);
    }
    void Amethyst()
    {
        // Veins climb outwards on different beats, and then hold in silhouette.
        // Broad curved faces have a dark body, a narrow chipped edge and interior air.
        for(int i=0;i<5;i++){
            float s=i%2==0?-1:1, g=Ease(Sat((age-.027f*i)/(.30f+.08f*R(i))));
            Vector2 a=V((i-2)*.064f,.045f),tip=a+V(s*(.13f+.15f*R(i+2)),.23f+.30f*R(i+4))*g;
            Vector2 v=tip-a,n=V(-v.y,v.x).normalized;
            pen.Stroke(a,a+v*.28f+n*.028f,a+v*.72f-n*.018f,tip,.058f*g,plum,1,.35f);
            pen.Stroke(a+n*.012f,a+v*.40f+n*.027f,a+v*.67f,tip,.035f*g,violet,.94f,.40f);
            pen.Stroke(a+v*.17f,a+v*.43f+n*.030f,a+v*.81f+n*.013f,tip,.009f*g,orchid,.96f,.50f);
            if(i==3){float flash=Mathf.Pow(Sat(Sin(t*3.4f)),9);pen.Flash(tip,.075f*flash,.74f,orchid,paper,flash);}
        }
    }
    void Dust()
    {
        float p=Sat(age/.55f);if(p>=1)return;
        for(int i=0;i<5;i++){
            float s=i%2==0?-1:1;Vector2 q=V(s*(.13f+p*(.23f+.17f*R(i))),.08f+.095f*Sin(p*3.14f)*R(i+4));
            float r=(.11f+.10f*p)*Env(p);
            pen.Cel(p<.68f?2:3,q,s*r,r*.62f,s*(.20f-p*.45f),.18f,p*6,ochre,amber,gold,Env(p)*.82f);
            pen.Dart(q,V(s*.071f,.026f),.016f,.009f,gold,Env(p)*.74f);
        }
    }
}
