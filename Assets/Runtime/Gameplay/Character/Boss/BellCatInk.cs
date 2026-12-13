using UnityEngine;
using static UnityEngine.Mathf;
using static BellCatBrush;
using Act = BellCatEncounter.Action;

/// <summary>钟魁的笔势。动作时间驱动笔头、飞墨和重力，战斗与图鉴共用震地分镜。</summary>
internal sealed class BellCatInk
{
    const float Tau = PI*2;
    static readonly Color Ink = Tint(0x1d101e), Lacquer = Tint(0x8c1321), Red = Tint(0xed3823),
        Orange = Tint(0xff802b), Gold = Tint(0xffc154), Paper = Tint(0xfff3c6),
        Night = Tint(0x11193c), Blue = Tint(0x2861b8), Jade = Tint(0x29ccdc), Ice = Tint(0xc1ffff);
    internal readonly BellCatBrush back = new();
    internal readonly BellCatBrush front = new();

    static float Ramp(float a, float b, float t) => SmoothStep(0,1,InverseLerp(a,b,t));
    static float Window(float t, float a, float b, float c, float d) => Ramp(a,b,t)*Ramp(d,c,t);
    static Vector2 Up(float h) => V(0,h);
    static Vector2 Orbit(float a, float r, float depth) => V(Cos(a)*r,Sin(a)*r*depth);

    internal void Begin() { back.Clear(); front.Clear(); }

    internal void Atmosphere(Act state, float t, Vector2 center, Vector2 extent)
    {
        bool cold = state==Act.Echo, last = state==Act.Ultimate;
        float length = cold ? 3.3f : last ? 4.38f : 2.35f;
        float a = Window(t,0,.72f,length-.8f,length);
        if (a < .001f) return;
        Vector2 dx = V(extent.x, -extent.y);
        back.Quad(center-extent,center-dx,center+extent,center+dx,
            Fade(cold ? Night : Ink, a*(last || cold ? .69f : .37f)));
        back.Oval(V(3,2.4f),14,9,Fade(cold ? Blue : Red,.36f*a),true);
        for (int i=0; i<46; i++)
        {
            float u = Repeat(t*(.24f+.35f*R(i+64)) + R(i),1);
            float x = (R(i+131)-.5f)*26+2+Sin(5*u+i)*.87f;
            Vector2 p = V(x,12*u-.7f);
            float s = (.06f+.21f*R(i+184))*Sin(PI*u);
            back.Chip(p,D(i+t*2.4f)*s,s*.24f,Fade(cold ? Ice : Gold,.76f*a));
        }
    }

    internal void Shadow(float lift)
    {
        float scale = 1-lift*.11f;
        back.Oval(Vector2.zero,4.65f*scale,.61f,Fade(Ink,.69f*scale),true);
        back.Oval(V(0,-.02f),3.85f*scale,.34f,Fade(Ink,.89f*scale),true);
    }

    internal void Step(Vector2 foot, float age)
    {
        if (age >= .38f) return;
        float u = age/.38f;
        for (int i=0;i<8;i++)
        {
            float r = (.06f+.28f*R(i+10))*(1-u*u);
            var p = foot + V((R(i)-.85f)*(u*2+.4f), u*(1-u)*R(i+70)*2);
            back.Oval(p,r*1.55f,r,Fade(Tint(0xf1c381),.48f*(1-u)),true);
            back.Chip(p,D(i+u*5)*r*.52f,r*.18f,Fade(Ink,.75f*(1-u)));
        }
    }

    internal void ActFrame(Act action, float t, Vector2 target, Vector2 clapper)
    {
        switch(action)
        {
            case Act.Swipe: Swipe(t,false); break;
            case Act.Pounce: Swipe(t,true); break;
            case Act.Slam: Slam(t,target,8); break;
            case Act.Echo: Echo(t); break;
            case Act.Ultimate: Finale(t,target); break;
        }
        if (action < Act.Slam || (action==Act.Ultimate && t>=3.92f)) return;
        bool cold = action==Act.Echo;
        float end = cold ? 3.3f : action==Act.Slam ? 2.4f : 3.92f;
        float a = Window(t,0,.38f,end-.45f,end);
        float s = .54f+.14f*Sin(15*t);
        Color c = cold ? Jade : Gold;
        front.Flash(clapper,a*s,t*2.5f,c,cold ? Ice : Paper);
        front.Arc(clapper,s*1.13f,s*.94f,t*9,4.9f,.037f,Fade(c,a));
        for(int i=0;i<8;i++)
        {
            float u=Repeat(t*1.7f+R(i),1);
            front.Chip(clapper + D(i*2.4f+t)*(.36f+u*1.13f), D(i*2.4f+t)*.13f,.036f,Fade(c,a*Sin(PI*u)));
        }
    }

