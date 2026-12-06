/// <summary>堡垒炮弹穿过单位，命中建筑时走标准伤害及命中特效链路。</summary>
public sealed class BuildingPierceProjectile : DamageSource
{
    protected override bool CanHit(ICollide receiver) =>
        receiver is BuildingHealth building && building &&
        building.TryGetComponent(out GameObjectProperty property) &&
        !property.isDead && !property.isUntargetable;
}
