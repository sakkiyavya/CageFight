using UnityEngine;
using static SpellVfxMesh;

/// <summary>Presentation for pooled cat projectiles and directed magic. Gameplay owns all movement and hits.</summary>
[DefaultExecutionOrder(180)]
internal sealed class CatProjectileVisual : MonoBehaviour
{
    internal enum Style { Scatter, Trauma, Nebula, Star, TowerOrb, Thunder, Drain }

    [SerializeField] private Style style;
    [SerializeField] private Material material;
    [SerializeField] private bool overrideTint;
    [SerializeField] private Color customTint = Color.white;

    private Color EffectTint => overrideTint ? customTint : Tint(style);

    private SpellVfxMesh mesh;
    private SpriteRenderer oldSprite;
    private DamageSource damageSource;
    private BoxCollider2D hitbox;
    private Vector3 previous;
    private Vector3 heading;
    private float started;
    private float shrink;
    private bool drawing;
    private bool sampled;
    private bool spriteWasEnabled;

    private void Awake()
    {
        oldSprite = GetComponentInChildren<SpriteRenderer>();
        damageSource = GetComponent<DamageSource>();
        hitbox = GetComponent<BoxCollider2D>();
        if (oldSprite) spriteWasEnabled = oldSprite.enabled;
    }

    private void OnEnable()
    {
        if (damageSource)
        {
            damageSource.DamagingHit += Impact;
            Begin();
        }
    }

    private void OnDisable()
    {
        if (damageSource) damageSource.DamagingHit -= Impact;
        mesh?.Hide();
        drawing = false;
        sampled = false;
        if (oldSprite) oldSprite.enabled = spriteWasEnabled;
    }

    private void OnDestroy() => mesh?.Dispose();

    internal void Begin()
    {
        if (!material) material = CatAttackArt.Ink;
        if (!material) return;
        if (oldSprite) oldSprite.enabled = false;
        started = Time.time;
        shrink = 1f;
        drawing = true;
        sampled = false;
    }

    internal void SetRemaining(float fraction) => shrink = Mathf.Clamp01(fraction);

    internal void Impact(Vector3 point)
    {
        var mark = style switch
        {
            Style.Trauma => CatAttackArt.Mark.Detonation,
            Style.TowerOrb or Style.Star => CatAttackArt.Mark.Ripple,
            _ => CatAttackArt.Mark.Break
        };
        CatMagicImpact.Emit(material, point, EffectTint, style == Style.Trauma ? .83f : .46f,
            sampled ? heading : transform.right, mark);
    }

    private void LateUpdate()
    {
        if (!drawing) return;
        mesh ??= CatAttackArt.Create(transform, material, oldSprite, style == Style.Nebula ? -1 : 2);

        Vector3 at = transform.position;
        Vector3 step = at - previous;
        if (!sampled || step.sqrMagnitude > 4f)
            heading = transform.right;
        else if (step.sqrMagnitude > .00001f)
            heading = step.normalized;
        sampled = true;
        previous = at;

        mesh.Begin();
        Color color = EffectTint;
        float age = Time.time - started;
        switch (style)
        {
            case Style.Scatter: DrawScatter(at, color, age); break;
            case Style.Trauma: DrawTrauma(at, color, age); break;
            case Style.Nebula: DrawNebula(at, age); break;
            case Style.Star: DrawStar(at, color, age); break;
            case Style.TowerOrb: DrawTowerOrb(at, color, age); break;
            case Style.Thunder: DrawThunder(at, color, age); break;
            case Style.Drain: DrawDrain(at, color, age); break;
        }
        mesh.Submit();
    }

    private void DrawScatter(Vector3 at, Color tint, float age)
    {
        // The knot leads. Yarn at the back unspools and snaps as it flies.
        float flick = age * 19f;
        Vector3 tail = at - heading * (.82f + .09f * Mathf.Sin(flick));
        CatAttackArt.Ribbon(mesh, CatAttackArt.Mark.Yarn, tail, at + heading * .29f,
            .62f, .11f, flick, Color.white);
    }

    private void DrawTrauma(Vector3 at, Color tint, float age)
    {
        float reach = hitbox ? (hitbox.offset.x + hitbox.size.x * .5f) * Mathf.Abs(transform.lossyScale.x) : 5f;
        float release = Progress(.014f, .105f, age);
        float fade = 1f - Progress(.108f, .215f, age);
        float length = reach * (.12f + .88f * release);
        float width = .4f + 1.3f * release;
        Vector3 front = at + heading * length;
        mesh.Glow(at, .52f * fade, .49f * fade, Alpha(tint, fade));
        CatAttackArt.Ribbon(mesh, CatAttackArt.Mark.Discharge, at, front,
            width * (.64f + .36f * fade), .12f * release, age * 29f, Alpha(Color.white, fade));
        // A shock front overtakes the jet as the caster's flash collapses.
        CatAttackArt.Stamp(mesh, CatAttackArt.Mark.Detonation, front, heading,
            width * .59f, width * 1.09f, Alpha(Color.white, release * fade * .85f));
    }

