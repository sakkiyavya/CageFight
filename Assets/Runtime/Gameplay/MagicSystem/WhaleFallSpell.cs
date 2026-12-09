using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(WhaleFallVisual))]
public sealed class WhaleFallSpell : HeldEngineerSpell, ISpellWarningArea, ISpellWarningAnchor
{
    enum Phase { Idle, Held, Locked, Windup, Breach }
    const float BreachReach = .4f, BreachWidth = 1.45f;
    internal const float RiseTime = .76f;
    internal const float TailDrop = 1.84f;
    internal const float TailImpact = 2.00f;
    internal const float EndTime = 2.62f;
    const float BreachRepel = 2f;
    const float BreachArcMultiplier = 1.35f;
    const float TailSquashDuration = 4f;
    const float TailSquashScaleY = .8f;
    [SerializeField, Min(1)] int breachDamage = 28, tailDamage = 124;
    [SerializeField, Min(.1f)] float tailRadius = 2f;
    readonly List<Collider2D> contacts = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> hit = new HashSet<GameObjectProperty>();
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    WhaleFallVisual visual;
    SpellWarningRing routeWarning, tailWarning;
    EngineerController caster;
    SpellDefinition definition;
    Camera battleCamera;
    Phase phase;
    Vector3 pointer, pressedPoint, origin, landing, sweptTo;
    Vector2 axis;
    int side;
    float elapsed, finAge, impactHold, viewWidth, viewHeight, viewTop;
    bool suspended, interrupted, slammed, receivedAim, dragged;

    public Vector2 WarningRadii => new Vector2(TailWidth * .5f, tailRadius * .675f);
    public Vector3 GetWarningCenter(Vector3 aim) => caster && definition ? landing : aim;

    public override bool DrawsOwnAim => true;
    public override Vector3 AimOrigin(EngineerController engineer) => engineer.transform.position;
    void Awake() => visual = GetComponent<WhaleFallVisual>();

    public override void Hold(EngineerController engineer, SpellDefinition spell)
    {
        Begin(engineer, spell, AimOrigin(engineer) + (Vector3)engineer.FacingDirection * spell.CastRangeFor(engineer), Phase.Held);
    }

    public override void Initialize(EngineerController engineer, SpellDefinition spell, Vector3 point)
    {
        Begin(engineer, spell, point, Phase.Windup);
    }

    void Begin(EngineerController engineer, SpellDefinition spell, Vector3 point, Phase mode, Vector3? lockedOrigin = null)
    {
        caster = engineer;
        definition = spell;
        side = engineer.Side;
        battleCamera = Camera.main;
        phase = mode;
        elapsed = 0f;
        transform.SetPositionAndRotation(lockedOrigin ?? AimOrigin(engineer), Quaternion.identity);
        pointer = point;
        ResolveRoute(lockedOrigin);
        visual.Call();
        visual.Aim(origin, landing, axis, 0f, 0f, viewWidth);
    }

    public override void AimAt(Vector3 point)
    {
        if (phase != Phase.Held && phase != Phase.Windup) return;
        if (!receivedAim)
        {
            pressedPoint = point;
            receivedAim = true;
        }
        else if ((point - pressedPoint).sqrMagnitude > .045f) dragged = true;
        pointer = point;
        ResolveRoute();
    }

    void ResolveRoute(Vector3? lockedOrigin = null)
    {
        origin = lockedOrigin ?? AimOrigin(caster);
        Vector3 point = pointer;
        point.z = origin.z;
        Vector3 delta = Vector3.ClampMagnitude(point - origin, definition.CastRangeFor(caster));
        landing = ClampToMap(origin + delta);
        Vector2 route = landing - origin;
        axis = route.sqrMagnitude > .0001f ? route.normalized : caster.FacingDirection;
        viewHeight = battleCamera && battleCamera.orthographic ? 2f * battleCamera.orthographicSize : 10f;
        viewWidth = viewHeight * (battleCamera ? battleCamera.aspect : 16f / 9f);
        viewTop = (battleCamera ? battleCamera.transform.position.y : origin.y) + viewHeight * .46f;
    }

