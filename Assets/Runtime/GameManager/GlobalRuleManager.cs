using System.Collections.Generic;
using UnityEngine;

/// <summary>全局规则 ID（选关界面开启，本局全程生效）。</summary>
public enum GlobalRuleId
{
    None = 0,
    Strengthen1 = 1,   // 本局起始每秒获取金币 +80。
    Strengthen2 = 2,   // 本局友方建筑局外等级 +2（兵营/黑暗兵营/哨塔/大本营）。
}

/// <summary>
/// 全局规则管理器：选关界面开启的规则在下一局全程生效。
/// 选择状态存 UserGlobalInfo 的临时字段（不进存档，仅本局）；
/// 效果应用：Strengthen1 在 GameplayState 开局时加成每秒金币；
/// Strengthen2 在友方建筑等级注入点（BuildingPlace / StageObjectInstantiator）加局外等级。
/// 局内图鉴旁显示规则图标。
/// </summary>
public static partial class GlobalRuleManager
{
    public const int Strengthen1BonusIncome = 80;   // Strengthen1：本局每秒金币加成。
    public const int Strengthen2BonusLevel = 2;     // Strengthen2：友方建筑局外等级加成。

    /// <summary>Strengthen1（金币强化）的效果字幕。</summary>
    public const string Strengthen1Description = "本局起始每秒获取金币 +80。";

    /// <summary>Strengthen2（建筑等级强化）的效果字幕。</summary>
    public const string Strengthen2Description = "本局友方建筑局外等级 +2。";

    /// <summary>当前选中的全局规则位掩码（可多规则并存）。</summary>
    public static int SelectedMask
    {
        get
        {
            UserGlobalInfo info = UserGlobalInfo.Instance;
            return info != null ? info.SelectedGlobalRuleMask : 0;
        }
    }

    /// <summary>该规则是否为本局选中。</summary>
    public static bool IsEnabled(GlobalRuleId id) => id != GlobalRuleId.None && (SelectedMask & (1 << (int)id)) != 0;

    /// <summary>切换规则：再点一次同一规则则关闭（可多选并存）。</summary>
    public static void Toggle(GlobalRuleId id)
    {
        if (id == GlobalRuleId.None)
            return;

        UserGlobalInfo info = UserGlobalInfo.Instance;
        if (info == null)
            return;

        info.SetSelectedGlobalRuleMask(SelectedMask ^ (1 << (int)id));
    }

    /// <summary>规则的图标精灵键（SpriteRegistry；与选关按钮同素材）。</summary>
    public static string GetIconKey(GlobalRuleId id)
    {
        switch (id)
        {
            case GlobalRuleId.Strengthen1: return "Radiate Energy_1";
            case GlobalRuleId.Strengthen2: return "Radiate Energy_0";
            default: return string.Empty;
        }
    }

    public const int MasterModeEnemyLevelBonus = 3;
    public const string PoolAddress = "GlobalRulePool";

    private const string EnemyHpRule = "enemyHpBoost";
    private const string AllRunRule = "allRunSpeed";
    private const string EnemyAttackRule = "enemyAtk";
    private const string EnemyIncomeRule = "enemyStartingIncome";
    private const string MixedSizeRule = "mixedTroopSize";
    private const string FullFirepowerRule = "fullFirepower";
    internal static float SpellCooldownMultiplier => activeIds.Contains(FullFirepowerRule) ? .65f : 1f;
    private const string SpaceMouseRule = "spaceMouseIncome";
    private const string W73AngelFormulaRule = "w73AngelFormula";
    private const string GuluRule = "guluBirthBuffs";
    private const string NianGaoRule = "nianGaoSpellEcho";
    internal static bool EchoPlayerSpells => activeIds.Contains(NianGaoRule);
    private const int W73BirthLayers = 3;

    private static readonly List<GlobalRuleDefinition> activeRules = new List<GlobalRuleDefinition>();
    private static readonly HashSet<string> activeIds = new HashSet<string>(System.StringComparer.Ordinal);

