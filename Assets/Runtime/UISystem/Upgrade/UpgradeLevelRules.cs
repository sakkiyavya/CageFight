using UnityEngine;

/// <summary>可升级的建筑类型（升级面板三行）。</summary>
public enum UpgradeBuildingKind
{
    Barracks = 0,
    DarkBarracks = 1,
    Sentry = 2,
}

/// <summary>可升级的魔法类型（Magic 页两行）。</summary>
public enum UpgradeMagicKind
{
    AttackMagic = 0,
    DefenseMagic = 1,
}

public static class UpgradeLevelRules
{
    public const int BaseCostPerLevel = WorkshopPrices.DefaultBase;
    public const int BaseDiamondCostPerLevel = WorkshopPrices.DefaultBase;

    private static WorkshopUpgrade Item(UpgradeBuildingKind kind)
    {
        switch (kind)
        {
            case UpgradeBuildingKind.Barracks: return WorkshopUpgrade.Barracks;
            case UpgradeBuildingKind.DarkBarracks: return WorkshopUpgrade.DarkBarracks;
            case UpgradeBuildingKind.Sentry: return WorkshopUpgrade.Sentry;
            default: throw new System.ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private static WorkshopUpgrade Item(UpgradeMagicKind kind)
    {
        switch (kind)
        {
            case UpgradeMagicKind.AttackMagic: return WorkshopUpgrade.AttackMagic;
            case UpgradeMagicKind.DefenseMagic: return WorkshopUpgrade.DefenseMagic;
            default: throw new System.ArgumentOutOfRangeException(nameof(kind));
        }
    }

    public static long GetUpgradeCost(UpgradeBuildingKind kind, int level) => WorkshopPrices.GetCost(Item(kind), level);
    public static long GetMagicUpgradeCost(UpgradeMagicKind kind, int level) => WorkshopPrices.GetCost(Item(kind), level);
    public static long GetWeaponUpgradeCost(int level) => WorkshopPrices.GetCost(WorkshopUpgrade.Weapon, level);

    public static int GetUpgradeCost(int level) => (int)System.Math.Min(int.MaxValue, GetUpgradeCost(UpgradeBuildingKind.Barracks, level));
    public static int GetMagicUpgradeCost(int level) => (int)System.Math.Min(int.MaxValue, GetMagicUpgradeCost(UpgradeMagicKind.AttackMagic, level));

    internal static void ConfirmUpgrade(object source, UpgradeBuildingKind kind, System.Action<bool> completed,
        System.Action insufficient = null)
    {
        string name = kind == UpgradeBuildingKind.Barracks ? "兵营" : kind == UpgradeBuildingKind.DarkBarracks ? "黑暗兵营" : "哨塔";
        Confirm(source, Item(kind), GetLevel(kind), name, completed, insufficient);
    }

    internal static void ConfirmUpgrade(object source, UpgradeMagicKind kind, System.Action<bool> completed,
        System.Action insufficient = null)
    {
        string name = kind == UpgradeMagicKind.AttackMagic ? "攻击魔法" : "防御魔法";
        Confirm(source, Item(kind), GetMagicLevel(kind), name, completed, insufficient);
    }

    internal static void ConfirmWeaponUpgrade(object source, System.Action<bool> completed,
        System.Action insufficient = null)
    {
        var info = UserGlobalInfo.Instance;
        if (info != null) Confirm(source, WorkshopUpgrade.Weapon, info.EngineerWeaponLevel, "武器", completed, insufficient);
    }

    private static void Confirm(object source, WorkshopUpgrade item, int level, string name, System.Action<bool> completed,
        System.Action insufficient)
    {
        var info = UserGlobalInfo.Instance;
        long price = WorkshopPrices.GetCost(item, level);
        if (info == null || level == int.MaxValue || price > int.MaxValue) return;
        bool magic = item == WorkshopUpgrade.AttackMagic || item == WorkshopUpgrade.DefenseMagic;
        bool affordable = price <= (magic ? info.DiamondCount : info.GoldBarCount);
        if (!affordable && insufficient != null)
        {
            insufficient();
            return;
        }
        string details = $"{name}  Lv.{level} → Lv.{level + 1}";
        int nextTotal = LevelScale.TotalLevel(
            item == WorkshopUpgrade.Barracks ? level + 1 : info.BarracksLevel,
            item == WorkshopUpgrade.DarkBarracks ? level + 1 : info.DarkBarracksLevel,
            item == WorkshopUpgrade.Sentry ? level + 1 : info.SentryTowerLevel);
        if (nextTotal > info.TotalLevel)
            details += $"\n总等级 {nextTotal}　工程师生命上限和法术直接伤害提升";
        ShopSecondaryDialogs.Confirm(source, affordable ? "确认升级" : (magic ? "钻石不足" : "金条不足"),
            details,
            () =>
            {
                bool current = info && info == UserGlobalInfo.Instance;
                bool success = current && info.TryWorkshopUpgrade(item, level, price);
                if (!success && current && insufficient != null && price > (magic ? info.DiamondCount : info.GoldBarCount))
                    insufficient();
                else completed(success);
            },
            magic ? ShopSecondaryDialogs.Diamond : ShopSecondaryDialogs.Gold, (int)price, affordable);
    }

    /// <summary>
    /// 黑暗兵营建造解锁（局内规则）：本方大本营的**局内等级** ≥ 2 才可建造。
    /// 局内等级 = 大本营 BuildUP 在局内升级后的显示等级（1 级起步）。
    /// 玩家读我方大本营（StageObjectInstantiator.LastFriendlyMainBase），
    /// 敌方 AI 读本队大本营（StageGoalTracker.LastEnemyMainBase）；找不到大本营按未解锁处理。
    /// </summary>
    public static bool CanBuildDarkBarracksForSide(int side)
    {
        GameObject mainBase = TeamRules.IsEnemySide(side)
            ? StageGoalTracker.LastEnemyMainBase
            : StageObjectInstantiator.LastFriendlyMainBase;

        if (mainBase == null || !mainBase.activeInHierarchy ||
            !mainBase.TryGetComponent(out GameObjectProperty prop) || prop.side != side || prop.isDead)
            return false;

        return mainBase.TryGetComponent(out BuildingBase buildingBase) && buildingBase.Level >= 2;
    }

    /// <summary>按建筑阵营解析本方大本营局内等级，判断黑暗兵营是否解锁。</summary>
    public static bool CanBuildDarkBarracks(GameObjectProperty prop)
    {
        return CanBuildDarkBarracksForSide(prop != null ? prop.side : 1);
    }

    /// <summary>读取该建筑当前等级（三个建筑至少 1 级起步；无全局信息时按 1）。</summary>
    public static int GetLevel(UpgradeBuildingKind kind)
    {
        UserGlobalInfo info = UserGlobalInfo.Instance;
        if (info == null)
            return 1;

        switch (kind)
        {
            case UpgradeBuildingKind.Barracks: return Mathf.Max(1, info.BarracksLevel);
            case UpgradeBuildingKind.DarkBarracks: return Mathf.Max(1, info.DarkBarracksLevel);
            case UpgradeBuildingKind.Sentry: return Mathf.Max(1, info.SentryTowerLevel);
            default: return 1;
        }
    }

    /// <summary>
    /// 扣除金条并把该建筑等级 +1；金条不足或全局信息缺失时返回 false（不产生任何变更）。
    /// </summary>
    public static bool TryUpgrade(UpgradeBuildingKind kind)
    {
        var info = UserGlobalInfo.Instance;
        int level = GetLevel(kind);
        return info != null && info.TryWorkshopUpgrade(Item(kind), level, GetUpgradeCost(kind, level));
    }

    /// <summary>读取该魔法当前等级（攻击/防御魔法；无全局信息时按 0）。</summary>
    public static int GetMagicLevel(UpgradeMagicKind kind)
    {
        UserGlobalInfo info = UserGlobalInfo.Instance;
        if (info == null)
            return 0;

        switch (kind)
        {
            case UpgradeMagicKind.AttackMagic: return Mathf.Max(0, info.AttackMagicLevel);
            case UpgradeMagicKind.DefenseMagic: return Mathf.Max(0, info.DefenseMagicLevel);
            default: return 0;
        }
    }

    /// <summary>
    /// 扣除钻石并把对应魔法等级 +1；钻石不足或全局信息缺失时返回 false（不产生任何变更）。
    /// </summary>
    public static bool TryUpgradeMagic(UpgradeMagicKind kind)
    {
        var info = UserGlobalInfo.Instance;
        int level = GetMagicLevel(kind);
        return info != null && info.TryWorkshopUpgrade(Item(kind), level, GetMagicUpgradeCost(kind, level));
    }
}
