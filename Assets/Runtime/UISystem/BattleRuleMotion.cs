using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>横幅下层和头像前景各一张动态网格。所有特效都使用局部时间，不消耗战斗随机数。</summary>
internal sealed class BattleRuleMotion : IMeshFactory
{
    const float Tau = PI * 2;
    static readonly Vector2 Center = new Vector2(503,342);
    static readonly Color Light = new Color32(255,237,192,255);
    readonly GImage image;
    readonly bool front, hero;
    readonly string id;
    readonly Color accent;
    VertexBuffer mesh;
    Vector2 target;
    float t, exit, alpha;

    internal BattleRuleMotion(GComponent parent, GlobalRuleIndicator.DisplayEntry entry, Color accent, bool front)
    {
        id = entry.id;
        hero = entry.isHero;
        this.accent = accent;
        this.front = front;
        image = new GImage { texture = NTexture.Empty, touchable = false };
        image.SetSize(1536, 748);
        image.displayObject.graphics.meshFactory = this;
        parent.AddChild(image);
    }

    internal static Vector2 Flight(Vector2 end, float u) =>
        Vector2.Lerp(Center, end, u) + new Vector2(53,-33) * Sin(PI * u);

    internal void Update(float time, float departure, Vector2 end)
    {
        t = time;
        exit = departure;
        target = end;
        image.displayObject.graphics.SetMeshDirty();
    }

    static Vector2 Direction(float angle) => new Vector2(Cos(angle), Sin(angle));
    float Cycle(float period, float delay = 0) => Repeat((t - .61f - delay) / period, 1);
    static float Noise(int n) => Repeat(Sin(n * 13.87f + 5.359f) * 21479.192f, 1);
    static float Ease(float value) => 1 - Pow(1 - Clamp01(value), 3);