    private void DrawNebula(Vector3 at, float age)
    {
        float detach = Progress(0f, .32f, age);
        float shrinkToFlight = Mathf.Lerp(1f, .67f, Progress(.09f, .76f, age));
        float facing = heading.x < 0f ? -1f : 1f;
        float angle = age * 2.9f * detach;
        // Start in the pose of the painted wheel. Keep its oval upright while the interior turns.
        Vector3 horizontal = new Vector3(Mathf.Cos(angle) * facing * 1.35f, Mathf.Sin(angle) * 1.48f) * shrinkToFlight;
        Vector3 vertical = new Vector3(-Mathf.Sin(angle) * facing * 1.35f, Mathf.Cos(angle) * 1.48f) * shrinkToFlight;
        mesh.FeatheredStrip(at - heading * (1.18f * detach), at, .025f, .32f,
            Alpha(new Color(.44f, .67f, 1f), .48f * detach));
        CatAttackArt.Section(mesh, CatAttackArt.Mark.Wheel, at - horizontal, at + horizontal,
            vertical, vertical, 0f, 1f, Alpha(Color.white, Mathf.Lerp(.20f, 1f, Progress(.035f, .14f, age))));
    }

    private void DrawStar(Vector3 at, Color tint, float age)
    {
        mesh.FeatheredStrip(at - heading * .65f, at, .015f, .08f, Alpha(tint, .78f));
        float size = .39f + .04f * Mathf.Sin(age * 20f);
        CatAttackArt.Stamp(mesh, CatAttackArt.Mark.Wheel, at, Dir(age * 7f), size, size,
            overrideTint ? tint : Color.white);
    }

    private void DrawTowerOrb(Vector3 at, Color tint, float age)
    {
        float beat = .5f + .5f * Mathf.Sin(age * 19f);
        float diameter = .67f + .07f * beat;
        for (int i = 2; i >= 1; i--)
        {
            float offset = i * .27f;
            Vector3 trail = at - heading * offset;
            mesh.Glow(trail, diameter * (.48f - i * .09f), diameter * (.43f - i * .09f),
                Alpha(tint, (.42f - i * .10f) * Progress(0f, .08f, age)));
        }
        mesh.Glow(at, diameter * .78f, diameter * .78f, Alpha(tint, .46f));
        CatAttackArt.Stamp(mesh, CatAttackArt.Mark.Orb, at, Dir(.12f * Mathf.Sin(age * 8f)),
            diameter, diameter, Color.white);
    }



    private void DrawThunder(Vector3 at, Color tint, float age)
    {
        float size = .63f + .12f * Mathf.Sin(age * 27f);
        CatAttackArt.Ribbon(mesh, CatAttackArt.Mark.Lightning, at, at - heading * 1.06f,
            .42f, .12f, age * 21f, Alpha(Color.white, .90f));
        CatAttackArt.Stamp(mesh, CatAttackArt.Mark.Storm, at, Dir(age * 7.5f), size, size, Color.white);
    }

    private void DrawDrain(Vector3 at, Color tint, float age)
    {
        float size = Mathf.Sqrt(shrink);
        float upright = heading.x < 0f ? -1f : 1f;
        CatAttackArt.Ribbon(mesh, CatAttackArt.Mark.Spirit, at - heading * (.70f * size),
            at + heading * (.36f * size), .69f * size * upright, .12f * size,
            age * 16f, Alpha(Color.white, Mathf.Min(1f, shrink * 5f)));
    }


    internal static Color Tint(Style kind) => kind switch
    {
        Style.Scatter => new Color(.74f, .67f, 1f),
        Style.Trauma => new Color(.86f, .35f, 1f),
        Style.Nebula => new Color(.48f, .37f, .94f),
        Style.Star => new Color(.66f, .64f, 1f),
        Style.TowerOrb => new Color(.32f, .76f, 1f),
        Style.Thunder => new Color(.35f, .68f, 1f),
        _ => new Color(.76f, .37f, .98f)
    };

    internal static float Progress(float start, float end, float time) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, time));

    internal static Color Highlight(Color tint) => Color.Lerp(tint, Color.white, .67f);
}

