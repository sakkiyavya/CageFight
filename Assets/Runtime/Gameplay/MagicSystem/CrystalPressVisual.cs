using UnityEngine;
using static SpellVfxMesh;

// One atlas and one dynamic mesh per pooled press. The Animator supplies the release event.
public sealed class CrystalPressVisual : MonoBehaviour, ISpellCastGlyphArt
{
    [SerializeField] Material atlas;
    [SerializeField] Sprite castGlyph;
    [SerializeField] Material glyphMaterial;
    [SerializeField] AudioClip accent;
    public Sprite CastGlyph => castGlyph;
    public Material InkMaterial => glyphMaterial;

    const float Unit = 2.8f / 392f;
    const float Windup = 2.633333f;
    static readonly Rect Base = new Rect(2, 2, 271, 192);
    static readonly Rect LeftJaw = new Rect(280, 2, 108, 273);
    static readonly Rect RightJaw = new Rect(400, 2, 105, 273);
    static readonly Rect LeftShell = new Rect(2, 200, 149, 174);
    static readonly Rect RightShell = new Rect(156, 282, 149, 174);
    static readonly Rect Facets = new Rect(312, 285, 149, 174);
    static readonly Rect Chip = new Rect(4, 399, 120, 94);
    static readonly Color Violet = new Color(.65f, .26f, 1f);
    static readonly Color Lilac = new Color(1f, .84f, 1f);
    // Limit contact trails independently of gameplay hit count.
    readonly Vector3[] contacts = new Vector3[6];
    int contactCount;
    SpellVfxMesh mesh;
    Vector3 ground;
    float start, released, radius, nextFrame;
    bool active, cracked;

    public void Begin(Vector3 point, float reach, SpriteRenderer legacy)
    {
        if (!legacy || !atlas) return;
        legacy.forceRenderingOff = true;
        if (mesh == null)
            mesh = new SpellVfxMesh(transform, atlas, legacy, 4, new Vector2(.97f, .03f), initialCapacity: 768);
        ground = point;
        radius = reach;
        start = Time.time;
        contactCount = 0;
        cracked = false;
        active = true;
        Draw();
    }

    public void MarkContact(Vector3 point)
    {
        if (active && contactCount < contacts.Length) contacts[contactCount++] = point;
    }

