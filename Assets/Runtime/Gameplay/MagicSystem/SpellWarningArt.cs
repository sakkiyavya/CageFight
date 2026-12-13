using System.Collections.Generic;
using UnityEngine;
using static SpellVfxMesh;

// Single batched mesh, below troops. All measurements are in world units.
internal sealed class SpellWarningArt
{
    const float Tau = 2 * Mathf.PI;
    static readonly Color Ink = new Color32(42, 23, 33, 245);
    static readonly Color Cream = new Color32(255, 242, 200, 255);
    static readonly Color Frost = new Color32(174, 237, 255, 255);
    static readonly Color Lilac = new Color32(208, 175, 255, 255);
    readonly SpellVfxMesh mesh;
    List<Collider2D> contacts;
    HashSet<GameObjectProperty> marked;
    Color edge, light;
    float progress, clock;
    bool field;
    Vector3 center;
    Vector2 r;

    internal SpellWarningArt(Transform parent, Material material)
    {
        mesh = new SpellVfxMesh(parent, material, null, -1, initialCapacity: 2048, indexBudget: 9600);
        var block = new MaterialPropertyBlock();
        block.SetTexture("_MainTex", Texture2D.whiteTexture);
        mesh.SetProperties(block);
    }

    internal void Hide() => mesh.Hide();
    internal void Dispose() => mesh.Dispose();

    internal void Draw(SpellWarningFrame f)
    {
        bool enemy = TeamRules.IsEnemySide(f.side);
        bool support = f.id is "shield_spell" or "healing_circle" or "huge_cheese_magic" or "Broom cat magic";
        bool shared = f.id is "fireball" or "Omniscient magic";
        edge = shared ? new Color32(255, 141, 36, 255) :
            support ? (enemy ? new Color32(194, 110, 255, 255) : new Color32(49, 229, 162, 255)) :
            enemy ? new Color32(255, 62, 36, 255) : new Color32(255, 186, 46, 255);
        light = Color.Lerp(edge, Color.white, .64f);
        clock = Time.time;
        progress = f.progress;
        center = f.area.center;
        r = Vector2.Max(f.area.radii, new Vector2(.1f, .065f));
        field = f.active && progress < 0;
        mesh.Begin();
        if (f.invalid)
        {
            Line(center, new Vector3(.22f, .18f), Ink, .065f);
            Line(center, new Vector3(.22f,-.18f), Ink, .065f);
            Line(center, new Vector3(.22f, .18f), Cream, .026f);
            Line(center, new Vector3(.22f,-.18f), Cream, .026f);
        }
        else Paint(f);
        mesh.Submit();
    }

