using UnityEngine;

/// <summary>三只手弹幕仍按普通碰撞结算；仅三倍出手回收实际扣血的一部分。</summary>
public sealed class ThreeHandProjectile : DamageSource
{
    private ThreeHandAbility thief;
    private GameObjectProperty shooter;
    private int spawnVersion;
    private int hpBefore;

    internal void BindStrike(GameObjectProperty unit, ThreeHandAbility lifeStealOwner)
    {
        shooter = unit;
        thief = lifeStealOwner;
        spawnVersion = unit.SpawnVersion;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        thief = null;
        shooter = null;
        hpBefore = 0;
    }

    protected override bool CaptureResolvedHit => thief;

    protected override bool PrepareImpact(ICollide receiver, ref Damage impact)
    {
        if (thief) hpBefore = ReadHp(receiver);
        return true;
    }

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        if (!thief || !thief.isActiveAndEnabled || !shooter || shooter.isDead ||
            shooter.SpawnVersion != spawnVersion || result.missed || result.finalDamage <= 0) return;

        int damage = Mathf.Clamp(hpBefore - ReadHp(receiver), 0, result.finalDamage);
        if (damage > 0) thief.HealFromTripleStrike(damage);
    }

    private static int ReadHp(ICollide receiver) => receiver switch
    {
        CharacterHealth troop => troop.HP,
        BuildingHealth building => building.HP,
        EngineerController engineer => engineer.CurrentHp,
        _ => 0
    };
}
