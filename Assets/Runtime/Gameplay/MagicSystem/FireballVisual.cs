using UnityEngine;
using static SpellVfxMesh;

internal sealed class FireballVisual
{
    public const float ImpactDuration = .28f;
    static readonly Color Orange = new Color(1f, .36f, .035f);
    static readonly Color Gold = new Color(1f, .72f, .15f);
    static readonly Color Hot = new Color(1f, .98f, .72f);

    readonly Sprite[] frames;
    readonly SpriteRenderer flame;
    readonly SpellVfxMesh sparks;
    float animationTime;

    public FireballVisual(Transform root, Material material, Sprite[] frames)
    {
        this.frames = frames;
        flame = new GameObject("Painted flame").AddComponent<SpriteRenderer>();
        flame.transform.SetParent(root, false);
        flame.sortingLayerName = "OnMap";
        flame.sortingOrder = 19;
        flame.sharedMaterial = material;
        flame.enabled = false;
        sparks = new SpellVfxMesh(root, material, flame, 1);
    }

    public void Flight(Vector3 center, Vector2 heading, float distance, float age, float opacity)
    {
        // Anchor the nose so varying cel shapes do not make the contact edge jitter.
        if (opacity >= 1f) animationTime = age;
        float stretch = Mathf.SmoothStep(.43f, 1f, distance / 1.15f);
        Vector3 nose = center + (Vector3)heading * .30f;
        DrawFlame(nose, heading, stretch * opacity, Mathf.Lerp(.6f, 1f, opacity), opacity);
        sparks.Hide();
    }

    public void Impact(Vector3 contact, Vector2 heading, float age)
    {
        // The tail catches up to the nose while the fire folds outward against the surface.
        float squash = Mathf.SmoothStep(0f, 1f, age / .115f);
        float opacity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.048f, .14f, age));
        DrawFlame(contact, heading, Mathf.Lerp(1f, .16f, squash),
            1f + .34f * Mathf.Sin(squash * Mathf.PI), opacity);

        Vector3 axis = heading;
        Vector3 normal = new Vector3(-heading.y, heading.x);
        float flash = 1f - Mathf.SmoothStep(0f, 1f, age / .14f);
        sparks.Begin();
        sparks.Glow(contact, .29f, .39f, Alpha(Orange, flash * .82f));
        sparks.Glow(contact, .12f, .18f, Alpha(Hot, flash * .94f));
        // Uneven angles, speeds and lengths keep the five cinders visually separate.
        for (int i = 0; i < 5; i++)
        {
            float angle = (-69f + i * 33f) * Mathf.Deg2Rad;
            Vector3 ray = -axis * Mathf.Cos(angle) + normal * Mathf.Sin(angle);
            float life = .205f + (i % 3) * .032f;
            float t = Mathf.Clamp01(age / life);
            float alpha = 1f - t * t;
            float start = .39f + .16f * (i % 3);
            Vector3 mid = contact + ray * (start + (1f - (1f - t) * (1f - t)) * (.45f + .095f * i))
                + Vector3.down * (.17f * t * t);
            float length = (.12f + .03f * (i % 3)) * (1f - .6f * t);
            float width = (.022f + .007f * (i % 2)) * alpha;
            Color amber = Alpha(Orange, alpha);
            Color yellow = Alpha(Hot, alpha);
            sparks.Strip(mid - ray * length, mid, 0f, width, amber, yellow);
            sparks.Strip(mid, mid + ray * length, width, 0f, yellow, Alpha(Gold, alpha));
        }
        sparks.Submit();
    }

    void DrawFlame(Vector3 nose, Vector2 heading, float stretch, float height, float opacity)
    {
        flame.enabled = opacity > .001f;
        if (!flame.enabled) return;
        flame.sprite = frames[Mathf.FloorToInt(animationTime * 24f) % frames.Length];
        flame.transform.SetPositionAndRotation(nose,
            Quaternion.Euler(0f, 0f, Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg));
        flame.transform.localScale = new Vector3(stretch, height, 1f);
        flame.color = Alpha(Color.white, opacity);
    }

    public void Hide()
    {
        flame.enabled = false;
        sparks.Hide();
    }

    public void Dispose() => sparks.Dispose();
}