    // 纸屑、墨滴分两批弹出。种子固定，每一片的自转、风阻、重力与寿命独立。
    void Scatter(Vector2 origin, float age, float radius, float life, int count, int seed, bool cold = false)
    {
        if (age<0 || age>life*1.2f) return;
        for(int i=0;i<count;i++)
        {
            int k = seed+i*11;
            float u=(age-life*.15f*R(k))/(life*(.46f+.54f*R(k+1)));
            if(u<0 || u>=1) continue;
            float a=R(k+2)*3.81f-.33f;
            float dist=radius*(.32f+.73f*R(k+3));
            float x=Cos(a)*dist*(1-(1-u)*(1-u));
            float y=(Sin(a)*u-.85f*u*u)*dist*1.46f;
            var p=origin+V(x,y);
            if(p.y<-.35f) continue;
            float s=(.044f+.18f*R(k+4))*(1-u*u);
            Color col=i%4==0 ? Ink : i%4==1 ? (cold?Blue:Red) : i%4==2 ? (cold?Jade:Gold) : (cold?Ice:Paper);
            var axis = D(a+u*(4+7*R(k+5)));
            front.Chip(p,axis*s,s*(.2f+.32f*Abs(Sin(i+11*u))),col);
            if(i%5==1)front.Chip(p-axis*.27f,N(axis)*s*.54f,s*.18f,Ink);
        }
    }

    void Swipe(float t, bool low)
    {
        float hit=t-.75f;
        float charge=Window(t,.27f,.56f,.65f,.8f);
        float u=Ramp(.33f,.65f,t);
        Vector2 paw=low ? V(1.55f+u*.61f,1.09f+u*.81f) : V(2.08f+1.26f*u,4.13f+1.61f*u);
        front.Flash(paw,charge*.92f,2.7f*t,Red,Paper);
        for(int j=0;j<12 && charge>0;j++)
        {
            float f=Repeat(2.4f*t+R(j),1);
            var dir=D(j*2.41f+t);
            front.Chip(paw+dir*(1-f)*1.9f,dir*(.1f+.16f*f),.043f,Fade(Gold,charge*Sin(PI*f)));
        }
        if (hit<-.19f || hit>.64f) return;
        for(int i=0;i<3;i++)
        {
            float k=i-1;
            float h=hit-i*.019f;
            float to=Ramp(-.18f,.116f,h), from=Ramp(-.036f,.37f,h);
            if(to-from<.004f)continue;
            // 三股笔锋分时离爪。低扑贴地外翻，横扫由上方劈向落点。
            Vector2 a=low ? V(.53f,1.15f+.41f*k) : V(2.92f,5.53f+.41f*k);
            Vector2 b=low ? V(3.1f,-.48f+.36f*k) : V(4.77f,5.34f+.34f*k);
            Vector2 c=low ? V(5.54f,.39f+.55f*k) : V(6.77f+.52f*k,2.57f);
            Vector2 d=low ? V(7.21f+.5f*k,3.68f+.6f*k) : V(5.15f+.48f*k,.05f);
            Cut(a,b,c,d,from,to,(.34f-.051f*k)*(1-from*.68f),i);
        }
        var at=low?V(4.92f,1.18f):V(5.08f,2.1f);
        float impact=Window(hit,-.04f,.012f,.045f,.24f);
        front.Flash(at,1.63f*impact,low?.34f:1.21f,Orange,Paper);
        float flick=Window(hit,-.164f,-.059f,.112f,.249f);
        for(int j=0;j<3;j++)
        {
            float y=5.84f-4.28f*Ramp(-.155f,.19f,hit)+.24f*(j-1);
            Vector2 grip=low?V(2.8f,.79f+j*.27f):V(3.47f+.43f*Ramp(-.14f,0,hit),y);
            Vector2 hook=low?V(4.88f+j*.42f,1.42f+j*.06f):V(5.21f+.29f*(j-1),y-.71f);
            front.Stroke(grip,grip+V(.85f,.29f),hook+Up(low?-.84f:.52f),hook,.112f*flick,Red,0,1,12,.72f);
            front.Stroke(grip,grip+V(.74f,.34f),hook+Up(low?-.84f:.52f),hook,.039f*flick,Paper,0,1,10);
        }
        for(int j=0;j<52 && flick>0;j++)
        {
            float v=R(81+j);
            float q=hit+.17f-v*.236f;
            if(q<0 || q>.35f) continue;
            Vector2 src=low?V(1+6*v,1+8*v*(v-.67f)):V(2.79f+3.11f*Sin(1.74f*v),5.53f-4.73f*v*v);
            Vector2 d=D(R(j+77)*Tau);
            var pos=src+d*(.51f+q*(3+4*R(j))) - Up(10*q*q);
            float size=(1-q/.35f)*(.054f+.114f*R(j+44));
            front.Chip(pos,d*size,size*.43f,Fade(j%3==0?Ink:j%3==1?Paper:Gold,flick));
        }
        Scatter(at,hit,3.43f,.53f,51,low?721:111);
        if(hit>0 && hit<.44f)
        {
            float f=hit/.44f;
            for(int i=0;i<9;i++)
            {
                float a=R(i*12);
                Vector2 slip=V((low?-1:1)*(1.6f+3*f+a),.05f+.32f*a);
                back.Stroke(slip,slip+Up(f*a),slip+V(-1.2f,1.7f*f*a),slip+V(-1.7f,1.2f*f),
                    .12f*(1-f),i%2==0?Ink:Gold,0,1,7);
            }
        }
    }

