using UnityEngine;

/// <summary>堡垒炮弹命中兵种后继续飞行，撞到首座敌方建筑时爆炸并回收。</summary>
public sealed class BuildingPierceProjectile : DamageSource
{
    [SerializeField, Min(0f)] private float buildingExplosionBonus = .5f;
    private SpriteRenderer _sprite;

    protected override bool CanHit(ICollide receiver)
    {
        if (!(receiver is BuildingHealth || receiver is CharacterHealth || receiver is EngineerController) ||
            !(receiver is Component component))
            return false;

        var property = component.GetComponentInParent<GameObjectProperty>();
        return property && !property.isDead && !property.isUntargetable &&
            (!(receiver is CharacterHealth unit) || !unit.IsReforming);
    }

    protected override bool PrepareImpact(ICollide receiver, ref Damage impact)
    {
        impact.repel = 0f;
        if (!(receiver is BuildingHealth))
            return false;

        // 炮击和爆炸加成合并结算，不额外消耗一次格挡或触发两次受击。
        impact.initialDamage = Mathf.RoundToInt(impact.initialDamage * (1f + buildingExplosionBonus));
        return true;
    }

    protected override bool CaptureResolvedHit => true;

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        if (lastHit && receiver is BuildingHealth)
        {
            if (!_sprite) _sprite = GetComponentInChildren<SpriteRenderer>();
            if (_sprite)
                CatMagicImpact.Emit(_sprite.sharedMaterial, contact, new Color(1f, .66f, .28f),
                    1f, transform.right, CatAttackArt.Mark.Detonation);
        }
    }
}
