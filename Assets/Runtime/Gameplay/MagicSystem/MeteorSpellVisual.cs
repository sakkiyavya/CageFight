using UnityEngine;
using static SpellVfxMesh;

internal sealed class MeteorSpellVisual
{
    internal const float AftermathDuration = 1.65f;
    const int ImpactFrameCount = 12;
    const float ImpactFramesPerSecond = 15f;
    const float Tau = 2f * Mathf.PI;

    static readonly Color Ink = new Color(.13f, .055f, .12f);
    static readonly Color Violet = new Color(.53f, .18f, .84f);
    static readonly Color Lilac = new Color(.89f, .56f, 1f);
    static readonly Color Cinder = new Color(.84f, .22f, .09f);
    static readonly Color Gold = new Color(1f, .58f, .22f);
    static readonly Color WhiteHot = new Color(1f, .93f, .70f);
    static readonly float[] RingScales = { .16f, .33f, .54f, .76f, 1f };
    // Radius, plume height and brightness of the twelve authored impact poses.
    static readonly Vector3[] ImpactPoses =
    {
        new Vector3(.10f, .28f, 1f), new Vector3(.23f, .76f, 1f),
        new Vector3(.37f, 1f, .96f), new Vector3(.51f, .95f, .85f),
        new Vector3(.64f, .83f, .76f), new Vector3(.76f, .71f, .64f),
        new Vector3(.86f, .58f, .54f), new Vector3(.94f, .46f, .43f),
        new Vector3(1f, .37f, .34f), new Vector3(1.04f, .29f, .25f),
        new Vector3(1.07f, .22f, .18f), new Vector3(1.09f, .15f, .10f)
    };

    readonly SpellVfxMesh floor, air, rock;
    readonly SpellVfxMesh groundSeals, skySeals;
    Vector3 center, entry;
    float radius, flatten;
    int lastImpactFrame;

    internal MeteorSpellVisual(Transform parent, Material material, Texture2D atlas, Texture2D runeCircle)
    {
        floor = new SpellVfxMesh(parent, material, null, -2, initialCapacity: 1200, indexBudget: 2700);
        air = new SpellVfxMesh(parent, material, null, 10, initialCapacity: 1200);
        rock = new SpellVfxMesh(parent, material, null, 11, initialCapacity: 120);
        groundSeals = new SpellVfxMesh(parent, material, null, -1, initialCapacity: 36);
        skySeals = new SpellVfxMesh(parent, material, null, 12, initialCapacity: 24);
        int layer = SortingLayer.NameToID("Player");
        air.SetSorting(layer, 8);
        skySeals.SetSorting(layer, 9);
        rock.SetSorting(layer, 10);
        var paint = new MaterialPropertyBlock();
        paint.SetTexture("_MainTex", atlas);
        rock.SetProperties(paint);
        paint.SetTexture("_MainTex", runeCircle);
        groundSeals.SetProperties(paint);
        skySeals.SetProperties(paint);
    }

    internal void Begin(SpellRangeGeometry footprint, Camera camera)
    {
        center = footprint.center;
        radius = footprint.radii.x;
        flatten = footprint.radii.y / radius;
        float rise = radius * 1.25f;
        if (camera)
        {
            float depth = camera.WorldToViewportPoint(center).z;
            float top = camera.ViewportToWorldPoint(new Vector3(.5f, 1f, depth)).y;
            rise = Mathf.Max(rise, top - center.y + radius * .50f);
        }
        entry = center + new Vector3(-radius * .45f, rise);
        lastImpactFrame = -1;
    }

    internal void Warning(float progress, float descent)
    {
        floor.Begin();
        air.Begin();
        groundSeals.Begin();
        skySeals.Begin();
        float beat = .78f + .22f * Mathf.Sin(progress * 48f);
        floor.Ring(center, radius - .14f, .14f, flatten, Alpha(Cinder, .76f), steps: 48);
        floor.Glow(center, radius, radius * flatten, Alpha(Ink, .37f + .16f * progress));

        for (int i = 0; i < RingScales.Length; i++)
        {
            float appear = i * .095f;
            float visibility = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(appear, appear + .082f, progress));
            if (i == 0) visibility = Mathf.Max(.34f, visibility);
            float r = radius * RingScales[i];
            float rotation = (i % 2 == 0 ? -1f : 1f) * (progress * (3f + .4f * i) + i);
            Color color = Color.Lerp(Lilac, Gold, Mathf.Clamp01(progress + i * .07f));
            DrawSeal(groundSeals, center, r, flatten, rotation, Alpha(color, visibility * beat));
        }

        float travel = descent * (.27f + .73f * descent);
        Vector3 tip = Vector3.Lerp(entry, center, travel);
        DrawGuide(progress, descent, tip);

