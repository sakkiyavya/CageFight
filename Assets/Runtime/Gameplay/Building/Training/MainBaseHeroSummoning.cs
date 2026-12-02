using System;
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

    private static bool usedThisBattle;
    private static float previousTimeScale;
    private GameObjectProperty property;
    private BuildingBase building;

    internal static MainBaseHeroSummoning ActiveSelection { get; private set; }
    internal static bool IsSelectionPending => ActiveSelection;
    internal TroopDefinition[] Heroes => heroes;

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
    }

    internal static MainBaseHeroSummoning TryBeginSelection()
    {
        if (ActiveSelection || usedThisBattle || Time.timeScale <= 0f || DialogueManager.IsInputBlocked
            || (GameOverManager.Instance && GameOverManager.Instance.IsGameOver))
            return null;

        var mainBase = StageObjectInstantiator.LastFriendlyMainBase;
        if (!mainBase || !mainBase.TryGetComponent(out MainBaseHeroSummoning source) || !source.IsEligible ||
            source.heroes == null || !Array.Exists(source.heroes, IsConfiguredHero))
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
            !IsConfiguredHero(hero) || Array.IndexOf(heroes, hero) < 0) return false;

        if (hero.HeroRule)
        {
            if (!GlobalRuleManager.TryActivateHeroRule(hero.HeroRule)) return false;
            BookProgress.MarkRuleHeroOwned(hero.Id);
        }
        else if (!TrySpawnHero(hero, out failure)) return false;

        usedThisBattle = true;
        CancelSelection();
        failure = null;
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
        summoned.isFacingLeft = false;
        summoned.ApplyFacingToScale();
        summoned.barracksLevel = property.barracksLevel;
        summoned.darkBarracksLevel = property.darkBarracksLevel;
        summoned.sentryTowerLevel = property.sentryTowerLevel;
        summoned.defenseMagicLevel = property.defenseMagicLevel;
        summoned.attackMagicLevel = property.attackMagicLevel;
        summoned.troopTag = hero.Tag;
        summoned.threatScore = hero.ThreatScore;
        summoned.ApplyLevelScale(property.barracksLevel);
        BookProgress.MarkOwned(hero.PrefabKey);
        return true;
    }

    private bool TryFindSpawn(Vector2Int footprint, out Vector3 position)
    {
        float offset = .5f * (property.occupySpace.x + Mathf.Max(1, footprint.x)) + .1f;
        position = transform.position + Vector3.right * offset;
        var map = MapCells.Instance;
        if (!map) return true;

        var origin = Vector2Int.FloorToInt(position);
        int bestDistance = int.MaxValue;
        for (int x = 0; x < map.width; x++)
        {
            for (int y = 0; y < map.height; y++)
            {
                int distance = Mathf.Abs(origin.x - x) + Mathf.Abs(origin.y - y);
                if (distance >= bestDistance || !IsFree(map, new Vector2Int(x, y), footprint)) continue;
                bestDistance = distance;
                position = new Vector3(x + .5f, y + .5f, transform.position.z);
            }
        }
        return bestDistance != int.MaxValue;
    }

    private static bool IsFree(MapCells map, Vector2Int cell, Vector2Int footprint)
    {
        if (!map.CanFitUnitAt(cell, footprint)) return false;

        var occupied = CharacterBase.OccupiedCells(footprint, (Vector2)cell + Vector2.one * .5f);
        foreach (var occupiedCell in occupied.allPositionsWithin)
            if (map.IsPathBlocked(occupiedCell)) return false;

        return true;
    }
}
