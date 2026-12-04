using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(EngineerController), typeof(ParalysisDebuff))]
internal sealed class GoatProfessorCharge : MonoBehaviour
{
    const float Duration = 12f;
    const float StrikeInterval = 1f;
    internal static readonly Vector2 StrikeRadii = new Vector2(5f, 3.6f);
    const int StrikeDamage = 20;
    const float FlashTime = .23f;
    const int MaxLayers = 3;
    const int OrbitSegmentsPerSide = 12;
    static readonly Color ShockBlue = CelBrush.ColorOf(0x6693ec);
    static readonly Color ShockCore = CelBrush.ColorOf(0xe2fff6);
    static readonly Color ShockRim = Color.Lerp(ShockBlue, ShockCore, .32f);
    static readonly int Ink = Shader.PropertyToID("_ChargeInk");
    static readonly int InkSize = Shader.PropertyToID("_ChargeInkSize");

    [SerializeField] SpriteRenderer outline;
    [SerializeField] Material lightningMaterial;
    [SerializeField] AudioClip castLaugh;
    [SerializeField] AudioClip hitCheer;
    [SerializeField] AudioClip strikeSound;

    struct ChargeLayer
    {
        public double StartedAt;
        public double EndsAt;
        public double NextStrike;
        public double FlashEndsAt;
        public Vector3 HitPoint;
    }

    readonly HashSet<GameObject> occupiers = new HashSet<GameObject>();
    readonly ChargeLayer[] layers = new ChargeLayer[MaxLayers];
    EngineerController engineer;
    SpriteRenderer body;
    ParalysisDebuff paralysis;
    SpellVfxMesh effects;
    SpellVfxMesh farOrbit, damageRange;
    bool rangeVisible;
    Vector3 rangeScale;
    MaterialPropertyBlock outlineProperties;
    Texture outlineTexture;
    double nextDraw;
    bool hasPendingEffect;

    void Awake()
    {
        engineer = GetComponent<EngineerController>();
        body = GetComponent<SpriteRenderer>();
        paralysis = GetComponent<ParalysisDebuff>();
        effects = new SpellVfxMesh(transform, lightningMaterial, body, 8, initialCapacity: 1600);
        farOrbit = new SpellVfxMesh(transform, lightningMaterial, body, -2, initialCapacity: 1080);
        damageRange = new SpellVfxMesh(transform, lightningMaterial, body, -4, initialCapacity: 624, indexBudget: 624);
        outlineProperties = new MaterialPropertyBlock();
    }

    internal void Activate()
    {
        if (!isActiveAndEnabled || engineer.CurrentHp <= 0) return;
        StartLayer(Time.timeAsDouble);
        Play(castLaugh, 7, 1f);
    }

    void StartLayer(double now)
    {
        AdvanceLayers(now, out _);
        int slot = 0;
        for (int i = 1; i < layers.Length; i++)
            if (layers[i].EndsAt < layers[slot].EndsAt) slot = i;

        // Empty slots sort first. At the cap, replace only the oldest cast.
        layers[slot].StartedAt = now;
        layers[slot].EndsAt = now + Duration;
        layers[slot].NextStrike = now + StrikeInterval;
        if (!rangeVisible) DrawRange();
        hasPendingEffect = true;
        nextDraw = now;
    }

    void LateUpdate()
    {
        if (!hasPendingEffect) return;
        if (engineer.CurrentHp <= 0)
        {
            Clear();
            return;
        }

        double now = Time.timeAsDouble;
        bool charging = AdvanceLayers(now, out bool hasFlash);
        if (!charging && rangeVisible) HideRange();
        else if (charging && rangeScale != transform.lossyScale) DrawRange();
        if (outline) outline.enabled = charging && body && body.sprite;
        if (!charging && !hasFlash)
        {
            Clear();
            return;
        }

        if (outline && outline.enabled) SyncOutline();
        if (now >= nextDraw)
        {
            DrawElectricity(now);
            nextDraw = now + .05 - .0001;
        }
    }

