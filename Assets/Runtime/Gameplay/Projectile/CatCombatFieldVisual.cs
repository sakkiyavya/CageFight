using UnityEngine;
using static CatProjectileVisual;
using static SpellVfxMesh;

/// <summary>Animated markers on existing pooled ground areas and the thunder guard follower.</summary>
[DefaultExecutionOrder(190)]
internal sealed class CatCombatFieldVisual : MonoBehaviour
{
    internal enum Style { LinkGlyph, AttackWard, MoveWard, ThunderGuard }

    [SerializeField] private Style style;
    [SerializeField] private Material material;

    private SpriteRenderer oldSprite;
    private SpellVfxMesh mesh;
    private float radius, intensity, started, duration, nextDraw;
    private float rising = -1f;
    private CatCombatFieldVisual linked;
    private uint placement, linkedPlacement;
    private float lastFlash;
    private bool playing;
    private bool spriteWasEnabled;

    private void Awake()
    {
        oldSprite = GetComponentInChildren<SpriteRenderer>();
        if (oldSprite) spriteWasEnabled = oldSprite.enabled;
    }

    internal bool PrepareMesh()
    {
        if (!material) material = CatAttackArt.Ink;
        if (!material) return false;
        mesh ??= CatAttackArt.Create(transform, material, oldSprite, style == Style.ThunderGuard ? 1 : 0);
        return true;
    }

    internal bool Begin(float size, float opacity, float lifetime = 0f)
    {
        if (!PrepareMesh()) return false;
        if (oldSprite)
        {
            // Messenger sets the Map sort layer before Begin, after the mesh may have been prepared.
            if (style == Style.AttackWard || style == Style.MoveWard)
                mesh.SetSorting(oldSprite.sortingLayerID, oldSprite.sortingOrder);
            oldSprite.enabled = false;
        }
        radius = Mathf.Max(.1f, size);
        intensity = opacity;
        duration = lifetime;
        started = nextDraw = Time.time;
        rising = -1f;
        lastFlash = float.NegativeInfinity;
        linked = null;
        placement++;
        playing = true;
        return true;
    }

    internal bool BeginThunderGuard(Material sharedMaterial, float size, float peak, float life)
    {
        style = Style.ThunderGuard;
        material = sharedMaterial;
        return Begin(size, peak, life);
    }

    internal void SetIntensity(float opacity) => intensity = opacity;
    internal void SetRise(float progress) => rising = progress;

    internal void LinkTo(CatCombatFieldVisual other)
    {
        linked = other;
        linkedPlacement = other ? other.placement : 0;
    }

    internal void Flash(Vector3 point)
    {
        lastFlash = Time.time;
        var mark = style == Style.AttackWard ? CatAttackArt.Mark.Decree
            : style == Style.MoveWard ? CatAttackArt.Mark.Chain : CatAttackArt.Mark.Ripple;
        CatMagicImpact.Emit(material, point, Tint(), Mathf.Min(radius * .78f, 1.34f), Vector3.right, mark);
    }

    private void LateUpdate()
    {
        if (!playing || Time.time < nextDraw) return;
        nextDraw = Time.time + 1f / 30f;
        float age = Time.time - started;
        float settle = Progress(0f, .16f, age);
        float close = duration > 0 ? 1f - Progress(duration - .25f, duration, age) : 1f;
        float pulse = .84f + Mathf.Sin(age * 5f) * .16f;
        float opacity = intensity * close;
        Vector3 center = transform.position;
        Color tint = Tint();

        mesh.Begin();
        if (style == Style.ThunderGuard)
            DrawGuard(center, tint, age, opacity, settle);
        else
            DrawGlyph(center, tint, age, opacity, pulse, settle);
        mesh.Submit();
    }

