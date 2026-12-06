using UnityEngine;
using static SpellVfxMesh;

/// <summary>Draws the falling ore, the grounding warning, and the burst from a shared atlas.</summary>
public sealed class CrystalPressVisual : MonoBehaviour, ISpellCastGlyphArt
{
    internal static readonly Rect OreChunk = new Rect(4, 4, 204, 196);
    internal static readonly Rect OrePile = new Rect(218, 4, 290, 134);
    internal static readonly Rect WarningBeacon = new Rect(4, 210, 137, 184);
    internal static readonly Rect OreBurst = new Rect(152, 212, 356, 196);
    internal static readonly Rect Smoke = new Rect(22, 408, 116, 100);
    const float AtlasSize = 512f;
    const float FallTime = .32f;
    const float FireballLife = .58f;
    static readonly Color Amber = new Color(1f, .61f, .22f);
    static readonly Color Hot = new Color(1f, .25f, .27f);
    static readonly Color WhiteHot = new Color(1f, .89f, .64f);
    static readonly Color Ink = new Color(.13f, .042f, .052f);

    [SerializeField] Material atlas;
    [SerializeField] Sprite castGlyph;
    [SerializeField] Material glyphMaterial;
    public Sprite CastGlyph => castGlyph;
    public Material InkMaterial => glyphMaterial;

    SpellVfxMesh surface, effects;
    Vector2 radii;
    float started, rainTime, first, last, lastLanding, armed, exploded, blastLife, nextDraw;
    int drops, landed;
    bool active;

    internal void Begin(Vector2 area, float time, float duration, int count, float firstLanding, float lastLandingAt)
    {
        if (!atlas) return;
        if (effects == null)
        {
            var solid = new Vector2(510.5f / AtlasSize, 1f - 510.5f / AtlasSize);
            surface = new SpellVfxMesh(transform, atlas, null, solidTexel: solid, initialCapacity: 420);
            surface.SetSorting(SortingLayer.NameToID("Map"), short.MaxValue);
            effects = new SpellVfxMesh(transform, atlas, null, solidTexel: solid, initialCapacity: 480);
            effects.SetSorting(SortingLayer.NameToID("OnMap"), 7);
        }

        radii = area;
        started = time;
        rainTime = duration;
        drops = count;
        first = firstLanding;
        last = lastLandingAt;
        lastLanding = armed = exploded = float.NegativeInfinity;
        landed = 0;
        active = true;
        Draw(time);
    }

    internal void Land(int count, float now)
    {
        landed = count;
        lastLanding = now;
        nextDraw = 0f;
    }

    internal void Arm(float now)
    {
        armed = now;
        nextDraw = 0f;
    }

    internal void Burst(float now, float lifetime)
    {
        exploded = now;
        blastLife = lifetime;
        nextDraw = 0f;
    }

    void LateUpdate()
    {
        if (active && Time.deltaTime > 0f && Time.time >= nextDraw) Draw(Time.time);
    }

    void Draw(float now)
    {
        nextDraw = now + 1f / 30f - .0001f;
        Vector3 center = transform.position;
        float elapsed = now - started;
        float charge = Mathf.Clamp01(elapsed / rainTime);
        float pulse = Mathf.Clamp01(1f - (now - lastLanding) / .23f);
        float ratio = radii.y / radii.x;
        surface.Begin();
        effects.Begin();
        if (float.IsNegativeInfinity(exploded))
        {
            bool isArmed = !float.IsNegativeInfinity(armed);
            float alarm = isArmed ? .58f + .42f * Mathf.Abs(Mathf.Cos((now - armed) * 22f)) : 0f;
            Color warning = Color.Lerp(Amber, Hot, Mathf.Max(charge * .85f, alarm));
            surface.Glow(center, radii.x, radii.y, Alpha(warning, .22f + .17f * pulse + .17f * alarm));
            DrawBoundary(center, ratio, warning, pulse, alarm, charge);
            for (int i = 0; i < 8; i++)
            {
                Vector3 radial = Dir((i + .5f) * Mathf.PI / 4f);
                radial.y *= ratio;
                surface.Strip(center + radial * radii.x * .96f, center + radial * radii.x * .83f,
                    .048f, .012f, WhiteHot, Alpha(warning, .62f));
            }

            DrawStones(center, elapsed, pulse);
            DrawTimer(center, charge, warning, alarm);
        }
        else DrawBurst(center, now - exploded, ratio);
        surface.Submit();
        effects.Submit();
    }