    void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color, float strength = 1)
    {
        color.a *= Clamp01(strength * alpha);
        Color32 tint = color;
        mesh.AddVert(a, tint, Vector2.zero);
        mesh.AddVert(b, tint, Vector2.zero);
        mesh.AddVert(c, tint, Vector2.zero);
        mesh.AddVert(d, tint, Vector2.zero);
    }

    void Line(Vector2 a, Vector2 b, float width, Color color, float opacity = 1)
    {
        Vector2 normal = Vector2.Perpendicular((b - a).normalized) * (width * .5f);
        Quad(a + normal, a - normal, b - normal, b + normal, color, opacity);
    }

    void Star(Vector2 p, float r, float opacity)
    {
        if (opacity <= 0) return;
        var x = new Vector2(r,0);
        var y = new Vector2(0,r);
        Quad(p - x, p - y * .13f, p + x, p + y * .13f, Light, opacity);
        Quad(p - x * .12f, p - y, p + x * .12f, p + y, accent, opacity);
    }

    void Arc(Vector2 center, float radius, float angle, float length, float width, float opacity, Color color)
    {
        int count = Max(1, CeilToInt(length * 11));
        Vector2 prev = Direction(angle);
        for (int i = 1; i <= count; i++)
        {
            var next = Direction(angle + length * i / count);
            Quad(center + prev * radius, center + prev * (radius + width),
                center + next * (radius + width), center + next * radius, color, opacity);
            prev = next;
        }
    }

    void Wave(Vector2 p, float radius, float u) =>
        Arc(p, radius * (.33f + .67f * Ease(u)), 0, Tau, 4 - 3 * u, (1 - u) * (1 - u), accent);

    public void OnPopulateMesh(VertexBuffer vb)
    {
        mesh = vb;
        alpha = 1;
        if (!front) DrawInk();
        alpha = Ease((t - .43f) / .46f) * (1 - SmoothStep(0,1,exit / .32f));
        if (alpha > 0)
        {
            if (front) DrawAccent();
            else DrawHalo();
        }
        if (front && exit > .12f) DrawTrail();
        mesh.AddTriangles();
        mesh = null;
    }

    void Brush(Vector2 a, Vector2 b, float width)
    {
        var perp = Vector2.Perpendicular((b-a).normalized);
        var mid = Vector2.Lerp(a,b,.48f);
        Quad(a, mid - perp * width, b, mid + perp * width * .62f, accent);
        for (int i = 0; i < 14; i++)
        {
            float offset = (Noise(i) - .5f) * width * 2;
            Line(Vector2.Lerp(a,b,Noise(i+5)*.48f) + perp*offset,
                Vector2.Lerp(a,b,.66f+.34f*Noise(i+10)) + perp*offset*.76f, 1.2f, accent);
        }
    }

    void DrawInk()
    {
        alpha = SmoothStep(0,1,(t-.51f)/.23f) * (1 - SmoothStep(0,1,exit/.32f));
        if (alpha <= 0) return;
        Brush(new Vector2(637,225), new Vector2(838,220), 22);
        Quad(new Vector2(664,204), new Vector2(819,201), new Vector2(808,239), new Vector2(658,242), accent);
        Brush(new Vector2(307,476), new Vector2(632,450), 5);
        Brush(new Vector2(884,479), new Vector2(1154,435), 4);
        Brush(new Vector2(1092,241), new Vector2(1253,182), 4);
        for (int i = 0; i < 34; i++)
        {
            float u = Repeat(t*.48f + Noise(i+23),1);
            float x = 333 + Noise(i*3+8)*821 + u*35;
            float y = (i%3 == 1 ? 235 : 495) - u*85 - .046f*(x-300);
            Line(new Vector2(x,y), new Vector2(x+3,y-4), 1.8f, accent, .9f*Sin(PI*u));
        }
        alpha *= SmoothStep(0,1,(t-1.39f)/.26f) * (1 - Clamp01(exit/.16f));
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float x = 768 + sign*((hero ? 116 : 75)+3*Cos(t*4));
            Star(new Vector2(x,522),9,1);
            Line(new Vector2(x+sign*14,522), new Vector2(768+sign*161,522), 2,accent,.8f);
        }
    }


    void DrawHalo()
    {
        if (id == "fullFirepower")
        {
            var hub = new Vector2(497,302);
            float phase = -1.93f - .18f*(t-1) + 1.6f*(1-alpha);
            Arc(hub,117,phase-2.56f,5.12f,3.5f,1,accent);
            Arc(hub,125,phase-2,4,1,.82f,accent);
            for (int i=-24;i<=24;i++)
            {
                var d = Direction(phase+i*Tau/60);
                Line(hub+d*(i%5==0?100:111),hub+d*121,i%5==0?3:1.5f,Light);
            }
            Star(hub+Direction(phase+Sin(t*1.3f))*117,18,1);
            return;
        }
        if (id == "arenaBell")
            for (int i=0;i<4;i++)
            {
                var top = new Vector2(410+i*60,193);
                Line(top,top+Vector2.up*225,47,accent,.17f+.12f*Cos(t*5-i*1.2f));
            }
        for (int j=0;j<3;j++)
        {
            float a=.35f*t+j*Tau/3;
            Arc(Center,147,a,1.72f*alpha,2.4f,.85f,accent);
            Arc(Center,154,a+.27f,1.16f*alpha,1,.7f,accent);
            Star(Center+147*Direction(a),8,.95f);
        }
        if (hero || id == "strengthen1" || id == "strengthen2")
        {
            Wave(Center,202,Cycle(1.85f));
            Wave(Center,202,Cycle(1.85f,id=="nianGaoSpellEcho"?.5f:.93f));
        }
    }

    void Arrow(float x, float y, float rotation, float opacity, Color tint)
    {
        var p = new Vector2(x,y);
        Line(p,p+Direction(rotation+.58f)*25,7,tint,opacity);
        Line(p,p+Direction(rotation+PI-.58f)*25,7,tint,opacity);
    }

    void Slash(Vector2 center, float angle, float u)
    {
        float opacity = Min(u*8,(1-u)*3);
        var d = Direction(angle);
        var n = Vector2.Perpendicular(d);
        Quad(center - d*143,center - n*5,center + d*143,center + n*5,accent,opacity);
        Line(center-d*117+n*6,center+d*135,2,Light,opacity);
        Star(center+d*(Ease(u)*260-130),22,opacity);
    }

    void DrawAccent()
    {
        Star(new Vector2(1147,328),38,1-Abs(t-1.36f)*6);
        for (int i = 0; i < 33; i++)
        {
            float u = (t-.58f-Noise(i)*.23f)/(.42f+Noise(i*5)*.71f);
            if (u<0 || u>1) continue;
            var d = Direction((.35f+Noise(i+3)*1.23f)*PI);
            var p = Center+d*(87+Ease(u)*(90+96*Noise(i+1)))+Vector2.up*(u*u*47);
            Line(p,p+d*(22-20*u),2.5f,accent,Sin(PI*u));
        }
        float beat = Cycle(1.9f);
        switch(id)
        {
            case "fullFirepower":
                Star(new Vector2(599,370),21,.3f+.68f*Pow(.5f+.5f*Cos(4.4f*t),4));
                break;
            case "arenaBell":
                for(int i=0;i<3;i++)
                {
                    float phase=Cycle(1.62f,i*.18f);
                    for(int j=0;j<2;j++) Arc(new Vector2(575,379),46+55*phase,.12f+1.6f*j,1.17f,4-2*phase,1-phase,accent);
                }
                break;
            case "duelEtiquette":
            case "enemyAtk":
                bool duel=id=="duelEtiquette";
                for(int i=0;i<2;i++) Slash(Center+(duel?new Vector2(2,22):new Vector2(65,0)),
                    duel?.68f-1.36f*i:-1.08f+i*.42f,Clamp01((beat-i*.105f)/.33f));
                break;
            case "supplyDiscount":
                for(int i=0;i<3;i++)
                {
                    float phase=Cycle(.81f,i*.21f);
                    var p=new Vector2(572,337);
                    var d=Direction(i*Tau/3+t*3);
                    var k=p+d*51-Vector2.Perpendicular(d)*9;
                    Line(p+d*28,k,3,Color.cyan,1-phase);
                    Line(k,k+Vector2.up*15,3,Light,1-phase);
                    Line(k+Vector2.up*15,p+d*92,3,Color.cyan,1-phase);
                    Star(p+d*91,13,1-phase);
                }
                break;
            case "victoryMedal":
                for(int i=0;i<4;i++)
                {
                    float phase=Cycle(1.64f,i*.38f);
                    var p=new Vector2(500+(i%2==0?-1:1)*(96+11*i),419-202*phase);
                    var green = new Color32(154,255,195,255);
                    Line(p-Vector2.right*10,p+Vector2.right*10,6,green,Sin(PI*phase));
                    Line(p-Vector2.up*10,p+Vector2.up*10,6,green,Sin(PI*phase));
                }
                break;
            case "allRunSpeed":
            case "blackMarket":
            case "strengthen2":
                if(id=="blackMarket") Arc(Center,153,-PI/2,Tau*(1-Cycle(2.2f)),4,1,accent);
                for(int i=0;i<(id=="strengthen2"?2:3);i++)
                {
                    float u=Cycle(id=="allRunSpeed"?1.1f:1.66f,i*.19f);
                    if(id=="allRunSpeed") Arrow(332+115*u-24*i,408,PI/2,Sin(PI*u),accent);
                    else Arrow(id=="blackMarket"?616:400,395-136*u,0,Sin(PI*u),accent);
                }
                break;
            case "mixedTroopSize":
                Arrow(367,367-33*Cos(PI*t),PI,1,accent);
                Arrow(633,367+33*Cos(PI*t),0,1,accent);
                break;
            case "trainingShuffle": Star(new Vector2(574,345),25,.5f+.5f*Cos(10.4f*t)); break;
            case "enemyHpBoost":
                for(int j=0;j<10;j++) Arc(Center,154,-.17f+j*.15f,.113f,8,j<7+3*Sin(t*5)?1:.35f,accent);
                Wave(new Vector2(544,377),88,Cycle(.91f));
                break;
            case "ironVanguard":
                for(int k=-1;k<=1;k+=2)
                {
                    float delta=k*91*(1-Ease((t-.66f)/.55f));
                    var side = Center + new Vector2(delta+k*142,-107);
                    Line(Center+new Vector2(delta,-154),side,3,Light);
                    Line(side,side+Vector2.up*155,3,Light);
                    Line(side+Vector2.up*155,Center+new Vector2(delta,160),3,Light);
                }
                Star(Center+new Vector2(50,52),25,.5f+.5f*Cos(t*4));
                break;
            case "w73AngelFormula":
                for(int i=0;i<3;i++)
                {
                    var p=new Vector2(453+i*47,455);
                    float r=Ease((t-.71f-i*.17f)/.28f);
                    Quad(p-Vector2.right*13*r,p-Vector2.up*21*r,p+Vector2.right*13*r,p+Vector2.up*21*r,accent);
                    Star(p,13*r,1);
                }
                break;
            case "guluBirthBuffs":
                for(int i=0;i<3;i++) Slash(new Vector2(554-i*27,373),-1.03f,Clamp01((beat-.07f*i)/.31f));
                break;
            case "nianGaoSpellEcho":
                for(int i=0;i<2;i++) Wave(new Vector2(570,335),95,Cycle(1.85f,.5f*i));
                break;
        }
    }

    void DrawTrail()
    {
        alpha = 1;
        float k = SmoothStep(0,1,(exit-.14f)/.675f);
        for(int j=0;j<9;j++)
        {
            float a=Clamp01(k-(j+2)*.023f), b=Clamp01(k-j*.023f);
            var from=Flight(target,a)+new Vector2(69,85)*(1-a);
            var to=Flight(target,b)+new Vector2(69,85)*(1-b);
            Line(from,to,8-j*.72f,accent,(1-j/9f)*Sin(PI*k));
        }
        if(exit<.75f)return;
        float pulse=Clamp01((exit-.75f)/.33f);
        Wave(target,66,pulse);
        Star(target+new Vector2(21,13),35,Sin(PI*pulse));
    }
}
