using UnityEngine;

// Four columns of illustrated brushes. Width and height are full world-space dimensions.
internal static class CatAttackArt
{
    internal enum Mark { Yarn, Discharge, Wheel, Star, Orb, Storm, Spirit, Break, Sigil, Decree, Chain, Lightning, Detonation, Ripple = 15 }

    private static Material bundledInk;

    // A remote prefab can carry another copy of the atlas with the same name.
    // Never retain that bundle-owned material in the shared impact batch.
    internal static Material Ink
    {
        get
        {
            if (!bundledInk || !bundledInk.mainTexture)
                bundledInk = Resources.Load<Material>("CatAttackInk");
            return bundledInk && bundledInk.mainTexture
                ? SpellVfxMesh.BatchMaterial(bundledInk, bundledInk.mainTexture) : null;
        }
    }

    internal static SpellVfxMesh Create(Transform parent, Material material, SpriteRenderer sorting, int order)
    {
        var ink = Ink;
        return new SpellVfxMesh(parent, ink ? ink : material, sorting, order, new Vector2(.5f, .13f));
    }

    internal static void Stamp(SpellVfxMesh mesh, Mark mark, Vector3 center, Vector3 axis,
        float width, float height, Color tint)
    {
        Vector3 side = new Vector3(-axis.y, axis.x) * (height * .5f);
        Vector3 a = center - axis * (width * .5f);
        Vector3 b = center + axis * (width * .5f);
        Section(mesh, mark, a, b, side, side, 0f, 1f, tint);
    }

    // The two ends stay pinned; the inner spans carry the brush through successive poses.
    internal static void Ribbon(SpellVfxMesh mesh, Mark mark, Vector3 start, Vector3 end,
        float height, float bend, float phase, Color tint)
    {
        Vector3 delta = end - start;
        Vector3 normal = new Vector3(-delta.y, delta.x).normalized;
        Vector3 previous = start;
        Vector3 previousSide = normal * (height * .5f);
        const int spans = 8;
        for (int i = 1; i <= spans; i++)
        {
            float t = i / (float)spans;
            float envelope = Mathf.Sin(t * Mathf.PI);
            Vector3 next = start + delta * t + normal * (bend * envelope * Mathf.Sin(phase + t * 6.2f));
            Vector3 nextSide = normal * (height * (.5f + .10f * envelope * Mathf.Cos(phase + t * 5f)));
            Section(mesh, mark, previous, next, previousSide, nextSide, (i - 1f) / spans, t, tint);
            previous = next;
            previousSide = nextSide;
        }
    }

    // Sample just the central sword or shackle when a unit violates a ward.
    internal static void Emblem(SpellVfxMesh mesh, Mark mark, Vector3 center, float size, Color tint)
    {
        Vector3 right = Vector3.right * (size * .36f), up = Vector3.up * (size * .48f);
        float u = ((int)mark % 4 + .5f) * .25f;
        float v = 1f - ((int)mark / 4 + .5f) * .25f;
        mesh.TexturedQuad(center - right - up, center - right + up, center + right + up, center + right - up,
            u - .038f, u + .038f, v - .055f, v + .055f, tint);
    }

    internal static void Section(SpellVfxMesh mesh, Mark mark, Vector3 a, Vector3 b,
        Vector3 sideA, Vector3 sideB, float from, float to, Color tint)
    {
        const float inset = 8f / 1024f;
        const float size = .25f - 2f * inset;
        float left = ((int)mark % 4) * .25f + inset;
        float bottom = .75f - ((int)mark / 4) * .25f + inset;
        mesh.TexturedQuad(a - sideA, a + sideA, b + sideB, b - sideB,
            left + size * from, left + size * to, bottom, bottom + size, tint);
    }
}
