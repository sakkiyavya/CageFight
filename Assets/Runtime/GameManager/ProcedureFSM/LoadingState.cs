using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LoadingState : SceneStateBase
{
    private const float BattleUiTimeout = 15f;
    [SerializeField] private PlayerLoadoutManager playerLoadout;
    [SerializeField, Tooltip("图鉴目录：进关前注册，供“遇见即解锁”标记解析条目。")]
    private BookCatalog bookCatalog;

    #region 生命周期与回调
    /// <summary>
    /// 加载当前关卡所需资源，等待资源系统完成后实例化关卡对象，并切换到游戏状态。
    /// 任一前置条件或加载步骤失败时会记录错误并终止进入流程。
    /// </summary>
    /// <returns>等待资源加载和关卡实例化完成的协程。</returns>
    protected override IEnumerator OnEnter()
    {
        GlobalRuleManager.EndMatch();
        if (CurrentStageConfig == null)
        {
            Debug.LogError("[LoadingState] StageConfig is missing.");
            RecoverFromLoadFailure();
            yield break;
        }

        if (ResourceManager.Instance == null)
        {
            Debug.LogError("[LoadingState] ResourceManager is not initialized.");
            RecoverFromLoadFailure();
            yield break;
        }

        Debug.Log($"[LoadingState] Loading resources for stage: {CurrentStageConfig.stageId}");
        // 与关卡资源并行加载。操作界面就绪之前不能创建战场、开始计时或刷兵。
        FairyGuiPackageLoader.EnsureReady("Battle");
        FairyGuiPackageLoader.EnsureMenuPages();
        BookProgress.RegisterCatalog(bookCatalog);
        bool hasGuide = GuideDialoguePlayer.HasBattleGuide(CurrentStageConfig) ||
            GlobalRuleManager.DrawsCampaignNeutralRule(CurrentStageConfig);
        if (hasGuide) FairyGuiPackageLoader.EnsureReady("StageSelect");
        if (!ResourceManager.Instance.LoadStageResources(CurrentStageConfig, SceneFSM.Instance?.BattleMusicKey))
        {
            Debug.LogError("[LoadingState] Failed to start resource loading.");
            RecoverFromLoadFailure();
            yield break;
        }

        // LoadStageResources has already reset the stage cache and started its
        // coroutine. Loading the selected equipment here overlaps the two queues.
        if (playerLoadout)
        {
            while (!playerLoadout.IsReady) yield return null;
            yield return playerLoadout.PreloadGameplayResources();
        }

        while (ResourceManager.Instance.CurrentState == ResourceState.Loading)
            yield return null;

        if (ResourceManager.Instance.CurrentState != ResourceState.LoadComplete)
        {
            Debug.LogError($"[LoadingState] Resource loading did not complete. Current state: {ResourceManager.Instance.CurrentState}");
            RecoverFromLoadFailure();
            yield break;
        }

        var environment = Object.FindObjectOfType<ChapterBattleEnvironment>(true);
        if (environment) yield return environment.ApplyForStage(CurrentStageConfig.chapterId);
        if (CurrentStageConfig.chapterId == StageProgression.CityChapter &&
            (!environment || environment.AppliedChapter != StageProgression.CityChapter))
        {
            RecoverFromLoadFailure();
            yield break;
        }

        if (CurrentStageConfig.stageType == UserGlobalInfo.StageType.Boss)
        {
            var resources = ResourceManager.Instance;
            string key = CurrentStageConfig.bossPrefabKey;
            yield return resources.PreloadGameObjectWithDependencies(key);
            var boss = !string.IsNullOrWhiteSpace(key) && resources ? resources.GetGameObject(key) : null;
            if (!StageGoalTracker.IsValidBossPrefab(boss))
            {
                Debug.LogError($"[LoadingState] 关卡 {CurrentStageConfig.stageId} 的 Boss 预制体加载失败或缺少角色组件：{key}。");
                RecoverFromLoadFailure(GameState.Menu);
                yield break;
            }
        }

        var manager = ResourceManager.Instance;
        var race = manager.BattleRace;
        if (playerLoadout && (!race || !CheckBuildings(race)))
        {
            Debug.LogError($"[LoadingState] 种族建筑未就绪，已取消进关。存档={UserGlobalInfo.Instance?.SelectedRaceId} 本局={race?.Id}");
            RecoverFromLoadFailure(GameState.Menu);
            yield break;
        }
        string friendlyMainBasePrefabKey = StageObjectInstantiator.ResolveRaceMainBaseKey(
            playerLoadout ? playerLoadout.SelectedRaceMainBasePrefabKey : string.Empty);
        yield return PreloadAvailableHeroes(CurrentStageConfig, friendlyMainBasePrefabKey);
        if (race)
        {
            TroopPreloader.PreloadRaceTroops(race.Id, playerOwnedOnly: true);
            var barracks = BuildingButton.TryResolveBuilding(race.Id, BuildingType.Barracks).GetComponent<BuildingTraining>();
            yield return manager.LoadStartingTroops(barracks);
            var starter = barracks.GetOwnedTroop(1, 0);
            if (starter && !manager.GetGameObject(starter.PrefabKey))
            {
                // A transient failure must not consume the first production cycle.
                yield return manager.PreloadGameObjectWithDependencies(starter.PrefabKey);
                if (!manager.GetGameObject(starter.PrefabKey))
                {
                    Debug.LogError($"[LoadingState] 初始兵种加载失败：{race.Id} / {starter.PrefabKey}");
                    RecoverFromLoadFailure();
                    yield break;
                }
            }
            Debug.Log($"[LoadingState] 玩家种族={race.Id} 大本营={friendlyMainBasePrefabKey} 兵营={barracks.name} 哨塔={StageObjectInstantiator.ResolvePlayerBuildingKey(BuildingType.Sentry)}");
        }
        if (CurrentStageConfig.enemyTeams != null)
        {
            for (int i = 0; i < CurrentStageConfig.enemyTeams.Count; i++)
            {
                EnemyTeamConfig team = CurrentStageConfig.enemyTeams[i];
                if (team != null && !string.IsNullOrEmpty(team.raceId))
                {
                    TroopPreloader.PreloadTeamTroops(team);
                    var hero = team.headquartersHero;
                    if (MainBaseHeroSummoning.IsConfiguredCombatHero(hero))
                    {
                        TroopPreloader.Preload(hero);
                        yield return ResourceManager.Instance.PreloadGameObjectWithDependencies(hero.PrefabKey);
                    }
                    if (team.engineer?.character)
                        yield return EnemyEngineerAI.Preload(team.engineer, ResourceManager.Instance);
                }
            }
        }

        GlobalRulePool rulePool = null;
        if (GlobalRuleManager.RequiresRulePool(CurrentStageConfig))
        {
            bool completed = false;
            ResourceManager.Instance.LoadExtraResourceAsync<GlobalRulePool>(GlobalRuleManager.PoolAddress, pool =>
            {
                rulePool = pool;
                completed = true;
            });
            while (!completed) yield return null;
            if (!rulePool)
            {
                Debug.LogError("[LoadingState] 困难模式全局规则池加载失败。");
                RecoverFromLoadFailure();
                yield break;
            }
        }
        float uiDeadline = Time.unscaledTime + BattleUiTimeout;
        while (!FairyGuiPackageLoader.EnsureReady("Battle") || !FairyGuiPackageLoader.EnsureMenuPages())
        {
            if (Time.unscaledTime >= uiDeadline)
            {
                Debug.LogWarning("[LoadingState] 战斗界面加载超时。");
                RecoverFromLoadFailure();
                yield break;
            }
            yield return null;
        }
        // Troop preload callbacks may still be fetching projectiles, animations and sounds
        // from split bundles. Let them finish before the match starts, outside the UI timeout.
        while (ResourceManager.Instance.HasPendingStageAssets) yield return null;
        GlobalRuleManager.BeginMatch(CurrentStageConfig, rulePool);
        if (hasGuide)
        {
            float deadline = Time.unscaledTime + 5f;
            while (!FairyGuiPackageLoader.EnsureReady("StageSelect") && Time.unscaledTime < deadline)
                yield return null;
        }

        Debug.Log($"[LoadingState] Resources loaded. Instantiating stage: {CurrentStageConfig.stageId}");
        if (!StageObjectInstantiator.InstantiateStage(CurrentStageConfig, friendlyMainBasePrefabKey))
        {
            Debug.LogError("[LoadingState] Failed to instantiate stage objects.");
            RecoverFromLoadFailure();
            yield break;
        }

        SceneFSM.Instance.LoadState(GameState.Gameplay);
    }

    private static bool CheckBuildings(RaceDefinition race)
    {
        foreach (var type in new[] { BuildingType.MainBase, BuildingType.Sentry, BuildingType.Barracks, BuildingType.DarkBarracks })
        {
            var prefab = BuildingButton.TryResolveBuilding(race.Id, type);
            if (!prefab || !prefab.GetComponent<BuildingBase>()) return false;
            if ((type == BuildingType.Barracks || type == BuildingType.DarkBarracks) &&
                !prefab.GetComponent<BuildingTraining>()) return false;
        }
        return true;
    }

    private IEnumerator PreloadAvailableHeroes(StageConfig stage, string friendlyMainBaseKey)
    {
        var resources = ResourceManager.Instance;
        if (stage.disableHeroSummoning || !stage.hasFriendlyMainBaseGridPosition) yield break;
        string key = StageObjectInstantiator.ResolveRaceMainBaseKey(friendlyMainBaseKey);
        if (string.IsNullOrEmpty(key)) yield break;
        var mainBase = resources.GetGameObject(key);
        if (!mainBase || !mainBase.TryGetComponent(out MainBaseHeroSummoning summoning)) yield break;
        var keys = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        var avatarKeys = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var hero in summoning.HeroesForStage(stage, UserGlobalInfo.Instance))
        {
            if (!hero || !hero.HeroOnly) continue;
            string avatarKey = BookProgress.FindHeroEntry(hero.Id)?.avatarSpriteKey;
            if (!string.IsNullOrEmpty(avatarKey) && avatarKeys.Add(avatarKey))
                yield return resources.LoadRegisteredSprite(avatarKey);

            if (hero.HeroRule || string.IsNullOrWhiteSpace(hero.PrefabKey) ||
                !keys.Add(hero.PrefabKey)) continue;
            TroopPreloader.Preload(hero);
            yield return resources.PreloadGameObjectWithDependencies(hero.PrefabKey);
        }
    }

    private void RecoverFromLoadFailure(GameState destination = GameState.StageSelect)
    {
        GameObjectPool.Instance?.ReleaseAllActive();
        GlobalRuleManager.EndMatch();
        Debug.LogWarning(destination == GameState.Menu
            ? "[LoadingState] 加载失败，返回主菜单，请重试。"
            : "[LoadingState] 加载失败，返回选关界面，请重试。");
        if (SceneFSM.Instance) SceneFSM.Instance.LoadState(destination);
    }

    #endregion
}
