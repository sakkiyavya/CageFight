using UnityEngine;

/// <summary>保留普通弹幕结算，按命中扣血为歧路学徒结算虚魇吸血。</summary>
public sealed class ForkApprenticeProjectile : DamageSource
{
    private GameObjectProperty shooter;
    private InnateNightmarePower nightmare;
    private int spawnVersion;
    private int hpBefore;

    internal void BindShooter(GameObjectProperty unit)
    {
        shooter = unit;
        nightmare = unit.GetComponent<InnateNightmarePower>();
        spawnVersion = unit.SpawnVersion;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        shooter = null;
        nightmare = null;
    }

    protected override bool CaptureResolvedHit => true;

    protected override bool PrepareImpact(ICollide receiver, ref Damage impact)
    {
        hpBefore = ReadHp(receiver);
        return true;
    }

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        if (!nightmare || !nightmare.isActiveAndEnabled || !shooter || shooter.SpawnVersion != spawnVersion ||
            result.missed || result.finalDamage <= 0)
            return;

        nightmare.HealFromDamage(Mathf.Clamp(hpBefore - ReadHp(receiver), 0, result.finalDamage));
    }

    private static int ReadHp(ICollide receiver) => receiver switch
    {
        CharacterHealth troop => troop.HP,
        BuildingHealth building => building.HP,
        EngineerController engineer => engineer.CurrentHp,
        _ => 0
    };
}
