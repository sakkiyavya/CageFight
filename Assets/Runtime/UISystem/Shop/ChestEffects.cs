using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Four batched layers, independent of the number of sparks. Coordinates match the 1600 x 800 preview.</summary>
internal sealed class ChestEffects : IMeshFactory
{
    internal enum Pass { Room, Burst, Debris, Glint, Banner }
    readonly GImage image;
    readonly bool crystal;
    readonly Pass pass;
    readonly Color glow, lit, hot, rim;
    static readonly Vector2 Center = new(.5f, .5f);
    static readonly Vector2 Origin = new(800, 415);
    static NTexture gradient;
    VertexBuffer mesh;
    float t, u, prizeY;
    Vector2 socket;

    // The center texel also serves as solid white for polygon fills.
    internal static NTexture Glow
    {
        get
        {
            if (gradient != null && gradient.nativeTexture) return gradient;
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "Chest radial falloff", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; ++i)
            {
                float r = new Vector2(i % size - 47.5f, i / size - 47.5f).magnitude / 48f;
                pixels[i] = new Color(1, 1, 1, Pow(Clamp01(1.03f - r), 2.35f));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            gradient = new NTexture(tex);
            return gradient;
        }
    }

    internal ChestEffects(GComponent parent, Pass pass, bool crystal)
    {
        this.crystal = crystal;
        this.pass = pass;
        glow = crystal ? RGB(0x8021ef) : RGB(0xe45e08);
        lit = crystal ? RGB(0xb18aff) : RGB(0xffc449);
        hot = crystal ? RGB(0xeffaff) : RGB(0xfff6c4);
        rim = crystal ? RGB(0x56dfff) : RGB(0xf89018);
        image = new GImage { name = pass.ToString(), touchable = false, texture = Glow };
        image.SetSize(parent.width, parent.height);
        if (pass != Pass.Debris && pass != Pass.Banner) image.blendMode = BlendMode.Add;
        image.displayObject.graphics.meshFactory = this;
        parent.AddChild(image);
    }

    internal static void Banner(GComponent parent, bool crystal) => new ChestEffects(parent, Pass.Banner, crystal);

    internal void Update(float time, float sinceBurst, Vector2 lockPosition, float y)
    {
        t = time;
        u = sinceBurst;
        socket = lockPosition;
        prizeY = y;
        image.displayObject.graphics.SetMeshDirty();
    }

    static Color RGB(int c) => new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
    static Color Tint(Color c, float a) { c.a = Clamp01(a); return c; }
    static Vector2 Dir(float a) => new(Cos(a), Sin(a));
    static Vector2 Ellipse(float a, float r, float aspect) => new(Cos(a) * r, Sin(a) * r * aspect);
    static float E(float x, float a, float b) => SmoothStep(0, 1, (x - a) / (b - a));
    static float Out(float x) { float r = 1 - Clamp01(x); return 1 - r*r*r; }
    static float Pulse(float x, float duration) => E(x, 0, .036f) * E(x, duration, duration * .47f);
    // Never advance UnityEngine.Random: the same pose is deterministic even after skipping.
    static float Noise(int seed)
    {
        uint n = unchecked((uint)seed * 2654435761u + 0x9e3779b9u);
        n = unchecked((n ^ (n >> 16)) * 0x45d9f3bu);
        return ((n ^ (n >> 16)) & 65535) / 65535f;
    }

