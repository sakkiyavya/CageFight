using System.Collections.Generic;
using UnityEngine;

/// <summary>将笼使的短划线、火花和冲击波绘入同一个复用的动态网格。</summary>
internal sealed class CageEnvoyVfx
{
    internal static readonly Color Ice = new Color(.43f, .83f, 1f);
    internal static readonly Color White = new Color(.77f, .95f, 1f);
    internal static readonly Color Violet = new Color(.59f, .49f, 1f);
    private readonly List<Vector3> _positions = new List<Vector3>(1280);
    private readonly List<Color32> _colors = new List<Color32>(1280);
    private readonly List<int> _triangles = new List<int>(1920);
    private readonly Mesh _mesh;
    private readonly MeshRenderer _renderer;
    private readonly Transform _transform;

    internal CageEnvoyVfx(Transform owner, Material material, int sortingLayer, int order, string name = "Envoy animated effects")
    {
        var node = new GameObject(name);
        _transform = node.transform;
        _transform.SetParent(owner, false);
        _mesh = new Mesh { name = "Envoy spell strokes" };
        _mesh.MarkDynamic();
        node.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = node.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = material;
        _renderer.sortingLayerID = sortingLayer;
        _renderer.sortingOrder = order;
        _renderer.enabled = false;
    }

    internal void Clear()
    {
        _positions.Clear();
        _colors.Clear();
        _triangles.Clear();
        _renderer.enabled = false;
    }

    internal void Draw()
    {
        if (_positions.Count == 0) return;
        _mesh.Clear(keepVertexLayout: true);
        _mesh.SetVertices(_positions);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_triangles, 0);
        _renderer.enabled = true;
    }

    internal void Dispose() => Object.Destroy(_mesh);

    internal void Scale(Vector2 center, Vector2 velocity, float width, Color tint, Color tip, float light)
    {
        Vector2 cross = Vector2.Perpendicular(velocity.normalized) * width;
        tint.a = tip.a = Mathf.Clamp01(light);
        Quad(center - velocity, center + cross, center + velocity, center - cross * .65f, tint, tint, tip, tint);
    }

    internal void Stroke(Vector2 a, Vector2 b, float width, Color color, float alpha, float tip = .2f)
    {
        Vector2 segment = b - a;
        if (segment.sqrMagnitude < .00001f || alpha <= 0) return;
        Vector2 normal = Vector2.Perpendicular(segment.normalized) * (width * .5f);
        color.a = Mathf.Clamp01(alpha);
        var end = new Color(color.r, color.g, color.b, color.a * tip);
        Quad(a + normal, a - normal, b - normal * .62f, b + normal * .62f, color, color, end, end);
    }

    internal void Beam(Vector2 a, Vector2 b, float width, Color color, float alpha, float tip)
    {
        Vector2 segment = b - a;
        if (segment.sqrMagnitude < .00001f || alpha <= 0) return;
        Vector2 normal = Vector2.Perpendicular(segment.normalized) * (width * .5f);
        color.a = Mathf.Clamp01(alpha);
        var edge = new Color(color.r, color.g, color.b, 0f);
        var end = new Color(color.r, color.g, color.b, color.a * tip);
        float taper = Mathf.Lerp(.18f, .79f, tip);
        Quad(a + normal, a, b, b + normal * taper, edge, color, end, edge);
        Quad(a, a - normal, b - normal * taper, b, color, edge, edge, end);
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
    {
        int i = _positions.Count;
        _positions.Add(_transform.InverseTransformPoint(a));
        _positions.Add(_transform.InverseTransformPoint(b));
        _positions.Add(_transform.InverseTransformPoint(c));
        _positions.Add(_transform.InverseTransformPoint(d));
        _colors.Add(ca);
        _colors.Add(cb);
        _colors.Add(cc);
        _colors.Add(cd);
        _triangles.Add(i);
        _triangles.Add(i + 1);
        _triangles.Add(i + 2);
        _triangles.Add(i);
        _triangles.Add(i + 2);
        _triangles.Add(i + 3);
    }

    internal void Orbit(Vector2 center, Vector2 radius, float angle, int count, Color tint, float alpha, float width)
    {
        float step = 2f * Mathf.PI / count;
        for (int i = 0; i < count; i++)
        {
            float phase = angle + i * step;
            Stroke(center + Vector2.Scale(Unit(phase), radius), center + Vector2.Scale(Unit(phase + step * .70f), radius),
                width, tint, alpha);
        }
    }

    internal void Burst(Vector2 center, float age, float duration, Vector2 area, Color tint, int count)
    {
        float t = age / duration;
        if (t < 0f || t >= 1f) return;
        float distance = Mathf.Sqrt(t);
        Orbit(center, area * (.10f + distance * .90f), t, 13, tint, (1f - t) * .70f, .085f);
        for (int i = 0; i < count; i++)
        {
            Vector2 direction = Vector2.Scale(Unit(i * 2.399963f), area);
            float travel = distance * (.31f + (i % 7) * .11f);
            Vector2 head = center + direction * travel;
            Stroke(head, head - direction * (.08f + .08f * (1f - t)),
                Mathf.Lerp(.105f, .025f, t), i % 3 == 0 ? White : tint, 1f - t);
        }
    }

    internal static Vector2 Unit(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
}