    private void DrawGlyph(Vector3 center, Color tint, float age, float opacity, float pulse, float settle)
    {
        float edge = radius * Mathf.Lerp(.64f, 1f, settle);
        if (style == Style.LinkGlyph)
        {
            DrawLink(center, tint, age, opacity, edge);
            return;
        }

        bool decree = style == Style.AttackWard;
        float response = 1f - Progress(0f, .32f, Time.time - lastFlash);
        float size = edge * (1.65f + .11f * response);
        float ink = Mathf.Clamp01(opacity * (.51f + .18f * pulse + response * .27f));
        var mark = decree ? CatAttackArt.Mark.Decree : CatAttackArt.Mark.Chain;
        // Keep the sword and shackle upright. Energy travels around the actual scan perimeter.
        float tilt = decree ? .49f : .54f;
        CatAttackArt.Stamp(mesh, mark, center, Dir(.045f * Mathf.Sin(age * 1.4f)), size, size * tilt, Alpha(Color.white, ink));
        float turn = age * (decree ? .63f : -.87f);
        for (int i = 0; i < 3; i++)
        {
            float angle = turn + i * Mathf.PI * 2f / 3f;
            mesh.Ring(center, edge, edge * .009f, 1f, Alpha(tint, opacity * (.44f + .29f * response)),
                angle, decree ? 1.35f : 1.72f, 12);
        }
        if (response > 0f)
            mesh.Ring(center, edge * (.62f + .36f * response), .055f * response, tilt,
                Alpha(tint, response * opacity * .7f), steps: 32);
    }

    private void DrawLink(Vector3 center, Color tint, float age, float opacity, float edge)
    {
        float rise = Mathf.Max(0f, rising);
        float tilt = .51f + .16f * rise;
        float turn = age * .48f + rise * 1.35f;
        Vector3 across = Dir(turn) * edge;
        Vector3 up = Dir(turn + Mathf.PI * .5f) * edge;
        across.y *= tilt;
        up.y *= tilt;
        if (linked && linked.playing && linked.placement == linkedPlacement)
        {
            Vector3 end = linked.transform.position;
            float alpha = Mathf.Min(opacity, linked.intensity);
            mesh.FeatheredStrip(center, end, .046f, .046f, Alpha(tint, alpha));
            Vector3 bead = Vector3.Lerp(center, end, Mathf.Repeat(age * .78f, 1f));
            mesh.Glow(bead, .12f, .085f, Alpha(Color.white, alpha));
        }
        CatAttackArt.Section(mesh, CatAttackArt.Mark.Sigil, center - across, center + across, up, up,
            0f, 1f, Alpha(Color.white, Mathf.Min(1f, opacity * 1.4f)));
        if (rising < 0f) return;
        float flare = Mathf.Sin(Mathf.PI * rise);
        for (int i = 0; i < 6; i++)
        {
            Vector3 node = center + across * Mathf.Cos(i * Mathf.PI / 3f) + up * Mathf.Sin(i * Mathf.PI / 3f);
            mesh.FeatheredStrip(node, node + Vector3.up * (.34f + .63f * rise),
                .085f * flare, .012f, Alpha(tint, flare * opacity));
        }
    }



    private void DrawGuard(Vector3 center, Color tint, float age, float opacity, float settle)
    {
        float size = radius * (.72f + settle * .28f);
        const int sections = 5;
        for (int i = 0; i < 3; i++)
        {
            float phase = age * 1.8f + i * Mathf.PI * 2f / 3f;
            for (int k = 0; k < sections; k++)
            {
                float t = k / (float)sections, next = (k + 1f) / sections;
                Vector3 n0 = Dir(phase + t * 1.77f), n1 = Dir(phase + next * 1.77f);
                Vector3 a = center + n0 * size, b = center + n1 * size;
                float band = size * (.18f + .045f * Mathf.Sin(age * 18f + i));
                CatAttackArt.Section(mesh, CatAttackArt.Mark.Lightning, a, b, n0 * band, n1 * band,
                    t, next, Alpha(Color.white, Mathf.Min(1f, opacity * 1.5f)));
            }
        }
    }


    private Color Tint() => style switch
    {
        Style.LinkGlyph => new Color(.41f, .94f, 1f),
        Style.AttackWard => new Color(1f, .75f, .30f),
        Style.MoveWard => new Color(.34f, .92f, .84f),
        _ => new Color(.35f, .67f, 1f)
    };

    private void OnDisable()
    {
        playing = false;
        mesh?.Hide();
        if (oldSprite) oldSprite.enabled = spriteWasEnabled;
    }

    private void OnDestroy() => mesh?.Dispose();
}