    bool AdvanceLayers(double now, out bool hasFlash)
    {
        bool charging = false;
        hasFlash = false;
        for (int i = 0; i < layers.Length; i++)
        {
            ref ChargeLayer layer = ref layers[i];
            if (layer.EndsAt > 0)
            {
                while (layer.EndsAt > 0 && layer.NextStrike <= now && layer.NextStrike <= layer.EndsAt)
                {
                    layer.NextStrike += StrikeInterval;
                    Strike(ref layer, now);
                }
                if (now >= layer.EndsAt)
                {
                    layer.EndsAt = 0;
                    nextDraw = now;
                }
                else charging = true;
            }
            hasFlash |= layer.FlashEndsAt > now;
        }
        return charging;
    }

    void Strike(ref ChargeLayer layer, double now)
    {
        if (!MapCells.Instance) return;
        Vector2 feet = transform.position;
        occupiers.Clear();
        MapCells.Instance.CollectOccupiersInBounds(Vector2Int.FloorToInt(feet - StrikeRadii),
            Vector2Int.CeilToInt(feet + StrikeRadii), occupiers);

        CharacterHealth target = null;
        GameObjectProperty targetUnit = null;
        int valid = 0;
        foreach (var obj in occupiers)
        {
            if (!obj || !obj.activeInHierarchy || !obj.TryGetComponent(out GameObjectProperty unit) ||
                unit.isDead || unit.isUntargetable || TeamRules.IsSameAlliance(engineer.Side, unit.side) ||
                !InStrikeRange((Vector2)obj.transform.position - feet) ||
                !obj.TryGetComponent(out CharacterHealth health)) continue;
            if (Random.Range(0, ++valid) != 0) continue;
            target = health;
            targetUnit = unit;
        }

        if (!target) return;
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.target = target.gameObject;
        damage.side = engineer.Side;
        damage.type = DamageType.magic;
        damage.initialDamage = StrikeDamage;
        damage.repel = 0f;
        damage.collideDir = target.transform.position.x < feet.x ? -1 : 1;
        var hit = target.OnCollide(damage);
        if (hit.missed || hit.finalDamage <= 0) return;

        if (!targetUnit.isDead) target.ApplyBuff(paralysis, hit);
        layer.HitPoint = target.transform.position + Vector3.up * .65f;
        layer.FlashEndsAt = now + FlashTime;
        nextDraw = now;
        Play(strikeSound, 27, .44f);
        if (Random.Range(0, 4) == 0) Play(hitCheer, 13, .96f);
    }

    static bool InStrikeRange(Vector2 offset)
    {
        float x = offset.x / StrikeRadii.x;
        float y = offset.y / StrikeRadii.y;
        return x * x + y * y <= 1f;
    }