    Vector3 LandingPoint(Vector3 center, int index)
    {
        float radius = .14f + .48f * Mathf.Sqrt((index + .5f) / drops);
        Vector3 point = Dir(index * 2.399963f);
        return center + new Vector3(point.x * radii.x * radius, point.y * radii.y * radius);
    }

    void DrawBoundary(Vector3 center, float ratio, Color warning, float pulse, float alarm, float charge)
    {
        const int segments = 48;
        const float start = -Mathf.PI * .5f;
        Vector3 previous = center + Vector3.down * radii.y;
        for (int i = 1; i <= segments; i++)
        {
            Vector3 radial = Dir(start + i * (2f * Mathf.PI / segments));
            radial.y *= ratio;
            Vector3 next = center + radial * radii.x;
            Color highlight = i <= segments * charge ? Color.Lerp(warning, WhiteHot, .57f) : warning;
            float width = .041f + .022f * Mathf.Max(pulse, alarm);
            surface.Strip(previous, next, width + .025f, width + .025f, BlackInk(), BlackInk());
            surface.Strip(previous, next, width, width, highlight, highlight);
            previous = next;
        }
    }

    void DrawStones(Vector3 center, float elapsed, float pulse)
    {
        if (landed > 0)
        {
            float pileSize = Mathf.Lerp(.78f, 2.16f, landed / (float)drops);
            effects.Glow(center + Vector3.up * .25f, pileSize * .62f, .44f,
                Alpha(Hot, .29f + .42f * pulse));
            Cel(effects, OrePile, center + Vector3.up * (pileSize * .20f), pileSize * (1f + .04f * pulse), 0f,
                Color.Lerp(Color.white, WhiteHot * 1.25f, pulse * .80f));
        }
        for (int i = 0; i < drops; i++)
        {
            Vector3 point = LandingPoint(center, i);
            float age = elapsed - MagicEnergySing.LandingTime(i, drops, first, last);
            float size = .41f + (i % 3) * .075f;
            if (age < -FallTime) continue;
            if (age < 0f)
            {
                float progress = Mathf.Clamp01(1f + age / FallTime);
                float fall = (1f - progress * progress) * (2.55f + .24f * (i % 3));
                Vector3 air = point + new Vector3((i % 2 == 0 ? -.38f : .38f) * (1f - progress), fall + size * .40f);
                effects.FeatheredStrip(air + Vector3.up * .67f, air, .014f, .10f, Alpha(Hot, .64f));
                Cel(effects, OreChunk, air, size, (i % 2 == 0 ? 42f : -43f) * progress, Color.white);
                continue;
            }

            float heat = Mathf.Clamp01(1f - age / .24f);
            Cel(effects, OreChunk, point + Vector3.up * size * .30f, size, i * 37f,
                Color.Lerp(Color.white, WhiteHot, Mathf.Max(heat, pulse * .72f)));
            if (heat <= 0f) continue;
            effects.Glow(point + Vector3.up * .24f, .29f, .27f, Alpha(WhiteHot, heat));
            for (int spark = 0; spark < 5; spark++)
            {
                Vector3 heading = Dir(.18f + spark * .61f);
                Vector3 tip = point + heading * (.13f + age * 2.7f);
                effects.FeatheredStrip(tip, tip - heading * .16f, .023f, 0f, Alpha(Amber, heat));
            }
        }
    }

