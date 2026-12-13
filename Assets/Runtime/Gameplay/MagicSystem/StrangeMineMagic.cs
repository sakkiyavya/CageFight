using System.Collections.Generic;
using UnityEngine;

// Direct-spawn mineral. The jaw emits four swept ground fissures per bite, on a scattered ellipse;
// none of the intervening ground acts as a persistent damage field.
[RequireComponent(typeof(Animator))]
public sealed class StrangeMineMagic : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea, IActiveSpellWarning
{
    public Vector2 WarningRadii => new Vector2(radius, radius * depthRatio);
    [SerializeField] private TraumaDebuff traumaBuff;
    [SerializeField, Min(.1f)] private float radius = 4.5f; // Horizontal ellipse radius.
    [SerializeField, Range(.05f, 1f)] private float depthRatio = .31f;
    [SerializeField, Min(.1f)] private float duration = 5f;
    [SerializeField, Min(.05f)] private float tickInterval = .5f;
    [SerializeField] private LayerMask targetLayers = ~0;
    [SerializeField, Min(.5f)] private float fallbackTimeout = 10f;

    const float ContactRadius = .30f;
    const float BlastRadius = .80f;
    const float MaxFlightTime = .45f;
    const int BlastDamage = 10;
    const int FissureCount = 4;
    const float ScatterJitter = 15f;

    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(16);
    readonly List<Collider2D> splash = new List<Collider2D>(16);
    readonly HashSet<GameObjectProperty> damaged = new HashSet<GameObjectProperty>();
    readonly bool[] travelling = new bool[FissureCount];
    readonly Vector2[] waveOffsets = new Vector2[FissureCount];
    readonly Vector3[] previous = new Vector3[FissureCount];

    enum Phase { Idle, Enter, Active, Exit }
    Animator animator;
    Phase phase;
    float phaseEndsAt, nextTick, startedAt, waveStartedAt;
    StoneMawVisual visual;
    SpriteRenderer body;
    ContactFilter2D filter;
    EngineerController caster;
    BuffBase[] payload;
    int side;

    void Awake()
    {
        TryGetComponent(out visual);
        animator = GetComponent<Animator>();
        body = GetComponent<SpriteRenderer>();
        if (!traumaBuff) traumaBuff = GetComponent<TraumaDebuff>();
        if (traumaBuff) payload = new BuffBase[] { traumaBuff };
        filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(targetLayers);
    }

    public void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        if (!engineer || !traumaBuff || !GameObjectPool.Instance ||
            GameObjectPool.Instance.GetPrefab(gameObject) == null)
        {
            gameObject.SetActive(false);
            return;
        }