    public override void Suspend(bool value)
    {
        if (phase != Phase.Held) return;
        suspended = value;
        if (value) visual.Hide();
    }

    public override bool TryLockAim(EngineerController engineer, SpellDefinition spell, Vector3 point)
    {
        if (phase != Phase.Held || suspended || interrupted || caster != engineer || definition != spell || !IsCasterReady(caster)) return false;
        AimAt(point);
        phase = Phase.Locked;
        visual.Hide();
        ShowRouteWarning();
        return true;
    }

    public override bool TryLockEcho(EngineerController engineer, SpellDefinition spell, Vector3 origin, Vector3 point)
    {
        if (!IsCasterReady(engineer)) return false;
        Begin(engineer, spell, point, Phase.Locked, origin);
        visual.Hide();
        ShowRouteWarning();
        return true;
    }

    public override bool Discharge(EngineerController engineer, SpellDefinition spell, Vector3 point)
    {
        if (phase == Phase.Held && !TryLockAim(engineer, spell, point)) return false;
        if (phase != Phase.Locked || interrupted || caster != engineer || definition != spell || !IsCasterReady(caster)) return false;
        Release();
        return true;
    }

    void Release()
    {
        phase = Phase.Breach;
        elapsed = 0f;
        sweptTo = origin;
        visual.Breach();
        ShowRouteWarning();
        if (!tailWarning) tailWarning = SpellWarningRing.CreateGround(transform);
        RenderAttack();
    }

    public override void CancelHold()
    {
        if (phase == Phase.Held || phase == Phase.Locked) GameObjectPool.Instance.Release(gameObject);
    }

    void Update()
    {
        if (phase == Phase.Idle || Time.deltaTime <= 0f) return;
        if (phase != Phase.Breach)
        {
            if (!IsCasterReady(caster)) interrupted = true;
            if (interrupted)
            {
                visual.Hide();
                if (phase == Phase.Windup) GameObjectPool.Instance.Release(gameObject);
                return;
            }
            if (phase == Phase.Locked) return;
            elapsed += Time.deltaTime;
            if (dragged) finAge += Time.deltaTime;
            ResolveRoute();
            if (phase == Phase.Windup && elapsed >= .35f) Release();
            else if (!suspended) visual.Aim(origin, landing, axis, elapsed, finAge, viewWidth);
            return;
        }
        if (!caster || !caster.gameObject.activeInHierarchy) { GameObjectPool.Instance.Release(gameObject); return; }
        float frame = Time.deltaTime;
        float held = Mathf.Min(frame, impactHold);
        elapsed += frame - held;
        impactHold -= held;
        if (!slammed)
        {
            Vector3 next = Vector3.Lerp(origin, landing, Mathf.Clamp01(elapsed / RiseTime));
            if (next != sweptTo || elapsed <= Time.deltaTime)
            {
                Vector2 size = new Vector2(Vector3.Distance(next, sweptTo) + 2f * BreachReach, BreachWidth);
                Physics2D.OverlapBox((next + sweptTo) * .5f, size,
                    Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg, filter, contacts);
                ApplyHits(true);
                sweptTo = next;
            }
            if (elapsed - frame < RiseTime && elapsed >= RiseTime) routeWarning.Hide();
            if (elapsed >= TailImpact)
            {
                elapsed = TailImpact;
                slammed = true;
                if (tailWarning) tailWarning.Hide();
                impactHold = .034f;
                hit.Clear();
                Physics2D.OverlapBox(landing, new Vector2(TailWidth, tailRadius * 1.35f), 0f, filter, contacts);
                ApplyHits(false);
                visual.Impact();
            }
        }
        if (elapsed >= EndTime) GameObjectPool.Instance.Release(gameObject);
        else RenderAttack();
    }

    float TailWidth => Mathf.Max(tailRadius * 2.4f, viewWidth * .62f);