    public void Fracture()
    {
        if (!active || cracked) return;
        cracked = true;
        released = Time.time;
        if (accent && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(accent, 32, transform, .52f);
        Draw();
    }

    void LateUpdate()
    {
        if (active && Time.time >= nextFrame) Draw();
    }

    void Draw()
    {
        nextFrame = Time.time + 1f / 30f - .0001f;
        float age = Time.time - start;
        float after = cracked ? Time.time - released : 0f;
        float fade = 1f - Mathf.SmoothStep(0f, 1f, (after - .66f) / .62f);
        if (fade <= 0f) { mesh.Hide(); active = false; return; }

        mesh.Begin();
        float enter = Mathf.SmoothStep(0f, 1f, age / .22f);
        float pressure = Mathf.SmoothStep(0f, 1f, age / Windup);
        float opening = Mathf.Clamp01(after / .14f);
        float recoil = 1f - (1f - opening) * (1f - opening);
        Vector3 foot = ground + Vector3.down * (.18f * (1f - enter) + .33f * (1f - fade));
        Vector3 core = foot + new Vector3(3f * Unit, 261f * Unit + .28f * (1f - enter) - pressure * .075f);
        float jawAngle = cracked ? Mathf.Lerp(-6f, 28f, recoil) - Mathf.Sin(after * 27f) * 5f * Mathf.Exp(-after * 5f)
            : Mathf.Lerp(19f, -6f, pressure);
        DrawJaw(foot, true, jawAngle, fade * enter);
        DrawJaw(foot, false, jawAngle, fade * enter);
        Quad(Base, foot + Vector3.up * (96f * Unit), 271f * Unit, 192f * Unit, 0f, Alpha(Color.white, enter * fade));

        float shellLife = 1f - Mathf.SmoothStep(0f, 1f, (after - .27f) / .46f);
        float gap = cracked ? .14f + recoil * .32f + after * .50f : 0f;
        float shellWidth = 149 * Unit * (1f - pressure * .10f);
        float shellHeight = 174 * Unit * (1f + pressure * .055f);
        if (shellLife > 0f)
        {
            float shellY = cracked ? after * (1.20f - 2.6f * after) : 0f;
            float turn = cracked ? recoil * 15f + after * 23f : 0f;
            Color stone = Color.Lerp(new Color(.64f, .56f, .77f), Color.white, pressure);
            stone.a = enter * shellLife;
            Quad(LeftShell, core + new Vector3(-gap, shellY), shellWidth, shellHeight, turn, stone);
            Quad(RightShell, core + new Vector3(gap, shellY * .77f), shellWidth, shellHeight, -turn, stone);
        }
        if (!cracked)
        {
            Quad(Facets, core, shellWidth, shellHeight, 0f, Alpha(Lilac, pressure * pressure * .95f));
            mesh.Glow(core - Vector3.up * .05f, .14f + pressure * .36f, .17f + pressure * .39f,
                Alpha(Lilac, pressure * pressure * .7f));
        }
        else if (after < .63f) Discharge(core, after);
        mesh.Submit();
    }

    void DrawJaw(Vector3 foot, bool left, float angle, float opacity)
    {
        // Rotate around the two sockets in the pedestal; the feet of the arms stay seated.
        float degrees = left ? angle : -angle;
        Vector3 pivot = foot + new Vector3(left ? -46f : 52f, 125f) * Unit;
        Vector3 offset = new Vector3(left ? -35.5f : 31f, 130.5f) * Unit;
        Vector3 center = pivot + Quaternion.Euler(0, 0, degrees) * offset;
        Rect tile = left ? LeftJaw : RightJaw;
        Quad(tile, center, tile.width * Unit, tile.height * Unit, degrees, Alpha(Color.white, opacity));
    }

    void Discharge(Vector3 core, float age)
    {
        float flash = Mathf.Clamp01(1f - age / .17f);
        mesh.Glow(core, .76f, .57f, Alpha(Violet, flash));
        mesh.Glow(core, .29f, .41f, Alpha(Color.white, flash));
        // Each confirmed contact gets an immediate bright path from the seam. The tail peels away first.
        if (age < .19f)
        {
            for (int i = 0; i < contactCount; i++)
            {
                Vector3 end = contacts[i];
                float t = age / .19f;
                Vector3 tail = Vector3.Lerp(core, end, t * t);
                Vector3 delta = end - tail;
                Vector3 normal = new Vector3(-delta.y, delta.x).normalized;
                Vector3 elbow = tail + delta * .42f + normal * (.09f * (1f - t));
                float width = .14f * (1f - t);
                mesh.FeatheredStrip(tail, elbow, width, width * 1.7f, Alpha(Violet, 1f - t));
                mesh.FeatheredStrip(elbow, end, width * 1.7f, 0f, Alpha(Violet, 1f - t));
                mesh.Strip(tail, elbow, 0f, width * .41f, Lilac, Color.white);
                mesh.Strip(elbow, end, width * .41f, 0f, Color.white, Lilac);
                mesh.Glow(end, .32f, .26f, Alpha(Lilac, 1f - t));
            }
        }

        for (int i = 0; i < 8; i++)
        {
            float t = Mathf.Clamp01(age / (.38f + i % 3 * .105f));
            if (t >= 1f) continue;
            Vector3 dir = Dir(i * 2.39996f + .27f);
            dir.y *= .6f;
            float range = radius * (.66f + (i % 3) * .13f);
            float travel = 1f - Mathf.Pow(1f - t, 3f);
            Vector3 tip = core + dir * (.12f + travel * range) + Vector3.down * (.48f * t * t);
            float tailLength = range * (.13f + .23f * Mathf.Sin(Mathf.PI * t)) * (1f - t);
            Vector3 tail = tip - dir * tailLength;
            mesh.FeatheredStrip(tail, tip, 0, .11f * (1f - t), Alpha(Violet, 1f - t));
            mesh.Strip(tail, tip, .015f * (1f - t), 0f, Alpha(Lilac, 1f - t), Color.white);
            float size = (.26f + .065f * (i % 3)) * (1f - t * .54f);
            float heading = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            Quad(Chip, tip, size, size * .7f, heading - 30f + 18f * t, Alpha(Color.white, 1f - t * t));
        }
    }

    void Quad(Rect tile, Vector3 center, float w, float h, float degrees, Color tint)
    {
        Vector3 right = Dir(degrees * Mathf.Deg2Rad);
        Vector3 y = new Vector3(-right.y, right.x) * (.5f * h);
        Vector3 x = right * (.5f * w);
        const float inv = 1f / 512f;
        mesh.TexturedQuad(center-x-y, center-x+y, center+x+y, center+x-y,
            (tile.xMin + .5f)*inv, (tile.xMax - .5f)*inv,
            1f-(tile.yMax - .5f)*inv, 1f-(tile.yMin + .5f)*inv, tint);
    }

    void OnDisable() { active = false; mesh?.Hide(); }
    void OnDestroy() => mesh?.Dispose();
}
