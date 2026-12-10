using System.Collections.Generic;
using UnityEngine;

/// <summary>发现近处敌人或首次受到伤害时点燃引信，阵亡时取消。</summary>
public sealed class EggBombBehaviour : BehaviourBase
{
    const float WarningRateMultiplier = 2.2f;

    [SerializeField, Min(.1f)] float fuseDuration = 2.5f;
    [SerializeField, Min(.1f)] float blastRadius = 1.45f;
    [SerializeField] GameObject burstPrefab;
    [SerializeField] AudioClip warningCluck;

    readonly List<Collider2D> contacts = new List<Collider2D>(12);
    readonly HashSet<GameObjectProperty> damaged = new HashSet<GameObjectProperty>();
    CharacterBase body;
    CharacterHealth health;
    GameObjectProperty owner;
    double ignitedAt;
    float fuseElapsed;
    float nextSearch;
    float nextWarning;
    bool armed;

    internal bool IsArmed => armed && !owner.isDead;
    internal float FuseElapsed => fuseElapsed;
    internal float FuseProgress => IsArmed ? Mathf.Clamp01(fuseElapsed / fuseDuration) : 0f;

    void Awake()
    {
        body = GetComponent<CharacterBase>();
        health = GetComponent<CharacterHealth>();
        owner = GetComponent<GameObjectProperty>();
    }

    void OnEnable()
    {
        armed = false;
        fuseElapsed = 0f;
        nextSearch = 0f;
        nextWarning = 0f;
        owner.OnHitted += OnHitted;
    }

    void OnDisable()
    {
        owner.OnHitted -= OnHitted;
        armed = false;
    }

    void OnHitted(Damage hit)
    {
        if (!hit.missed && hit.finalDamage > 0 && hit.finalDamage < owner.currentHp) Ignite();
    }

    void Ignite()
    {
        if (armed) return;
        armed = true;
        ignitedAt = Time.timeAsDouble;
        PlayWarning();
    }

    void Update()
    {
        if (!IsArmed) return;
        fuseElapsed = (float)(Time.timeAsDouble - ignitedAt);
        if (fuseElapsed >= fuseDuration) Detonate(owner, health);
        else PlayWarning();
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (prop.IsDarkTimeStopped) return true;
        if (armed) return false;

        if (Time.time < nextSearch) return false;
        nextSearch = Time.time + .05f;

        bool faceLeft = prop.isFacingLeft;
        if (prop.target && prop.target.TryGetComponent(out GameObjectProperty target) && IsHostile(prop, target))
        {
            var ownCells = CharacterBase.OccupiedCells(prop);
            var targetCells = CharacterBase.OccupiedCells(target);
            if (targetCells.xMin != ownCells.xMin) faceLeft = targetCells.xMin < ownCells.xMin;
        }
        RectInt range = body.AttackCellsAt(self.transform.position, prop.occupySpace, prop.atkRange, faceLeft);
        var nearbyEnemy = FindEnemyInRange(prop, range);
        if (!nearbyEnemy) return false;

        prop.target = nearbyEnemy.gameObject;
        prop.isFacingLeft = faceLeft;
        prop.ApplyFacingToScale();
        Ignite();
        // 点燃引信后继续交给 FindPath 和 Move，可追击但仍受限于原有占格规则。
        return false;
    }

    void PlayWarning()
    {
        if (fuseElapsed < nextWarning || fuseDuration - fuseElapsed < .072f) return;
        float progress = FuseProgress;
        float scheduledProgress = Mathf.Clamp01(nextWarning / fuseDuration);
        float interval = Mathf.Lerp(.69f, .16f, scheduledProgress) / WarningRateMultiplier;
        float scheduled = nextWarning + interval;
        nextWarning = scheduled > fuseElapsed ? scheduled : fuseElapsed + interval;
        if (warningCluck && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(warningCluck, 45, transform,
                Mathf.Lerp(.68f, .86f, progress), Mathf.Lerp(.96f, 1.27f, progress), followPan: true);
    }

    GameObjectProperty FindEnemyInRange(GameObjectProperty owner, RectInt range)
    {
        // 碰撞框可能比逻辑占地偏高，先做稍宽的物理检索，再用占地格精确过滤。
        var center = new Vector2(range.xMin + range.width * .5f, range.yMin + range.height * .5f);
        var size = new Vector2(range.width + .5f, range.height + 2f);
        Physics2D.OverlapBox(center, size, 0f, new ContactFilter2D { useTriggers = true }, contacts);
        GameObjectProperty closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (var contact in contacts)
        {
            if (!contact) continue;
            var candidate = contact.GetComponentInParent<GameObjectProperty>();
            if (!IsHostile(owner, candidate) || !CharacterBase.OccupiedCells(candidate).Overlaps(range)) continue;
            if (candidate.gameObject == owner.target) return candidate;
            float distance = ((Vector2)(candidate.transform.position - transform.position)).sqrMagnitude;
            if (distance >= closestDistance) continue;
            closest = candidate;
            closestDistance = distance;
        }
        return closest;
    }

    void Detonate(GameObjectProperty prop, CharacterHealth health)
    {
        Vector3 origin = transform.position;
        var pool = GameObjectPool.Instance;
        if (pool && burstPrefab)
        {
            var effect = pool.Get(burstPrefab);
            if (effect) effect.GetComponent<EggBombBurst>().Play(origin);
        }

        damaged.Clear();
        Physics2D.OverlapCircle(origin, blastRadius, new ContactFilter2D { useTriggers = true }, contacts);
        foreach (var contact in contacts)
        {
            if (!contact) continue;
            var candidate = contact.GetComponentInParent<GameObjectProperty>();
            if (!IsHostile(prop, candidate) || !damaged.Add(candidate) || !candidate.TryGetComponent(out ICollide receiver)) continue;

            receiver.OnCollide(new Damage
            {
                source = gameObject,
                target = candidate.gameObject,
                side = prop.side,
                initialDamage = prop.atk,
                type = DamageType.normal,
                repel = prop.repel,
                collideDir = candidate.transform.position.x < origin.x ? -1 : 1
            });
        }
        damaged.Clear();

        if (!health.IsDead()) health.Die();
        if (pool) pool.Release(gameObject);
        else Destroy(gameObject);
    }

    static bool IsHostile(GameObjectProperty owner, GameObjectProperty other) =>
        other && other != owner && other.isActiveAndEnabled && !other.isDead && !other.isUntargetable &&
        !TeamRules.IsSameAlliance(owner.side, other.side) && other.GetComponent<ICollide>() != null;
}
