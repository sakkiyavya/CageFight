using System;
using UnityEngine;

internal sealed class CollapseWinchEffects
{
    static readonly Color Violet = new Color(.73f, .34f, 1f);
    static readonly Color Lavender = new Color(.92f, .74f, 1f);
    static readonly Color Gold = new Color(1f, .83f, .51f);
    static Sprite filamentArt, ringArt, flashArt;

    readonly Transform root;
    readonly SpriteRenderer reference;
    readonly UniversalWeaponAccents accents;
    readonly SpriteRenderer body, crystal, flash;
    readonly SpriteRenderer[] rings = new SpriteRenderer[3];
    readonly SpriteRenderer[] streaks = new SpriteRenderer[12];

    public Transform Body => body.transform;
    public Transform Crystal => crystal.transform;

    public CollapseWinchEffects(Transform root, SpriteRenderer reference, Texture2D bodyArt, Texture2D crystalArt)
    {
        this.root = root;
        this.reference = reference;
        if (!ringArt)
        {
            ringArt = CreateArt("CollapseWinchRing", 192, p =>
            {
                float edge = Mathf.Abs(p.magnitude - .43f);
                return Mathf.Max(Mathf.Clamp01(1 - edge / .014f),
                    Mathf.Pow(Mathf.Clamp01(1 - edge / .06f), 2f) * .64f);
            });
            filamentArt = CreateArt("CollapseWinchFilament", 48, p =>
                Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(p.x) * 2f), .65f) *
                Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(p.y) * 2f), 1.5f));
            flashArt = CreateArt("CollapseWinchFlash", 96, p =>
            {
                Vector2 q = new Vector2(p.x + p.y, p.x - p.y) * .7071f;
                float star = 1f - Mathf.Min(Mathf.Abs(p.x) * 2.25f + Mathf.Abs(p.y) * 7f,
                    Mathf.Abs(q.x) * 3.8f + Mathf.Abs(q.y) * 6f);
                return Mathf.Max(Mathf.Clamp01(star), Mathf.Pow(Mathf.Clamp01(1f - p.magnitude * 2f), 3f));
            });
        }
        body = MakeSprite("Winch Body", UniversalEngineerWeaponSettings.SpriteFor(bodyArt, false));
        crystal = MakeSprite("Independent Amethyst Projectile", UniversalEngineerWeaponSettings.SpriteFor(crystalArt, false));
        flash = MakeSprite("Compression Flash", flashArt);
        for (int i = 0; i < rings.Length; i++) rings[i] = MakeSprite("Ground Shockwave " + i, ringArt);
        for (int i = 0; i < streaks.Length; i++) streaks[i] = MakeSprite("Amethyst Streak " + i, filamentArt);
        accents = new UniversalWeaponAccents(root, reference);
        Clear();
    }

    static Sprite CreateArt(string name, int size, Func<Vector2, float> opacity)
    {
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var p = new Vector2((x + .5f) / size - .5f, (y + .5f) / size - .5f);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(opacity(p)) * 255));
        }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return UniversalEngineerWeaponSettings.SpriteFor(texture, false);
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite)
    {
        var node = new GameObject(name);
        node.transform.SetParent(root, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (reference) renderer.sharedMaterial = reference.sharedMaterial;
        return renderer;
    }

    public void Clear()
    {
        HideAttack();
        accents.Clear();
    }

    void HideAttack()
    {
        foreach (var ring in rings) ring.enabled = false;
        foreach (var streak in streaks) streak.enabled = false;
        crystal.enabled = flash.enabled = false;
    }

    public void BeginFrame(Vector3 position, float aimAngle, float charge, float now)
    {
        HideAttack();
        float vibration = Mathf.Sin(now * 89f) * .019f * charge;
        Paint(body, position + Vector3.up * vibration, 1.12f + .045f * charge, 1.12f + .045f * charge,
            aimAngle, Color.white, 7);
        if (charge > 0f)
            Paint(flash, position, .47f + charge * .16f, .24f + charge * .1f, aimAngle,
                Fade(Lavender, charge * (.34f + Mathf.Sin(now * 36f) * .18f)), 8);
        accents.Draw(now);
    }

    public void Vent(Vector3 center, float aimAngle)
    {
        var rotation = Quaternion.Euler(0, 0, aimAngle);
        accents.Steam(center + rotation * new Vector3(-.29f, .22f), rotation * new Vector3(-.37f, 1f));
        accents.Steam(center + rotation * new Vector3(.24f, .22f), rotation * new Vector3(.37f, 1f));
    }

    public void Launch(Vector3 origin, Vector2 direction) => accents.Burst(origin, direction, Violet, 9);
    public void Land(Vector3 anchor, float radius, float pullTime)
    {
        accents.Burst(anchor, Vector2.up, Violet, 11);
        accents.strokes.Play(WeaponStroke.Vortex, anchor + Vector3.up * .18f, Vector2.right,
            radius * 1.1f, pullTime, StrokeMotion.Contract, turn: -162f, opacity: .84f, order: 8);
    }
    public void Explode(Vector3 anchor) => accents.Burst(anchor, Vector2.zero, Gold, 21);

    public void DrawFlight(Vector3 origin, Vector3 anchor, float elapsed)
    {
        Vector3 point = Trajectory(origin, anchor, elapsed);
        Vector3 tangent = point - Trajectory(origin, anchor, elapsed - .014f);
        Paint(crystal, point, .49f, .49f, AngleOf(tangent), Color.white, 12);
        Ring(0, anchor, .32f + elapsed * .28f, .52f, Fade(Violet, .56f), 3);
        for (int i = 0; i < 9; i++)
        {
            float at = elapsed - i * .031f;
            if (at <= 0) break;
            float tail = 1f - i / 9f;
            Vector3 a = Trajectory(origin, anchor, at - .047f);
            Vector3 b = Trajectory(origin, anchor, at);
            Line(i, a, b, .13f * tail, Fade(Color.Lerp(Violet, Lavender, tail), tail * .95f));
        }
    }

    static Vector3 Trajectory(Vector3 origin, Vector3 anchor, float t)
    {
        t = Mathf.Clamp01(t);
        return Vector3.Lerp(origin, anchor + Vector3.up * .18f, t) + Vector3.up * (4.6f * t * (1f - t));
    }

    public void DrawPull(Vector3 anchor, float radius, float aspect, float elapsed, float now)
    {
        float t = Mathf.Clamp01(elapsed);
        var center = anchor + Vector3.up * .18f;
        Paint(crystal, center, .44f - .11f * t, .44f - .11f * t, 90f + Mathf.Sin(now * 34f) * 8f, Color.white, 13);
        Ring(0, anchor, radius, aspect, Fade(Violet, .36f - .13f * t), 4);
        Ring(1, anchor, Mathf.Lerp(radius * .9f, .29f, t), aspect, Fade(Lavender, .85f), 5);
        for (int i = 0; i < streaks.Length; i++)
        {
            float life = Mathf.Repeat(t * 1.5f + (i % 4) / 4f, 1f);
            float angle = i * Mathf.PI * 2f / streaks.Length + life * .44f;
            var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * aspect);
            float r = Mathf.Lerp(radius, .11f, life);
            Vector3 tail = anchor + radial * r;
            Vector3 tip = center + radial * Mathf.Max(0f, r - .45f - .32f * life);
            Line(i, tail, tip, .085f + .06f * life, Fade(i % 3 == 0 ? Lavender : Violet, Mathf.Sin(life * Mathf.PI) * .9f));
        }
    }

    public void DrawHold(Vector3 anchor, float elapsed, float now)
    {
        float t = Mathf.Clamp01(elapsed);
        var center = anchor + Vector3.up * .18f;
        float size = Mathf.Lerp(.34f, .15f, t);
        Paint(crystal, center, size, size, 90f, Color.Lerp(Lavender, Color.white, t), 13);
        Paint(flash, center, size * 2f, size * 1.1f, 0f, Fade(Lavender, .58f + Mathf.Sin(now * 34f) * .18f), 14);
    }

    public void DrawBurst(Vector3 anchor, float radius, float aspect, float elapsed)
    {
        float t = Mathf.Clamp01(elapsed);
        float outward = 1f - (1f - t) * (1f - t);
        float rim = radius * Mathf.Lerp(.16f, 1.32f, outward);
        float fade = 1f - t;
        Ring(0, anchor, rim * 1.045f, aspect, Fade(Violet, fade * .94f), 17);
        Ring(1, anchor, rim, aspect, Fade(Gold, fade), 18);
        float echo = Mathf.Clamp01((t - .14f) / .86f);
        Ring(2, anchor, radius * echo * (2f - echo), aspect, Fade(Lavender, (1f - echo) * .64f), 16);
        float flare = Mathf.Clamp01(1f - t * 2.6f);
        Paint(flash, anchor + Vector3.up * .18f, 2.05f + t * 1.5f, 1.35f + t, 0f, Fade(Gold, flare), 21);
        for (int i = 0; i < streaks.Length; i++)
        {
            float angle = i * Mathf.PI * 2f / streaks.Length + .11f * (i % 3);
            var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * aspect);
            float reach = rim * (.62f + .14f * (i % 4));
            Vector3 lift = Vector3.up * (.15f + .3f * Mathf.Sin(t * Mathf.PI));
            Line(i, anchor + radial * Mathf.Max(0, reach - .6f) + lift, anchor + radial * reach + lift,
                .20f * fade, Fade(i % 3 == 0 ? Gold : Violet, fade));
        }
    }

    void Ring(int index, Vector3 point, float radius, float aspect, Color color, int order)
    {
        float width = radius / .43f;
        Paint(rings[index], point, width, width * aspect, 0f, color, order);
    }

    void Line(int index, Vector3 start, Vector3 end, float width, Color color)
    {
        var direction = end - start;
        Paint(streaks[index], (start + end) * .5f, direction.magnitude * 1.4f, width,
            AngleOf(direction), color, 15);
    }

    static float AngleOf(Vector3 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

    static Color Fade(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    void Paint(SpriteRenderer sprite, Vector3 position, float width, float height, float angle, Color color, int order)
    {
        sprite.enabled = color.a > .001f;
        sprite.color = color;
        sprite.sortingLayerID = reference ? reference.sortingLayerID : 0;
        sprite.sortingOrder = (reference ? reference.sortingOrder : 0) + order;
        sprite.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, angle));
        sprite.transform.localScale = new Vector3(width, height, 1f);
    }
}
