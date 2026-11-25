using System.Collections.Generic;
using UnityEngine;

public sealed class ThunderLanceSpell : HeldEngineerSpell
{
    enum Phase { Idle, Held, Windup, Strike }
    const float Windup = .28f;
    const float Lifetime = .52f;
    const float Width = .66f;

    [SerializeField] Material lightningMaterial;
    [SerializeField] AudioClip chargeSound, releaseSound;
    [SerializeField, Min(1)] int baseDamage = 42;

    readonly List<Collider2D> overlaps = new List<Collider2D>(24);
    readonly HashSet<GameObjectProperty> hit = new HashSet<GameObjectProperty>();
    readonly List<Collider2D> contacts = new List<Collider2D>(6);
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    ThunderLanceVisual visual;
    EngineerController caster;
    SpellDefinition definition;
    Phase phase;
    Vector3 target, origin, end;
    float started;
    bool suspended, interrupted;

    public bool IsHeld => phase == Phase.Held;
    public override Vector3 AimOrigin(EngineerController engineer) => engineer.LightningOrigin;

    void Awake() => visual = new ThunderLanceVisual(transform, lightningMaterial);

    // The normal caster also supports callers that do not supply pointer-down events.
    public override void Initialize(EngineerController engineer, SpellDefinition spell, Vector3 point)
    {
        StartCharge(engineer, spell, point, Phase.Windup);
    }

    public override void Hold(EngineerController engineer, SpellDefinition spell)
    {
        StartCharge(engineer, spell, engineer.LightningOrigin, Phase.Held);
    }

    void StartCharge(EngineerController engineer, SpellDefinition spell, Vector3 point, Phase mode)
    {
        caster = engineer;
        definition = spell;
        target = point;
        phase = mode;
        suspended = false;
        interrupted = false;
        started = Time.time;
        transform.SetPositionAndRotation(engineer.LightningOrigin, Quaternion.identity);
        visual.Charge(engineer.LightningOrigin, 0f);
        Play(chargeSound, .48f);
    }

    public override void Suspend(bool value)
    {
        if (!IsHeld) return;
        suspended = value;
        if (value) visual.Hide();
    }

    public override bool Discharge(EngineerController engineer, SpellDefinition spell, Vector3 point)
    {
        if (!IsHeld || suspended || interrupted || caster != engineer || definition != spell) return false;
        target = point;
        Fire();
        return true;
    }

    public override void CancelHold()
    {
        if (IsHeld) GameObjectPool.Instance.Release(gameObject);
    }

    void Update()
    {
        if (phase == Phase.Idle || Time.deltaTime <= 0f) return;
        float age = Time.time - started;
        if (phase == Phase.Strike)
        {
            if (age >= Lifetime) GameObjectPool.Instance.Release(gameObject);
            else visual.Discharge(origin, end, contacts, age);
            return;
        }
        if (interrupted) return;
        if (!caster || !caster.isActiveAndEnabled || caster.IsStunned)
        {
            // The HUD owns a held instance until pointer-up or cancellation.
            if (IsHeld) { interrupted = true; visual.Hide(); }
            else GameObjectPool.Instance.Release(gameObject);
            return;
        }
        if (phase == Phase.Windup && age >= Windup) Fire();
        else if (!suspended) visual.Charge(caster.LightningOrigin, age);
    }

    void Fire()
    {
        origin = caster.LightningOrigin;
        Vector2 route = target - origin;
        Vector2 axis = route.sqrMagnitude > .0001f ? route.normalized : caster.FacingDirection;
        float distance = Mathf.Clamp(route.magnitude, .7f, definition.MaxDistance);
        end = origin + (Vector3)(axis * distance);
        phase = Phase.Strike;
        started = Time.time;
        Physics2D.OverlapBox((origin + end) * .5f, new Vector2(distance, Width),
            Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg, filter, overlaps);
        int power = EngineerSpellCaster.ScaleDirectSpellDamage(baseDamage);
        foreach (var collider in overlaps)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || unit.isDead || unit.isUntargetable || TeamRules.IsSameAlliance(caster.Side, unit.side)
                || !hit.Add(unit) || !unit.TryGetComponent<ICollide>(out var receiver)) continue;
            var damage = Damage.DefaultDamage;
            damage.side = caster.Side;
            damage.source = caster.gameObject;
            damage.target = unit.gameObject;
            damage.type = DamageType.magic;
            damage.initialDamage = power;
            damage.collideDir = axis.x < 0f ? -1 : 1;
            damage.repel = .65f;
            var result = receiver.OnCollide(damage);
            if (!result.missed && result.finalDamage > 0 && contacts.Count < 6) contacts.Add(collider);
        }
        Play(releaseSound, .82f);
        visual.Discharge(origin, end, contacts, 0f);
    }

    void Play(AudioClip clip, float volume)
    {
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 32, transform, volume);
    }

    void OnDisable()
    {
        phase = Phase.Idle;
        caster = null;
        definition = null;
        overlaps.Clear();
        hit.Clear();
        contacts.Clear();
        visual?.Hide();
    }

    void OnDestroy() => visual?.Dispose();
}