    void Cut(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float from,float to,float w,int id)
    {
        Vector2 off=N((d-a).normalized)*w;
        front.Stroke(a,b,c,d,w*1.16f,Ink,from,to,27,.54f);
        front.Stroke(a,b+off*.7f,c+off*.53f,d,w*.79f,id==1?Orange:Red,from,to,24,.51f);
        front.Stroke(a,b-off*.4f,c-off*.63f,d,w*.45f,Paper,from,to,28,.41f);
        for(int i=0;i<8;i++)
        {
            float x=Lerp(from,to,R(i*4+id)*.82f);
            Vector2 v=off*((i%2==0?1:-1)*(.85f+R(i+10+id)*1.42f));
            front.Stroke(a+v*.81f,b+v,c+v,d+v,.013f+.047f*R(i*7),
                i%3==0?Ink:i%3==1?Gold:Paper,x,Min(x+.41f,to),9,.82f);
        }
    }

    internal void Slam(float t, Vector2 target, float radius)
    {
        Quake(t-1.15f,target,radius,.59f,1.15f,0);
    }

    // 预警外沿始终对应命中椭圆，内层收向拳头。震波的前缘与战斗扫描同速。
    void Quake(float age, Vector2 p, float radius, float travel, float charge, int beat)
    {
        if (age < -charge || age > travel+.67f) return;
        bool last=beat==3;
        float power=beat==0?1:beat==1?.77f:beat==2?1.08f:1.39f;
        float f=Clamp01(1+age/charge);
        float r=radius;
        if(age<.17f)
        {
            float alpha=Ramp(0,.21f,f)*Ramp(.17f,0,age);
            back.opacity=alpha;
            back.Oval(p,r,r*.5f,Fade(Lacquer,.35f+.3f*f),true);
            float angle=age*2.8f+f*f*2.6f;
            for(int j=0;j<3;j++)
            {
                float a=angle+Tau*j/3;
                back.Arc(p,r,.5f*r,a,2.18f,.072f,Ink,24);
                back.Arc(p,r,.5f*r,a,2.18f,.038f,Gold,24);
                back.Arc(p,r*.92f,.46f*r,-a,1.75f,.111f,Red,18,0,.61f);
                back.Arc(p,r*.911f,.455f*r,-a+.04f,1.23f,.035f,Paper);
                float inner=r*(.86f-.78f*f*f);
                back.Arc(p,inner,.5f*inner,a*1.4f+j*1.257f,1.82f,.053f+.072f*f,Orange,22,0,.8f);
            }
            for(int j=0;j<24;j++)
            {
                float a=Tau*j/24 + .29f*angle;
                Vector2 hub = Orbit(a,r,.5f);
                Vector2 x = p+hub*.84f;
                bool chime=j%3==0;
                back.Chip(x,hub*(chime?.089f:.031f),chime?.125f:.052f,chime?Gold:Paper);
                if(chime)back.Chip(x,hub*.04f,.057f,Ink);
            }
            back.opacity=1;
            Charge(age,f,p,power,last);
        }
        if(age<0)return;
        float wave=Clamp01(age/travel);
        float fade=Ramp(travel+.44f,travel*.84f,age);
        float edge=r*wave;
        float angle0=age*4.45f;
        // 远沿在身后，近沿跨过脚边。裂缝沿波前展开后从根部收回。
        back.Oval(p,edge,edge*.5f,Fade(Red,.4f*fade),true);
        for(int i=0;i<13;i++)
        {
            float a=i*Tau/13+R(i+99)*.38f;
            Vector2 v=Orbit(a,r*(.6f+.42f*R(i+21)),.5f);
            Vector2 b=v*.45f+N(v)*.09f,c=v*.63f-N(v)*.16f;
            float from=Ramp(travel*.8f,travel+.52f,age);
            back.Stroke(p,p+b,p+c,p+v,.079f*power,Ink,from,wave,10,.95f);
            back.Stroke(p,p+b,p+c,p+v,.028f*power,Gold,from,wave,10);
        }
        for(int k=0;k<2 && fade>0;k++)
        {
            var g=k==0?back:front;
            float arc=k==0?0:PI;
            float w=(.076f+.128f*(1-wave))*power*fade*Ramp(0,.17f,wave);
            g.Arc(p,edge,edge*.5f,arc,PI,w*2.06f,Ink,52,0,.49f);
            g.Arc(p,edge,edge*.5f,arc,PI,w*1.37f,Red,44,0,.57f);
            g.Arc(p,edge,edge*.5f,arc,PI,w*.62f,Paper,42,0,.24f);
            for(int j=0;j<7;j++)
            {
                float u=Repeat(j*.149f+age*.47f,1);
                float rr=edge*(.97f-.28f*R(j+21));
                g.Arc(p,rr,rr*.5f,arc+PI*u,Min(PI*(1-u),.27f+.47f*R(j+6)),w*.78f,
                    j%3==0?Orange:Gold,10,0,.84f);
            }
        }
        float flash=Ramp(.33f,0,age);
        front.Oval(p,r*.86f*flash,3.9f*flash,Fade(Orange,.83f*flash),true);
        front.Flash(p+Up(.34f),flash*2.22f*power,angle0,Orange,Paper);
        for(int side=-1;side<=1;side+=2)
        {
            float h=power*Window(age,0,.081f,.2f,travel+.28f);
            if(h<=.001f)continue;
            Vector2 tip=p+V(edge*side,0);
            // 浪头上翻，在冲击前端剥离出弯曲的红金色笔丝。
            for(int k=0;k<6;k++)
            {
                float s=side*(.46f+.17f*k);
                float y=h*(.66f+R(k+beat+(side+1)*7)*2.06f);
                Vector2 x=tip-V(s*2.5f,.24f);
                Vector2 b=tip+V(s,.05f), c=tip+V(s*.3f,y*.83f);
                Vector2 d=tip+V(s*(1.73f+Sin(k+age*10)),y);
                front.Stroke(x,b,c,d,.255f*h,Ink,0,1,15,.72f);
                front.Stroke(x,b+Up(.1f),c,d,.165f*h,k%2==0?Gold:Red,0,1,14,.72f);
                front.Stroke(x,b,c,d,.065f*h,Paper,0,.86f,12);
                Vector2 offset=V(.28f*s,.42f)*h;
                front.Stroke(x,b+offset,c+offset,d+offset,.032f*h,Gold,0,.92f,11,.84f);
                front.Stroke(x,b-offset,c-offset,d-offset,.041f*h,Ink,.08f,.91f,10,.8f);
                for(int j=0;j<3;j++)
                {
                    int seed=k*3+j+71;
                    Vector2 pos=d+V(s*age*(1.6f+R(seed)*3.6f),Sin(seed+age*3)*.46f)*h;
                    front.Chip(pos,D(seed+age*4)*.18f*h,.072f*h,j==0?Ink:j==1?Gold:Red);
                }
            }
        }
        Eruption(p,age,r,power,beat);
        Scatter(p,age,r*.96f,.61f*power,beat==3?88:51,beat*230+113);
    }

