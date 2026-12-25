using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One transparent mesh per pooled spell instance. All positions supplied in world space.
internal sealed class SpellVfxMesh
{
    // The shared batches use vertex colors and optionally one atlas, not
    // SpriteRenderer per-instance data. Keep these materials local to the client.
    static Material solid, cat;
    internal static Material BatchMaterial(Material fallback, Texture atlas = null)
    {
        var cached = atlas ? cat : solid;
        if (cached && (!atlas || cached.mainTexture == atlas))
            return cached;
        var shader = Resources.Load<Shader>("CombatMesh");
        if (!shader || !shader.isSupported) return fallback;
        var result = new Material(shader) { name = atlas ? "Cat combat ink" : "Combat strokes" };
        if (atlas)
        {
            result.mainTexture = atlas;
            if (cat) Object.Destroy(cat);
            cat = result;
        }
        else solid = result;
        return result;
    }

    const int DefaultIndexBudget = 1800;
    readonly int baseIndexBudget;
    int indexBudget;
    readonly List<Vector3> vertices;
    readonly List<Color32> colors;
    readonly List<Vector2> uv;
    readonly List<int> indices;
    readonly Mesh mesh;
    readonly MeshRenderer renderer;
    readonly Transform node;
    readonly Vector2 solidUV;
    Matrix4x4 toLocal;

    public SpellVfxMesh(Transform parent, Material material, SpriteRenderer reference, int orderOffset = 1, Vector2? solidTexel = null, int initialCapacity = DefaultIndexBudget, int indexBudget = DefaultIndexBudget)
    {
        this.indexBudget = baseIndexBudget = indexBudget;
        vertices = new List<Vector3>(initialCapacity);
        colors = new List<Color32>(initialCapacity);
        uv = new List<Vector2>(initialCapacity);
        indices = new List<int>(initialCapacity);
        solidUV = solidTexel ?? Vector2.one * .5f;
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
        renderer.sortingOrder = (reference ? reference.sortingOrder : 0) + orderOffset;
        Hide();
    }

    public void Begin(int extraIndexBudget = 0)
    {
        indexBudget = baseIndexBudget + extraIndexBudget;
        toLocal = node.worldToLocalMatrix;
        vertices.Clear();
        colors.Clear();
        uv.Clear();
        indices.Clear();
    }

    public void Submit()
    {
        if (vertices.Count == 0) { Hide(); return; }
        mesh.Clear();
        if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(indices, 0);
        renderer.enabled = true;
    }

    public void SetSorting(int layer, int order)
    {
        renderer.sortingLayerID = layer;
        renderer.sortingOrder = order;
    }

    public void SetProperties(MaterialPropertyBlock properties) => renderer.SetPropertyBlock(properties);

    // 共享批次可能比某个 Addressables 材质实例存活更久。
    public void RestoreMaterial(Material material)
    {
        if (material && renderer.sharedMaterial != material) renderer.sharedMaterial = material;
    }

    public void Hide() => renderer.enabled = false;
    public void Dispose() => Object.Destroy(mesh);

