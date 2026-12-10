using UnityEngine;

/// <summary>A normal ranged hit marks a surviving enemy through CharacterHealth's debuff pipeline.</summary>
[DisallowMultipleComponent]
public sealed class RuneSummonerProjectile : DamageSource
{
    [SerializeField] private GameObject srstiPrefab;
    [SerializeField] private GameObject coffinEntrancePrefab;
    [SerializeField] private GameObject cursePrefab;

    private void Awake() => WarmCursePool();

    internal void WarmCursePool()
    {
        if (cursePrefab && GameObjectPool.Instance) GameObjectPool.Instance.WarmIdle(cursePrefab, 8);
    }
    [SerializeField, Min(.1f)] private float curseDuration = 10f;

    protected override bool CaptureResolvedHit => true;

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        if (!(receiver is CharacterHealth health) || previousHp <= 0 || !health || health.IsDead() ||
            health.IsReforming || !health.isActiveAndEnabled || !srstiPrefab ||
            result.missed || result.finalDamage <= 0 ||
            !health.TryGetComponent(out GameObjectProperty victim) ||
            TeamRules.IsSameAlliance(victim.side, result.side) ||
            victim.TryGetComponent<BuildingBase>(out _))
            return;

        TryApplyCurse(health, result);
    }

    // Both casters share the same configured rune, lifetime and Srsti kill effect.
    internal bool TryApplyCurse(CharacterHealth health, Damage result)
    {
        if (!health || !srstiPrefab || !health.TryGetComponent(out GameObjectProperty property)) return false;
        if (health.EffectReceiver is CharacterHealth receiver)
        {
            health = receiver;
            if (!health.TryGetComponent(out property)) return false;
        }
        var existing = RuneSummonerCurse.FindMark(property);
        if (existing) return existing.TryApply(health, result, srstiPrefab, coffinEntrancePrefab, curseDuration);

        var pool = GameObjectPool.Instance;
        if (!pool || !cursePrefab) return false;
        var instance = pool.Get(cursePrefab);
        if (!instance) return false;
        if (instance.TryGetComponent(out RuneSummonerCurse curse) &&
            curse.TryApply(health, result, srstiPrefab, coffinEntrancePrefab, curseDuration)) return true;
        pool.Release(instance);
        return false;
    }
}