    void Charge(float age,float progress,Vector2 p,float power,bool leap)
    {
        float swing=Ramp(-.176f,.012f,age);
        float draw=Ramp(-.206f,-.105f,age);
        float jump=leap ? 2.32f*4*progress*(1-progress) : 0;
        for(int side=-1;side<=1;side+=2)
        {
            Vector2 top=V(1.46f+1.8f*side,6.98f+jump);
            Vector2 fist=V(1.44f+side*1.4f,.49f);
            Vector2 b=top+V(1.58f,.18f), c=fist+V(.48f,3.08f);
            Vector2 at=Vector2.Lerp(V(.76f+side*1.43f,2.18f),top,Ramp(0,.68f,progress));
            float s=progress*Ramp(1,.79f,progress);
            front.Oval(at,1.28f,1.45f,Fade(Orange,.4f*s),true);
            front.Arc(at,.91f,1.07f,side*age*8,4.28f,.093f*s,Gold,22,.35f,.81f);
            if(draw>0 && age<.16f)
            {
                float tail=Ramp(-.026f,.16f,age);
                front.Stroke(top,b,c,fist,.49f*power,Fade(Lacquer,.72f),tail,swing,22,.59f);
                front.Stroke(top,b+V(.27f,0),c,fist,.186f*power,Orange,tail,swing,22,.87f);
                front.Stroke(top,b,c,fist,.092f*power,Paper,tail,swing,20);
            }
        }
        if(age>=0)return;
        for (int i=0;i<27;i++)
        {
            float u=Repeat(1.38f*age+R(i+6),1);
            float r=(1-u)*4.3f+.42f;
            Vector2 d=Orbit(i*2.4f+age*1.68f,r,.44f);
            var at=p+d+Up(2.54f*u*u+.18f);
            front.Chip(at,d*.063f-Up(.15f),.043f,Fade(i%2==0?Gold:Paper,Sin(u*PI)*progress));
        }
    }

    void Eruption(Vector2 p,float age,float r,float power,int beat)
    {
        float span=beat==3?.67f:.45f;
        for(int j=0;j<17;j++)
        {
            float u=Clamp01((age-.12f*R(j*7))/span);
            if(u<=0 || u>=1)continue;
            float x=(2*R(j+91)-1)*r*.67f;
            float y=(1.06f+R(j+41)*3.4f)*power;
            Vector2 root=p+V(x*.26f,0),tip=p+V(x,y);
            Vector2 b=root+V(x*.23f,y*.76f),c=tip+V(-x*.4f,-.39f*y);
            float w=(.084f+R(j+59)*.42f)*power*(1-u*.8f);
            float from=u*u,to=1-(1-u)*(1-u)*(1-u);
            var g=j%3==0?front:back;
            g.Stroke(root,b,c,tip,w,Ink,from,to,11,.94f);
            g.Stroke(root,b+V(.05f,0),c,tip,.67f*w,j%3==1?Red:Orange,from,to,10,.79f);
            g.Stroke(root,b,c,tip,.31f*w,Paper,from,to,10);
        }
        // 石块随波脱离地面，按各自的滞空时间落回，落地只剩一笔灰尘。
        for(int i=0;i<34;i++)
        {
            float u=(age-.21f*R(i+112))/(.41f+.31f*R(i+12));
            if(u<0 || u>1)continue;
            float s=(.063f+.235f*R(i+27))*power*(1-u*u);
            var at=p+V((R(i*13)-.5f)*r*(.48f+1.48f*u),4*u*(1-u)*(.7f+2.75f*R(i+80))*power);
            Vector2 axis=D(i*3.3f+u*9)*s;
            front.Chip(at,axis,s*.64f,Ink);
            front.Chip(at+Up(.074f*s),axis*.79f,s*.4f,i%3==0?Red:Tint(0x864135));
            front.Chip(at+N(axis)*.32f,axis*.66f,s*.13f,Gold);
        }
    }

