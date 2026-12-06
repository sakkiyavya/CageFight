using System.Collections.Generic;
using UnityEngine;

/// <summary>A pooled ground spell with a swept plow hit and a separate crystal dump.</summary>
[RequireComponent(typeof(LastMinecartVisual))]
public sealed class LastMinecartSpell : MonoBehaviour, IEngineerAimedSpellInstance, ISpellLandingPoint, ISpellRangePreview
{
    public void SetWarningGeometry(EngineerController caster, Vector3 landing, ref SpellRangeGeometry area)
    {
        Vector2 delta = landing - SpellWarningFootprint.MapPoint(caster.transform.position);
        Vector2 axis = delta.sqrMagnitude > .01f ? delta.normalized : caster.FacingDirection;
        area.shape = SpellRangeShape.Fan;
        area.radii = Vector2.one * DumpRadius;
        area.angle = Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
    }

    public Vector3 GetLandingPoint(EngineerController engineer, SpellDefinition spell, Vector3 aim)
    {
        Vector3 origin = SpellWarningFootprint.MapPoint(engineer.transform.position);
        Vector3 point = SpellWarningFootprint.LimitAim(origin, aim, engineer.FacingDirection, spell.CastRangeFor(engineer));
        return SpellWarningFootprint.MapPoint(point);
    }

    const int Capacity = 4;
    const float WarningTime = .28f;
    internal const float DumpTime = .18f;
    internal const float ExitTime = .85f;
    const float DumpRadius = 2.5f;
    const float HalfDumpAngleCosine = .5f;
    const float PlowReach = .8f;
    const float PlowWidth = 1.35f;
    const float PlowOffset = .35f;

    [SerializeField, Min(1)] int impactDamage = 16;
    [SerializeField, Min(1)] int dumpDamage = 32;
    [SerializeField, Min(0)] float dumpRepel = 2.2f;
    [SerializeField, Min(.1f)] float heavyResistance = 2f;

    readonly List<Collider2D> colliders = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> hit = new HashSet<GameObjectProperty>();
    readonly List<GameObjectProperty> passengers = new List<GameObjectProperty>(Capacity);
    LastMinecartVisual visual;
    SpellWarningRing trackWarning;
    SpellRangeGeometry trackArea;
    GameObject caster;
    Vector3 start, destination, position;
    Vector2 direction;
    ContactFilter2D filter;
    int side, facing;
    float elapsed, travelTime;
    bool running, dumped;

    void Awake()
    {
        visual = GetComponent<LastMinecartVisual>();
        filter = new ContactFilter2D { useTriggers = true };
    }