    public static Color Alpha(Color c, float a) { c.a = Mathf.Clamp01(a); return c; }
    public static Vector3 Dir(float angle) => new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));

    void Vertex(Vector3 p, Color32 color)
    {
        vertices.Add(toLocal.MultiplyPoint3x4(p));
        colors.Add(color);
        uv.Add(solidUV);
    }

    void Face(int a, int b, int c)
    {
        indices.Add(a);
        indices.Add(b);
        indices.Add(c);
    }

    // Four corners in world space, with independent texture coordinates for atlas ribbons.
    public void TexturedQuad(Vector3 lowerLeft, Vector3 upperLeft, Vector3 upperRight, Vector3 lowerRight,
        float u0, float u1, float v0, float v1, Color tint, float? lowerRightV = null)
    {
        TexturedQuad(lowerLeft, upperLeft, upperRight, lowerRight, new Vector2(u0, v0),
            new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, lowerRightV ?? v0), tint);
    }

    public void TexturedQuad(Vector3 lowerLeft, Vector3 upperLeft, Vector3 upperRight, Vector3 lowerRight,
        Vector2 lowerLeftUV, Vector2 upperLeftUV, Vector2 upperRightUV, Vector2 lowerRightUV, Color tint)
    {
        if (indices.Count + 6 > indexBudget || tint.a <= 0f) return;
        int first = vertices.Count;
        Vertex(lowerLeft, tint); Vertex(upperLeft, tint);
        Vertex(upperRight, tint); Vertex(lowerRight, tint);
        uv[first] = lowerLeftUV; uv[first + 1] = upperLeftUV;
        uv[first + 2] = upperRightUV; uv[first + 3] = lowerRightUV;
        Face(first, first + 1, first + 2);
        Face(first, first + 2, first + 3);
    }

    internal void DrawCel(DrawnContour part,Vector3 origin,Vector3 width,Vector3 height,float warp,float phase,Color tint)
    {
        if(indices.Count+part.indices.Length>indexBudget||tint.a<=0)return;
        int first=vertices.Count;
        // Only the tall parts are carried by the wind; the base stays attached.
        for(int i=0;i<part.points.Length;i++){
            Vector2 p=part.points[i];
            float shear=warp*p.y*p.y*(.66f*Mathf.Sin(p.y*6f+phase)+.34f*Mathf.Sin(p.x*9f-phase));
            Vertex(origin+width*(p.x+shear)+height*p.y,tint);
        }
        for(int i=0;i<part.indices.Length;i++)indices.Add(first+part.indices[i]);
    }

    public void Strip(Vector3 a, Vector3 b, float widthA, float widthB, Color ca, Color cb)
    {
        if (indices.Count + 6 > indexBudget || (ca.a <= 0 && cb.a <= 0)) return;
        Vector3 d = b - a;
        Vector3 normal = new Vector3(-d.y, d.x).normalized;
        Vector3 x = normal * widthA, y = normal * widthB;
        int first = vertices.Count;
        Vertex(a - x, ca); Vertex(a + x, ca);
        Vertex(b + y, cb); Vertex(b - y, cb);
        Face(first, first + 1, first + 2);
        Face(first, first + 2, first + 3);
    }

    public void FeatheredStrip(Vector3 a, Vector3 b, float widthA, float widthB, Color tint)
    {
        if (tint.a <= 0f || indices.Count + 12 > indexBudget) return;
        Vector3 d = b - a;
        Vector3 normal = new Vector3(-d.y, d.x).normalized;
        Vector3 x = normal * widthA, y = normal * widthB;
        Color clear = Alpha(tint, 0f);
        int first = vertices.Count;
        Vertex(a - x, clear); Vertex(a, tint); Vertex(a + x, clear);
        Vertex(b - y, clear); Vertex(b, tint); Vertex(b + y, clear);
        Face(first, first + 1, first + 4);
        Face(first, first + 4, first + 3);
        Face(first + 1, first + 2, first + 5);
        Face(first + 1, first + 5, first + 4);
    }

    internal void GroundRim(Vector3 center, Vector2 radii, Color tint) =>
        Ring(center, radii.x, .07f, radii.y / radii.x, tint, steps: 32);

    public void Ring(Vector3 p, float radius, float width, float flatten, Color tint,
        float rotation = 0, float sweep = 6.2831853f, int steps = 24)
    {
        if (tint.a <= 0 || indices.Count + steps * 12 > indexBudget) return;
        Color clear = Alpha(tint, 0);
        float inner = Mathf.Max(0, radius - width);
        for (int i = 0; i <= steps; i++)
        {
            Vector3 d = Dir(rotation + sweep * i / steps);
            d.y *= flatten;
            int b = vertices.Count;
            Vertex(p + d * inner, clear);
            Vertex(p + d * radius, tint);
            Vertex(p + d * (radius + width), clear);
            if (i == 0) continue;
            int a = b - 3;
            Face(a, a + 1, b + 1); Face(a, b + 1, b);
            Face(a + 1, a + 2, b + 2); Face(a + 1, b + 2, b + 1);
        }
    }

    public void Glow(Vector3 p, float x, float y, Color tint)
    {
        const int steps = 16;
        if (tint.a <= 0 || indices.Count + steps * 3 > indexBudget) return;
        Color edge = Alpha(tint, 0);
        int center = vertices.Count;
        Vertex(p, tint);
        for (int i = 0; i < steps; i++)
        {
            Vector3 d = Dir(i * Mathf.PI * 2 / steps);
            Vertex(p + new Vector3(d.x * x, d.y * y), edge);
            Face(center, center + 1 + i, center + 1 + (i + 1) % steps);
        }
    }

    public void Crystal(Vector3 foot, Vector3 axis, float length, float width, Color tint)
    {
        if (tint.a <= 0 || indices.Count + 12 > indexBudget) return;
        Vector3 side = new Vector3(-axis.y, axis.x) * width;
        Vector3 shoulder = foot + axis * (length * .32f);
        Vector3 tip = foot + axis * length;
        Vector3 ridge = shoulder + side * .18f;
        Color bright = Color.Lerp(tint, Color.white, .66f);
        bright.a = tint.a;
        Color shade = new Color(tint.r * .47f, tint.g * .44f, tint.b * .6f, tint.a);
        int i = vertices.Count;
        Vertex(foot, shade);
        Vertex(shoulder + side, tint);
        Vertex(ridge, bright);
        Vertex(shoulder - side, shade);
        Vertex(tip, bright);
        Face(i, i + 1, i + 2);
        Face(i, i + 2, i + 3);
        Face(i + 2, i + 1, i + 4);
        Face(i + 2, i + 4, i + 3);
    }

    public void Lightning(Vector3 from, Vector3 to, float jag, float width, float seed, Color tint,
        int segments = 6)
    {
        Vector3 delta = to - from;
        Vector3 side = new Vector3(-delta.y, delta.x).normalized;
        Vector3 previous = from;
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