    // 钟顶为悬点，钟舌滞后摆动。轮廓由钟肩向外撇出，钟口和内壁随倾角一起翻转。
    void Chime(Vector2 pivot,float size,float swing,float lag,float appear,float time,bool cold)
    {
        if(appear<.001f)return;
        var g=back;
        Color dark=cold?Night:Ink, body=cold?Tint(0x154977):Lacquer;
        Color mid=cold?Blue:Red, edge=cold?Jade:Gold, light=cold?Ice:Paper;
        Vector2 x=D(swing)*size,y=N(x);
        Vector2 center=pivot-y*.92f;
        g.opacity=appear;
        g.Oval(center,1.92f*size,1.78f*size,Fade(mid,.52f),true);
        g.Arc(center+y*.92f,.31f*size,.33f*size,swing-.51f,4.21f,size*.093f,edge);
        g.Arc(center+y*.92f,.31f*size,.33f*size,swing+.21f,2.61f,size*.026f,light);
        Vector2 left=default,right=default;
        for(int i=0;i<=18;i++)
        {
            float u=i/18f;
            float w=.48f+.23f*Sqrt(u)+.31f*u*u*u;
            Vector2 at=center+y*(.84f-1.49f*u);
            Vector2 l=at-x*w,r=at+x*w;
            if(i>0)
            {
                Vector2 midA=Vector2.Lerp(left,right,.39f), midB=Vector2.Lerp(l,r,.39f);
                Color wash=Color.Lerp(body,dark,u*.68f);
                g.Wash(left,midA,midB,l,Color.Lerp(wash,edge,.44f),wash);
                g.Wash(midA,right,r,midB,wash,dark);
                g.Wash(left,left+x*.15f,l+x*.15f,l,Fade(edge,.54f),Fade(mid,.12f));
                g.Wash(right,right-x*.28f,r-x*.28f,r,Fade(mid,.49f),Fade(dark,.24f));
            }
            left=l;right=r;
        }
        for(int side=-1;side<=1;side+=2)
        {
            Vector2 p=center+x*(side*.46f)+y*.85f;
            Vector2 c=center+x*(side*.67f)+y*.79f;
            Vector2 q=center+x*(side*.73f)-y*.36f;
            Vector2 tip=center+x*(side*1.04f)-y*.68f;
            g.Stroke(p,c,q,tip,.076f*size,edge,0,1,16,.6f);
            g.Stroke(p,c+x*(side*.05f),q,tip,.023f*size,light);
            g.Stroke(p-x*.14f*side,c-x*.12f*side,q-x*.09f*side,tip-x*.12f*side,.017f*size,mid);
        }
        for(int i=0;i<3;i++)
        {
            float w=i==0?.55f:i==1?.68f:.84f;
            Vector2 at=center+y*(i==0?.84f:i==1?.59f:-.36f);
            g.Oval(at,w*size,.111f*size,i==0?body:dark,false,swing);
            if(i==1)for(int j=-3;j<=3;j++)g.Chip(at+x*(j*.16f)-y*(.207f-.007f*j*j),y*.044f,.023f*size,edge);
            g.Arc(at,w*size,.12f*size,PI-.11f,3.4f,.042f*size,edge,24,swing);
            if(i==0)g.Arc(at,w*size,.116f*size,0,PI,.041f*size,light,16,swing);
        }
        // 铸在钟身的猫面。耳、眼、如意卷须均用独立笔锋。
        Vector2 face=center+y*.05f;
        g.Oval(face,.305f*size,.217f*size,edge,false,swing);
        for(int s=-1;s<=1;s+=2)
        {
            Vector2 u=x*s;
            g.Quad(face+u*.28f,face+u*.317f+y*.31f,face+u*.06f+y*.152f,face,edge);
            g.Chip(face+u*.146f+y*.026f,u*.104f+y*.041f,.029f*size,dark);
            g.Stroke(face-y*.046f,face+u*.32f-y*.34f,face+u*.64f-y*.21f,face+u*.58f+y*.03f,.038f*size,edge);
            g.Arc(face+u*.498f+y*.024f,.095f*size,.095f*size,s==1?0:PI,s*4.1f,.021f*size,edge,11,swing);
        }
        g.Chip(face-y*.056f,x*.051f,.031f*size,dark);
        Vector2 mouth=center-y*.66f;
        g.Oval(mouth,1.045f*size,.26f*size,dark,false,swing,32);
        g.Arc(mouth,1.023f*size,.25f*size,-.22f,PI+.46f,.097f*size,edge,34,swing,.45f);
        g.Arc(mouth,1.02f*size,.24f*size,PI-.23f,PI+.46f,.044f*size,edge,28,swing);
        g.Arc(mouth,1.025f*size,.28f*size,.26f,2.46f,.024f*size,light,16,swing);
        Vector2 hammer=mouth-y*.34f+x*lag;
        g.Chip((mouth+hammer)*.5f,(hammer-mouth)*.68f,.042f*size,edge);
        g.Oval(hammer,.169f*size,.169f*size,edge);
        g.Flash(hammer,size*(.41f+.18f*Cos(time*13)),time,mid,light);
        for(int i=0;i<3;i++)
        {
            float u=Repeat(1.55f*time+i/3f,1);
            float radius=size*(.83f+.89f*u);
            g.Arc(hammer,radius,radius*.28f,time*4+i*2,5.4f,.069f*size*(1-u),Fade(edge,1-u),38,swing,.56f);
        }
        // 光沿钟壁流下，余音从钟沿分裂成墨丝，随每次摆锤抛开。
        for(int i=0;i<26;i++)
        {
            float u=Repeat(time*(.44f+.52f*R(i))+R(i+31),1);
            float side=i%2==0 ? 1 : -1;
            float k=side*(.68f+.39f*R(i+19));
            Vector2 root=center+y*.76f+x*k*.67f;
            float alpha=Sin(u*PI);
            Vector2 b=center+x*k*.92f+y*.69f;
            Vector2 c=center+x*k*.84f-y*.34f;
            Vector2 tip=mouth+x*k*1.32f-y*.12f;
            g.Stroke(root,b,c,tip,size*(.004f+.016f*R(i+17)),Fade(i%3==0?light:edge,alpha*.76f),
                Max(0,u-.37f),u,8,.89f);
            if(i%3==1)
            {
                Vector2 z=mouth+x*side*(.91f+u*.72f)+y*(u*u*1.71f);
                g.Chip(z,y*(.025f+.08f*u),.037f*size,Fade(edge,alpha));
            }
        }
        for(int i=0;i<4;i++)
        {
            float u=Repeat(.88f*time+i*.25f,1);
            float phase=time*3.8f+i*1.57f;
            float r=size*(1.04f+.41f*u);
            Vector2 vortex=center+Up(size*(1.8f*u-1.14f));
            float width=Sin(u*PI)*size;
            g.Arc(vortex,r,r*.21f,phase,3.6f,width*.052f,Fade(mid,.82f),27,swing+.32f,.7f);
            g.Arc(vortex,r,r*.21f,phase+.32f,2.93f,width*.021f,light,24,swing+.32f);
            for(int k=0;k<4;k++)
                g.Arc(vortex,r+.045f*k,r*.21f+.051f*k,phase+.4f*k,.9f+R(k),width*.011f,edge,9,swing+.32f);
        }
        g.opacity=1;
    }