    public void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        caster = engineer.gameObject;
        side = engineer.Side;
        start = ClampToMap(engineer.transform.position);
        destination = EngineerSpellCaster.UsesLockedAim(engineer) ? target : GetLandingPoint(engineer, definition, target);
        Vector2 route = destination - start;
        direction = route.sqrMagnitude > .01f ? route.normalized : engineer.FacingDirection;
        facing = direction.x < 0f ? -1 : 1;
        travelTime = Mathf.Max(.35f, definition.FlightTime * Mathf.Clamp01(route.magnitude / definition.CastRangeFor(engineer)));
        transform.SetPositionAndRotation(start, Quaternion.identity);
        position = start;
        elapsed = 0f;
        dumped = false;
        running = true;
        Vector3 plowAxis = direction;
        trackArea = SpellRangeGeometry.Lane(start + plowAxis * (PlowOffset - PlowReach),
            destination + plowAxis * (PlowOffset + PlowReach), PlowWidth);
        if (!trackWarning) trackWarning = SpellWarningRing.CreateGround(transform);
        trackWarning.Draw(trackArea, 0f);
        visual.Begin(start, destination, direction, facing, DumpRadius);
    }

    void Update()
    {
        if (!running) return;
        if (!caster || !caster.activeInHierarchy)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }

        elapsed += Time.deltaTime;
        if (elapsed < WarningTime) trackWarning.Draw(trackArea, elapsed / WarningTime);
        else if (elapsed - Time.deltaTime < WarningTime) trackWarning.Hide();
        float drive = Mathf.Clamp01((elapsed - WarningTime) / travelTime);
        float brake = Mathf.Max(0f, elapsed - WarningTime - travelTime);
        if (elapsed >= WarningTime && !dumped)
        {
            Vector3 next = Vector3.Lerp(start, destination, drive);
            Sweep(position, next);
            position = next;
            PlacePassengers(brake);
            if (drive >= 1f && brake >= DumpTime)
                Dump();
        }

        visual.Tick(position, elapsed, Mathf.Clamp01(elapsed / WarningTime), drive, brake, dumped);
        if (brake >= ExitTime) GameObjectPool.Instance.Release(gameObject);
    }

    void Sweep(Vector3 from, Vector3 to)
    {
        Vector2 center = (from + to) * .5f + (Vector3)(direction * PlowOffset);
        Vector2 size = new Vector2(Vector2.Distance(from, to) + PlowReach * 2f, PlowWidth);
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        Physics2D.OverlapBox(center, size, angle, filter, colliders);
        int power = EngineerSpellCaster.ScaleDirectSpellDamage(side, impactDamage);
        foreach (var collider in colliders)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!CanDamage(unit) || !hit.Add(unit)) continue;
            bool canCarry = passengers.Count < Capacity && unit.blockHits == 0 && IsLight(unit)
                && !unit.MinecartCarrier && unit.TryGetComponent<CharacterAI>(out _);
            Damage result = DealDamage(unit, power, 0f);
            if (canCarry && result.finalDamage > 0 && !result.missed && CanDamage(unit))
            {
                unit.MinecartCarrier = this;
                passengers.Add(unit);
            }
        }
    }

    void PlacePassengers(float brake)
    {
        float tip = Mathf.Clamp01(brake / DumpTime);
        for (int i = 0; i < passengers.Count; i++)
        {
            var unit = passengers[i];
            if (!unit || unit.MinecartCarrier != this) continue;
            if (!CanDamage(unit))
            {
                Disembark(unit);
                continue;
            }
            float offset = -.53f + i * .28f + tip * .28f;
            unit.transform.position = new Vector3(position.x + facing * offset,
                position.y + .75f + tip * .25f + (i % 2) * .16f, unit.transform.position.z);
        }
    }

    void Dump()
    {
        dumped = true;
        hit.Clear();
        int power = EngineerSpellCaster.ScaleDirectSpellDamage(side, dumpDamage);
        foreach (var unit in passengers)
        {
            if (!unit || unit.MinecartCarrier != this) continue;
            Vector3 lifted = unit.transform.position;
            Disembark(unit);
            if (!CanDamage(unit) || !hit.Add(unit)) continue;
            DealDamage(unit, power, dumpRepel);
            if (unit.isDead || !unit.isRepel || !unit.repelInitialized) continue;

            // Start the existing knockback arc at the tilted hopper, with a landing
            // point measured from the ground. This keeps the passenger from snapping down.
            float distance = Mathf.Abs(unit.repelDistance);
            unit.repelStart = lifted;
            unit.repelEnd = ClampToMap(unit.transform.position + (Vector3)(direction * distance));
            unit.repelControl = (lifted + unit.repelEnd) * .5f + Vector3.up * .8f;
            unit.transform.position = lifted;
        }
        passengers.Clear();

        Physics2D.OverlapCircle(destination, DumpRadius, filter, colliders);
        foreach (var collider in colliders)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!CanDamage(unit)) continue;
            Vector2 offset = (Vector2)collider.bounds.center - (Vector2)destination;
            if (offset.sqrMagnitude > .25f && Vector2.Dot(offset.normalized, direction) < HalfDumpAngleCosine)
                continue;
            if (hit.Add(unit)) DealDamage(unit, power, IsLight(unit) ? dumpRepel : 0f);
        }
        visual.Dump();
    }

    bool CanDamage(GameObjectProperty unit) => unit && unit.gameObject.activeInHierarchy &&
        !unit.isDead && !unit.isUntargetable && !TeamRules.IsSameAlliance(side, unit.side);

    bool IsLight(GameObjectProperty unit) => (unit.objectType & GameObjectType.Character) != 0
        && (unit.objectType & GameObjectType.Building) == 0 && unit.antiRepel < heavyResistance
        && unit.troopTag != TroopTag.Tank && !unit.TryGetComponent<BossBlackboard>(out _);

    Damage DealDamage(GameObjectProperty unit, int power, float repel)
    {
        var damage = Damage.DefaultDamage;
        if (!unit.TryGetComponent<ICollide>(out var receiver)) return damage;
        damage.source = caster;
        damage.target = unit.gameObject;
        damage.side = side;
        damage.initialDamage = power;
        damage.type = DamageType.magic;
        damage.collideDir = facing;
        damage.repel = repel;
        return receiver.OnCollide(damage);
    }

    void Disembark(GameObjectProperty unit)
    {
        unit.MinecartCarrier = null;
        if (!unit.isDead && unit.gameObject.activeInHierarchy)
        {
            Vector3 ground = unit.transform.position;
            ground.y = position.y;
            unit.transform.position = ClampToMap(ground);
        }
    }

    static Vector3 ClampToMap(Vector3 point) =>
        MapCells.Instance ? MapCells.Instance.ClampToMap(point) : point;

    void OnDisable()
    {
        running = false;
        foreach (var unit in passengers)
            if (unit && unit.MinecartCarrier == this) Disembark(unit);
        passengers.Clear();
        hit.Clear();
        colliders.Clear();
        caster = null;
        if (trackWarning) trackWarning.Hide();
        if (visual) visual.Hide();
    }
}
