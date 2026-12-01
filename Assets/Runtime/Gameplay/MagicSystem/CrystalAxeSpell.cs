using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CrystalAxeVisual))]
public sealed class CrystalAxeSpell : HeldEngineerSpell, ISpellWarningAnchor, ISpellRangePreview
{
    public void SetWarningGeometry(EngineerController caster, Vector3 landing, ref SpellRangeGeometry area)
    {
        if (definition) area = SpellRangeGeometry.Lane(near, far, depth);
        area.radii.x += .19f;
    }

    enum State { Idle, Held, Locked, Windup, Attack }

    internal const float SweepStart = .29f, SweepEnd = .82f;
    internal const float LiftStart = .96f, LiftEnd = 1.44f;
    internal const float SlamStart = 1.75f, ImpactTime = 2.03f, Duration = 2.94f;
    const float SweepStop = .065f, LiftStop = .085f, SlamStop = .125f;
    [SerializeField, Min(1)] int sweepDamage = 24, liftDamage = 32, impactDamage = 56, markBonus = 24;

    readonly List<Collider2D> contacts = new List<Collider2D>(64);
    readonly HashSet<GameObjectProperty> hit = new HashSet<GameObjectProperty>();
    readonly Dictionary<GameObjectProperty, int> marks = new Dictionary<GameObjectProperty, int>();
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    CrystalAxeVisual visual;
    EngineerController caster;
    SpellDefinition definition;
    Camera battleCamera;
    State state;
    Vector3 pointer, near, far, impact;
    float age, hitStop, depth, viewWidth, riseCeiling, sweepProgress, liftProgress, shockProgress;
    bool left, suspended, interrupted, sweepCaught, liftCaught, impactPlayed;

    public Vector3 GetWarningCenter(Vector3 aim) => caster && definition ? impact : aim;

    public override bool DrawsOwnAim => true;
    public override Vector3 AimOrigin(EngineerController engineer) => engineer.transform.position;
    void Awake() => visual = GetComponent<CrystalAxeVisual>();

    public override void Hold(EngineerController engineer, SpellDefinition spell) =>
        Begin(engineer, spell, (Vector3)engineer.FacingDirection + engineer.transform.position, State.Held);

    public override void Initialize(EngineerController engineer, SpellDefinition spell, Vector3 point) =>
        Begin(engineer, spell, point, State.Windup);

    void Begin(EngineerController engineer, SpellDefinition spell, Vector3 point, State mode)
    {
        caster = engineer;
        definition = spell;
        battleCamera = Camera.main;
        state = mode;
        age = 0f;
        transform.SetPositionAndRotation(engineer.transform.position, Quaternion.identity);
        AimAt(point);
    }

    public override void AimAt(Vector3 point)
    {
        if (state != State.Held && state != State.Windup) return;
        pointer = point;
        Vector3 origin = caster.transform.position;
        float halfHeight = battleCamera && battleCamera.orthographic ? battleCamera.orthographicSize : 4.5f;
        viewWidth = 2 * halfHeight * (battleCamera ? battleCamera.aspect : 16f / 9f);
        Vector3 center = battleCamera ? battleCamera.transform.position : origin;
        float halfLane = viewWidth * .44f;
        depth = halfHeight * .92f;
        float y = Mathf.Clamp(point.y, center.y - halfHeight * .52f, center.y + halfHeight * .24f);
        left = Mathf.Abs(point.x - origin.x) < .22f ? caster.FacingDirection.x < 0 : point.x < origin.x;
        y = Clamp(new Vector3(origin.x, y, origin.z)).y;
        riseCeiling = Mathf.Max(.7f, center.y + halfHeight * .86f - y);
        Vector3 lo = new Vector3(center.x - halfLane, y, origin.z);
        Vector3 hi = new Vector3(center.x + halfLane, y, origin.z);
        near = left ? hi : lo;
        far = left ? lo : hi;
        impact = new Vector3(Mathf.Lerp(lo.x, hi.x, .59f), lo.y, origin.z);
        if (left) impact.x = Mathf.Lerp(lo.x, hi.x, .41f);
        if (!suspended && !interrupted) visual.Aim(near, far, impact, depth);
    }

    public override void Suspend(bool value)
    {
        if (state != State.Held) return;
        suspended = value;
        if (value) visual.Hide();
    }

    public override bool TryLockAim(EngineerController engineer, SpellDefinition spell, Vector3 point)
    {
        if (state != State.Held || suspended || interrupted || caster != engineer || definition != spell || !IsCasterReady(caster)) return false;
        AimAt(point);
        state = State.Locked;
        visual.Hide();
        return true;
    }

    public override bool Discharge(EngineerController engineer, SpellDefinition spell, Vector3 point)
    {
        if (state == State.Held && !TryLockAim(engineer, spell, point)) return false;
        if (state != State.Locked || interrupted || caster != engineer || definition != spell || !IsCasterReady(caster)) return false;
        Release();
        return true;
    }

    void Release()
    {
        state = State.Attack;
        age = 0f;
        RenderAttack();
    }

    public override void CancelHold()
    {
        if (state == State.Held || state == State.Locked) Recycle();
    }