    void Echo(float t)
    {
        float age = t-1.1f;
        float a = Window(t,.09f,.75f,2.33f,3.14f);
        float ring = Sin(age*7.58f)*Ramp(-.48f,.04f,age);
        Vector2 pivot=V(6.54f+.43f*ring,8.11f+.32f*Sin(t*3.4f)-.52f*Abs(ring));
        Chime(pivot,2.24f*(.67f+.33f*a),.25f*Sin(t*4)+.22f*ring,.46f*Sin(t*8-1),a,t,true);

        for(int i=0;i<5;i++)
        {
            float u=Repeat(t*.94f+.2f*i,1);
            float w=Sin(u*PI)*a;
            back.Stroke(V(-2.8f,4.3f),V(-4,10+i*.36f),V(5,10+Sin(5*t+i)),pivot,
                .059f*w,i%2==0?Jade:Ice,Max(0,u-.3f),u,14,.9f);
        }
        if(age>=0 && age<1.08f)
        {
            float p=Clamp01(age/.9f);
            // 首道音障与减速生效的扫描线重合，后两道只是残响。
            for(int i=0;i<3;i++)
            {
                float x=12*p-.36f*i;
                var at=V(x-2.1f,1.38f);
                front.Arc(at,2.1f,3.55f,-.72f,2.02f,(i==0?.092f:.04f)*Window(age,0,.12f,.79f,1.08f),
                    i==0?Ice:Jade,30,0,.61f);
            }
        }
        for(int i=0;i<3;i++)
        {
            float u=(age-.414f*i)/.9f;
            if(u<0 || u>=1.33f)continue;
            Vector2 p=V(u*12-.26f,1.41f+.46f*Sin(u*9+1.5f*i)+i*.82f);
            Spirit(p,1.18f-.135f*i,u,Window(u,0,.18f,.88f,1.32f),i);
        }
        Scatter(V(6.42f,4.35f),age,4.48f,.69f,36,290,true);
        Scatter(V(6.42f,4.35f),age-1.36f,4.48f,.72f,31,611,true);
    }

