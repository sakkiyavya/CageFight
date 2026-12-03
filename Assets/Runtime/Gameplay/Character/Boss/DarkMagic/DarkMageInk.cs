using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

internal sealed class DarkMageInk
{
    readonly Mesh mesh;
    readonly List<Vector3> vertices = new List<Vector3>(24000);
    readonly List<Color32> colors = new List<Color32>(24000);
    readonly List<int> indices = new List<int>(42000);
    public const float Tau = PI * 2;
    public static readonly Color shadow = new Color(.034f, .037f, .075f), deep = new Color(.09f, .068f, .16f), plum = new Color(.42f, .20f, .43f), mint = new Color(.30f, .93f, .71f), jade = new Color(.105f, .55f, .46f), gold = new Color(.95f, .69f, .35f), light = new Color(.88f, 1, .84f), pearl = new Color(1, .88f, .61f);
    public DarkMageInk(string name, int order, int layer, Transform parent, Material pigment)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;
        mesh = new Mesh
        {
            name = name
        };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().mesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = pigment;
        r.sortingLayerID = layer;
        r.sortingOrder = order;
    }

    public void Dispose() => UnityEngine.Object.Destroy(mesh);
    public void Begin()
    {
        vertices.Clear();
        colors.Clear();
        indices.Clear();
    }

    public void End()
    {
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
    }

    public static float rnd(float i)
    {
        return Repeat(Sin(i * 56.712f + 4.47f) * 4375.85f, 1);
    }

    public static Vector2 dir(float a) => new Vector2(Cos(a), Sin(a));
    public static Vector2 perp(Vector2 v) => new Vector2(-v.y, v.x);
    public static Color tint(Color c, float a)
    {
        c.a = Clamp01(a);
        return c;
    }

    void V(Vector2 v, Color c)
    {
        vertices.Add(v);
        colors.Add(c);
    }

    public void Tri(Vector2 a, Vector2 b, Vector2 c, Color col)
    {
        int j = vertices.Count;
        V(a, col);
        V(b, col);
        V(c, col);
        indices.Add(j);
        indices.Add(j + 1);
        indices.Add(j + 2);
    }

    public void Ribbon(Func<float, Vector2> curve, float width, Color col, int steps = 22, bool taper = true, float seed = 1)
    {
        if (width <= .0005f || col.a < .007f)
            return;
        int start = vertices.Count;
        Vector2 last = curve(0), p = last;
        for (int j = 0; j <= steps; j++)
        {
            float s = (float)j / steps;
            Vector2 next = j < steps ? curve((float)(j + 1) / steps) : p;
            Vector2 n = perp((next - last).normalized);
            float w = width * (.85f + .15f * Sin(s * 11 + seed)) * (taper ? Pow(Max(0, Sin(PI * s)), .62f) : 1);
            V(p + n * w, col);
            V(p - n * w * (.87f + .13f * Sin(s * 17 + seed)), col);
            if (j > 0)
            {
                int k = start + j * 2;
                indices.Add(k - 2);
                indices.Add(k);
                indices.Add(k - 1);
                indices.Add(k - 1);
                indices.Add(k);
                indices.Add(k + 1);
            }

            last = p;
            p = next;
        }
    }

    public void Stroke(Vector2 a, Vector2 b, float w, Color c)
    {
        var n = perp((b - a).normalized) * w;
        var mid = Vector2.Lerp(a, b, .43f);
        Tri(a, mid + n, b, c);
        Tri(a, b, mid - n * .8f, c);
    }

    public void Disk(Vector2 o, float rx, float ry, Color c, int n = 30)
    {
        if (rx < .001f || ry < .001f || c.a < .005f)
            return;
        int start = vertices.Count;
        V(o, c);
        for (int j = 0; j <= n; j++)
        {
            float a = Tau * j / n;
            V(o + new Vector2(rx * Cos(a), ry * Sin(a)), c);
            if (j > 0)
            {
                indices.Add(start);
                indices.Add(start + j);
                indices.Add(start + j + 1);
            }
        }
    }

    public void Arc(Vector2 o, float rx, float ry, float start, float span, float width, Color c, float turn = 0)
    {
        if (Abs(span) < .01f)
            return;
        Vector2 x = dir(turn), y = perp(x);
        Ribbon(u =>
        {
            float a = start + u * span, rough = 1 + .009f * Sin(7 * a + start) + .006f * Sin(19 * a);
            return o + (x * (Cos(a) * rx) + y * (Sin(a) * ry)) * rough;
        }, width, c, Clamp((int)(Abs(span) * rx * 7) + 7, 10, 110), Abs(span) < 6.27f);
    }

    public void Flake(Vector2 p, float angle, float len, float w, Color c, bool edged = false)
    {
        var d = dir(angle) * len;
        var n = perp(d.normalized) * w;
        var tip = p + d;
        var tail = p - d * .55f;
        Tri(tail, p + n, tip, c);
        Tri(tail, tip, p - n * .65f, c);
        if (edged)
            Tri(p + n, tip, p + n * .4f, tint(pearl, .82f * c.a));
    }

    // Angular sigils share a baseline but have different spurs, cuts and enclosed counters.
    public void Rune(Vector2 p, Vector2 x, Vector2 y, int id, float alpha, float scale = 1)
    {
        x *= scale;
        y *= scale;
        Color c = tint(id % 4 == 0 ? pearl : mint, alpha);
        Action<float, float, float, float> line = (a, b, d, e) => Stroke(p + x * a + y * b, p + x * d + y * e, .015f * scale, c);
        line(-.11f, -.20f, 0, .20f);
        line(0, .20f, .13f, .07f);
        if (id % 3 == 0)
        {
            line(.13f, .07f, -.06f, -.02f);
            line(-.13f, .07f, .10f, -.14f);
        }

        if (id % 3 == 1)
        {
            line(-.15f, .01f, .13f, .07f);
            line(.05f, -.05f, .13f, -.18f);
        }

        if (id % 3 == 2)
        {
            line(.13f, .07f, .06f, -.10f);
            line(.06f, -.10f, -.09f, -.12f);
        }
    }
}
