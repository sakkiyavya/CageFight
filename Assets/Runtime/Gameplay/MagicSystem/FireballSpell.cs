using System.Collections.Generic;
using UnityEngine;

public sealed class FireballSpell : MonoBehaviour, IEngineerAimedSpellInstance, ISpellLandingPoint, ISpellRangePreview
{
    public void SetWarningGeometry(EngineerController caster, Vector3 landing, ref SpellRangeGeometry area)
    {
        area = SpellRangeGeometry.Lane(caster.SpellPosition, landing, CollisionRadius * 2f);
    }

    public Vector3 GetLandingPoint(EngineerController engineer, SpellDefinition spell, Vector3 aim)
    {
        Vector3 origin = engineer.SpellPosition;
        if (((Vector2)(aim - origin)).sqrMagnitude <= .0025f) aim = origin;
        return SpellWarningFootprint.LimitAim(origin, aim, engineer.FacingDirection, spell.CastRangeFor(engineer), .65f);
    }

    enum Phase { Idle, Flight, Impact, Fade }
    const float CollisionRadius = .30f;
    const float FadeDuration = .12f;

    [SerializeField] Material effectMaterial;
    [SerializeField] Sprite[] flightFrames;
    [SerializeField] AudioClip impactSound;
    [SerializeField, Min(.1f)] float speed = 14f;
    [SerializeField, Min(1)] int baseDamage = 52;

    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(24);
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    FireballVisual visual;
    EngineerController caster;
    Phase phase;
    Vector2 heading;
    Vector3 contactPoint;
    float distance, range, age;

    void Awake() => visual = new FireballVisual(transform, effectMaterial, flightFrames);

    public void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        caster = engineer;
        Vector3 origin = engineer.SpellPosition;
        Vector3 end = EngineerSpellCaster.UsesLockedAim(engineer) ? target : GetLandingPoint(engineer, definition, target);
        Vector2 route = end - origin;
        range = route.magnitude;
        heading = range > .0001f ? route / range : engineer.FacingDirection;
        transform.SetPositionAndRotation(origin, Quaternion.identity);
        phase = Phase.Flight;
        visual.Flight(origin, heading, distance, 0f, 1f);
    }

    void Update()
    {
        float stepTime = Time.deltaTime;
        if (phase == Phase.Idle || stepTime <= 0f) return;
        age += stepTime;
        if (phase == Phase.Impact)
        {
            if (age >= FireballVisual.ImpactDuration) GameObjectPool.Instance.Release(gameObject);
            else visual.Impact(contactPoint, heading, age);
        }
        else if (phase == Phase.Fade)
        {
            if (age >= FadeDuration) GameObjectPool.Instance.Release(gameObject);
            else visual.Flight(transform.position, heading, distance, age, 1f - age / FadeDuration);
        }
        else if (!caster || !caster.isActiveAndEnabled)
        {
            GameObjectPool.Instance.Release(gameObject);
        }
        else Advance(Mathf.Min(range - distance, speed * stepTime));
    }

    void Advance(float step)
    {
        Vector3 start = transform.position;
        Physics2D.CircleCast(start, CollisionRadius, heading, filter, hits, step);
        GameObjectProperty target = null;
        ICollide receiver = null;
        RaycastHit2D contact = default;
        float nearest = float.PositiveInfinity;
        foreach (var hit in hits)
        {
            if (!hit.collider || hit.distance >= nearest) continue;
            var unit = hit.collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                (unit.objectType & GameObjectType.Character) == 0 ||
                (unit.objectType & GameObjectType.Building) != 0 ||
                TeamRules.IsSameAlliance(caster.Side, unit.side) ||
                !unit.TryGetComponent<ICollide>(out var candidate)) continue;

            target = unit;
            receiver = candidate;
            contact = hit;
            nearest = hit.distance;
        }

        if (receiver != null)
        {
            distance += nearest;
            transform.position = start + (Vector3)(heading * nearest);
            contactPoint = nearest > .001f
                ? new Vector3(contact.point.x, contact.point.y, start.z)
                : transform.position + (Vector3)(heading * CollisionRadius);
            phase = Phase.Impact;
            age = 0f;
            visual.Impact(contactPoint, heading, age);
            if (impactSound && AudioManager.Instance)
                AudioManager.Instance.PlayEffectClip(impactSound, 32, transform, .47f, 1.22f);

            var damage = Damage.DefaultDamage;
            damage.source = caster.gameObject;
            damage.target = target.gameObject;
            damage.side = caster.Side;
            damage.type = DamageType.magic;
            damage.initialDamage = EngineerSpellCaster.ScaleDirectSpellDamage(caster.Side, baseDamage);
            damage.collideDir = heading.x < 0f ? -1 : 1;
            damage.hasCustomHitVisual = true;
            receiver.OnCollide(damage);
            return;
        }

        distance += step;
        transform.position = start + (Vector3)(heading * step);
        visual.Flight(transform.position, heading, distance, age, 1f);
        if (distance >= range - .001f)
        {
            phase = Phase.Fade;
            age = 0f;
        }
    }

    void OnDisable()
    {
        phase = Phase.Idle;
        caster = null;
        distance = age = 0f;
        hits.Clear();
        visual?.Hide();
    }

    void OnDestroy() => visual?.Dispose();
}
