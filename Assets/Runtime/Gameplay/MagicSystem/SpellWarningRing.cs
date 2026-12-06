using UnityEngine;

/// <summary>A ground-level, ink-edged spell footprint. The outer edge stays fixed during the wind-up.</summary>
public sealed class SpellWarningRing : MonoBehaviour
{
    const int Steps = 64;
    static readonly Color32 Wash = new Color32(120, 43, 34, 33);
    static readonly Color32 Ink = new Color32(52, 28, 26, 255);
    static readonly Color32 Brick = new Color32(137, 61, 47, 255);
    static readonly Color32 Orange = new Color32(249, 105, 58, 255);
    static readonly Color32 Etching = new Color32(231, 97, 45, 156);

    SpellVfxMesh surface;
    Vector2 previousRadii;
    SpellRangeShape shape;
    float previousProgress = -1f;
    Vector3 previousScale;

    internal static SpellWarningRing CreateGround(Transform parent = null) =>
        Create(parent, null, SortingLayer.NameToID("OnMap"), -1);

    public static SpellWarningRing Create(Transform parent, Material sharedMaterial, int sortingLayerID, int sortingOrder)
    {
        var node = new GameObject("Spell warning ring");
        node.transform.SetParent(parent, true);
        var ring = node.AddComponent<SpellWarningRing>();
        if (!sharedMaterial)
        {
            // Unity's built-in sprite material is available in players where runtime shader lookup is stripped.
            var sprite = node.AddComponent<SpriteRenderer>();
            sprite.enabled = false;
            sharedMaterial = sprite.sharedMaterial;
        }
        ring.surface = new SpellVfxMesh(node.transform, sharedMaterial, null);
        ring.surface.SetSorting(sortingLayerID, sortingOrder);
        var properties = new MaterialPropertyBlock();
        properties.SetTexture("_MainTex", Texture2D.whiteTexture);
        properties.SetColor("_Color", Color.white);
        ring.surface.SetProperties(properties);
        return ring;
    }

    public void Draw(Vector3 center, Vector2 radii, float progress01)
        => Draw(new SpellRangeGeometry { center = center, radii = radii }, progress01);

    public void Draw(SpellRangeGeometry area, float progress01)
    {
        Vector3 center = area.center;
        Vector2 radii = area.radii;
        Quaternion rotation = Quaternion.Euler(0f, 0f, area.angle);
        radii.x = Mathf.Max(.05f, radii.x);
        radii.y = Mathf.Max(.035f, radii.y);
        float progress = Mathf.Clamp01(progress01);
        Vector3 scale = transform.lossyScale;
        if (radii == previousRadii && previousProgress == progress && previousScale == scale &&
            shape == area.shape)
        {
            transform.SetPositionAndRotation(center, rotation);
            return;
        }
        transform.SetPositionAndRotation(center, Quaternion.identity);
        shape = area.shape;
        previousRadii = radii;
        previousProgress = progress;
        previousScale = scale;

        // Keep strokes legible on small targets and narrow across the much larger area spells.
        float width = Mathf.Min(Mathf.Clamp(radii.x * .05f, .048f, .095f), radii.y * .25f);
        surface.Begin();
        Edge from = SampleEdge(center, radii, width, 0f);
        for (int i = 1; i <= Steps; i++)
        {
            float t = i / (float)Steps;
            Edge to = SampleEdge(center, radii, width, t);
            Quad(center, from.Outer, to.Outer, center, Wash);
            Quad(from.Outer, from.Inner, to.Inner, to.Outer, Ink);
            float segmentStart = (i - 1) / (float)Steps;
            if (progress > segmentStart && progress < t)
            {
                // Split the leading segment at the exact timer value for continuous motion.
                Edge tip = SampleEdge(center, radii, width, progress);
                Stroke(from, tip, Orange);
                Stroke(tip, to, Brick);
            }
            else Stroke(from, to, progress >= t ? Orange : Brick);
            from = to;
        }

        float stamp = Mathf.Min(radii.x * .11f, radii.y * .4f);
        if (shape == SpellRangeShape.Ellipse)
        {
            Diamond(center + Vector3.down * (radii.y * .52f), stamp, 1f);
            Diamond(center + Vector3.left * (radii.x * .50f), stamp * .82f, .72f);
            Diamond(center + Vector3.right * (radii.x * .55f), stamp * .58f, .48f);
        }
        surface.Submit();
        transform.rotation = rotation;
    }

    struct Edge
    {
        public Vector3 Outer, Inner, PaintOuter, PaintInner;
    }

    Edge SampleEdge(Vector3 center, Vector2 radii, float width, float t)
    {
        float a = Mathf.PI * (.5f + 2f * t);
        float x = Mathf.Cos(a), y = Mathf.Sin(a);
        Vector3 normal = new Vector3(x * radii.y, y * radii.x).normalized;
        float brush = Mathf.Sin(a * 9f) * .065f + Mathf.Sin(a * 23f + .8f) * .042f;
        Vector3 outer = center + new Vector3(radii.x * x, radii.y * y) + normal * (width * brush);
        if (shape != SpellRangeShape.Ellipse)
        {
            Vector2 p = Contour(t);
            outer = center + new Vector3(p.x * radii.x, p.y * radii.y);
            // Inset the polygon toward an interior point so edges meet cleanly at sharp corners.
            Vector2 inside = shape == SpellRangeShape.Fan ? new Vector2(.46f, 0f) : Vector2.zero;
            normal = new Vector3(p.x - inside.x, p.y - inside.y);
        }
        Vector3 stroke = normal * (width * (1f + brush));
        return new Edge { Outer = outer, Inner = outer - stroke,
            PaintOuter = outer - stroke * .23f, PaintInner = outer - stroke * .79f };
    }

    Vector2 Contour(float t)
    {
        if (shape == SpellRangeShape.Fan)
        {
            const float halfAngle = Mathf.PI / 3f;
            float angle = Mathf.Lerp(-halfAngle, halfAngle, Mathf.Clamp01((t - .25f) * 2f));
            float length = Mathf.Clamp01(Mathf.Min(t, 1f - t) * 4f);
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * length;
        }
        float side = t * 4f;
        if (side < 1f) return new Vector2(1f - side * 2f, 1f);
        if (side < 2f) return new Vector2(-1f, 3f - side * 2f);
        if (side < 3f) return new Vector2(side * 2f - 5f, -1f);
        return new Vector2(1f, side * 2f - 7f);
    }

    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        surface.TexturedQuad(a, b, c, d, .5f, .5f, .5f, .5f, color);
    }

    void Stroke(Edge from, Edge to, Color color)
    {
        Quad(from.PaintOuter, from.PaintInner, to.PaintInner, to.PaintOuter, color);
    }

    void Diamond(Vector3 center, float radius, float opacity)
    {
        Vector3 top = center + Vector3.up * (.49f * radius);
        Vector3 right = center + Vector3.right * radius;
        Vector3 bottom = center - Vector3.up * (.49f * radius);
        Vector3 left = center - Vector3.right * radius;
        Color paint = Etching;
        paint.a *= opacity;
        float pen = radius * .055f;
        surface.Strip(top, right, pen, pen * .55f, paint, paint);
        surface.Strip(right, bottom, pen * .55f, pen, paint, paint);
        surface.Strip(bottom, left, pen, pen * .55f, paint, paint);
        surface.Strip(left, top, pen * .55f, pen, paint, paint);
    }

    public void Hide()
    {
        surface?.Hide();
        previousProgress = -1f;
    }

    void OnDestroy() => surface?.Dispose();
}