        caster = engineer;
        side = engineer.Side;
        transform.position = target;
        if (visual) visual.Begin(target, body);
        startedAt = Time.time;
        phase = Phase.Enter;
        animator.enabled = true;
        animator.Rebind();
        animator.Play("Strange mine", 0, 0f);
        phaseEndsAt = Time.time + Mathf.Max(.05f, animator.GetCurrentAnimatorStateInfo(0).length);
    }

    void Update()
    {
        if (phase == Phase.Idle || Time.deltaTime <= 0f) return;
        float now = Time.time;
        if (now - startedAt >= fallbackTimeout)
        {
            Release();
            return;
        }

        AdvanceWave(now);
        if (phase == Phase.Active && now < phaseEndsAt && now >= nextTick)
        {
            nextTick = now + tickInterval;
            BeginWave(now);
        }
        if (now < phaseEndsAt) return;

        switch (phase)
        {
            case Phase.Enter:
                phase = Phase.Active;
                phaseEndsAt = now + duration;
                nextTick = now + tickInterval;
                if (visual) visual.Anticipate(nextTick);
                break;
            case Phase.Active:
                phase = Phase.Exit;
                if (visual) visual.Retreat();
                animator.Rebind();
                animator.Play("Strange mine3", 0, 0f);
                phaseEndsAt = now + Mathf.Max(.75f, animator.GetCurrentAnimatorStateInfo(0).length);
                break;
            case Phase.Exit:
                Release();
                break;
        }
    }

    void BeginWave(float now)
    {
        waveStartedAt = now;
        damaged.Clear();
        // Rotate the four sectors every bite, then jitter independently within each
        // sector so the pattern avoids the same fixed lanes without clumping.
        float rotation = Random.Range(0f, 360f);
        for (int i = 0; i < FissureCount; i++)
        {
            float angle = (rotation + i * (360f / FissureCount) +
                Random.Range(-ScatterJitter, ScatterJitter)) * Mathf.Deg2Rad;
            Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * depthRatio) * radius;
            waveOffsets[i] = offset;
            travelling[i] = true;
            previous[i] = transform.position;
            if (visual) visual.SetFissure(i, previous[i], offset.normalized, 0f);
        }
        if (visual) visual.Bite(nextTick < phaseEndsAt ? nextTick : float.PositiveInfinity);
    }

    void AdvanceWave(float now)
    {
        float flightTime = Mathf.Min(tickInterval, MaxFlightTime);
        float fraction = Mathf.Clamp01((now - waveStartedAt) / flightTime);
        for (int i = 0; i < FissureCount; i++)
        {
            if (!travelling[i]) continue;
            Vector2 offset = waveOffsets[i];
            Vector2 axis = offset.normalized;
            Vector3 end = transform.position + (Vector3)(offset * fraction);
            Vector3 start = previous[i];
            float travel = Vector2.Distance(end, start);
            if (travel <= .0001f) continue;

            Physics2D.CircleCast(start, ContactRadius, axis, filter, hits, travel);
            float nearest = float.PositiveInfinity;
            GameObjectProperty direct = null;
            foreach (var hit in hits)
            {
                if (hit.distance >= nearest) continue;
                var candidate = Target(hit.collider);
                if (!candidate || damaged.Contains(candidate)) continue;
                direct = candidate;
                nearest = hit.distance;
            }
            if (direct)
            {
                Blast(start + (Vector3)(axis * nearest), axis, direct);
                travelling[i] = false;
            }
            else if (fraction >= 1f)
                travelling[i] = false;

            if (visual) visual.SetFissure(i, end, axis, travelling[i] ? Vector2.Distance(end, transform.position) : 0f);
            previous[i] = end;
        }
    }

    GameObjectProperty Target(Collider2D contact)
    {
        if (!contact) return null;
        var unit = contact.GetComponentInParent<GameObjectProperty>();
        return unit && unit.isActiveAndEnabled && !unit.isDead && !unit.isUntargetable &&
               !TeamRules.IsSameAlliance(unit.side, side) && unit.TryGetComponent<CharacterHealth>(out _)
            ? unit : null;
    }

    void Blast(Vector3 point, Vector2 axis, GameObjectProperty direct)
    {
        if (visual) visual.ShowBlast(point);
        Strike(direct, axis);
        Physics2D.OverlapCircle(point, BlastRadius, filter, splash);
        foreach (var contact in splash)
        {
            var unit = Target(contact);
            if (unit) Strike(unit, axis);
        }
    }

    void Strike(GameObjectProperty unit, Vector2 axis)
    {
        if (!unit || unit.isDead || !damaged.Add(unit) || !unit.TryGetComponent<ICollide>(out var receiver)) return;
        var damage = Damage.DefaultDamage;
        damage.source = caster ? caster.gameObject : null;
        damage.target = unit.gameObject;
        damage.side = side;
        damage.type = DamageType.magic;
        damage.initialDamage = BlastDamage;
        damage.collideDir = Mathf.Abs(axis.x) > .01f ? (axis.x < 0f ? -1 : 1) : 1;
        damage.buffs = payload;
        receiver.OnCollide(damage);
    }

    void Release()
    {
        if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
        else gameObject.SetActive(false);
    }

    void OnDisable()
    {
        phase = Phase.Idle;
        if (animator) animator.enabled = false;
        caster = null;
        hits.Clear();
        splash.Clear();
        damaged.Clear();
        System.Array.Clear(travelling, 0, travelling.Length);
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.travelling = travelling;
        f.fissures = waveOffsets;
        return phase == Phase.Enter || phase == Phase.Active;
    }
}