    void ShowRouteWarning()
    {
        if (!routeWarning) routeWarning = SpellWarningRing.CreateGround(transform);
        Vector3 reach = (Vector3)axis * BreachReach;
        routeWarning.Draw(SpellRangeGeometry.Lane(origin - reach, landing + reach, BreachWidth), 0f);
    }

    void RenderAttack()
    {
        if (!slammed)
            tailWarning.Draw(landing, WarningRadii, Mathf.InverseLerp(0f, TailImpact, elapsed));
        visual.Attack(origin, landing, axis, elapsed, TailWidth, viewWidth, viewHeight, viewTop);
    }

    void ApplyHits(bool breach)
    {
        int power = EngineerSpellCaster.ScaleDirectSpellDamage(side, breach ? breachDamage : tailDamage);
        foreach (var collider in contacts)
        {
            if (!collider) continue;
            if (!breach)
            {
                Vector2 offset = collider.ClosestPoint(landing) - (Vector2)landing;
                offset.x /= TailWidth * .5f;
                offset.y /= tailRadius * .675f;
                if (offset.sqrMagnitude > 1f) continue;
            }
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                TeamRules.IsSameAlliance(side, unit.side) || !hit.Add(unit) ||
                !unit.TryGetComponent<ICollide>(out var receiver)) continue;
            bool lift = breach && unit.blockHits == 0 && !unit.MinecartCarrier &&
                (unit.objectType & GameObjectType.Character) != 0 && (unit.objectType & GameObjectType.Building) == 0 &&
                unit.antiRepel < 2f && unit.troopTag != TroopTag.Tank &&
                unit.TryGetComponent<CharacterAI>(out _) && !unit.TryGetComponent<BossBlackboard>(out _);
            var damage = Damage.DefaultDamage;
            damage.side = side;
            damage.source = caster.gameObject;
            damage.target = unit.gameObject;
            damage.initialDamage = power;
            damage.type = DamageType.magic;
            damage.collideDir = axis.x < 0 ? -1 : 1;
            damage.repel = lift ? BreachRepel : 0f;
            var result = receiver.OnCollide(damage);
            if (result.missed || result.finalDamage <= 0 || unit.isDead) continue;
            if (!breach)
            {
                // Reuse the same timed, stacking squash effect used by squash projectiles.
                if ((unit.objectType & GameObjectType.Character) != 0 &&
                    (unit.objectType & GameObjectType.Building) == 0 && unit.TryGetComponent<CharacterHealth>(out _))
                {
                    if (!unit.TryGetComponent<SquashedVisualState>(out var squash))
                        squash = unit.gameObject.AddComponent<SquashedVisualState>();
                    squash.AddLayer(TailSquashDuration, TailSquashScaleY);
                }
                continue;
            }
            if (!lift || !unit.isRepel) continue;
            // Let the unit's normal knockback update own the flight and its cleanup.
            Vector3 close = Vector3.ClampMagnitude(unit.repelStart - landing, tailRadius * .45f);
            unit.repelEnd = ClampToMap(landing + close);
            unit.repelEnd.z = unit.repelStart.z;
            unit.repelControl = (unit.repelStart + unit.repelEnd) * .5f + Vector3.up * (Mathf.Clamp(viewHeight * .48f, 3.8f, 5.6f) * BreachArcMultiplier);
            unit.repelDuration = Mathf.Max(.12f, TailImpact - elapsed - .05f);
        }
    }

    static Vector3 ClampToMap(Vector3 p) => MapCells.Instance ? MapCells.Instance.ClampToMap(p) : p;

    void OnDisable()
    {
        phase = Phase.Idle;
        suspended = interrupted = slammed = false;
        receivedAim = dragged = false;
        finAge = impactHold = 0f;
        battleCamera = null;
        caster = null;
        definition = null;
        contacts.Clear();
        hit.Clear();
        if (routeWarning) routeWarning.Hide();
        if (tailWarning) tailWarning.Hide();
        if (visual) visual.Hide();
    }
}