    public static IReadOnlyList<GlobalRuleDefinition> ActiveRules => activeRules;
    private static readonly List<GlobalRuleDefinition> campaignNeutralRules = new List<GlobalRuleDefinition>(2);
    internal static IReadOnlyList<GlobalRuleDefinition> CampaignNeutralRules => campaignNeutralRules;

    private const string TrainingShuffleRule = "trainingShuffle";

    internal static float RollTrainingInterval(float baseSeconds) =>
        activeIds.Contains(TrainingShuffleRule)
            ? baseSeconds * (Random.Range(0, 2) == 0 ? .75f : 1.25f)
            : baseSeconds;
    internal static int Revision { get; private set; }

    internal static bool DrawsCampaignNeutralRule(StageConfig config) =>
        config && config.chapterId == StageProgression.CatChapter;

    internal static bool RequiresRulePool(StageConfig config) =>
        IsMasterMode || DrawsCampaignNeutralRule(config);

    public static bool IsMasterMode =>
        UserGlobalInfo.Instance != null && UserGlobalInfo.Instance.MasterModeEnabled;
    public static int EnemyLevelBonus => IsMasterMode ? MasterModeEnemyLevelBonus : 0;

    internal static int EnemyIncomeBonus { get; private set; }
    internal static int PlayerHeroIncomeBonus { get; private set; }
    private static float enemyHealthMultiplier = 1f;
    private static float enemyAttackMultiplier = 1f;
    private static bool campaignDamageBonus;
    private static bool trainedTroopsGainFalseLife;
    private static float allMoveBonus;
    private static bool mixedSize;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void EndMatch()
    {
        ResetCombatRules();
        BattleHeadquarters.Reset();
        activeRules.Clear();
        activeIds.Clear();
        campaignNeutralRules.Clear();
        enemyHealthMultiplier = enemyAttackMultiplier = 1f;
        campaignDamageBonus = false;
        PlayerHeroIncomeBonus = 0;
        trainedTroopsGainFalseLife = false;
        EnemyIncomeBonus = 0;
        allMoveBonus = 0f;
        mixedSize = false;
        Revision++;
    }

    internal static void BeginMatch(StageConfig config, GlobalRulePool pool)
    {
        EndMatch();
        campaignDamageBonus = StageProgression.HasCampaignDamageBonus(config);
        if (config && config.GlobalRules != null)
        {
            foreach (var rule in config.GlobalRules)
            {
                if (rule && rule.Category != GlobalRuleCategory.Hero
                    && !Activate(rule) && !activeIds.Contains(rule.RuleId))
                    Debug.LogWarning($"[GlobalRuleManager] 全局规则“{rule.DisplayName}”缺少可用效果。", rule);
            }
        }

        if (!pool || pool.Rules == null) return;
        bool master = IsMasterMode;
        bool campaignNeutral = DrawsCampaignNeutralRule(config);
        if (master) DrawRule(pool.Rules, GlobalRuleCategory.Negative);
        if (!master && !campaignNeutral) return;

        int neutralCount = (campaignNeutral ? 1 : 0) + (master ? 1 : 0);
        for (int i = 0; i < neutralCount; i++)
        {
            var neutral = DrawRule(pool.Rules, GlobalRuleCategory.Neutral, campaignNeutral);
            if (!neutral) break;
            if (campaignNeutral) campaignNeutralRules.Add(neutral);
        }
    }