    void Update()
    {
        if (state == State.Idle || Time.deltaTime <= 0f) return;
        if (state != State.Attack)
        {
            if (!IsCasterReady(caster)) interrupted = true;
            if (interrupted)
            {
                visual.Hide();
                if (state == State.Windup) Recycle();
                return;
            }
            if (state == State.Locked) return;
            age += Time.deltaTime;
            if (!suspended) AimAt(pointer);
            if (state == State.Windup && age >= .23f) Release();
            return;
        }

        if (!caster || !caster.gameObject.activeInHierarchy) { Recycle(); return; }

        // A confirmed contact holds this cast's pose and collision clock.
        float remaining = Time.deltaTime;
        float held = Mathf.Min(hitStop, remaining);
        hitStop -= held;
        remaining -= held;
        if (remaining <= 0f) { RenderAttack(); return; }

        float prior = age;
        age += remaining;
        if (prior < ImpactTime && age >= ImpactTime) age = ImpactTime;

        float sweep = MotionProgress(age, SweepStart, SweepEnd);
        if (sweep > sweepProgress)
        {
            if (sweepProgress == 0f) visual.PlaySwing(false);
            Sweep(Vector3.Lerp(near, far, sweepProgress), Vector3.Lerp(near, far, sweep), depth, 1);
            sweepProgress = sweep;
        }

        float lift = MotionProgress(age, LiftStart, LiftEnd);
        if (lift > liftProgress)
        {
            if (liftProgress == 0f) { hit.Clear(); visual.PlaySwing(true); }
            Sweep(Vector3.Lerp(far, near, liftProgress), Vector3.Lerp(far, near, lift), depth * .88f, 2);
            liftProgress = lift;
        }

        if (age >= ImpactTime)
        {
            if (!impactPlayed)
            {
                impactPlayed = true;
                hitStop = SlamStop;
                hit.Clear();
                visual.PlayImpact();
            }
            float shock = Mathf.Clamp01((age - ImpactTime) / .19f + .07f);
            if (shock > shockProgress)
            {
                Sweep(Vector3.Lerp(impact, near, shockProgress), Vector3.Lerp(impact, near, shock), depth, 3);
                Sweep(Vector3.Lerp(impact, far, shockProgress), Vector3.Lerp(impact, far, shock), depth, 3);
                shockProgress = shock;
            }
        }
        if (age >= Duration) Recycle();
        else RenderAttack();
    }

    void RenderAttack() => visual.Attack(near, far, impact, viewWidth, riseCeiling, left, age, marks);

    internal static float MotionProgress(float time, float start, float end)
    {
        float t = Mathf.InverseLerp(start, end, time);
        return t * t * (3f - 2f * t);
    }

    void Sweep(Vector3 from, Vector3 to, float width, int stage)
    {
        Physics2D.OverlapBox((from + to) * .5f,
            new Vector2(Mathf.Abs(to.x - from.x) + .38f, width), 0f, filter, contacts);
        foreach (var collider in contacts)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                TeamRules.IsSameAlliance(caster.Side, unit.side) || !hit.Add(unit) ||
                !unit.TryGetComponent<ICollide>(out var receiver)) continue;

            bool lift = stage == 2 && unit.blockHits == 0 && !unit.MinecartCarrier &&
                (unit.objectType & GameObjectType.Character) != 0 && (unit.objectType & GameObjectType.Building) == 0 &&
                unit.antiRepel < 2f && unit.troopTag != TroopTag.Tank &&
                unit.TryGetComponent<CharacterAI>(out _) && !unit.TryGetComponent<BossBlackboard>(out _);
            bool marked = marks.TryGetValue(unit, out int version) && version == unit.SpawnVersion;
            int power = stage == 1 ? sweepDamage : stage == 2 ? liftDamage : impactDamage + (marked ? markBonus : 0);
            var damage = Damage.DefaultDamage;
            damage.side = caster.Side;
            damage.source = caster.gameObject;
            damage.target = unit.gameObject;
            damage.initialDamage = EngineerSpellCaster.ScaleDirectSpellDamage(caster.Side, power);
            damage.type = DamageType.magic;
            damage.collideDir = (left == (stage != 2)) ? -1 : 1;
            damage.repel = lift ? 1f : 0f;
            var result = receiver.OnCollide(damage);
            if (result.missed || result.finalDamage <= 0) continue;
            if (stage == 1 && !sweepCaught)
            {
                sweepCaught = true;
                hitStop = SweepStop;
            }
            if (stage == 2 && !liftCaught)
            {
                liftCaught = true;
                hitStop = LiftStop;
            }
            if (stage != 3 || marked)
                visual.BurstAt(collider.bounds.center + Vector3.up * .22f, age);
            if (stage == 1 && !unit.isDead) marks[unit] = unit.SpawnVersion;
            if (stage == 3)
            {
                marks.Remove(unit);
            }
            if (!lift || unit.isDead || !unit.isRepel) continue;
            // Use the character's existing flight update and land before the third hit.
            Vector3 land = Vector3.Lerp(unit.repelStart, impact, .27f);
            land.z = unit.repelStart.z;
            unit.repelEnd = Clamp(land);
            unit.repelControl = (unit.repelStart + unit.repelEnd) * .5f + Vector3.up * 4.35f;
            unit.repelDuration = Mathf.Max(.18f, ImpactTime - age - .025f);
            unit.repelElapsed = -hitStop;
        }
    }

    static Vector3 Clamp(Vector3 point) => MapCells.Instance ? MapCells.Instance.ClampToMap(point) : point;
    void Recycle() => GameObjectPool.Instance.Release(gameObject);

    void OnDisable()
    {
        state = State.Idle;
        caster = null;
        definition = null;
        battleCamera = null;
        hit.Clear();
        marks.Clear();
        contacts.Clear();
        sweepProgress = liftProgress = shockProgress = hitStop = 0f;
        suspended = interrupted = sweepCaught = liftCaught = impactPlayed = false;
        if (visual) visual.ResetVisual();
    }
}