    void Play(AudioClip clip, uint priority, float volume)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, priority, transform, volume);
    }

    void SyncOutline()
    {
        outline.sprite = body.sprite;
        outline.flipX = body.flipX;
        outline.flipY = body.flipY;
        outline.color = SpellVfxMesh.Alpha(ShockRim, body.color.a);
        if (outlineTexture != body.sprite.texture)
        {
            outlineTexture = body.sprite.texture;
            outlineProperties.SetTexture(Ink, outlineTexture);
            outlineProperties.SetVector(InkSize, new Vector4(1f / outlineTexture.width, 1f / outlineTexture.height, 0, 0));
            outline.SetPropertyBlock(outlineProperties);
        }
    }

    void DrawElectricity(double now)
    {
        effects.Begin();
        farOrbit.Begin();
        Bounds bounds = body.bounds;
        Vector3 center = bounds.center;
        Vector3 waist = transform.position + Vector3.up * (bounds.size.y * .37f);
        float radius = bounds.extents.x * 1.12f;
        float flicker = (float)System.Math.Floor(now * 17);
        float activation = 0;
        for (int i = 0; i < layers.Length; i++)
        {
            ChargeLayer layer = layers[i];
            if (layer.EndsAt > now)
            {
                float age = (float)(now - layer.StartedAt);
                Vector3 orbitCenter = waist + Vector3.up * (i * .26f);
                float orbitRadius = radius * (1f + i * .085f);
                float phase = age * 4.6f + i * 2.0944f;
                DrawOrbit(farOrbit, orbitCenter, orbitRadius, 0f, phase, flicker + i * 2.7f);
                DrawOrbit(effects, orbitCenter, orbitRadius, Mathf.PI, phase, flicker + i * 2.7f);
                activation = Mathf.Max(activation, 1f - Mathf.Clamp01(age / .33f));
            }
            if (layer.FlashEndsAt > now)
                DrawHit(center, layer.HitPoint, (float)((layer.FlashEndsAt - now) / FlashTime), flicker + i * 2.7f);
        }

        if (activation > 0)
            effects.Glow(center, bounds.extents.x * 1.6f, bounds.extents.y * 1.3f,
                SpellVfxMesh.Alpha(ShockBlue, activation * .37f));
        farOrbit.Submit();
        effects.Submit();
    }

    void DrawHit(Vector3 center, Vector3 hitPoint, float power, float flicker)
    {
        Arc(center, hitPoint, .15f, flicker + 2f, power);
        effects.Glow(hitPoint, .45f * power, .64f * power, SpellVfxMesh.Alpha(ShockBlue, power * .55f));
        for (int i = 0; i < 5; i++)
        {
            Vector3 direction = SpellVfxMesh.Dir(i * 1.26f + flicker);
            effects.Strip(hitPoint + direction * .12f, hitPoint + direction * (.22f + (1f - power) * FlashTime),
                .023f, 0f, SpellVfxMesh.Alpha(ShockCore, power), Color.clear);
        }
    }

    static void DrawOrbit(SpellVfxMesh mesh, Vector3 waist, float radius, float start, float phase, float flicker)
    {
        float step = Mathf.PI / OrbitSegmentsPerSide;
        for (int i = 0; i < OrbitSegmentsPerSide; i++)
        {
            float angle = start + i * step;
            Vector3 from = OrbitPoint(waist, radius, angle);
            Vector3 to = OrbitPoint(waist, radius, angle + step);
            float middle = angle + step * .5f;
            float head = Mathf.Clamp01((Mathf.Cos(middle - phase) - .1f) / .9f);
            float tail = Mathf.Clamp01((Mathf.Cos(middle - phase + 2.65f) - .45f) / .55f) * .65f;
            float intensity = Mathf.Max(head, tail);
            mesh.FeatheredStrip(from, to, .083f, .083f, SpellVfxMesh.Alpha(ShockBlue, .39f + .44f * intensity));
            if (intensity > .15f)
            {
                mesh.Lightning(from, to, .048f, .031f, flicker + middle * 5f,
                    SpellVfxMesh.Alpha(ShockCore, .31f + .69f * intensity), 3);
            }
            else
            {
                Color rim = SpellVfxMesh.Alpha(ShockRim, .52f);
                mesh.Strip(from, to, .019f, .019f, rim, rim);
            }
        }
    }

    static Vector3 OrbitPoint(Vector3 waist, float radius, float angle)
    {
        Vector3 offset = SpellVfxMesh.Dir(angle) * radius;
        offset.y = offset.y * .43f + offset.x * .14f;
        return waist + offset;
    }

    void Arc(Vector3 start, Vector3 end, float jitter, float seed, float power)
    {
        effects.Lightning(start, end, jitter, .059f, seed, SpellVfxMesh.Alpha(ShockBlue, power * .56f), 6);
        effects.Lightning(start, end, jitter, .019f, seed, SpellVfxMesh.Alpha(ShockCore, power), 6);
    }

    void DrawRange()
    {
        Vector3 feet = transform.position;
        damageRange.Begin();
        damageRange.Glow(feet, StrikeRadii.x, StrikeRadii.y, SpellVfxMesh.Alpha(ShockBlue, .23f));
        const float rimWidth = .055f;
        damageRange.Ring(feet, StrikeRadii.x - rimWidth, rimWidth, StrikeRadii.y / StrikeRadii.x, SpellVfxMesh.Alpha(ShockRim, .72f), steps: 48);
        damageRange.Submit();
        rangeVisible = true;
        rangeScale = transform.lossyScale;
    }

    void HideRange()
    {
        damageRange?.Hide();
        rangeVisible = false;
    }

    void Clear()
    {
        System.Array.Clear(layers, 0, layers.Length);
        hasPendingEffect = false;
        occupiers.Clear();
        if (outline) outline.enabled = false;
        effects?.Hide();
        farOrbit?.Hide();
        HideRange();
    }

    void OnDisable() => Clear();
    void OnDestroy()
    {
        effects?.Dispose();
        farOrbit?.Dispose();
        damageRange?.Dispose();
    }
}