    private static GlobalRuleDefinition DrawRule(List<GlobalRuleDefinition> rules, GlobalRuleCategory category, bool allowCampaignRules = false)
    {
        var candidates = new List<GlobalRuleDefinition>();
        var ids = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            if (!rule || rule.Category != category || !HasImplementedEffect(rule)
                || (!allowCampaignRules && rule.RuleId == TrainingShuffleRule) ||
                activeIds.Contains(rule.RuleId) || !ids.Add(rule.RuleId))
                continue;

            candidates.Add(rule);
        }
        if (candidates.Count == 0) return null;
        var selected = candidates[Random.Range(0, candidates.Count)];
        return Activate(selected) ? selected : null;
    }

    private static bool HasImplementedEffect(GlobalRuleDefinition rule)
    {
        switch (rule.RuleId)
        {
            case EnemyHpRule:
            case AllRunRule:
            case EnemyAttackRule:
            case EnemyIncomeRule:
            case MixedSizeRule:
            case ArenaBell:
            case DuelEtiquette:
            case IronVanguard:
            case BlackMarket:
            case SupplyDiscount:
            case VictoryMedal:
            case FullFirepowerRule:
            case TrainingShuffleRule:
            case SpaceMouseRule:
            case W73AngelFormulaRule:
            case GuluRule:
            case NianGaoRule:
                return true;
            default:
                return false;
        }
    }

    internal static bool CanActivateHeroRule(GlobalRuleDefinition rule) =>
        rule && rule.Category == GlobalRuleCategory.Hero && HasImplementedEffect(rule)
        && !activeIds.Contains(rule.RuleId);

    internal static bool TryActivateHeroRule(GlobalRuleDefinition rule) =>
        CanActivateHeroRule(rule) && Activate(rule);

    private static bool Activate(GlobalRuleDefinition rule)
    {
        if (!HasImplementedEffect(rule) || !activeIds.Add(rule.RuleId)) return false;

        switch (rule.RuleId)
        {
            case EnemyHpRule: enemyHealthMultiplier = 1.3f; break;
            case AllRunRule: allMoveBonus = .5f; break;
            case EnemyAttackRule: enemyAttackMultiplier = 1.1f; break;
            case EnemyIncomeRule: EnemyIncomeBonus = 60; break;
            case SupplyDiscount: weaponClockOrigin = Time.time; supplyActive = true; break;
            case MixedSizeRule: mixedSize = true; break;
            case SpaceMouseRule: PlayerHeroIncomeBonus = 100; break;
            case W73AngelFormulaRule: trainedTroopsGainFalseLife = true; break;
        }

        activeRules.Add(rule);
        Revision++;
        return true;
    }

    internal static float HealthMultiplier(int side) =>
        IsEnemy(side) ? enemyHealthMultiplier : 1f;

    internal static float AttackMultiplier(int side, GameObjectType type) =>
        IsEnemy(side) && IsCharacter(type) ? enemyAttackMultiplier : 1f;

    // 普通和大师使用同一关卡系数。对角色、建筑、固定伤害的 Boss 技能只结算一次。
    internal static int CampaignDamage(int damage, int sourceSide, int targetSide)
    {
        if (!campaignDamageBonus || damage <= 0 || !IsEnemy(sourceSide) ||
            targetSide <= 0 || TeamRules.IsSameAlliance(sourceSide, targetSide)) return damage;
        return (int)System.Math.Min(int.MaxValue, (damage * 6L + 2) / 5);
    }

    internal static float MoveBonus(int side, GameObjectType type) =>
        side > 0 && IsCharacter(type) ? allMoveBonus : 0f;

    internal static void ApplyTrainedTroopRules(GameObjectProperty troop)
    {
        bool grantFalseLife = trainedTroopsGainFalseLife && troop.side == 1;
        bool grantGulu = troop.side == 1 && activeIds.Contains(GuluRule);
        if ((!mixedSize && !grantFalseLife && !grantGulu) || !troop.TryGetComponent(out CharacterHealth health)) return;
        if (mixedSize) health.ApplyTrainedSizeBuff(Random.Range(-2, 3));
        if (grantFalseLife) health.ApplyTrainedFalseLifeLayers(W73BirthLayers);
        if (grantGulu)
        {
            health.ApplyTrainedSizeBuff(1);
            health.ApplyTrainedRage();
        }
    }

    private static bool IsEnemy(int side) => side > 0 && TeamRules.IsEnemySide(side);
    private static bool IsCharacter(GameObjectType type) => (type & GameObjectType.Character) != 0;
}
