using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

// 坐标以三更脚底为原点，+X 为出手方向。图鉴读取同一批顶点，不需要战斗相机。
internal sealed class BellCatBrush
{
    internal readonly List<Vector3> points = new(4096);
    internal readonly List<Color32> colors = new(4096);
    internal readonly List<int> indices = new(10240);
    readonly List<Vector2> uv = new(4096);
    Mesh mesh;
    MeshRenderer paint;
    const float Tau = PI * 2;
    internal float opacity = 1;

    internal void Attach(SpriteRenderer owner, string name)
    {
        var go = new GameObject(name) { layer = owner.gameObject.layer };
        go.transform.SetParent(owner.transform, false);
        mesh = new Mesh { name = name };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        paint = go.AddComponent<MeshRenderer>();
        paint.sharedMaterial = StatusArt.Ink;
        paint.shadowCastingMode = ShadowCastingMode.Off;
        paint.receiveShadows = false;
        paint.lightProbeUsage = LightProbeUsage.Off;
        paint.reflectionProbeUsage = ReflectionProbeUsage.Off;
        paint.enabled = false;
    }

    internal void Clear()
    {
        points.Clear();
        colors.Clear();
        uv.Clear();
        indices.Clear();
        opacity = 1;
    }

    internal void Submit(SpriteRenderer body, int order)
    {
        if (indices.Count == 0) { Hide(); return; }
        mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(indices, 0);
        paint.sortingLayerID = body.sortingLayerID;
        paint.sortingOrder = body.sortingOrder + order;
        paint.enabled = true;
    }

    internal void Hide() { if (paint) paint.enabled = false; }
    internal void Dispose() { if (mesh) Object.Destroy(mesh); }

    internal static Vector2 V(float x, float y) => new Vector2(x, y);
    internal static Vector2 D(float a) => V(Cos(a), Sin(a));
    internal static Vector2 N(Vector2 d) => V(-d.y, d.x);
    internal static Color Tint(int rgb, float alpha = 1) =>
        new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)(Clamp01(alpha) * 255));
    internal static Color Fade(Color c, float a) { c.a *= a; return c; }

    // 粒子初值只依赖编号。不同帧率、暂停重播都走同一条轨迹。
    internal static float R(int seed)
    {
        unchecked
        {
            uint n = (uint)(seed + 17) * 0x9E3779B9u;
            n = (n ^ (n >> 16)) * 0x7feb352du;
            n = (n ^ (n >> 15)) * 0x846ca68bu;
            return ((n ^ (n >> 16)) & 65535) / 65536f;
        }
    }

    void Vertex(Vector2 p, Color c, float side = .5f)
    {
        points.Add(p);
        c.a *= opacity;
        colors.Add(c);
        uv.Add(V(.5f, side));
    }

    void Tri(int a, int b, int c)
    {
        indices.Add(a); indices.Add(b); indices.Add(c);
    }

    internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
    {
        int n = points.Count;
        Vertex(a,col); Vertex(b,col); Vertex(c,col); Vertex(d,col);
        Tri(n,n+1,n+2); Tri(n,n+2,n+3);
    }

    internal void Wash(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color from, Color to)
    {
        int n = points.Count;
        Vertex(a,from); Vertex(b,to); Vertex(c,to); Vertex(d,from);
        Tri(n,n+1,n+2); Tri(n,n+2,n+3);
    }

    internal void Chip(Vector2 p, Vector2 axis, float halfWidth, Color c)
    {
        Vector2 cross = N(axis.normalized) * halfWidth;
        Quad(p - axis, p + cross, p + axis, p - cross - axis * .24f, c);
    }

    // 以顶点色做柔边亮斑，也能画不透明色块。没有发光贴图。
    internal void Oval(Vector2 p, float x, float y, Color c, bool soft = false, float tilt = 0, int steps = 18)
    {
        if (c.a <= .002f || x <= .001f || y <= .001f) return;
        Vector2 u = D(tilt), v = N(u) * y;
        u *= x;
        int start = points.Count;
        Vertex(p,c);
        if (soft) c.a = 0;
        for (int i=0; i<steps; i++)
        {
            float a = Tau * i / steps;
            Vertex(p + u*Cos(a) + v*Sin(a), c);
            Tri(start, start+1+i, start+1+(i+1)%steps);
        }
    }

    void Edge(Vector2 p, Vector2 radius, Color c, bool first)
    {
        int n = points.Count;
        Vertex(p - radius, c, 0);
        Vertex(p + radius, c, 1);
        if (first) return;
        Tri(n-2, n-1, n);
        Tri(n, n-1, n+1);
    }

    // 从同一条三次曲线截取笔锋与笔尾，截段的两端单独收尖，避免整条轨迹同时淡入。
    internal void Stroke(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float width, Color color,
        float from = 0, float to = 1, int steps = 14, float dry = 0)
    {
        if (width < .001f || to-from < .001f || color.a < .002f) return;
        for (int i=0; i<=steps; i++)
        {
            float q = i/(float)steps, u = Lerp(from,to,q), v = 1-u;
            Vector2 p = a*(v*v*v) + b*(3*u*v*v) + c*(3*v*u*u) + d*(u*u*u);
            Vector2 tangent = (b-a)*(v*v) + (c-b)*(2*u*v) + (d-c)*(u*u);
            float w = width * (4*q*(1-q)) * (.46f + 1.04f*q);
            if (dry > 0) w *= 1 + dry * (R(7*i)-.5f);
            Edge(p, N(tangent.normalized)*w, color, i == 0);
        }
    }

    internal void Arc(Vector2 p, float x, float y, float start, float sweep, float width, Color c,
        int steps = 20, float tilt = 0, float dry = 0)
    {
        if (x <= .001f || y <= .001f || width < .001f || c.a < .002f) return;
        Vector2 u = D(tilt), v = N(u);
        for (int i=0; i<=steps; i++)
        {
            float q = i/(float)steps, a = start+sweep*q;
            Vector2 across = u*Cos(a), up = v*Sin(a);
            float w = width * (4*q*(1-q)) * (1 + dry*(R(11*i)-.5f));
            Edge(p+across*x+up*y,(across+up)*w,c,i==0);
        }
    }

    internal void Flash(Vector2 p, float r, float angle, Color hot, Color core)
    {
        if (r <= .01f) return;
        Oval(p, r, r*.76f, Fade(hot,.48f), true);
        Vector2 axis = D(angle) * r;
        Chip(p,axis,r*.083f,core);
        Chip(p,N(axis)*.72f,r*.097f,core);
        Oval(p,r*.13f,r*.13f,core,false,0,9);
    }
}
