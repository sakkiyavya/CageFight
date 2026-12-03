using System.Collections.Generic;
using UnityEngine;

public sealed class ShieldSpell : MonoBehaviour, IEngineerTargetedSpellInstance, ISpellUnitTarget
{
    const float Duration = 10f;
    const float AimTolerance = .45f;
    [SerializeField] Material effectMaterial;

    readonly List<Collider2D> contacts = new List<Collider2D>(24);
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    GameObjectProperty unit;
    Collider2D body;
    int spawnVersion;
    float expires;
    ShieldVisual visual;

    void Awake() => visual = new ShieldVisual(transform, effectMaterial);

    public bool TryInitialize(EngineerController caster, SpellDefinition definition, Vector3 point)
    {
        var target = FindAimTarget(caster, definition, point);
        return target && BeginOnUnit(caster, target, target.SpawnVersion);
    }

    static bool CanShield(EngineerController caster, GameObjectProperty candidate)
    {
        if (!candidate || !candidate.isActiveAndEnabled || candidate.isDead || candidate.isUntargetable ||
            !TeamRules.IsSameAlliance(caster.Side, candidate.side)) return false;
        if (candidate.TryGetComponent<EngineerController>(out var engineer)) return engineer.CurrentHp > 0;
        return (candidate.objectType & GameObjectType.Building) == 0 &&
               candidate.TryGetComponent<CharacterHealth>(out _) && candidate.currentHp > 0;
    }

    public GameObjectProperty FindAimTarget(EngineerController caster, SpellDefinition definition, Vector3 point)
    {
        Physics2D.OverlapCircle(point, AimTolerance, filter, contacts);
        float bestDistance = float.PositiveInfinity, bestCenter = float.PositiveInfinity;
        GameObjectProperty target = null;
        foreach (var contact in contacts)
        {
            // Only body colliders can be aimed at. Child attack and detection zones may extend well beyond a unit.
            if (!contact || !contact.TryGetComponent<GameObjectProperty>(out var candidate) ||
                !CanShield(caster, candidate) ||
                Vector2.Distance(candidate.transform.position, caster.transform.position) > definition.CastRangeFor(caster))
                continue;

            float distance = (contact.ClosestPoint(point) - (Vector2)point).sqrMagnitude;
            float center = (contact.bounds.center - point).sqrMagnitude;
            if (distance > bestDistance || (distance == bestDistance && center >= bestCenter)) continue;
            bestDistance = distance;
            bestCenter = center;
            target = candidate;
        }
        contacts.Clear();
        return target;
    }

    public bool BeginOnUnit(EngineerController caster, GameObjectProperty target, int spawnVersion)
    {
        if (!CanShield(caster, target) || target.SpawnVersion != spawnVersion) return false;
        // Feet may have a second collider for movement. Size the shell from the combat body for either pick.
        if (target.TryGetComponent<BoxCollider2D>(out var hitbox) && hitbox.enabled) body = hitbox;
        else
        {
            target.GetComponents(contacts);
            foreach (var contact in contacts)
                if (contact.enabled) { body = contact; break; }
            contacts.Clear();
        }
        if (!body) return false;
        unit = target;

        if (unit.ActiveShield) GameObjectPool.Instance.Release(unit.ActiveShield.gameObject);
        unit.ActiveShield = this;
        this.spawnVersion = spawnVersion;
        expires = Time.time + Duration;
        Draw();
        return true;
    }

    bool Protecting => unit && unit.isActiveAndEnabled && !unit.isDead && unit.ActiveShield == this &&
        unit.SpawnVersion == spawnVersion && Time.time < expires;

    internal static bool TryBlock(GameObjectProperty target, ref Damage damage)
    {
        var shield = target ? target.ActiveShield : null;
        if (!shield || !shield.Protecting) return false;
        if (damage.initialDamage <= 0 && TeamRules.IsSameAlliance(target.side, damage.side)) return false;
        damage = DamageComputor.DamageCompute(damage);
        if (!damage.missed)
        {
            Vector2 incoming = damage.source
                ? (Vector2)(damage.source.transform.position - target.transform.position)
                : Vector2.zero;
            // Infantry positions are at their feet. A small lane offset is depth on the map.
            if (damage.source && damage.source.TryGetComponent<GameObjectProperty>(out _) &&
                Mathf.Abs(incoming.y) < Mathf.Abs(incoming.x) * .55f) incoming.y = 0;
            if (incoming.sqrMagnitude < .001f)
                incoming = damage.collideDir > 0 ? Vector2.left : Vector2.right;
            shield.visual.Hit(incoming.normalized);
        }
        damage.finalDamage = 0;
        damage.repel = 0f;
        return true;
    }

    void LateUpdate()
    {
        if (!Protecting || !body)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }
        Draw();
    }

    void Draw()
    {
        var bounds = body.bounds;
        float height = Mathf.Max(.42f, bounds.size.y * .74f);
        float width = Mathf.Max(height * .86f, bounds.extents.x * 1.22f);
        Vector3 center = new Vector3(bounds.center.x, bounds.min.y + height * .92f, bounds.center.z);
        transform.position = center;
        visual.Draw(center, width, height, Mathf.Clamp01((expires - Time.time) / .15f));
    }

    void OnDisable()
    {
        if (unit && unit.ActiveShield == this) unit.ActiveShield = null;
        unit = null;
        body = null;
        visual?.Reset();
    }

    void OnDestroy() => visual?.Dispose();
}