    // 四肢从肩胯连续出笔，落爪时屈肘，腾跃时舒展。细尾笔与脊线相接。
    void Spirit(Vector2 at,float s,float u,float a,int id)
    {
        if(a<.015f)return;
        var g=front;
        g.opacity=a;
        float phase=Tau*1.62f*u+id, stride=Cos(phase), lift=Sin(phase);
        Vector2 chest=at+V(-.42f,.19f*lift)*s;
        Vector2 head=chest+V(.52f,.22f+.11f*stride)*s;
        Vector2 hip=chest+V(-1.62f-.34f*stride,.12f-.32f*lift)*s;
        g.Oval(at-V(s,0),3.5f*s,1.46f*s,Fade(Blue,.58f),true);
        g.Oval(chest,1.41f*s,1.13f*s,Fade(Jade,.51f),true);
        for(int i=0;i<7;i++)
        {
            float k=i*.106f;
            Vector2 far=hip+V(-2.7f-.36f*i,.93f*Sin(phase+i*.33f)+k)*s;
            Vector2 b=hip+V(-1.6f,.97f-k-.51f*Cos(phase))*s;
            Vector2 c=hip+V(-1.98f,-1.8f+k+Sin(phase))*s;
            g.Stroke(hip+V(.26f,.1f),b,c,far,(i==0?.14f:.032f)*s,
                i%2==0?Jade:Ice,0,1,23,.63f);
        }
        for(int j=-1;j<=1;j+=2)
        {
            float k=Cos(phase+j*.62f), h=Sin(phase+j*.62f);
            Vector2 elbow=chest+V(.18f+.52f*k,-.55f+.26f*h)*s;
            Vector2 foot=elbow+V(.31f+.43f*k,-.14f+.28f*h)*s;
            Vector2 knee=hip+V(.06f-.58f*k,-.55f-.20f*h)*s;
            Vector2 toe=knee+V(-.27f-.5f*k,-.12f-.22f*h)*s;
            Color fur=j<0?Blue:Ice;
            Limb(chest,elbow,foot,s,fur);
            Limb(hip,knee,toe,s,j<0?Blue:Jade);
        }
        Vector2 arch=Up((.43f-.24f*stride)*s);
        g.Stroke(hip-V(.68f*s,0),hip+arch,chest+arch,head,.415f*s,Night,0,1,19,.27f);
        g.Oval(hip,.42f*s,.37f*s,Jade,false,.31f*stride,12);
        g.Oval(chest,.51f*s,.412f*s,Ice,false,-.42f,13);
        g.Stroke(hip-V(.61f*s,0),hip+arch,chest+arch,head,.327f*s,Jade,0,1,19,.46f);
        g.Stroke(hip-V(.5f*s,0),hip+arch*1.69f,chest+arch*1.28f,head,.142f*s,Ice);
        for(int i=0;i<5;i++)
        {
            Vector2 band=Vector2.Lerp(hip,chest,.25f+i*.133f)+arch*.65f;
            g.Stroke(band+Up(.26f*s),band,band-V(.16f,.09f)*s,band-V(.56f,.23f)*s,.056f*s,Blue,0,1,7,.71f);
        }
        for(int j=-1;j<=1;j+=2)
        {
            Vector2 ear=head+V(-.14f+.18f*j,.16f)*s;
            g.Quad(ear-V(.23f*s,0),ear+V(-.22f,.43f+.12f*j)*s,ear+V(.18f,.08f)*s,ear,Ice);
            g.Chip(ear+V(-.082f,.17f)*s,V(-.1f,.18f)*s,.057f*s,Blue);
        }
        g.Oval(head,.46f*s,.353f*s,Ice,false,-.22f,13);
        g.Chip(head+V(.31f,-.082f)*s,V(.28f*s,0),.168f*s,Ice);
        g.Chip(head+V(.18f,.037f)*s,V(.176f,-.063f)*s,.053f*s,Night);
        g.Chip(head+V(.492f,-.063f)*s,V(.091f,0)*s,.037f*s,Night);
        for(int i=0;i<3;i++)
            g.Stroke(head,head+V(-.32f,-.1f)*s,chest+Up(.3f*i),chest+V(-.66f,.61f*i)*s,.058f*s,i==0?Blue:Ice);
        for(int j=0;j<18;j++)
        {
            float q=Repeat(u*1.47f+R(j),1);
            Vector2 p=hip+V(-q*4.1f,.93f*Sin(j+phase+q)-.15f)*s;
            g.Chip(p,V(.12f+q*.26f,.058f*Sin(j)),.046f,Fade(j%3==0?Ice:Jade,1-q));
        }
        g.opacity=1;
    }

    void Limb(Vector2 shoulder,Vector2 joint,Vector2 paw,float s,Color c)
    {
        Vector2 span=N((joint-shoulder).normalized)*s;
        front.Quad(shoulder-span*.23f,shoulder+span*.23f,joint+span*.089f,joint-span*.089f,c);
        front.Oval(joint,s*.115f,s*.112f,c,false,0,8);
        span=N((paw-joint).normalized)*(.097f*s);
        front.Quad(joint-span,joint+span,paw+span*.62f,paw-span*.62f,c);
        front.Oval(paw,.156f*s,.097f*s,c,false,-.32f,8);
    }

