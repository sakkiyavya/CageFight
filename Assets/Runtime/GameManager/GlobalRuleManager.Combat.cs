using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class GlobalRuleManager
{
    internal const string ArenaBell = "arenaBell", DuelEtiquette = "duelEtiquette",
        IronVanguard = "ironVanguard", BlackMarket = "blackMarket",
        SupplyDiscount = "supplyDiscount", VictoryMedal = "victoryMedal";

    private static readonly HashSet<GameObject> nearby = new HashSet<GameObject>();
    private static string lastSpell;
    private static float lastCastAt, weaponClockOrigin;
    private static bool supplyActive;
    private static BattleRuleField field;
    private static GameObjectPool creditPool;
    private static readonly Dictionary<GameObject, BattleRuleSpellCredit> spellCredits =
        new Dictionary<GameObject, BattleRuleSpellCredit>();
    internal static bool IronVanguardActive => activeIds.Contains(IronVanguard);

    internal static float WeaponTime => supplyActive ? Time.time + .75f * (Time.time - weaponClockOrigin) : Time.time;
    internal static float WeaponDeltaTime => Time.deltaTime * (supplyActive ? 1.75f : 1f);
    internal static bool BlackMarketActive => activeIds.Contains(BlackMarket);

    private static void ResetCombatRules()
    {
        lastSpell = null;
        supplyActive = false;
        nearby.Clear();
        if (creditPool) creditPool.Releasing -= ClearSpellCredit;
        creditPool = null;
        spellCredits.Clear();
        if (field) { field.gameObject.SetActive(false); UnityEngine.Object.Destroy(field.gameObject); }
        field = null;
    }

    internal static void StartBattlefield()
    {
        if (field || !MapCells.Instance) return;
        if (IronVanguardActive && GameObjectPool.Instance)
            GameObjectPool.Instance.PrepareIdle(PrepareVanguardActor);
        bool bell = activeIds.Contains(ArenaBell);
        bool duel = activeIds.Contains(DuelEtiquette);
        if (!bell && !duel && !activeIds.Contains(VictoryMedal)) return;
        var host = new GameObject("战场规则");
        host.transform.SetParent(MapCells.Instance.transform, false);
        field = host.AddComponent<BattleRuleField>();
        field.Initialize(MapCells.Instance, bell, duel, IconFor(DuelEtiquette), IconFor(VictoryMedal));
    }

    private static Sprite IconFor(string id)
    {
        foreach (var rule in activeRules)
            if (rule.RuleId == id) return rule.Icon;
        return null;
    }

    internal static float RingSpeed(GameObjectProperty unit) =>
        field && unit.BattleTroop && field.InActiveBand(unit.transform.position) ? .20f : 0f;

    internal static float DuelDamage(GameObjectProperty unit) =>
        activeIds.Contains(DuelEtiquette) && IsIsolated(unit) ? 1.15f : 1f;

    internal static bool IsIsolated(GameObjectProperty unit)
    {
        var grid = MapCells.Instance;
        if (!unit || !unit.DuelTroop || !grid) return false;
        Vector2 center = unit.transform.position;
        Vector2 reach = Vector2.one * 2f;
        nearby.Clear();
        grid.CollectOccupiersInBounds(Vector2Int.FloorToInt(center - reach), Vector2Int.FloorToInt(center + reach), nearby);
        foreach (var obj in nearby)
        {
            if (obj == unit.gameObject || !obj.TryGetComponent(out GameObjectProperty ally) ||
                !ally.DuelTroop || !TeamRules.IsSameAlliance(ally.side, unit.side)) continue;
            if (((Vector2)ally.transform.position - center).sqrMagnitude <= 4f) return false;
        }
        return true;
    }

    internal static int BattleSpellCost(SpellDefinition spell)
    {
        int cost = EngineerWeaponEquipment.PlayerSpellCost(spell.GoldCost);
        if (!BlackMarketActive || lastSpell != spell.Id || Time.time - lastCastAt >= 8f) return cost;
        return (int)Math.Min(int.MaxValue, (cost * 120L + 50L) / 100L);
    }

    internal static void RecordPlayerCast(SpellDefinition spell)
    {
        if (!BlackMarketActive) return;
        lastSpell = spell.Id;
        lastCastAt = Time.time;
    }

    private static void PrepareVanguardActor(GameObject unit)
    {
        if (unit.TryGetComponent(out CharacterHealth health)) health.PrepareTrainedResolute();
    }

    internal static void ApplyVanguard(GameObjectProperty troop)
    {
        if (activeIds.Contains(IronVanguard) && IsEnemy(troop.side) &&
            troop.TryGetComponent(out CharacterHealth health)) health.ApplyTrainedResolute();
    }

    internal static void TrackSpellForMedal(GameObject instance, EngineerController caster)
    {
        if (!activeIds.Contains(VictoryMedal) || !instance || !caster) return;
        var pool = GameObjectPool.Instance;
        if (!pool) return;
        if (creditPool != pool)
        {
            if (creditPool) creditPool.Releasing -= ClearSpellCredit;
            creditPool = pool;
            creditPool.Releasing += ClearSpellCredit;
        }
        spellCredits[instance] = new BattleRuleSpellCredit(caster);
    }

    private static void ClearSpellCredit(GameObject instance) => spellCredits.Remove(instance);

    internal static void OnHostileDefeated(Damage damage, GameObjectProperty victim)
    {
        if (!activeIds.Contains(VictoryMedal) || !victim || victim.side <= 0 || !damage.source) return;
        damage.source.TryGetComponent(out GameObjectProperty killer);
        if (damage.source.activeInHierarchy && spellCredits.TryGetValue(damage.source, out var credit) && !damage.source.GetComponent<CharacterHealth>())
            killer = credit.Caster;
        if (!killer || !killer.isActiveAndEnabled ||
            killer.MedalUsed || killer.isDead || killer.side <= 0 || TeamRules.IsSameAlliance(killer.side, victim.side)) return;
        if (killer.TryGetComponent(out EngineerController engineer))
        {
            if (!QualifiesForMedal(engineer.CurrentHp, engineer.MaxHp)) return;
            killer.MedalUsed = true;
            engineer.HealFromMedal(Mathf.Max(1, Mathf.RoundToInt(engineer.MaxHp * .2f)));
        }
        else
        {
            if (!killer.TryGetComponent(out CharacterHealth health) || health.IsReforming ||
                !QualifiesForMedal(killer.currentHp, killer.maxHp)) return;
            killer.MedalUsed = true;
            health.Heal(Mathf.Max(1, Mathf.RoundToInt(killer.maxHp * .2f)));
        }
        if (field) field.ShowMedal(killer);
    }

    private static bool QualifiesForMedal(int hp, int max) => hp > 0 && hp * 4L < max;
}
