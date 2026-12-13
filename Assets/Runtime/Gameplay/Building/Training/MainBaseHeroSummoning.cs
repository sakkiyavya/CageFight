using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>三级己方大本营提供的本局一次英雄选择。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(GameObjectProperty), typeof(BuildingBase))]
public sealed class MainBaseHeroSummoning : MonoBehaviour
{
    public const int RequiredLevel = 3;

    [SerializeField, Tooltip("此英雄名单所属的 RaceDefinition ID")]
    private string raceId;
    [SerializeField] private TroopDefinition[] heroes = Array.Empty<TroopDefinition>();

    [SerializeField, Tooltip("仅在存档已拥有时可召唤的英雄")]
    private TroopDefinition[] ownedHeroes = Array.Empty<TroopDefinition>();

    private static bool usedThisBattle;
    private static float previousTimeScale;
    private GameObjectProperty property;
    private BuildingBase building;
    private readonly List<TroopDefinition> availableHeroes = new List<TroopDefinition>();

    internal static event Action<TroopDefinition> EnemyHeroSummoned;

    internal static MainBaseHeroSummoning ActiveSelection { get; private set; }
    internal static bool IsSelectionPending => ActiveSelection;
    internal IReadOnlyList<TroopDefinition> AvailableHeroes => availableHeroes;

    private bool IsEligible =>
        isActiveAndEnabled && property && property.side == 1 && !property.isDead && !property.isUntargetable
        && building && !building.IsPlacementPreview && building.Level >= RequiredLevel
        && StageObjectInstantiator.LastFriendlyMainBase == gameObject
        && UserGlobalInfo.Instance && !string.IsNullOrWhiteSpace(raceId)
        && string.Equals(UserGlobalInfo.Instance.SelectedRaceId, raceId, StringComparison.OrdinalIgnoreCase);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetForStage()
    {
        CancelSelection();
        usedThisBattle = false;
    }

    private void Awake()
    {
        property = GetComponent<GameObjectProperty>();
        building = GetComponent<BuildingBase>();
    }

    private void OnDisable()
    {
        if (ActiveSelection == this) CancelSelection();
        availableHeroes.Clear();
    }

    internal IEnumerable<TroopDefinition> HeroesForStage(StageConfig stage, UserGlobalInfo info)
    {
        if (!stage || stage.disableHeroSummoning) yield break;
        if (heroes != null)
            foreach (var hero in heroes)
                if (hero && (stage.heroTrialEnabled || (info && info.HasCatRaceHero(hero.Id)))) yield return hero;
        if (info && ownedHeroes != null)
            foreach (var hero in ownedHeroes)
                if (hero && info.IsTroopOwned(hero.Id)) yield return hero;
        foreach (var hero in ShopGiftPackCatalog.RecruitedHeroes(info, raceId))
            yield return hero;
    }

    internal void ConfigureForStage(StageConfig stage)
    {
        availableHeroes.Clear();
        foreach (var hero in HeroesForStage(stage, UserGlobalInfo.Instance))
            if (!availableHeroes.Contains(hero)) availableHeroes.Add(hero);
    }

    internal static bool IsTrialHero(TroopDefinition hero) =>
        !UserGlobalInfo.Instance || !UserGlobalInfo.Instance.IsTroopOwned(hero.Id);

    internal static MainBaseHeroSummoning TryBeginSelection()
    {
        if (ActiveSelection || usedThisBattle || Time.timeScale <= 0f || DialogueManager.IsInputBlocked
            || SceneFSM.Instance?.CurrentStageConfig?.disableHeroSummoning == true
            || (GameOverManager.Instance && GameOverManager.Instance.IsGameOver))
            return null;

        var mainBase = StageObjectInstantiator.LastFriendlyMainBase;
        if (!mainBase || !mainBase.TryGetComponent(out MainBaseHeroSummoning source) || !source.IsEligible ||
            !source.availableHeroes.Exists(IsConfiguredHero))
            return null;

        previousTimeScale = Time.timeScale;
        ActiveSelection = source;
        Time.timeScale = 0f;
        return source;
    }

    internal static void CancelSelection()
    {
        if (ActiveSelection && Time.timeScale == 0f) Time.timeScale = previousTimeScale;
        ActiveSelection = null;
    }

    internal static bool IsConfiguredHero(TroopDefinition hero) =>
        hero && hero.HeroOnly && !hero.StageEnemyOnly
        && (hero.HeroRule ? GlobalRuleManager.CanActivateHeroRule(hero.HeroRule) : !string.IsNullOrWhiteSpace(hero.PrefabKey));

