using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum DamageType
{
    normal = 0,
    magic = 1,
}

/// <summary>
/// 未命中反馈接口：攻击者的攻击在伤害结算中被判定未命中（目盲等）时回调，
/// 供攻击者获得反馈（如 Cat dad 每次未命中获得一层狂暴）。
/// </summary>
public interface IMissHandler
{
    void OnAttackMissed();
}

/// <summary>
/// 命中反馈接口：攻击者的攻击在伤害结算中未被未命中判定拦下（成功命中）时回调，
/// 供攻击者获得反馈（如 Cat son 每次命中获得一层狂暴）。
/// </summary>
public interface IHitHandler
{
    void OnAttackHit();
}
// Shared by all damage evaluations from one opt-in swing.
internal sealed class AttackAim
{
    internal bool resolved;
    internal bool missed;
}

[Serializable]
public struct Damage
{
    public int side;                   // 发起伤害的阵营编号，用于友军和敌军判定。
    public int initialDamage;          // 进入防御、抗性等结算前的基础伤害值。

    public int finalDamage;            // 完成全部伤害修正后实际扣除的生命值。
    [NonSerialized] internal AttackAim swingAim;
    [NonSerialized] internal bool useRepelPathOnDeath;
    [NonSerialized] internal GroundLaunch groundLaunch;
    [NonSerialized] internal bool hasCustomHitVisual;
    [NonSerialized] internal bool affectsAlliances;
    [NonSerialized] internal bool isTraumaTick;
    public bool missed;                // 本次伤害是否因未命中（目盲）而落空。
    public int collideDir;             // 命中方向，通常以 -1 或 1 表示左右。

    public float repel;                // 命中后施加给目标的击退强度。
    public DamageType type;            // 决定采用物理防御还是魔法防御的伤害类型。

    public GameObject source;          // 产生本次伤害的游戏对象。
    public GameObject target;          // 接收本次伤害的游戏对象。
    public BuffBase[] buffs;           // 命中目标后需要一并施加的 Buff 列表。

    
    public static Damage DefaultDamage => new Damage
    {
        side = 0,
        initialDamage = 10,
        finalDamage = 0,
        collideDir = 1,
        type = DamageType.normal,
        source = null,
        target = null,
        repel = 0,
        buffs = null,
    };
}

public static class DamageComputor
{
    #region 游戏逻辑
    /// <summary>
    /// 复制来源伤害，并将最终伤害初始化为基础伤害。
    /// 应用来源增伤倍率（damageMultiplier）、目标受伤倍率（damageTakenMultiplier），
    /// 并按来源暴击概率（critChance）判定是否造成 200% 伤害。
    /// </summary>
    /// <param name="sourceDamage">伤害源提供的原始伤害数据。</param>
    /// <returns>已经写入最终伤害值的计算结果副本。</returns>
    public static Damage DamageCompute(Damage sourceDamage)
    {
        Damage f = sourceDamage;
        f.finalDamage = f.initialDamage;
        f.missed = false;

        GameObjectProperty sourceProp = f.source != null
            ? f.source.GetComponent<GameObjectProperty>()
            : null;
        GameObjectProperty targetProp = f.target != null
            ? f.target.GetComponent<GameObjectProperty>()
            : null;

        AttackAim swing = f.swingAim;
        bool firstEvaluation = swing == null || !swing.resolved;
        bool missed = firstEvaluation
            ? sourceProp != null && sourceProp.missChance > 0f && UnityEngine.Random.value < sourceProp.missChance
            : swing.missed;
        if (swing != null && firstEvaluation)
        {
            swing.missed = missed;
            swing.resolved = true;
        }

        // Derived damage must not inherit this hit's aim state or death motion.
        f.swingAim = null;
        f.useRepelPathOnDeath = false;
        f.groundLaunch = default;
        f.hasCustomHitVisual = false;
        f.affectsAlliances = false;
        if (missed)
        {
            f.finalDamage = 0;
            f.repel = 0f;
            f.missed = true;
            if (firstEvaluation && f.source != null)
                f.source.GetComponent<IMissHandler>()?.OnAttackMissed();
            return f;
        }

        if (firstEvaluation && f.source != null)
            f.source.GetComponent<IHitHandler>()?.OnAttackHit();

        float multiplier = 1f;
        if (sourceProp != null)
            multiplier *= sourceProp.damageMultiplier * (1f + sourceProp.AngerDamageBonus);
        if (targetProp != null)
            multiplier *= targetProp.damageTakenMultiplier;

        if (sourceProp != null && sourceProp.critChance > 0f &&
            UnityEngine.Random.value < sourceProp.critChance)
        {
            multiplier *= 2f;
        }

        int attack = f.initialDamage;
        if (attack > 0 && sourceProp != null && sourceProp != targetProp && sourceProp.CrownConfused)
        {
            int upper = (int)Math.Min(int.MaxValue, 2L * attack);
            int rolledAttack = UnityEngine.Random.Range(0, upper) + 1;
            f.finalDamage = (int)Math.Clamp(Math.Round(rolledAttack * (double)multiplier), 0d, int.MaxValue);
        }
        else
        {
            f.finalDamage = Mathf.Max(0, Mathf.RoundToInt(attack * multiplier));
        }

        f.finalDamage = ApplyMitigation(f.finalDamage, targetProp);
        return f;
    }

    // Normal-hit estimate for targeting, without rolling RNG or invoking on-hit effects.
    internal static int EstimateNormalHit(int power, GameObjectProperty source, GameObjectProperty target)
    {
        float multiplier = source.damageMultiplier * (1f + source.AngerDamageBonus) * target.damageTakenMultiplier;
        return ApplyMitigation(Mathf.Max(0, LevelScale.RoundStat(power * multiplier)), target);
    }

    private static int ApplyMitigation(int damage, GameObjectProperty targetProp)
    {
        // 目标免伤（护甲 Buff 提供）：在全部乘算修正后直接扣除，最低为 0。
        if (targetProp != null && targetProp.armor > 0)
            damage = Mathf.Max(0, damage - targetProp.armor);

        // 目标最终伤害减免（勇气 Buff 提供）：在结算最后按比例乘算，最低为 0。
        if (targetProp != null && targetProp.damageReduction > 0f)
            damage = Mathf.Max(0, Mathf.RoundToInt(damage * (1f - targetProp.damageReduction)));

        // 坚毅格挡：目标还有格挡次数时，本次伤害变为 1 点（层消耗与击退免疫由 CharacterHealth 处理）。
        if (targetProp != null && targetProp.blockHits > 0)
            damage = 1;

        return damage;
    }
    #endregion
}