    void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        if (color.a <= 0) return;
        mesh.AddVert(a, color, Center);
        mesh.AddVert(b, color, Center);
        mesh.AddVert(c, color, Center);
        mesh.AddVert(d, color, Center);
    }

    void Ray(Vector2 p, Vector2 q, float width, Color color, float endWidth = -1)
    {
        Vector2 normal = Vector2.Perpendicular(q - p).normalized * .5f;
        Vector2 a = normal * width, b = normal * (endWidth < 0 ? width : endWidth);
        Quad(p + a, p - a, q - b, q + b, color);
    }

    void Light(Vector2 p, float w, float h, Color color, float a)
    {
        if (a > .004f) mesh.AddQuad(new Rect(p.x - w, p.y - h, 2*w, 2*h), Tint(color,a), mesh.uvRect);
    }

    void Star(Vector2 p, float size, float a, float angle = 0, float ratio = 1)
    {
        if (a < .01f || size < 1) return;
        Light(p, size*1.6f, size*1.6f, lit, .64f*a);
        Vector2 x = Dir(angle)*size, y = Vector2.Perpendicular(x);
        Color color = Tint(hot,a);
        Quad(p - x*ratio, p - y*.105f, p + x*ratio, p + y*.105f, color);
        Quad(p - y, p - x*.12f, p + y, p + x*.12f, color);
    }

    void Ring(Vector2 p, float r, float aspect, float alpha, float rotation, bool magic = false)
    {
        if (alpha < .015f) return;
        Vector2 prev = Ellipse(rotation, r, aspect);
        for (int i = 1; i <= 80; ++i)
        {
            Vector2 v = Ellipse(rotation + i * (PI/40), r, aspect);
            Ray(p+prev,p+v,2.6f,Tint(lit,alpha));
            if (i%10 < 8) Ray(p+prev*.93f,p+v*.93f,2,Tint(hot,alpha*.84f));
            if (magic)
            {
                Ray(p+prev*.76f,p+v*.76f,1.7f,Tint(rim,alpha*.8f));
                if (i%10 == 0)
                {
                    Vector2 tip = p+v*1.05f;
                    Ray(tip,p+Ellipse(rotation+(i-5)*PI/40,r*.7f,aspect),2,Tint(lit,alpha));
                    Ray(tip,p+Ellipse(rotation+(i+5)*PI/40,r*.7f,aspect),2,Tint(lit,alpha));
                    Star(tip,10,alpha);
                }
                else Ray(p+v*.83f,p+v*.87f,2,Tint(lit,alpha));
            }
            prev = v;
        }
    }

    void Bolt(Vector2 from, Vector2 to, int seed, float a)
    {
        if (a < .02f) return;
        var side = Vector2.Perpendicular(to-from);
        Vector2 p = from;
        for (int i=1; i<=14; ++i)
        {
            float k = i / 14f;
            Vector2 q = Vector2.Lerp(from,to,k) + side * ((Noise(seed + i + FloorToInt(t*25)*47) - .5f) * .19f * Sin(PI*k));
            Ray(p,q,12,Tint(glow,.54f*a));
            Ray(p,q,5,Tint(lit,.85f*a));
            Ray(p,q,2,Tint(hot,a));
            p = q;
        }
    }

    internal static Vector2 Flight(Vector2 socket, float f, bool crystal) => socket + new Vector2(
        (crystal ? 1 : -1)*(465*(1-Out(f)) + Sin(PI*f)*160),
        -175*(1-Out(f)) - 105*Sin(PI*f) + 36*Sin(f*PI*2));

    public void OnPopulateMesh(VertexBuffer vb)
    {
        mesh = vb;
        switch (pass)
        {
            case Pass.Room: Room(); break;
            case Pass.Burst: Burst(); break;
            case Pass.Glint: Glints(); break;
            case Pass.Debris: Debris(); break;
            case Pass.Banner: Ribbon(); break;
        }
        vb.AddTriangles();
        mesh = null;
    }

    void Room()
    {
        float shift = E(u,.18f,.7f);
        var floor = new Vector2(800,610+shift*107);
        float charged = E(t,.73f,1.65f)*E(u,.08f,-.1f);
        Light(new Vector2(800,374),650,484,glow,.24f+.29f*E(t,.2f,.65f));
        Light(floor,514,99,lit,.18f+charged*.32f+Pulse(u,1.37f)*.62f);
        for (int i=0;i<76;i++)
        {
            float x = Noise(i)*1600+24*Sin(t*1.2f+i);
            float y = 800-Repeat(Noise(100+i)*800+(12+Noise(i+200)*54)*t,820);
            Star(new Vector2(x,y),1.5f+Noise(i+300)*3,.51f+.34f*Sin(t*4+i));
        }
        float b = Clamp01((t-.31f)/.43f);
        if (b>0 && b<1)
        {
            float a = (1-b)*(1-b);
            Ring(floor,140+410*Out(b),.15f,a,0);
            Light(floor,530,78,lit,a);
            for (int i=0;i<28;i++)
            {
                float dx = (i%2==0?1:-1)*(133+Noise(i)*80+Out(b)*(109+Noise(i+82)*326));
                var p = floor + new Vector2(dx,-Sin(PI*b)*(13+Noise(i+14)*108));
                Light(p,53+b*55,22+b*35,glow,a*.56f);
                Star(p,8,a,i+b*6);
            }
        }
        if (crystal)
        {
            Ring(floor,348+16*Sin(t*7),.215f,.92f*E(t,.33f,.72f)*E(u,.68f,.18f),t,true);
            Ring(new Vector2(800,240),186+38*E(u,.2f,.97f),.92f,.5f*E(u,.18f,.47f),-u*.45f,true);
        }
        if (u < 0) return;
        float pulse = Pulse(u,.66f);
        Light(Origin,790,575,glow,pulse);
        for (int i=0;i<52;i++)
        {
            var d = Dir(Noise(i+555)*PI*2);
            float distance = 580+Noise(i)*567, w = 5+Noise(i+400)*45;
            if (u<.66f && (!crystal || i%3==0))
            {
                Vector2 far = d*distance*Out(u/.42f);
                Vector2 normal = Vector2.Perpendicular(d)*w;
                Quad(Origin+d*distance*E(u,0,.69f),Origin+far*.72f+normal,Origin+far,
                    Origin+far*.79f-normal*.6f,Tint(i%3==0?hot:lit,pulse*(.09f+Noise(i+94)*.44f)));
            }
            if (d.y > .17f) continue;
            d = Dir(Noise(i+555)*PI*2+u*.08f);
            var side = Vector2.Perpendicular(d)*w*1.65f;
            var tip = Origin + d*distance*.74f;
            var c = Tint(lit,E(u,.04f,.25f)*(.05f+Noise(i+26)*.19f));
            mesh.AddVert(Origin,c,Center);
            mesh.AddVert(tip-side,Color.clear,Center);
            mesh.AddVert(tip+side,Color.clear,Center);
            mesh.AddVert(Origin,c,Center);
        }
    }

    void Burst()
    {
        if (t > .36f && t < 1.29f)
        {
            float f = Clamp01((t-.36f)/.7f), fade = E(t,1.29f,1.09f)*E(f,0,.14f);
            var p = Flight(socket, f, crystal);
            Light(p,115,108,lit,.68f*fade);
            for (int i=1;i<=20;i++)
            {
                var q = Flight(socket,Max(0,f-i*.013f),crystal);
                Ray(p,q,8,Tint(rim,.54f*fade));
                Ray(p,q,2.4f,Tint(hot,fade));
                p=q;
            }
        }
        float charge = E(t,.76f,1.22f)*E(u,.12f,-.06f);
        Light(socket,122,116,glow,charge);
        Star(socket,59,Pulse(t-1.02f,.37f)+charge*.56f,t*.5f,1.8f);
        Ring(socket,52+155*Out((t-1.03f)/.38f),.93f,Pulse(t-1.02f,.39f),2*t);
        if (crystal) Magic();
        if (u < -.024f) return;

        float pulse = Pulse(u,.66f);
        float shift = E(u,.18f,.7f);
        var mouth = new Vector2(800,415+shift*146);
        Light(mouth,380,188,lit,.7f*Pulse(u,.51f)+.27f);
        Light(mouth,210,63,hot,.93f);
        Light(mouth,135,29,hot,.91f);
        Ring(Origin,60+Out(u/.77f)*890,.72f,(1-Out(u/.77f))*1.27f,u);
        Ring(Origin,100+Out(u/.6f)*820,.29f,pulse*.87f,u);
        float flash = Pulse(u,.201f);
        Light(Origin,983,749,lit,flash*.69f);
        Light(Origin,650,436,hot,flash*.67f);
        Star(Origin,200,flash,crystal?PI*.5f:-.115f,3);
        var prize = new Vector2(800,prizeY);
        float brightness = E(u,.09f,.32f);
        Light(prize,370,316,glow,brightness*.84f);
        Light(prize,225,167,lit,brightness*.72f);
        Spray(false);
    }

    void Magic()
    {
        float orbit = E(t,.2f,1.1f)*E(u,-.03f,-.28f);
        if (orbit > 0)
        {
            for (int i=0;i<12;i++)
            {
                var p = Orbit(i);
                Light(p,62,62,rim,orbit*.53f);
                if (t>1.15f && i%3==0) Bolt(p,socket,i*73,.72f*orbit);
            }
            float pull = E(u,-.78f,-.05f);
            for (int i=0;i<38 && pull>0;i++)
            {
                float z = Repeat(pull*1.76f+Noise(i+211),1), r = 440*Pow(1-z,1.75f);
                Ray(socket+Ellipse(i*2.4f,r,.64f),socket+Ellipse(i*2.4f+.08f,r+24,.64f),
                    2,Tint(rim,pull*orbit));
            }
        }
        Star(socket,115*E(u,-.78f,-.05f),E(u,-.71f,-.12f)*E(u,.05f,-.11f),PI*.5f,2.24f);
        if (u<0 || u>1.65f) return;
        float power = E(u,.01f,.123f)*E(u,1.65f,.35f);
        Light(new Vector2(800,60),194,930,lit,.62f*power);
        Light(new Vector2(800,60),46,812,hot,.93f*power);
        if (u<.54f)
            for (int i=0;i<7;i++)
                Bolt(Origin,Origin+Ellipse(i*PI*2/7,650*Out(u/.77f),.78f),i*36,Pulse(u,.57f));
        var center = new Vector2(800,487+E(u,.17f,.77f)*71);
        for (int j=0;j<2;j++)
        {
            var last = center;
            for (int i=0;i<76;i++)
            {
                float h = i/76f, theta = h*7.8f-8*u+j*PI;
                float r = (39+h*470)*(.32f+.68f*Out(u/.55f));
                var p = center+Ellipse(theta,r,.17f)-Vector2.up*(h*631);
                if (i>0)
                {
                    Ray(last,p,17,Tint(glow,power*.35f));
                    Ray(last,p,5,Tint(j==0?lit:rim,power*.78f));
                    Ray(last,p,1.8f,Tint(hot,power));
                }
                last=p;
            }
        }
    }

    Vector2 Orbit(int i)
    {
        float theta = i*2.39996f+t*(2.75f+E(t,.99f,2.04f)*2.2f);
        float r = (i%2==0?440:325)*(1-.95f*E(u,-.48f,0));
        return new Vector2(800,376+Sin(t*4+i*13)*32+Cos(theta)*r*.17f)+Ellipse(theta,r,.39f);
    }

    void Debris()
    {
        if (crystal)
        {
            float orbit = E(t,.2f,1.1f)*E(u,-.03f,-.28f);
            if (orbit>0)
                for (int i=0;i<12;i++) Shard(Orbit(i),(12+24*Noise(i+1))*orbit,t+i);
        }
        Spray(true);
    }

    void Spray(bool solid)
    {
        if (u<0 || u>1.94f) return;
        for (int i=0;i<144;i++)
        {
            bool large = i%6==0;
            if (solid != large) continue;
            float age = u-Noise(i+111)*.28f, life = .49f+Noise(i+18)*1.14f;
            if (age<0 || age>=life) continue;
            float h = age/life;
            float dx = (i%4<2?1:-1)*(.12f+.88f*Noise(i+77))*(310+770*Noise(i+222));
            float gravity = 530+510*Noise(i+121), speed = 386+634*Noise(i+75);
            var p = Origin+new Vector2(dx*age*(1-.18f*h),age*(age*gravity-speed));
            float z = (6+22*Noise(i+273))*E(h,1,.68f)*E(age,0,.035f);
            if (z<.5f) continue;
            if (large)
            {
                if (crystal) Shard(p,z*1.42f,age*5+i);
                else Coin(p,z,age*4+i,age*7+i);
            }
            else
            {
                var d = new Vector2(dx,2*gravity*age-speed).normalized;
                Ray(p-d*z*1.5f,p+d*z,4,Tint(i%3==0?hot:lit,E(h,1,.68f)),.15f);
                if (i%4==1) Light(p,16,16,lit,.56f);
            }
        }
    }

    void Shard(Vector2 p, float r, float angle)
    {
        Vector2 y = Dir(angle)*r, x = Vector2.Perpendicular(y)*.41f;
        Vector2 a = p-y, b = p+x, c = p+y, d = p-x;
        Quad(a,b,c,d,RGB(0x4a2488));
        Quad(a,b,p,p,RGB(0xb98bff));
        Quad(d,a,p,p,RGB(0xdafaff));
        Quad(d,c,p,p,RGB(0x8246e1));
        Ray(a,d,1.8f,hot);
    }

    void Coin(Vector2 p, float radius, float angle, float spin)
    {
        var x = Dir(angle)*radius;
        var y = Vector2.Perpendicular(x)*Max(.16f,Abs(Cos(spin)));
        var last = p+x;
        for (int i=1;i<=12;i++)
        {
            float theta = i*PI/6;
            var q = p+x*Cos(theta)+y*Sin(theta);
            Quad(p,last,q,p,RGB(0xffad1c));
            Ray(last,q,radius*.14f,i>6?hot:RGB(0x873a08));
            last=q;
        }
        Quad(p-x*.4f,p-y*.62f,p+x*.4f,p+y*.62f,hot);
    }

    void Glints()
    {
        float age = u-.095f;
        if (age<=0) return;
        float show = E(age,.21f,.57f);
        for (int i=0;i<38;i++)
        {
            float q = Repeat(age*.75f+Noise(i+109),1), angle = PI*2*Noise(i+321)+u*.4f;
            var p = new Vector2(800,prizeY)+Ellipse(angle,131+114*q,.71f);
            if (p.y<299) Star(p,3+Noise(i+13)*11,Pow(Sin(PI*q),4)*show,.65f*age+i);
        }
        for (int i=0;i<5;i++)
            Star(new Vector2(800,prizeY)+Ellipse(i*2.4f+1.6f,94,.82f),14+(i%2)*15,
                Max(0,Sin(age*5.4f+i*10))*show,.16f+age*.24f);
        Star(new Vector2(940,318),32,Pulse(age-.43f,.6f),.1f,2);
    }

    void Ribbon()
    {
        var dark = RGB(0x190b14);
        for (int s=-1;s<=1;s+=2)
        {
            var c = new Vector2(280,44);
            Vector2 At(float x,float y) => c+new Vector2(s*x,y);
            var cloth = crystal ? RGB(0x372055) : RGB(0x682818);
            Quad(At(174,-24),At(270,-13),At(245,4),At(179,4),cloth);
            Quad(At(179,4),At(245,4),At(270,30),At(179,33),cloth);
            Ray(At(199,-17),At(256,-10),2,lit);
            Ray(At(256,-10),At(237,4),2,lit);
            Ray(At(237,4),At(256,25),2,lit);
            Ray(At(256,25),At(198,28),2,lit);
            for (int i=0;i<3;i++)
            {
                float w = 218-i*5, h = 42-i*4;
                Color color = i==0 ? dark : i==1 ? lit : crystal ? RGB(0x321c4b) : RGB(0x4e2213);
                Quad(At(0,-h),At(w-21,-h+3),At(w,0),c,color);
                Quad(c,At(w,0),At(w-21,h-3),At(0,h),color);
            }
            Quad(At(173,0),At(182,-12),At(191,0),At(182,12),lit);
        }
    }
}
