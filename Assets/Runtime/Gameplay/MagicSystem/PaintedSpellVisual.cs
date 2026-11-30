using UnityEngine;

// The animator on older spells still supplies gameplay events. Its sprite track
// is hidden independently, so switching the illustration never retimes a hit.
public sealed class PaintedSpellVisual : MonoBehaviour, ISpellCastGlyphArt
{
    public enum Motif { Crowbar, Statue, Cheese, Ice, Resonator, Maw, Meteor, Ram, Broom, Furnace, Astrolabe }

    [SerializeField] Motif motif;
    [SerializeField] Sprite resting, energized, fragment;
    [SerializeField] SpriteRenderer legacyBody;
    [SerializeField] Material inkMaterial;
    [SerializeField] AudioClip accent;
    [SerializeField, Min(.1f)] float size = 2f;

    SpriteRenderer body;
    readonly SpriteRenderer[] chips = new SpriteRenderer[7];
    float start, strike, exit, lastSound, radius;
    bool landed, active;

    public Sprite CastGlyph => fragment;
    public Material InkMaterial => inkMaterial;

    void Awake()
    {
        if (legacyBody) legacyBody.forceRenderingOff = true;
        body = Layer("Illustration", resting, 2);
        for (int i = 0; i < chips.Length; i++)
            chips[i] = Layer("Fragment", fragment, 4);
    }

