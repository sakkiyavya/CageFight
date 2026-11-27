using UnityEngine;
using static SpellVfxMesh;

internal sealed class ShieldVisual
{
    static readonly Color Honey = new Color(1f, .68f, .26f);
    static readonly Color Silk = new Color(1f, .84f, .54f);
    static readonly Color Ivory = new Color(1f, .97f, .82f);
    readonly SpellVfxMesh shell, hits;
    readonly float[] struck = new float[3];
    readonly float[] angles = new float[3];
    int next;

    public ShieldVisual(Transform root, Material material)
    {
        shell = new SpellVfxMesh(root, material, null, 18);
        hits = new SpellVfxMesh(root, material, null, 19);
        Reset();
    }

    public void Reset()
    {
        for (int i = 0; i < struck.Length; i++) struck[i] = float.NegativeInfinity;
        shell.Hide();
        hits.Hide();
    }

    public void Dispose() { shell.Dispose(); hits.Dispose(); }

    public void Hit(Vector2 direction)
    {
        angles[next] = Mathf.Atan2(direction.y, direction.x);
        struck[next] = Time.time;
        next = (next + 1) % struck.Length;
    }

    public void Draw(Vector3 center, float x, float y, float opacity)
    {
        float breath = .5f + .5f * Mathf.Sin(Time.time * 2.1f);
        shell.Begin();
        shell.Glow(center, x, y, Alpha(Silk, .11f * opacity));
        shell.Ring(center, x * .95f, x * .075f, y / x, Alpha(Honey, (.20f + .035f * breath) * opacity), steps: 40);
        shell.Ring(center, x, x * .018f, y / x, Alpha(Silk, .49f * opacity), steps: 48);
        // Give the shell a few overlapping, tapered brush strokes along its crown and foot.
        Rim(center, x, y, 1.04f, 2.26f, .014f, opacity);
        Rim(center, x, y, 4.00f, 5.43f, .017f, opacity);
        Rim(center, x, y, -.94f, .38f, .019f, opacity * .8f);
        Rim(center + Vector3.up * (.034f * y), x * .98f, y * .97f, 1.29f, 2.12f, .013f, opacity * .77f);
        Rim(center + Vector3.down * (.022f * y), x * 1.015f, y * .98f, 4.39f, 5.54f, .014f, opacity * .8f);
        shell.Submit();

        hits.Begin();
        for (int i = 0; i < struck.Length; i++)
        {
            float age = Time.time - struck[i];
            if (age < .50f) Impact(center, x, y, angles[i], age, opacity);
        }
        hits.Submit();
    }

    void Rim(Vector3 center, float x, float y, float from, float to, float width, float opacity)
    {
        Vector3 last = center + new Vector3(x * Mathf.Cos(from), y * Mathf.Sin(from));
        float previous = 0;
        for (int i = 1; i <= 12; i++)
        {
            float t = i / 12f, angle = Mathf.Lerp(from, to, t);
            float taper = Mathf.Sin(Mathf.PI * t);
            Vector3 p = center + new Vector3(x * Mathf.Cos(angle), y * Mathf.Sin(angle));
            shell.Strip(last, p, x * width * previous, x * width * taper,
                Alpha(Silk, previous * opacity), Alpha(Silk, taper * opacity));
            last = p;
            previous = taper;
        }
    }

    void Impact(Vector3 center, float x, float y, float angle, float age, float opacity)
    {
        Vector3 normal = Dir(angle), tangent = new Vector3(-normal.y, normal.x);
        Vector3 point = center + new Vector3(x * normal.x, y * normal.y);
        float travel = Mathf.Clamp01(age / .50f);
        float fade = (1f - travel) * opacity;
        // Each ripple starts at the contact and curls back onto the surface at its tips.
        for (int wave = 0; wave < 2; wave++)
        {
            Vector3 previous = default;
            float previousWidth = 0;
            for (int j = 0; j <= 16; j++)
            {
                float s = (j - 8f) / 8f, u = Mathf.Abs(s);
                float taper = Mathf.Sin(Mathf.PI * (j / 16f));
                float along = s * (.38f + travel * .53f + wave * .19f);
                float outward = (.072f + .14f * travel + .076f * wave) * Mathf.Sin(u * Mathf.PI) - .66f * along * along;
                Vector3 p = point + normal * (outward * x) + tangent * (along * y);
                float width = x * (.019f - .004f * wave) * taper;
                Color color = Alpha(wave == 0 ? Silk : Honey, fade * .96f);
                if (j > 0)
                {
                    Color halo = Alpha(Honey, fade * .19f);
                    hits.Strip(previous, p, previousWidth * 2.6f, width * 2.6f, halo, halo);
                    hits.Strip(previous, p, previousWidth, width, color, color);
                }
                previous = p;
                previousWidth = width;
            }
        }
        float flash = Mathf.Clamp01(1f - age / .27f);
        hits.Glow(point, x * .32f, x * .32f, Alpha(Honey, flash * .90f * opacity));
        hits.Glow(point, x * .14f, x * .14f, Alpha(Ivory, flash * opacity));
        for (int i = 0; i < 8 && flash > 0; i++)
        {
            float length = i % 2 == 0 ? .34f : .18f;
            Vector3 ray = Dir(i * Mathf.PI * .25f + .13f);
            hits.Strip(point, point + ray * (x * length * flash), x * .041f * flash, 0,
                Alpha(Color.white, opacity * Mathf.Sqrt(flash)), Alpha(Ivory, .42f * flash));
        }
    }
}
