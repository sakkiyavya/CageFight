using UnityEngine;
using static SpellVfxMesh;

internal sealed class ChainLightningVisual
{
    public const float Afterglow = .26f;
    static readonly Color Cyan = new Color(.22f, .72f, 1f);
    static readonly Color Ice = new Color(.82f, .96f, 1f);
    readonly SpellVfxMesh mesh;

    public ChainLightningVisual(Transform root, Material material) =>
        mesh = new SpellVfxMesh(root, material, null, 20);

    public void Begin() => mesh.Begin();
    public void Submit() => mesh.Submit();
    public void Hide() => mesh.Hide();
    public void Dispose() => mesh.Dispose();

    public void Draw(Vector3 from, Vector3 to, int hop, float age, int shieldFacing)
    {
        bool strike = hop == 0;
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.055f, strike ? .155f : Afterglow, age));
        if (age >= Afterglow) return;

        if (strike)
        {
            Camera camera = Camera.main;
            float top = camera && camera.orthographic
                ? camera.transform.position.y + camera.orthographicSize
                : to.y + 7f;
            from = to + new Vector3(.13f, Mathf.Max(2f, top - to.y + .1f), 0f);
        }

        float strength = fade * (1f - hop * .12f);
        float width = (strike ? .040f : .035f) * Mathf.Lerp(.32f, 1f, fade);
        float span = Vector3.Distance(from, to);
        int segments = strike ? 9 : Mathf.Clamp(Mathf.RoundToInt(span * 3f), 4, 9);
        float jag = strike ? .23f : Mathf.Min(.19f, span * .115f);
        float seed = hop * 6.3f + Mathf.Min(1f, Mathf.Floor(age * 22f)) * .65f;
        Bolt(from, to, jag, width, seed, strength, segments);

        float burst = strength * (1f - Mathf.InverseLerp(.028f, .15f, age));
        if (burst > 0f) Impact(to, strike ? .78f : .31f, burst, seed, shieldFacing);
        if (shieldFacing != 0)
        {
            float rim = 1f - Mathf.InverseLerp(.06f, Afterglow, age);
            Vector3 edge = to + Vector3.right * (shieldFacing * .09f);
            Vector3 upper = edge + new Vector3(-shieldFacing * .18f, .52f);
            Vector3 lower = edge + new Vector3(-shieldFacing * .17f, -.48f);
            mesh.Lightning(upper, edge, .045f, .039f, 1.4f, Alpha(Cyan, rim), 3);
            mesh.Lightning(edge, lower, .045f, .039f, 2.6f, Alpha(Cyan, rim), 3);
            mesh.Lightning(upper, edge, .045f, .014f, 1.4f, Alpha(Ice, rim), 3);
            mesh.Lightning(edge, lower, .045f, .014f, 2.6f, Alpha(Ice, rim), 3);
        }
    }

    void Bolt(Vector3 from, Vector3 to, float jag, float width, float seed, float strength, int segments)
    {
        Vector3 delta = to - from;
        Vector3 normal = new Vector3(-delta.y, delta.x).normalized;
        Vector3 previous = from;
        Color glow = Alpha(Cyan, strength * .55f);
        Color edge = Alpha(Ice, strength);
        Color core = Alpha(Color.white, strength);
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            float offset = i == segments ? 0f : Mathf.Sin(i * 4.49f + seed) * jag;
            Vector3 point = Vector3.Lerp(from, to, t) + normal * offset;
            mesh.Strip(previous, point, width * 2.85f, width * 2.4f, glow, glow);
            mesh.Strip(previous, point, width * 1.06f, width * .93f, edge, edge);
            mesh.Strip(previous, point, width * .55f, width * .44f, core, core);
            previous = point;
        }
    }

    void Impact(Vector3 point, float radius, float strength, float seed, int shieldFacing)
    {
        mesh.Glow(point, radius, radius * .87f, Alpha(Cyan, strength * .54f));
        for (int i = 0; i < 8; i++)
        {
            Vector3 ray = shieldFacing == 0 ? Dir(seed + i * 2.39996f)
                : new Vector3(shieldFacing * Mathf.Cos(-1.35f + i * .38f), Mathf.Sin(-1.35f + i * .38f));
            float length = radius * (.5f + (i % 3) * .24f);
            Vector3 tip = point + ray * length;
            mesh.Strip(point + ray * (radius * .07f), tip, radius * .073f, 0f,
                Alpha(Color.white, strength), Alpha(Cyan, strength * .75f));
            mesh.Strip(tip + ray * .08f, tip + ray * .19f, .015f, 0f,
                Alpha(Ice, strength * .65f), Alpha(Cyan, 0f));
        }
    }
}