    SpriteRenderer Layer(string label, Sprite sprite, int order)
    {
        var node = new GameObject(label);
        node.transform.SetParent(transform, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = inkMaterial;
        renderer.sortingLayerID = SortingLayer.NameToID("OnMap");
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }

    public void Begin(float reach)
    {
        radius = reach;
        start = Time.time;
        strike = lastSound = float.NegativeInfinity;
        exit = float.PositiveInfinity;
        landed = false;
        active = true;
        Draw();
    }

    public void Land() => landed = true;
    public void Fade() => exit = Time.time;

    public void Strike()
    {
        if (!active) return;
        strike = Time.time;
        PlayAccent();
        Draw();
    }

    public void ProjectileContact(Vector3 point, Vector3 direction)
    {
        if (!active) return;
        SpellImpactBatch.ShowShaving(point, direction, fragment, inkMaterial);
        PlayAccent();
    }

    void PlayAccent()
    {
        if (accent && Time.time - lastSound >= .65f && AudioManager.Instance)
        {
            AudioManager.Instance.PlayEffectClip(accent, 32, transform, .52f);
            lastSound = Time.time;
        }
    }

    void LateUpdate()
    {
        if (active && Time.deltaTime > 0f) Draw();
    }

    void Draw()
    {
        float age = Time.time - start;
        float beat = Time.time - strike;
        float kick = Mathf.Clamp01(1f - beat / .36f);
        float opacity = Mathf.Clamp01(1f - (Time.time - exit) / .38f);
        float enter = Mathf.SmoothStep(.36f, 1f, age / .18f);
        float bounce = Mathf.Sin(age * 8f);
        float angle = 0f, height = 0f, stretch = 1f;
        bool lit = kick > 0f;
        bool flying = motif == Motif.Crowbar || motif == Motif.Meteor && !landed;
        switch (motif)
        {
            case Motif.Crowbar:
                lit = age > .10f;
                enter = 1f;
                angle = 43f; // Align the diagonal painting with the long axis of the hitbox.
                break;
            case Motif.Statue:
                angle = 9f * bounce;
                height = .12f * Mathf.Abs(bounce);
                lit = bounce > 0f;
                break;
            case Motif.Cheese:
                height = .55f * Mathf.Sin(Mathf.Clamp01(age / .6f) * Mathf.PI);
                stretch += .17f * kick;
                lit = age > .08f;
                opacity *= Mathf.Clamp01(1.6f - age * 1.5f);
                break;
            case Motif.Ice:
                lit = age > .27f;
                stretch += .07f * kick;
                height = -.45f * (1f - opacity);
                break;
            case Motif.Resonator:
                height = .18f + .09f * bounce;
                if (kick > 0f) angle = kick * Mathf.Sin(beat * 48f) * 9f;
                break;
            case Motif.Maw:
                lit = age > .45f;
                stretch += .15f * kick;
                angle = 3f * bounce * kick;
                break;
            case Motif.Meteor:
                enter = 1f;
                lit = landed;
                if (landed && beat < float.PositiveInfinity)
                    opacity *= Mathf.Clamp01(1f - beat * 6f);
                break;
            case Motif.Ram:
                height = Mathf.Max(0f, 1f - age / .28f) * 1.8f;
                stretch -= .18f * kick;
                break;
            case Motif.Broom:
                angle = 20f * Mathf.Sin(age * 10f);
                height = .28f + .13f * bounce;
                break;
            case Motif.Furnace:
                angle = 4f * Mathf.Sin(age * 25f) * (.3f + kick);
                stretch += .14f * kick;
                break;
            case Motif.Astrolabe:
                angle = 12f * Mathf.Sin(age * 5f);
                height = .35f + .14f * bounce;
                break;
        }

        body.sprite = lit ? energized : resting;
        // World sizes remain consistent on legacy roots imported at 1.4x and 2x.
        float width = size * enter;
        float spriteScale = Fit(body.sprite, width);
        float foot = flying ? 0f : body.sprite.bounds.extents.y * spriteScale * stretch;
        Vector3 center = transform.position;
        Quaternion rotation = flying ? transform.rotation : Quaternion.identity;
        Place(body, center + Vector3.up * (height + foot), rotation * Quaternion.Euler(0, 0, angle),
            spriteScale / stretch, spriteScale * stretch, opacity);
        DrawFragments(center, beat, Mathf.Clamp01(1f - (Time.time - exit) / .38f));
    }

    void DrawFragments(Vector3 center, float beat, float opacity)
    {
        float t = Mathf.Clamp01(beat / .54f);
        if (t >= 1f || opacity <= 0f)
        {
            if (chips[0].enabled) HideFragments();
            return;
        }
        float rise = Mathf.Sin(t * Mathf.PI);
        float spread = 1f - (1f - t) * (1f - t);
        float alpha = opacity * (1f - t * t);
        for (int i = 0; i < chips.Length; i++)
        {
            float a = i * 2.39996f + (int)motif;
            if (motif == Motif.Broom) a += t * 3.6f;
            Vector3 offset = new Vector3(Mathf.Cos(a), .38f * Mathf.Sin(a), 0) *
                (radius * (.45f + .09f * (i % 4)) * spread);
            offset.y += .25f + rise * (.45f + .20f * (i % 3));
            if (motif == Motif.Astrolabe)
                offset.y += (1f - spread) * (1.8f + .3f * i);
            else if (motif == Motif.Furnace || motif == Motif.Cheese)
                offset.y += rise * (1.0f + .18f * (i % 4));
            else if (motif == Motif.Ice || motif == Motif.Maw)
                offset = new Vector3(Mathf.Cos(a), .43f * Mathf.Sin(a), 0) *
                    radius * (.58f + .11f * (i % 4)) + Vector3.up * rise * .24f;
            float scale = Fit(fragment, size * (.15f + .03f * (i % 3)) * (1f - .5f * t));
            Place(chips[i], center + offset, Quaternion.Euler(0, 0, i * 53f + t * 110f),
                scale, scale, alpha);
        }
    }

    static float Fit(Sprite sprite, float span) =>
        span / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);

    void Place(SpriteRenderer renderer, Vector3 position, Quaternion rotation, float x, float y, float alpha)
    {
        renderer.enabled = alpha > .01f;
        if (!renderer.enabled) return;
        renderer.transform.SetPositionAndRotation(position, rotation);
        Vector3 parentScale = transform.lossyScale;
        renderer.transform.localScale = new Vector3(x / Mathf.Max(.001f, Mathf.Abs(parentScale.x)),
            y / Mathf.Max(.001f, Mathf.Abs(parentScale.y)), 1f);
        renderer.color = new Color(1, 1, 1, alpha);
    }

    void HideFragments()
    {
        foreach (var chip in chips) chip.enabled = false;
    }

    void OnDisable()
    {
        active = false;
        if (!body) return;
        body.enabled = false;
        HideFragments();
    }
}