    void DrawTimer(Vector3 center, float charge, Color color, float alarm)
    {
        Vector3 origin = center + new Vector3(-1.08f, 1.88f);
        Cel(effects, WarningBeacon, origin + Vector3.left * .34f, .29f, 0f,
            Color.Lerp(Color.white, WhiteHot, alarm));
        effects.Strip(origin - Vector3.right * .06f, origin + Vector3.right * 2.22f,
            .115f, .115f, BlackInk(), BlackInk());
        effects.Strip(origin, origin + Vector3.right * 2.16f, .058f, .058f,
            Alpha(WhiteHot, .33f), Alpha(WhiteHot, .33f));
        if (charge > .005f)
            effects.Strip(origin, origin + Vector3.right * (2.16f * charge), .058f, .058f, color, WhiteHot);
    }

    static Color BlackInk() => Alpha(Ink, .96f);

    void DrawBurst(Vector3 center, float age, float aspect)
    {
        float t = Mathf.Clamp01(age / FireballLife);
        float expansion = Mathf.Sin(Mathf.Min(1f, t * 2f) * Mathf.PI * .5f);
        float fade = (1f - t) * (1f - t);
        surface.Ring(center, Mathf.Lerp(.32f, radii.x, expansion), .17f * (1f - t), aspect,
            Alpha(Amber, .94f * fade), steps: 48);
        surface.Glow(center, radii.x * expansion, radii.y * expansion, Alpha(Hot, .53f * fade));
        for (int i = 0; i < 6; i++)
        {
            float delay = .10f + .045f * i;
            if (age < delay) continue;
            float drift = Mathf.Clamp01((age - delay) / (blastLife - delay));
            float opacity = Mathf.SmoothStep(0f, .80f, drift / .15f) *
                (1f - Mathf.SmoothStep(0f, 1f, (drift - .34f) / .66f));
            float direction = (i % 2 == 0 ? -1f : 1f) * (.42f + .19f * (i / 2));
            Vector3 plume = center + new Vector3(direction * (.32f + drift * 1.25f),
                .28f + (i % 3) * .19f + drift * .94f);
            Cel(effects, Smoke, plume, Mathf.Lerp(.65f, 1.77f, drift),
                direction * (12f + 25f * drift), Alpha(Color.white, opacity));
        }
        effects.Glow(center + Vector3.up * .40f, 1.5f, 1.08f, Alpha(WhiteHot, .80f * fade));
        Cel(effects, OreBurst, center + Vector3.up * (.37f + .26f * t),
            Mathf.Lerp(1.15f, radii.x * 2.1f, Mathf.Sqrt(t)), 0f, Alpha(Color.white, 1f - t * t));
        for (int i = 0; i < 14; i++)
        {
            Vector3 direction = Dir((i + .2f) * 2.399963f);
            Vector3 tip = center + direction * (expansion * (1f + (i % 4) * .19f)) +
                Vector3.up * (Mathf.Sin(t * Mathf.PI) * (.5f + (i % 3) * .22f));
            effects.FeatheredStrip(tip, tip - direction * .25f, .033f, 0, Alpha(WhiteHot, fade));
        }
    }

    static void Cel(SpellVfxMesh mesh, Rect rect, Vector3 center, float width, float rotation, Color color)
    {
        float height = width * rect.height / rect.width;
        var turn = Quaternion.Euler(0f, 0f, rotation);
        Vector3 x = turn * Vector3.right * (width * .5f);
        Vector3 y = turn * Vector3.up * (height * .5f);
        mesh.TexturedQuad(center - x - y, center - x + y, center + x + y, center + x - y,
            (rect.xMin + .5f) / AtlasSize, (rect.xMax - .5f) / AtlasSize,
            1f - (rect.yMax - .5f) / AtlasSize, 1f - (rect.yMin + .5f) / AtlasSize, color);
    }

    void OnDisable()
    {
        active = false;
        surface?.Hide();
        effects?.Hide();
    }

    void OnDestroy()
    {
        surface?.Dispose();
        effects?.Dispose();
    }
}