    void Paint(SpellWarningFrame f)
    {
        switch (f.id)
        {
            case "last_minecart":
                Route(f.origin, center, LastMinecartSpell.PlowWidth, true);
                Sector(f.area.angle * Mathf.Deg2Rad);
                break;
            case "Broom cat magic":
                Vector3 axis = Dir(f.area.angle * Mathf.Deg2Rad) * r.x;
                Route(center - axis, center + axis, 2 * r.y, false);
                break;
            case "whale_fall":
                Route(f.origin, center, WhaleFallSpell.BreachWidth, false);
                Ring(r, true);
                for (int i = -1; i <= 1; i += 2)
                {
                    Vector3 join = center + Vector3.up * r.y * .18f;
                    Vector3 tip = join + new Vector3(i * r.x * .48f, r.y * .27f);
                    Vector3 mid = join + new Vector3(i * r.x * .24f, -r.y * .35f);
                    Stroke(join, tip, .016f); Stroke(tip, mid, .016f);
                    Stroke(mid, center + Vector3.down * r.y * .38f, .016f);
                }
                break;
            case "crowbar":
                Target(new Vector2(.45f,.18f)); break;
            case "chain_lightning":
                Ring(r, dashed:true);
                Target(new Vector2(.77f,.29f)); Bolt(center, .15f); break;
            case "shield_spell":
                Target(r);
                Vector3 shield = center + Vector3.down * (r.y + .19f);
                Vector3 top = shield + Vector3.up * .19f;
                for (int j = -1; j <= 1; j += 2)
                {
                    Vector3 corner = shield + new Vector3(j * .21f,.1f);
                    Stroke(top, corner); Stroke(corner, shield + Vector3.down * .25f);
                }
                Plus(shield, .09f); break;
            case "thunder_lance":
                Ring(r, true);
                if (f.storm)
                {
                    Dashed(f.pinA, f.pinB); Dashed(f.pinB, f.pinC); Dashed(f.pinC, f.pinA);
                    Pin(f.pinA); Pin(f.pinB); Pin(f.pinC);
                }
                Bolt(center, .18f); break;
            case "fireball":
                Ring(r); Hazard();
                for (int i = 0; i < 8; i++)
                {
                    float angle = Tau * i / 8 - Mathf.PI / 2;
                    Arc(r * .89f, angle + .018f, Tau / 8 - .036f, Ink, .076f);
                    Arc(r * .89f, angle + .018f, Tau / 8 - .036f,
                        progress >= (i + 1) / 8f ? Cream : edge, .043f);
                }
                Arrows(r * .69f, 8, -1); break;
            case "meteor_fall":
                Ring(r, true); Ring(f.inner, tint:.34f);
                Arrows(r * .78f, 8, 1); break;
            case "brick_slam":
                Ring(r); Target(r * (1.45f - .36f * Mathf.Max(progress, 0))); break;
            case "Unstable ore Magic":
                Ring(r); Arrows(r * 1.12f, 8, 1); break;
            case "magic_energy_sing":
                Ring(r, true);
                Arrows(r * (1.25f - .25f * f.pulse), 4, -1);
                for (int i = 0; i < 4; i++) Gem(Point(r * .53f, i * Tau / 4 + .42f), .13f);
                break;
            case "strange_mine_magic":
                Ring(r, dashed:true);
                if (f.travelling != null)
                    for (int i = 0; i < f.travelling.Length; i++)
                        if (f.travelling[i])
                        {
                            Vector3 end = center + (Vector3)f.fissures[i];
                            mesh.Lightning(center, end, .07f, .069f, i, Ink);
                            mesh.Lightning(center, end, .07f, .032f, i, light);
                        }
                Gem(center, .19f); break;
            case "Bababoyi magic":
                if (!f.bursting)
                {
                    Ring(r, true);
                    Arrows(r * (.82f - .24f * f.pulse), 10, -1);
                }
                Ring(f.inner, f.bursting, tint:f.bursting ? .48f : .2f); break;
            case "hundred_years_ice":
                Ring(r, true); Ring(f.inner, tint:.18f);
                Arc(f.inner * .966f, 0, Tau, Frost, .028f);
                for (int i = 0; i < 10; i++)
                {
                    Snow(Point(f.inner, i * Tau / 10), .21f);
                    Snow(Point(r, (i + .5f) * Tau / 10), .15f);
                }
                break;
            case "entangling_roots":
                Ring(r);
                for (int i = 0; i < 12; i++)
                {
                    float t = i * Tau / 12;
                    Vector3 p = Point(r * (1.08f - .13f * Mathf.Max(0f, progress)), t);
                    mesh.Crystal(p - Dir(t) * .25f, Dir(t + .44f), .44f, .11f, edge);
                }
                break;
            case "dark_drain":
                Ring(r);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 previous = center;
                    for (int j = 1; j <= 14; j++)
                    {
                        Vector3 next = Point(r * (.9f * j / 14), i * Tau / 4 + .12f * j + clock);
                        mesh.Strip(previous, next, .025f, .033f, Lilac, Lilac);
                        previous = next;
                    }
                }
                Arrows(r * .88f, 8, -1); break;
            case "dancing_statue_magic":
                Ring(r, true);
                float beat = f.active ? f.pulse : Mathf.Repeat(clock, 1);
                Arc(r * beat, 0, Tau, Alpha(light, beat), .037f);
                for (int i = 0; i < 8; i++) Gem(Point(r, (i + .5f) * Tau / 8), .115f);
                break;
            case "Kende magic":
            case "Omniscient magic":
                Ring(r);
                if (f.id == "Omniscient magic")
                {
                    Hazard();
                    if (field) Arc(r * .92f, 0, Tau, Alpha(Cream, 1f - f.pulse), .055f);
                }
                for (int i = 0; i < 8; i++)
                {
                    float t = i * Tau / 8;
                    Vector3 p = Point(r * .78f, t);
                    Vector3 n = Dir(t), d = Dir(t + Mathf.PI / 2);
                    Stroke(p - d * .31f, p - n * .17f - d * .17f);
                    Stroke(p - n * .17f - d * .17f, p);
                    Stroke(p, p - n * .17f + d * .17f);
                    Stroke(p - n * .17f + d * .17f, p + d * .31f);
                    if (f.id == "Omniscient magic") Arrow(p + n * .1f, n, .12f);
                }
                break;
            case "Limitless Current":
                Ring(r, dashed:true);
                for (int i = 0; i < 8; i++) Bolt(Point(r, (i+.5f)*Tau/8), .15f);
                for (int i = 0; i < f.charges; i++)
                    Bolt(center + new Vector3((i - .5f * (f.charges-1)) * .4f, -.36f), .14f);
                break;
            case "healing_circle":
                Ring(r);
                if (field) Arc(r * (1 - .35f * f.pulse), 0, Tau, Alpha(light,.7f), .024f);
                for (int i = 0; i < 8; i++)
                    Plus(Point(r + Vector2.one * .21f, i * Tau / 8), .16f);
                break;
            case "huge_cheese_magic":
                Ring(r, true);
                if (f.cheese) MarkAllies(f);
                break;
            default: Ring(r, true); break;
        }
    }

    void MarkAllies(SpellWarningFrame f)
    {
        contacts ??= new List<Collider2D>(32);
        marked ??= new HashSet<GameObjectProperty>();
        f.cheese.QueryRecipients(center, contacts);
        foreach (var contact in contacts)
        {
            var unit = contact.GetComponentInParent<GameObjectProperty>();
            if (!HugeCheeseMagic.Eligible(unit, f.side) || !unit.TryGetComponent<CharacterHealth>(out _) ||
                !marked.Add(unit)) continue;
            UpArrows(unit.transform.position + Vector3.down * .31f);
        }
        if (marked.Count == 0) UpArrows(center);
        contacts.Clear();
        marked.Clear();
    }

    void UpArrows(Vector3 point)
    {
        Arrow(point, Vector3.up, .17f);
        Arrow(point + Vector3.up * .2f, Vector3.up, .17f);
    }

    Vector3 Point(Vector2 size, float t) => center + new Vector3(size.x * Mathf.Cos(t), size.y * Mathf.Sin(t));

    void Ring(Vector2 size, bool marks = false, bool dashed = false, float tint = .24f)
    {
        if (size.x < .01f || size.y < .01f) return;
        int count = size.x > 6 ? 72 : size.x > 2 ? 48 : 32;
        float width = Mathf.Clamp(size.y * .087f, .034f, .066f) * (field ? .72f : 1f);
        if (dashed)
        {
            for (int i = 0; i < count; i++)
            {
                float t = Tau * i / count;
                Stroke(Point(size, t), Point(size, t + Tau * .62f / count), .029f);
            }
            return;
        }
        Color wash = Alpha(edge, field ? .075f : tint);
        Vector3 prev = Point(size, 0);
        for (int i = 1; i <= count; i++)
        {
            Vector3 p = Point(size, Tau * i / count);
            Quad(center, prev, p, center, wash);
            prev = p;
        }
        Arc(size, 0, Tau, Ink, width, count);
        Arc(size, 0, Tau, edge, width * .72f, count);
        Arc(size, 0, Tau, light, width * .28f, count);
        if (marks)
        {
            for (int j = 0; j < 4; j++)
            {
                float a = Tau * j / 4;
                Arrow(Point(size, a), -Dir(a), Mathf.Min(.19f, size.y * .48f));
            }
            if (size.x > 2)
                for (int j = 0; j < 32; j++)
                {
                    float t = Tau * j / 32;
                    Vector3 p = Point(size, t);
                    mesh.Strip(p, p - Dir(t) * .14f, .015f, .015f, light, light);
                }
        }
        if (progress > 0 && size == r)
        {
            Vector2 rim = size + Vector2.one * .097f;
            float sweep = Tau * Mathf.Clamp01(progress);
            Arc(rim, Mathf.PI/2, -sweep, Ink, .044f, count);
            Arc(rim, Mathf.PI/2, -sweep, light, .024f, count);
            Gem(Point(rim, Mathf.PI/2 - sweep), .095f);
        }
    }

    void Arc(Vector2 size, float from, float sweep, Color color, float width, int steps = 40)
    {
        steps = Mathf.Max(2, Mathf.CeilToInt(steps * Mathf.Abs(sweep) / Tau));
        Vector3 p = Point(size, from);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 q = Point(size, from + sweep * i / steps);
            mesh.Strip(p, q, width, width, color, color);
            p = q;
        }
    }

    void Hazard()
    {
        int n = r.x > 6 ? 108 : 56;
        for (int i = 0; i < n; i++)
        {
            float a = Tau * i / n;
            Vector2 inner = r - new Vector2(.31f, .19f);
            Vector3 u = Point(inner, a), v = Point(r, a + 2f/n);
            Quad(u, v, Point(r, a + 5.8f/n), Point(inner, a + 3.8f/n), Ink);
            mesh.Strip(u, v, .034f, .034f, light, light);
        }
    }

    void Route(Vector3 from, Vector3 to, float width, bool rails)
    {
        Vector3 d = to - from;
        d.z = 0;
        float length = d.magnitude;
        if (length < .04f) return;
        d /= length;
        Vector3 n = new Vector3(-d.y,d.x);
        Vector3 w = n * (width * .5f);
        Quad(from - w, from + w, to + w, to - w, Alpha(edge, field ? .085f : .21f));
        if (rails)
            for (float i = .18f; i < length; i += .6f)
            {
                Vector3 p = from + d * i;
                mesh.Strip(p - w, p + w, .045f, .045f, Alpha(Ink,.55f), Alpha(Ink,.55f));
            }
        for (int s = -1; s <= 1; s += 2)
        {
            Stroke(from + w*s, to + w*s);
            Stroke(from + w*s*.83f, to + w*s*.83f, .016f);
            Gem(from + w*s,.12f); Gem(to + w*s,.12f);
        }
        Stroke(from-w,from+w,.018f); Stroke(to-w,to+w,.018f);
        for (float i = .23f + Mathf.Repeat(clock * 1.15f, 1.18f); i < length-.2f; i += 1.18f)
            Arrow(from + d*i, d, .26f);
    }

    void Sector(float angle)
    {
        float half = Mathf.Acos(LastMinecartSpell.HalfDumpAngleCosine);
        Vector3 p = Point(r, angle-half);
        for (int i = 1; i <= 24; i++)
        {
            Vector3 q = Point(r, angle-half+half*2*i/24);
            Quad(center,p,q,center,Alpha(edge,.34f));
            p = q;
        }
        Stroke(center, Point(r, angle-half)); Stroke(center, Point(r, angle+half));
        Arc(r,angle-half,half*2,Ink,.07f,72);
        Arc(r,angle-half,half*2,edge,.045f,72);
        Arc(r,angle-half,half*2,light,.018f,72);
        for (int i = 1; i <= 3; i++) Arc(r*(.3f*i), angle-half,half*2,light,.016f);
        for (int i = -2; i <= 2; i++)
        {
            float t = angle + i*half*.38f;
            Arrow(Point(r,t), Dir(t), .2f);
        }
        Gem(center,.22f);
    }

    void Target(Vector2 size)
    {
        for (int i = 0; i < 4; i++)
        {
            float a = i * Tau / 4;
            Arc(size, a-.57f, 1.14f, Ink, .055f);
            Arc(size, a-.57f, 1.14f, light, .032f);
            Arrow(Point(size + Vector2.one * .09f, a), -Dir(a), .12f);
        }
    }

    void Arrows(Vector2 size, int count, int sign)
    {
        for (int i = 0; i < count; i++)
        {
            float a = (i+.5f)*Tau/count;
            Arrow(Point(size,a), Dir(a)*sign,.16f);
        }
    }

    void Arrow(Vector3 p, Vector3 d, float size)
    {
        Vector3 n = new Vector3(-d.y,d.x);
        Vector3 left = p - d * size * .62f;
        Stroke(left + n * size * .77f, p + d * size * .56f, size*.18f);
        Stroke(left - n * size * .77f, p + d * size * .56f, size*.18f);
    }

    void Stroke(Vector3 a, Vector3 b, float width = .032f)
    {
        mesh.Strip(a,b,width*1.85f,width*1.85f,Ink,Ink);
        mesh.Strip(a,b,width,width,edge,edge);
        mesh.Strip(a,b,width*.54f,width*.54f,light,light);
    }

    void Line(Vector3 p, Vector3 axis, Color c, float w) => mesh.Strip(p-axis,p+axis,w,w,c,c);

    void Plus(Vector3 p, float size)
    {
        Stroke(p-Vector3.up*size,p+Vector3.up*size,size*.31f);
        Stroke(p-Vector3.right*size,p+Vector3.right*size,size*.31f);
    }

    void Snow(Vector3 p, float size)
    {
        for (int j = 0; j < 3; j++)
        {
            Vector3 d = Dir(j * Tau/6);
            Line(p,d*size,Ink,.036f); Line(p,d*size,Frost,.021f);
            for (int s = -1; s <= 1; s += 2)
                Line(p+d*size*s*.63f,new Vector3(-d.y,d.x)*size*.26f,Frost,.015f);
        }
    }

    void Bolt(Vector3 p, float size)
    {
        Vector3 d = new Vector3(.54f,1)*size, n = Vector3.right * (.46f*size);
        Stroke(p+d,p-n); Stroke(p-n,p+n); Stroke(p+n,p-d);
    }

    void Gem(Vector3 p, float size)
    {
        Vector3 h = Vector3.up * size, w = Vector3.right * size;
        Quad(p-w,p+h,p+w,p-h,Ink);
        Quad(p-w*.78f,p+h*.78f,p+w*.78f,p-h*.78f,edge);
        Quad(p-w*.78f,p+h*.78f,p+w*.78f,p,light);
    }

    void Pin(Vector3 p)
    {
        mesh.Ring(p,.55f,.07f,.36f,light);
        Bolt(p+Vector3.up*.24f,.17f);
    }

    void Dashed(Vector3 a, Vector3 b)
    {
        int n = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a,b)*4),1,48);
        for(int i=0;i<n;i++)
        {
            Vector3 start=Vector3.Lerp(a,b,(float)i/n), end=Vector3.Lerp(a,b,(i+.68f)/n);
            mesh.Strip(start,end,.047f,.047f,Ink,Ink);
            mesh.Strip(start,end,.023f,.023f,Lilac,Lilac);
        }
    }

    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color) =>
        mesh.TexturedQuad(a,b,c,d,0,1,0,1,color);
}
