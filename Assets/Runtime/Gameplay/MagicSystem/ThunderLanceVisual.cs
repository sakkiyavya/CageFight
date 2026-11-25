using System.Collections.Generic;
using UnityEngine;
using static SpellVfxMesh;

// Charge, lance and contact arcs share one reusable mesh. All points are in world space.
internal sealed class ThunderLanceVisual
{
    static readonly Color Blue = new Color(.22f, .43f, 1f);
    static readonly Color Violet = new Color(.64f, .38f, 1f);
    static readonly Color Ice = new Color(.76f, .94f, 1f);
    readonly SpellVfxMesh mesh;

    public ThunderLanceVisual(Transform root, Material material) =>
        mesh = new SpellVfxMesh(root, material, null, 18);

    public void Charge(Vector3 palm, float age)
    {
        float tick = Mathf.Floor(age * 23f);
        float build = Mathf.SmoothStep(.26f, 1f, age / .28f);
        float radius = (.43f + .04f * Mathf.Sin(tick * 2.1f)) * build;
        mesh.Begin();
        mesh.Glow(palm, radius * 1.45f, radius * 1.3f, Alpha(Blue, .60f));
        for (int i = 0; i < 8; i++)
        {
            float a = i * 2.39996f + .24f * tick;
            Vector3 elbow = palm + Dir(a) * radius * (.51f + .27f * Mathf.Sin(i + tick));
            Vector3 tip = elbow + Dir(a + .67f * Mathf.Sin(i * 4f + tick)) * radius * (.4f + .22f * (i % 4));
            Bolt(palm, elbow, radius * .19f, .035f * build, tick + i, 4, 1);
            mesh.Lightning(elbow, tip, radius * .13f, .014f, tick - i, Ice, 3);
        }
        mesh.Glow(palm, .16f * build, .14f * build, Color.white);
        mesh.Submit();
    }

    public void Discharge(Vector3 from, Vector3 to, List<Collider2D> targets, float age)
    {
        mesh.Begin();
        float flash = Mathf.Clamp01(1f - age / .17f);
        if (flash > 0f)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 side = new Vector3(-axis.y, axis.x);
            float length = Vector3.Distance(to, from);
            float tick = Mathf.Floor(age * 42f);
            mesh.Glow(from, .63f, .49f, Alpha(Blue, .85f * flash));
            Bolt(from, to, Mathf.Min(.17f, length * .05f), .115f, tick + 5f, 15, flash);
            for (int i = 0; i < 6; i++)
            {
                float t = .13f + i * .142f + .055f * Mathf.Sin(tick + i);
                float span = Mathf.Min(length * .18f, .74f) * (.45f + .22f * (i % 4));
                Vector3 ridge = Vector3.Lerp(from, to, t) + side * (i % 2 == 0 ? span : -span);
                Vector3 joint = Vector3.Lerp(from, to, Mathf.Min(1f, t + .25f));
                Bolt(joint, ridge, span * .23f, .044f, i + tick, 5, flash);
                Vector3 tail = ridge - axis * span * (1.05f + .22f * i);
                mesh.Lightning(ridge, tail, span * .20f, .018f, tick + i, Alpha(Violet, flash), 5);
                mesh.Lightning(ridge, tail + side * span * .45f, span * .1f, .009f, tick - i, Alpha(Ice, flash), 3);
            }
            mesh.Glow(to, .24f, .21f, Alpha(Ice, flash));
        }
        // Two short, separated afterimages wrap the moving hitboxes.
        float spark = Mathf.Max(Pulse(age, .19f), Pulse(age, .365f));
        if (spark > 0f)
        {
            float tick = Mathf.Floor(age * 25f);
            foreach (var target in targets)
            {
                if (!target || !target.enabled || !target.gameObject.activeInHierarchy) continue;
                Bounds bounds = target.bounds;
                Vector3 ext = bounds.extents;
                for (int i = 0; i < 3; i++)
                {
                    float a = i * 2.0944f + tick * .35f;
                    Vector3 start = bounds.center + Vector3.Scale(Dir(a), ext) * .87f;
                    Vector3 end = bounds.center + Vector3.Scale(Dir(a + 1.42f), ext) * .87f;
                    mesh.Lightning(start, end, .10f, .046f, tick + i, Alpha(Violet, spark), 5);
                    mesh.Lightning(start, end, .10f, .012f, tick + i, Alpha(Ice, spark), 5);
                }
            }
        }
        mesh.Submit();
    }

    void Bolt(Vector3 from, Vector3 to, float jag, float width, float seed, int segments, float strength)
    {
        Vector3 delta = to - from;
        Vector3 normal = new Vector3(-delta.y, delta.x).normalized;
        Vector3 previous = from;
        Color halo = Alpha(Blue, .68f * strength), edge = Alpha(Ice, strength), core = Alpha(Color.white, strength);
        float previousWidth = width;
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            float noise = Mathf.Sin(i * 5.19f + seed) * Mathf.Cos(i * 2.37f - seed * .6f);
            Vector3 point = from + delta * t + normal * (jag * noise * Mathf.Sin(Mathf.PI * t));
            float nextWidth = width * (1f - .94f * t);
            mesh.Strip(previous, point, previousWidth * 2.2f, nextWidth * 2.2f, halo, halo);
            mesh.Strip(previous, point, previousWidth, nextWidth, edge, edge);
            mesh.Strip(previous, point, previousWidth * .43f, nextWidth * .43f, core, core);
            previous = point;
            previousWidth = nextWidth;
        }
    }

    static float Pulse(float age, float start) => age < start ? 0f : Mathf.Clamp01(1f - (age - start) / .096f);
    public void Hide() => mesh.Hide();
    public void Dispose() => mesh.Dispose();
}