        // Lock on from the ground upward. The apertures sit on the same line as the falling rock.
        for (int i = 0; i < 3; i++)
        {
            float appear = .42f + i * .115f;
            float visibility = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(appear, appear + .09f, progress));
            if (visibility <= 0f) continue;
            float height = .14f + i * .16f;
            Vector3 gate = Vector3.Lerp(center, entry, height);
            float size = radius * (.41f - .055f * i);
            float passed = 1f - .65f * Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(1f - height, 1.12f - height, descent));
            DrawSeal(skySeals, gate, size, .24f, progress * (i % 2 == 0 ? 6f : -8f),
                Alpha(Lilac, visibility * passed));
        }

        floor.Submit();
        groundSeals.Submit();
        skySeals.Submit();
        rock.Begin();
        if (descent > 0f)
            DrawFallingRock(tip, (center - entry).normalized);
        rock.Submit();
        air.Submit();
    }

    static void DrawSeal(SpellVfxMesh mesh, Vector3 origin, float radius, float flatten, float angle, Color tint)
    {
        if (tint.a <= 0f) return;
        Vector3 right = Dir(angle) * radius;
        Vector3 up = Dir(angle + Mathf.PI * .5f) * radius;
        right.y *= flatten;
        up.y *= flatten;
        mesh.TexturedQuad(origin - right - up, origin - right + up, origin + right + up, origin + right - up,
            0f, 1f, 0f, 1f, tint);
    }

    void DrawGuide(float progress, float descent, Vector3 tip)
    {
        float lockOn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, .68f, progress));
        if (lockOn <= 0f) return;
        Vector3 source = descent > 0f ? tip : entry;
        Vector3 end = Vector3.Lerp(entry, center, lockOn);
        Vector3 axis = (center - entry).normalized;
        Vector3 normal = new Vector3(-axis.y, axis.x);
        float time = progress * 8f + descent * 1.1f;
        float pulse = .82f + .18f * Mathf.Sin(time * 10f);
        air.FeatheredStrip(source, end, .24f, .29f, Alpha(Violet, pulse * .84f));
        air.Strip(source, end, .038f, .053f, Alpha(Lilac, .82f), Alpha(WhiteHot, .94f));

        const int steps = 16;
        Vector3 previous = source;
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            float curl = Mathf.Sin(t * 26f - time * 12f) * Mathf.Sin(t * Mathf.PI) * .23f;
            Vector3 segment = Vector3.Lerp(source, end, t) + normal * curl;
            air.Strip(previous, segment, .039f, .039f, Alpha(Lilac, .72f), Alpha(Gold, .78f));
            previous = segment;
        }
        for (int i = 0; i < 6; i++)
        {
            float t = Mathf.Repeat(time * .47f + i / 6f, 1f);
            Vector3 head = Vector3.Lerp(source, end, t);
            Vector3 tail = Vector3.Lerp(source, end, Mathf.Max(0f, t - .058f));
            air.FeatheredStrip(tail, head, .035f, .105f, Alpha(WhiteHot, .88f));
        }
        if (lockOn >= .99f)
            air.Glow(center, radius * .125f, radius * .061f, Alpha(Lilac, pulse * .76f));
    }

    void DrawFallingRock(Vector3 tip, Vector3 axis)
    {
        Vector3 normal = new Vector3(-axis.y, axis.x);
        float halfHeight = radius * .20f;
        Vector3 rear = tip - axis * (radius * .81f);
        Paint(tip - axis * (radius * .13f), axis * (radius * 1.9f), normal * (halfHeight * 3.2f),
            .5f, .5f, 1f, .998f, Alpha(Gold, .86f));
        Paint(tip, axis * (radius * .81f), normal * (halfHeight * 2f),
            0f, .5f, .5f, 1f, Color.white);
        for (int i = 0; i < 5; i++)
        {
            float drift = (i - 2) * halfHeight * .17f;
            Vector3 from = rear + normal * drift;
            Vector3 tail = from - axis * radius * (.91f + i * .22f) + normal * drift;
            air.FeatheredStrip(tail, from, radius * .014f, radius * (.12f - i * .013f),
                Alpha(i % 2 == 0 ? Violet : Gold, .84f));
        }
        air.Glow(tip, radius * .20f, radius * .22f, Alpha(WhiteHot, .9f));
        air.FeatheredStrip(tip - axis * radius * .39f, tip + axis * radius * .14f, radius * .10f,
            radius * .027f, Alpha(Gold, .88f));
    }

    void Paint(Vector3 lip, Vector3 width, Vector3 height, float u0, float v0, float u1, float v1, Color tint)
    {
        Vector3 a = lip - width - height * .5f;
        Vector3 b = lip - height * .5f;
        rock.TexturedQuad(a, a + height, b + height, b, u0, u1, v0, v1, tint);
    }

    internal void Impact(float age)
    {
        const float burstSeconds = ImpactFrameCount / ImpactFramesPerSecond;
        int frame = Mathf.Min(ImpactFrameCount - 1, Mathf.FloorToInt(age * ImpactFramesPerSecond));
        if (age < burstSeconds && lastImpactFrame == frame) return;
        lastImpactFrame = frame;
        groundSeals.Hide();
        skySeals.Hide();
        rock.Begin();
        floor.Begin();
        air.Begin();

        float scorch = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, AftermathDuration, age));
        floor.Glow(center, radius * .96f, radius * flatten * .95f, Alpha(Ink, .93f * scorch));
        floor.Ring(center, radius * .37f, radius * .055f, flatten, Alpha(Cinder, .40f * scorch), steps: 36);
        for (int i = 0; i < 10; i++)
        {
            float angle = i * Tau / 10f + Seed(i, 3f) * .34f;
            Vector3 root = At(center, angle, radius * .11f, flatten);
            Vector3 knee = At(center, angle + .07f, radius * .31f, flatten);
            Vector3 tip = At(center, angle - .045f, radius * (.45f + .29f * Seed(i, 8f)), flatten);
            floor.Strip(root, knee, radius * .013f, radius * .009f, Alpha(Cinder, .78f * scorch), Alpha(Ink, .90f * scorch));
            floor.Strip(knee, tip, radius * .009f, 0f, Alpha(Ink, .90f * scorch), Alpha(Ink, .22f * scorch));
        }

        if (age < burstSeconds) DrawBurst(ImpactPoses[frame], frame / (ImpactFrameCount - 1f));
        rock.Submit();
        floor.Submit();
        air.Submit();
    }

    void DrawBurst(Vector3 pose, float t)
    {
        float reach = radius * pose.x;
        float height = radius * .68f * pose.y;
        float alpha = pose.z;
        floor.Ring(center, reach, radius * .057f * (1f - .40f * t), flatten, Alpha(Ink, alpha), steps: 40);
        floor.Ring(center, reach, radius * .027f, flatten, Alpha(WhiteHot, alpha), steps: 40);
        floor.Ring(center, reach * .86f, radius * .07f, flatten, Alpha(Cinder, alpha * .68f), steps: 28);
        floor.Ring(center, reach * .72f, radius * .023f, flatten, Alpha(Violet, alpha * .54f), steps: 24);
        air.Glow(center + Vector3.up * height * .28f, reach * .68f, height, Alpha(Gold, alpha * .78f));
        air.Glow(center + Vector3.up * height * .18f, radius * (.34f - .16f * t), height * .60f,
            Alpha(WhiteHot, alpha));
        // Painted flame cells tumble from contact and flatten into the travelling fire front.
        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? -1f : 1f;
            Vector3 outward = Vector3.right * sign;
            Vector3 lip = center + outward * (reach * .94f);
            Paint(lip + Vector3.up * (height * .16f), outward * (reach * .88f),
                Vector3.up * (height * .53f + radius * .035f), 0f, 0f, .5f, .5f, Alpha(WhiteHot, alpha));

            Vector3 top = center + outward * (reach * .46f) + Vector3.up * (height * .70f);
            Vector3 axis = new Vector3(sign * (.48f + .37f * t), .87f - .45f * t).normalized;
            Vector3 cross = new Vector3(-axis.y * sign, axis.x * sign);
            Paint(top, axis * (height * .82f + radius * .08f), cross * (reach * .32f + radius * .095f),
                .5f, .5f, 1f, 1f, Alpha(Gold, alpha * .95f));
        }
        for (int i = 0; i < 14; i++)
        {
            float angle = i * Tau / 17f + Seed(i, 6f) * .24f;
            float size = .44f + .56f * Seed(i, 9f);
            Vector3 root = At(center, angle, reach * (.16f + t * .42f), flatten);
            Vector3 edge = At(center, angle, reach * (.41f + size * .59f), flatten);
            Vector3 top = edge + Vector3.up * (height * size);
            Vector3 trail = Vector3.Lerp(root, top, .79f);
            air.FeatheredStrip(trail, top, radius * .010f * size, radius * .003f,
                Alpha(i % 4 == 0 ? Lilac : Gold, alpha));
            Vector3 shard = Vector3.Lerp(root, top, .48f + .48f * Seed(i, 1f)) + Dir(angle) * reach * .14f;
            Vector3 axis = Dir(angle + t * 3.2f);
            float shardSize = radius * (.024f + .063f * size) * (1f - .34f * t);
            Paint(shard, axis * shardSize, new Vector3(-axis.y, axis.x) * (shardSize * .75f), .5f, 0f, 1f, .5f,
                Alpha(i % 3 == 0 ? WhiteHot : Color.white, alpha));
        }
    }

    static Vector3 At(Vector3 origin, float angle, float r, float flat)
        => origin + new Vector3(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r * flat);

    static float Seed(int i, float salt) => Mathf.Repeat(Mathf.Sin(i * 113.78f + salt * 51.81f) * 17832.28f, 1f);

    internal void Hide()
    {
        floor.Hide();
        air.Hide();
        rock.Hide();
        groundSeals.Hide();
        skySeals.Hide();
    }

    internal void Dispose()
    {
        floor.Dispose();
        air.Dispose();
        rock.Dispose();
        groundSeals.Dispose();
        skySeals.Dispose();
    }
}
