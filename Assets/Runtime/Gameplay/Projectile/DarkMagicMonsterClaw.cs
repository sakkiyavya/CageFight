using UnityEngine;

public sealed class DarkMagicMonsterClaw : DamageSource
{
    protected override bool CaptureResolvedHit => true;

    protected override bool CanHit(ICollide receiver)
    {
        if (!target || receiver is not Component hit) return false;
        if (target.TryGetComponent(out CharacterHealth health) && health.EffectReceiver)
            return receiver == health.EffectReceiver;

        return hit.gameObject == target || hit.transform.IsChildOf(target.transform);
    }

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        if (!result.missed && result.source && result.source.TryGetComponent(out DarkMagicMonster parent))
            parent.HealFromPounce(Mathf.Clamp(result.finalDamage, 0, previousHp));
    }
}