    internal bool TrySummon(TroopDefinition hero, out string failure)
    {
        failure = "当前无法选择这位英雄";
        if (ActiveSelection != this || !IsEligible || usedThisBattle ||
            !IsConfiguredHero(hero) || !availableHeroes.Contains(hero)) return false;

        if (hero.HeroRule)
        {
            if (!GlobalRuleManager.TryActivateHeroRule(hero.HeroRule)) return false;
        }
        else if (!TrySpawnHero(hero, out failure)) return false;

        usedThisBattle = true;
        CancelSelection();
        var audio = AudioManager.Instance;
        if (audio)
        {
            var cue = Resources.Load<AudioClip>("Audio/HeroArrivals/" + hero.Id);
            var listener = audio.MainCamera;
            if (cue) audio.PlayEffectClip(cue, 0, listener ? listener.transform : transform, .88f);
        }
        failure = null;
        return true;
    }

    internal static bool IsConfiguredCombatHero(TroopDefinition hero) =>
        hero && hero.HeroOnly && !hero.StageEnemyOnly && !hero.HeroRule && !string.IsNullOrWhiteSpace(hero.PrefabKey);

    internal bool TrySummonEnemyHero(TroopDefinition hero, int teamId)
    {
        if (!isActiveAndEnabled || !property || !TeamRules.IsEnemySide(teamId) || property.side != teamId ||
            property.isDead || property.isUntargetable || !building || building.IsPlacementPreview ||
            building.Level < RequiredLevel || StageGoalTracker.LastEnemyMainBase != gameObject ||
            !IsConfiguredCombatHero(hero))
            return false;

        if (!TrySpawnHero(hero, out _)) return false;

        // Notify only after the unit is placed; a failed placement can be retried silently.
        try
        {
            var audio = AudioManager.Instance;
            if (audio)
            {
                var cue = Resources.Load<AudioClip>("Audio/HeroArrivals/" + hero.Id);
                if (!cue) cue = Resources.Load<AudioClip>("Audio/HeroArrivals/generic_enemy_arrival");
                // A null world origin uses the normal SFX mixer with no distance or camera panning.
                if (cue) audio.PlayEffectClip(cue, 0, null, .88f);
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e, this);
        }

        try
        {
            EnemyHeroSummoned?.Invoke(hero);
        }
        catch (Exception e)
        {
            Debug.LogException(e, this);
        }
        return true;
    }

    private bool TrySpawnHero(TroopDefinition hero, out string failure)
    {
        var resources = ResourceManager.Instance;
        var pool = GameObjectPool.Instance;
        var prefab = resources ? resources.GetGameObject(hero.PrefabKey) : null;
        failure = "英雄资源不可用，请选择另一位英雄";
        if (!prefab || !pool || !prefab.TryGetComponent(out GameObjectProperty template) ||
            !prefab.GetComponent<CharacterHealth>()) return false;

        if (!TryFindSpawn(template.occupySpace, out Vector3 position))
        {
            failure = "战场上没有容纳这位英雄的空格，请选择另一位英雄";
            return false;
        }

        var unit = pool.Get(prefab);
        if (!unit) return false;

        unit.transform.position = position;
        var summoned = unit.GetComponent<GameObjectProperty>();
        summoned.side = property.side;
        summoned.isFacingLeft = TeamRules.IsEnemySide(property.side);
        summoned.ApplyFacingToScale();
        summoned.barracksLevel = property.barracksLevel;
        summoned.darkBarracksLevel = property.darkBarracksLevel;
        summoned.sentryTowerLevel = property.sentryTowerLevel;
        summoned.defenseMagicLevel = property.defenseMagicLevel;
        summoned.attackMagicLevel = property.attackMagicLevel;
        summoned.BattleHero = true;
        summoned.troopTag = hero.Tag;
        summoned.threatScore = hero.ThreatScore;
        summoned.ApplyLevelScale(property.barracksLevel);
        if (unit.TryGetComponent(out CharacterBase character)) character.RefreshOccupancy();
        BookProgress.MarkEncountered(hero.PrefabKey);
        return true;
    }

    private bool TryFindSpawn(Vector2Int footprint, out Vector3 position)
    {
        float offset = .5f * (property.occupySpace.x + Mathf.Max(1, footprint.x)) + .1f;
        position = transform.position + Vector3.right * (TeamRules.IsEnemySide(property.side) ? -offset : offset);
        return StageObjectInstantiator.TryFindFreeTroopPosition(position, footprint, out position);
    }
}