    void Finale(float t, Vector2 p)
    {
        float a=Window(t,.03f,.91f,3.26f,3.66f);
        if (a>0)
        {
            float cycle=Clamp01((t-1.5f)/1.8f);
            float ring=Cos(Tau*(t-1.5f)/.9f);
            float strike=t<1.91f?t-1.5f:t<2.81f?t-2.4f:t-3.3f;
            float drop=Window(strike,-.26f,.012f,.064f,.38f);
            float finish=Ramp(3.09f,3.34f,t);
            Vector2 at=p+V(3.32f,5.65f);
            float sun=a*(4.05f+.31f*drop);
            back.Oval(at,sun,sun,Fade(Lacquer,a*.78f));
            back.Oval(at,sun,sun,Fade(Orange,a*.85f),true);
            for(int i=0;i<23;i++)
            {
                float v=R(i*3);
                Vector2 d=at+Up((v-.5f)*sun*1.74f);
                float x=sun*Sin(v*PI)*(.56f+.4f*R(i+88));
                back.Chip(d+V(.37f*Sin(t*2+i),0),V(x,.014f),.072f*R(i+22),Fade(i%2==0?Gold:Ink,.34f));
            }
            for(int i=0;i<3;i++)
            {
                float k=i*Tau/3+t*.89f;
                back.Arc(at,sun,sun,k,2.24f,.14f*a,Red,32,0,.96f);
                back.Arc(at,sun+.16f,sun+.16f,k+.3f,1.12f,.045f*a,Gold,20);
            }
            Vector2 strikeAt=Vector2.Lerp(at+Up(2.4f-.92f*drop-.28f*ring),p+Up(4.51f),finish);
            Chime(strikeAt,(2.42f+cycle*.31f+.29f*drop)*Ramp(0,.71f,t),
                .23f*Sin(t*7)*(1-drop),.43f*Sin(t*7-1.1f),a*(1-Ramp(3.24f,3.46f,t)),t,false);
            for(int j=0;j<24;j++)
            {
                float u=R(j*7),h=R(j+18);
                Vector2 origin=strikeAt+V((u-.5f)*6,-4.31f);
                Vector2 tip=p+V(8*(u-.5f),.28f*h);
                float lead=Ramp(-.27f,.039f,strike-.083f*h);
                float tail=Ramp(-.074f,.22f,strike-.046f*h);
                back.Stroke(origin,origin-Up(.69f),tip+Up(1.36f),tip,
                    .032f+.13f*h,j%3==0?Paper:j%3==1?Red:Gold,tail,lead,10,.8f);
            }
            for(int i=0;i<20;i++)
            {
                float f=Repeat(R(i)+t*.65f,1);
                Vector2 v=at+V(11*(R(i*4)-.5f),8*f-5);
                back.Chip(v,V(.067f,.54f*f),.061f,Fade(i%2==0?Gold:Red,a*Sin(f*PI)));
            }
        }
        Quake(t-1.50f,p,3,.235f,1.5f,1);
        Quake(t-2.40f,p,5,.39f,.47f,2);
        Quake(t-3.30f,p,8,.52f,.56f,3);
        float s=Window(t,2.72f,3.02f,3.28f,3.61f);
        if(s>0)
        {
            for(int i=0;i<20;i++)
            {
                Vector2 q=V((R(i)-.5f)*7,0);
                float u=Repeat(R(i+39)+t*1.92f,1);
                back.Stroke(q,q+V(.3f,3),q+Up(7),q+V(-.2f,10),s*(i%3==0?.155f:.053f),
                    i%3==0?Red:Gold,Max(0,u-.63f),u,8,.68f);
            }
        }
        // 力竭时金星绕头部前后穿行。
        s=Window(t,3.93f,4.22f,6.76f,7.06f);
        if(s<=0)return;
        Vector2 head=V(1.83f,4.62f+.14f*Sin(5*t));
        for(int i=0;i<3;i++)
        {
            float u=t*4.55f+i*Tau/3;
            var g=Sin(u)>0?back:front;
            Vector2 spot=head+Orbit(u,1.73f,.23f);
            g.Arc(head,1.73f,.40f,u-1.47f,1.47f,.047f*s,Gold);
            g.Flash(spot,.37f*s,t+u,Gold,Paper);
        }
    }

    internal void Mark(Vector2 p,float t,int index)
    {
        if(front.points.Count>65000) return;
        float u=t*5.46f+index;
        p+=Up(.07f*Sin(u));
        float tilt=.24f*Sin(u);
        Vector2 dx=D(tilt)*.31f, dy=N(dx);
        front.Oval(p,.67f,.7f,Fade(Blue,.74f),true,0,9);
        front.Quad(p-dx,p+dy*1.39f,p+dx,p-dy*1.39f,Night);
        front.Chip(p,dy*1.07f,.23f,Jade);
        front.Chip(p,dy*.77f,.125f,Night);
        front.Chip(p-dy+dx*.47f*Cos(u),dy*.33f,.105f,Ice);
        front.Arc(p,.49f,.49f,u,3.92f,.029f,Ice,12);
    }
}

