using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One transparent mesh per pooled spell instance. All positions supplied in world space.
internal sealed class SpellVfxMesh
{
    const int VertexBudget = 1800;
    readonly List<Vector3> vertices = new List<Vector3>(VertexBudget);
    readonly List<Color32> colors = new List<Color32>(VertexBudget);
    readonly List<Vector2> uv = new List<Vector2>(VertexBudget);
    readonly int[] indices = new int[VertexBudget];
    readonly Mesh mesh;
    readonly MeshRenderer renderer;
    readonly Transform node;
    Matrix4x4 toLocal;

    public SpellVfxMesh(Transform parent, Material material, SpriteRenderer reference)
    {
        node = new GameObject("Spell effects").transform;
        node.SetParent(parent, false);
        mesh = new Mesh { name = "Spell effects mesh" };
        mesh.MarkDynamic();
        node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = node.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.sortingLayerID = reference ? reference.sortingLayerID : SortingLayer.NameToID("OnMap");
        renderer.sortingOrder = (reference ? reference.sortingOrder : 0) + 1;
        for (int i = 0; i < indices.Length; i++) indices[i] = i;
        Hide();
    }

    public void Begin()
    {
        toLocal = node.worldToLocalMatrix;
        vertices.Clear();
        colors.Clear();
        uv.Clear();
    }

    public void Submit()
    {
        if (vertices.Count == 0) { Hide(); return; }
        mesh.Clear(false);
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetIndices(indices, 0, vertices.Count, MeshTopology.Triangles, 0);
        renderer.enabled = true;
    }

    public void Hide() => renderer.enabled = false;
    public void Dispose() => Object.Destroy(mesh);

    public static Color Alpha(Color c, float a) { c.a = Mathf.Clamp01(a); return c; }
    public static Vector3 Dir(float angle) => new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));

    void Vertex(Vector3 p, Color32 color)
    {
        vertices.Add(toLocal.MultiplyPoint3x4(p));
        colors.Add(color);
        uv.Add(Vector2.one * .5f);
    }

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
    {
        if (vertices.Count + 3 > VertexBudget || (ca.a <= 0 && cb.a <= 0 && cc.a <= 0)) return;
        Vertex(a, ca); Vertex(b, cb); Vertex(c, cc);
    }

    public void Strip(Vector3 a, Vector3 b, float widthA, float widthB, Color ca, Color cb)
    {
        Vector3 d = b - a;
        Vector3 normal = new Vector3(-d.y, d.x).normalized;
        Vector3 x = normal * widthA, y = normal * widthB;
        Triangle(a - x, a + x, b + y, ca, ca, cb);
        Triangle(a - x, b + y, b - y, ca, cb, cb);
    }

    public void Ring(Vector3 p, float radius, float width, float flatten, Color tint,
        float rotation = 0, float sweep = 6.2831853f, int steps = 32)
    {
        Color clear = Alpha(tint, 0);
        for (int i = 0; i < steps; i++)
        {
            Vector3 a = Dir(rotation + sweep * i / steps);
            Vector3 b = Dir(rotation + sweep * (i + 1) / steps);
            a.y *= flatten;
            b.y *= flatten;
            Vector3 innerA = p + a * Mathf.Max(0, radius - width);
            Vector3 innerB = p + b * Mathf.Max(0, radius - width);
            Vector3 crestA = p + a * radius;
            Vector3 crestB = p + b * radius;
            Vector3 outerA = p + a * (radius + width);
            Vector3 outerB = p + b * (radius + width);
            Triangle(innerA, crestA, crestB, clear, tint, tint);
            Triangle(innerA, crestB, innerB, clear, tint, clear);
            Triangle(crestA, outerA, outerB, tint, clear, clear);
            Triangle(crestA, outerB, crestB, tint, clear, tint);
        }
    }

    public void Glow(Vector3 p, float x, float y, Color tint)
    {
        Color edge = Alpha(tint, 0);
        const int steps = 20;
        for (int i = 0; i < steps; i++)
        {
            Vector3 a = Dir(i * Mathf.PI * 2 / steps);
            Vector3 b = Dir((i + 1) * Mathf.PI * 2 / steps);
            Triangle(p, p + new Vector3(a.x * x, a.y * y),
                p + new Vector3(b.x * x, b.y * y), tint, edge, edge);
        }
    }

    public void Crystal(Vector3 foot, Vector3 axis, float length, float width, Color tint)
    {
        Vector3 side = new Vector3(-axis.y, axis.x) * width;
        Vector3 shoulder = foot + axis * (length * .32f);
        Vector3 tip = foot + axis * length;
        Vector3 ridge = shoulder + side * .18f;
        Color bright = Color.Lerp(tint, Color.white, .66f);
        bright.a = tint.a;
        Color shade = new Color(tint.r * .47f, tint.g * .44f, tint.b * .6f, tint.a);
        Triangle(foot, shoulder + side, ridge, shade, tint, bright);
        Triangle(foot, ridge, shoulder - side, shade, bright, shade);
        Triangle(ridge, shoulder + side, tip, bright, tint, bright);
        Triangle(ridge, tip, shoulder - side, bright, bright, shade);
    }

    public void Lightning(Vector3 from, Vector3 to, float jag, float width, float seed, Color tint)
    {
        Vector3 delta = to - from;
        Vector3 side = new Vector3(-delta.y, delta.x).normalized;
        Vector3 previous = from;
        const int segments = 6;
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector3 next = Vector3.Lerp(from, to, t) + side *
                (i == segments ? 0 : Mathf.Sin(i * 9.23f + seed) * jag);
            Strip(previous, next, width, width * .75f, tint, tint);
            previous = next;
        }
    }
}
