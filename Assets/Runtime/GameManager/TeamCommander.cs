using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 敌方队伍指挥官（阶段 3）：与玩家同一套规则——只做“建造 + 生产”两类决策，
/// 不添加任何单位指令（单位只进不退，防守靠补塔 + 新兵就近迎敌）。
/// 经济：队伍独立账本（起始金币 + 增长曲线 − 维护费）；
/// 建造：先选关卡允许且养得起的兵种，再复用、升级或修建对应兵营；
/// 生产：按战场阵容和关卡偏好开训，已有生产线完成当前批次后再转产；
/// 反应：阵地半径内玩家威胁值超阈值进入回防态（优先补哨塔、前线兵营优先生产）。
/// 由 GameplayState 进入局内时按 StageConfig.enemyTeams 逐队 Configure。
/// </summary>
[DisallowMultipleComponent]
public sealed class TeamCommander : MonoBehaviour
{
    private const float TickInterval = 0.5f;

    private static readonly Dictionary<int, TeamCommander> Commanders = new Dictionary<int, TeamCommander>();
    internal static Dictionary<int, TeamCommander>.ValueCollection ActiveTeams => Commanders.Values;

    private EnemyTeamConfig _config;
    private StageConfig _stageConfig;
    private float _startTime;
    private EnemyEngineerAI _engineer;
    private bool _engineerSpawnAttempted;
    private bool _headquartersHeroSummoned;
    public EngineerController Engineer => _engineer ? _engineer.Controller : null;
    internal int EngineerWeaponLevel => Mathf.Max(1, _config?.engineer?.weaponLevel ?? 1) + GlobalRuleManager.EnemyLevelBonus;
    internal int EngineerSpellLevel => Mathf.Max(1, _stageConfig.enemyAttackMagicLevel + GlobalRuleManager.EnemyLevelBonus);

    private float _gold;
    private readonly Dictionary<object, int> _upkeepSources = new Dictionary<object, int>();
    private int _totalUpkeep;
    private int _defenseUpkeep;
    private readonly HashSet<object> _defenseSources = new HashSet<object>();
    private readonly Dictionary<BuildingTraining, TroopDefinition> _plannedTroops = new Dictionary<BuildingTraining, TroopDefinition>();
    private readonly float[] _armyRoles = new float[6];
    private readonly float[] _scoredRoles = new float[6];
    private float _friendlyDefense;

    private readonly List<BuildingBase> _buildings = new List<BuildingBase>();
    private readonly List<BuildingTraining> _barracks = new List<BuildingTraining>();
    private readonly Dictionary<string, (int limit, List<(GameObjectProperty unit, int spawnVersion)> units)> _deploymentLimits =
        new Dictionary<string, (int, List<(GameObjectProperty, int)>)>();
    private readonly List<BuildingBase> _pending = new List<BuildingBase>();
    private readonly HashSet<int> _builtOrSkippedSlots = new HashSet<int>();
    private readonly HashSet<int> _warnedInvalidSlots = new HashSet<int>();   // 已警告过的持续非法槽位（一次性日志）。
    private readonly List<int> _slotOrder = new List<int>();   // 本局槽位建造顺序（可选随机打乱）。
    private readonly List<Vector2Int> _buildCandidates = new List<Vector2Int>(6);
    private readonly List<int> _rowOffsets = new List<int>();
    private readonly List<int> _rowOrder = new List<int>();
    private float _nextBuildTime;                              // 下一次允许开工的时间（随机间隔）。
    private readonly Dictionary<int, float> _slotRetryAt = new Dictionary<int, float>();
    private readonly Dictionary<BuildingType, float> _buildTypeRetryAt = new Dictionary<BuildingType, float>();
    private TroopDefinition _goalTroop;
    private BuildingTraining _goalLine;
    private BuildingType _goalType;
    private bool _needsNewLine;
    private int _productionReserve;
    private bool _savingForHeadquarters;
    private float _nextTick;
    private float _surplusSince = -1f;   // 净收入盈余的持续起点（-1 = 无盈余）。
    private float _nextUpgradeTime;      // 下一次评估建筑升级的时间。
    private float _nextRotationTime;     // 下一次评估兵种转产的时间。
    private bool _defending;
    private bool _warnedRace;

    public int TeamId { get; private set; } = -1;
    public bool IsConfigured => _config != null;

    public int TotalUpkeep => _totalUpkeep;
    public int DefenseUpkeep => _defenseUpkeep;

    /// <summary>当前曲线毛产量（每秒金币）。</summary>
    public int CurrentCoinPerSec => ComputeCurveIncome(LevelTime);

    /// <summary>每秒净产量（毛产量 − 维护费，最小 0）。</summary>
    public int NetCoinPerSec => Mathf.Max(0, CurrentCoinPerSec - _totalUpkeep);

    private float LevelTime => Time.time - _startTime;

    /// <summary>按队伍号查询敌方指挥官（经济路由用）。</summary>
    public static TeamCommander GetForSide(int side)
    {
        return Commanders.TryGetValue(side, out TeamCommander commander) ? commander : null;
    }

    /// <summary>配置本指挥官（进入局内时由 GameplayState 调用）；config 为空则停用。</summary>
    public void Configure(EnemyTeamConfig config, StageConfig stageConfig)
    {
        UnregisterTeam();
        ClearRound();
        TeamId = -1;

        _config = config;
        _stageConfig = stageConfig;
        if (config == null || stageConfig == null)
        {
            enabled = false;
            return;
        }

        TeamId = Mathf.Max(2, config.teamId);
        if (config.troopUnlocks != null)
            foreach (var unlock in config.troopUnlocks)
                if (unlock != null && unlock.Troop && unlock.MaxDeployed > 0)
                    _deploymentLimits[unlock.Troop.Id] = (unlock.MaxDeployed, new List<(GameObjectProperty, int)>());
        enabled = true;
        _startTime = Time.time;
        _gold = Mathf.Max(0, config.startGold);
        // 各队 Tick 相位错峰：多支敌队不在同一帧齐爆，摊平决策与扫描的帧内峰值。
        _nextTick = Time.time + UnityEngine.Random.Range(0f, TickInterval);
        _warnedRace = false;

        // 建造随机性：可选打乱槽位顺序（每局不同），并给首次开工一个随机延迟。
        _slotOrder.Clear();
        if (config.buildSlots != null)
        {
            for (int i = 0; i < config.buildSlots.Count; i++)
                _slotOrder.Add(i);

            if (config.randomizeBuildOrder && _slotOrder.Count > 1)
            {
                for (int i = _slotOrder.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    int tmp = _slotOrder[i];
                    _slotOrder[i] = _slotOrder[j];
                    _slotOrder[j] = tmp;
                }
            }
        }
        _nextBuildTime = Time.time + UnityEngine.Random.Range(0.5f, 3f);
        _nextUpgradeTime = Time.time + UnityEngine.Random.Range(8f, 15f);
        _nextRotationTime = Time.time + UnityEngine.Random.Range(10f, 20f);

        Commanders[TeamId] = this;
    }

    internal static void CollectHostileEngineers(int side, List<GameObjectProperty> targets)
    {
        var player = EngineerController.HostilePlayerFor(side);
        if (player) targets.Add(player);
        foreach (var commander in Commanders.Values)
        {
            if (!TeamRules.IsSameAlliance(side, commander.TeamId) && commander.Engineer)
                targets.Add(commander.Engineer.GetComponent<GameObjectProperty>());
        }
    }

    private void UnregisterTeam()
    {
        if (TeamId >= 0 && Commanders.TryGetValue(TeamId, out TeamCommander existing) && existing == this)
            Commanders.Remove(TeamId);
    }

    private void OnDisable()
    {
        UnregisterTeam();
        ClearRound();
    }

    private void ClearRound()
    {
        if (_engineer && GameObjectPool.Instance) GameObjectPool.Instance.Release(_engineer.gameObject);
        _engineer = null;
        _engineerSpawnAttempted = false;
        _headquartersHeroSummoned = false;
        _savingForHeadquarters = false;
        foreach (var barracks in _barracks)
            if (barracks != null) barracks.ProductionCompleted -= OnProductionCompleted;
        _plannedTroops.Clear();
        _deploymentLimits.Clear();
        _defenseSources.Clear();
        _surplusSince = -1f;
        ClearProductionGoal();
        _slotRetryAt.Clear();
        _buildTypeRetryAt.Clear();
        _upkeepSources.Clear();
        _totalUpkeep = 0;
        _defenseUpkeep = 0;
        _buildings.Clear();
        _barracks.Clear();
        _pending.Clear();
        _builtOrSkippedSlots.Clear();
        _warnedInvalidSlots.Clear();
        _slotOrder.Clear();
        _defending = false;
    }

    private void Update()
    {
        if (!IsConfigured || Time.time < _nextTick)
            return;

        _nextTick = Time.time + TickInterval;
        Tick();
    }

    #region 经济账本
    /// <summary>登记维护费（训练/建筑维护）；供 TeamEconomy 路由调用。</summary>
    public bool RegisterUpkeep(object source, int amount, bool isDefense = false)
    {
        if (source == null)
            return false;
        if (amount <= 0)
            return UnregisterUpkeep(source);

        if (_upkeepSources.TryGetValue(source, out int old))
        {
            if (old == amount && _defenseSources.Contains(source) == isDefense)
                return false;

            _totalUpkeep += amount - old;
            if (_defenseSources.Remove(source)) _defenseUpkeep -= old;
            if (isDefense) { _defenseSources.Add(source); _defenseUpkeep += amount; }
            _upkeepSources[source] = amount;
            return true;
        }

        _upkeepSources.Add(source, amount);
        _totalUpkeep += amount;
        if (isDefense)
        {
            _defenseSources.Add(source);
            _defenseUpkeep += amount;
        }
        return true;
    }

    /// <summary>注销维护费。</summary>
    public bool UnregisterUpkeep(object source)
    {
        if (source == null || !_upkeepSources.TryGetValue(source, out int amount))
            return false;

        _upkeepSources.Remove(source);
        _totalUpkeep -= amount;
        if (_defenseSources.Remove(source)) _defenseUpkeep = Mathf.Max(0, _defenseUpkeep - amount);
        return true;
    }

    /// <summary>预算判定：新增 amount 维护费后净收入仍 ≥ reserve；防守类还受 defenseSpendRatio 上限。</summary>
    public bool CanOpenUpkeep(int amount, bool isDefense)
    {
        if (_config == null)
            return false;

        int newTotal = _totalUpkeep + amount;
        if (CurrentCoinPerSec - newTotal < Mathf.Max(0, _config.reserve))
            return false;

        if (isDefense)
        {
            int newNet = Mathf.Max(0, CurrentCoinPerSec - newTotal);
            if (_defenseUpkeep + amount > newNet * Mathf.Clamp01(_config.defenseSpendRatio))
                return false;
        }

        return true;
    }

    /// <summary>按本队增长曲线计算 t 时刻的每秒产量（基础值 + 各阶段已触发步数 × 每步增量）。</summary>
    private int ComputeCurveIncome(float t)
    {
        if (_config == null)
            return 0;

        float income = Mathf.Max(0f, _config.baseGoldPerSecond) + GlobalRuleManager.EnemyIncomeBonus;
        if (_config.incomeGrowth != null)
        {
            for (int i = 0; i < _config.incomeGrowth.Count; i++)
            {
                IncomeGrowthPhase phase = _config.incomeGrowth[i];
                if (phase == null || t <= phase.startTime)
                    continue;

                float windowEnd = phase.endTime > phase.startTime ? Mathf.Min(t, phase.endTime) : t;
                float span = Mathf.Max(0f, windowEnd - phase.startTime);
                float interval = Mathf.Max(0.1f, phase.stepInterval);
                int steps = Mathf.FloorToInt(span / interval);
                income += steps * Mathf.Max(0f, phase.stepAmount);
            }
        }

        return Mathf.Max(0, Mathf.RoundToInt(income));
    }
    #endregion

    #region 决策
    private void Tick()
    {
        // 1. 结算收入（0.5 秒一档），并维护“盈余持续”计时（用于扩张判定）。
        _gold += NetCoinPerSec * TickInterval;
        if (NetCoinPerSec > 0)
        {
            if (_surplusSince < 0f)
                _surplusSince = Time.time;
        }
        else
        {
            _surplusSince = -1f;
        }

        // 2. 清理失效对象，把完工建筑转入活跃列表。
        RefreshArmySnapshot();
        Sweep();
        var loadout = _config.engineer;
        if (loadout?.character && !_engineerSpawnAttempted && LevelTime >= loadout.spawnDelay)
        {
            _engineerSpawnAttempted = true;
            _engineer = EnemyEngineerAI.Spawn(this, _config, _stageConfig);
        }

        // 3. 一次扫描同时得到阵地威胁值与玩家主力定位（避免重复遍历网格）。
        EvaluatePlayerPresence(out float threat, out TroopTag dominantPlayerTag);
        float danger = Mathf.Max(0f, threat - _friendlyDefense);
        _defending = danger > 0f && danger >= _config.threatThreshold * (_defending ? 0.65f : 1f);
        _productionReserve = 0;
        _savingForHeadquarters = AdvanceHeadquartersHeroPlan();
        if (!_savingForHeadquarters)
            PlanProduction(dominantPlayerTag);

        // 攒升本金币时仍可调整现有兵线，但不提高每秒维护费。
        RotateTroops(dominantPlayerTag);
        if (!_savingForHeadquarters)
        {
            PlanSupportBuildings();
            TryUpgradeSentry();
        }
        if (_engineer) _engineer.Think(this, GoldBeyondPlan, _defending);
    }

    // 计划只保留到期的升本费用；已开工与等待召唤期间不暂停兵营。
    private bool AdvanceHeadquartersHeroPlan()
    {
        if (_headquartersHeroSummoned || !MainBaseHeroSummoning.IsConfiguredCombatHero(_config.headquartersHero))
            return false;

        var home = StageGoalTracker.LastEnemyMainBase;
        if (!home || !home.activeInHierarchy || !home.TryGetComponent(out GameObjectProperty property) ||
            property.side != TeamId || property.isDead || !home.TryGetComponent(out BuildingBase building) ||
            !home.TryGetComponent(out MainBaseHeroSummoning summoning))
            return false;

        if (building.Level >= MainBaseHeroSummoning.RequiredLevel)
        {
            if (LevelTime >= _config.headquartersHeroTime)
                _headquartersHeroSummoned = summoning.TrySummonEnemyHero(_config.headquartersHero, TeamId);
            return false;
        }

        float due = building.Level < 2 ? _config.headquartersLevel2Time :
            Mathf.Max(_config.headquartersLevel2Time, _config.headquartersLevel3Time);
        if (LevelTime < due || !home.TryGetComponent(out BuildUP upgrade) || !upgrade.CanUpgrade)
            return false;

        AdvanceProductionUpgrade(upgrade);
        return _productionReserve > 0;
    }

    /// <summary>盈余是否已持续达到配置时长（扩张新生产线用；第一条生产线不受此限制）。</summary>
    private bool HasSurplus()
    {
        if (_config == null || _config.surplusSeconds <= 0f)
            return true;

        return _surplusSince >= 0f && Time.time - _surplusSince >= _config.surplusSeconds;
    }

    /// <summary>
    /// 建筑区域规则：建筑只能修建在敌我大本营中点往右（敌方半场）。
    /// 建造分界为双方大本营横坐标的中点。
    /// </summary>
    private int MinBuildX
    {
        get
        {
            if (_stageConfig == null)
                return int.MinValue;

            int friendlyX = _stageConfig.friendlyMainBaseGridPosition.x;
            int enemyX = _stageConfig.EnemyMainBaseGridPosition.x;
            return (friendlyX + enemyX) / 2;
        }
    }

    // 一支队伍只推进一个生产目标；转产在旧兵出营后交接。
    private void PlanProduction(TroopTag opponent)
    {
        _productionReserve = 0;
        if (_goalTroop && ((!_needsNewLine && (!_goalLine || !_buildings.Contains(_goalLine.GetComponent<BuildingBase>()))) ||
            !CanFundTroop(_goalTroop, _goalLine)))
            ClearProductionGoal();

        if (!_goalTroop)
        {
            int best = int.MinValue;
            bool opening = !HasTrainingBarracks();
            foreach (var building in _buildings)
            {
                if (!building.TryGetComponent(out BuildingTraining line) || _plannedTroops.ContainsKey(line)) continue;
                ConsiderProduction(line, false, opening, opponent, ref best);
            }
            if (_slotOrder.Count > 0 && (opening || HasSurplus()) && !IsWaitingForFirstProduction())
            {
                ConsiderNewLine(BuildingType.Barracks, opening, opponent, ref best);
                ConsiderNewLine(BuildingType.DarkBarracks, opening, opponent, ref best);
            }
        }

        if (!_goalTroop) return;
        if (_needsNewLine)
        {
            if (_goalType == BuildingType.DarkBarracks && !UpgradeLevelRules.CanBuildDarkBarracksForSide(TeamId))
            {
                if (CanResearchDarkBarracks(out var tech)) AdvanceProductionUpgrade(tech);
                else ClearProductionGoal();
                return;
            }
            var prefab = BuildingButton.TryResolveBuilding(_config.raceId, _goalType, false);
            if (!prefab || IsSlotTypeAtCap(_goalType)) { ClearProductionGoal(); return; }
            _productionReserve = GetBuildCost(prefab);
            if (Time.time < _nextBuildTime || _gold < _productionReserve) return;
            if (!TryBuildType(_goalType))
            {
                _buildTypeRetryAt[_goalType] = Time.time + 5f;
                ClearProductionGoal();
            }
            return;
        }

        if (!_barracks.Contains(_goalLine)) return; // 正在施工。
        if (_goalLine.Level < _goalTroop.UnlockLevel)
        {
            AdvanceProductionUpgrade(_goalLine.GetComponent<BuildUP>());
            return;
        }
        if (_goalLine.IsTraining)
            _plannedTroops[_goalLine] = _goalTroop;
        else if (!HasTrainingBarracks() || HasSurplus())
            _goalLine.TryStartTraining(_goalTroop);
        else return;
        ClearProductionGoal();
    }

    private void ClearProductionGoal()
    {
        _goalTroop = null;
        _goalLine = null;
        _needsNewLine = false;
        _productionReserve = 0;
    }

    private bool CanFundTroop(TroopDefinition troop, BuildingTraining line)
    {
        int replaced = line && line.CurrentTroop ? line.CurrentTroop.Upkeep : 0;
        return CurrentCoinPerSec - _totalUpkeep + replaced - troop.Upkeep >= Mathf.Max(1, _config.reserve);
    }

    private bool CanResearchDarkBarracks(out BuildUP upgrade)
    {
        upgrade = null;
        if (LevelTime < 60f - Mathf.Clamp(_config.darkTechAdvanceSeconds, 0f, 60f)) return false;
        var home = StageGoalTracker.LastEnemyMainBase;
        return home && home.activeInHierarchy && home.TryGetComponent(out GameObjectProperty prop) &&
            prop.side == TeamId && !prop.isDead && home.TryGetComponent(out upgrade) &&
            upgrade.levels != null && upgrade.levels.Length >= 2;
    }

    private void ConsiderNewLine(BuildingType type, bool opening, TroopTag opponent, ref int best)
    {
        bool dark = type == BuildingType.DarkBarracks;
        if (IsSlotTypeAtCap(type) || HasIdleBarracks(dark) ||
            (_buildTypeRetryAt.TryGetValue(type, out float retry) && Time.time < retry)) return;
        foreach (var building in _pending)
            if (building.TryGetComponent(out BuildingTraining pending) && pending.IsDarkBarracks == dark) return;
        if (dark && !UpgradeLevelRules.CanBuildDarkBarracksForSide(TeamId) && !CanResearchDarkBarracks(out _)) return;
        var prefab = BuildingButton.TryResolveBuilding(_config.raceId, type, false);
        if (prefab && prefab.TryGetComponent(out BuildingTraining line) && line.IsDarkBarracks == dark)
            ConsiderProduction(line, true, opening, opponent, ref best);
    }

    private void ConsiderProduction(BuildingTraining line, bool newLine, bool opening, TroopTag opponent, ref int best)
    {
        var current = newLine ? null : line.CurrentTroop;
        int level = newLine ? 1 : line.Level;
        var upgrades = line.GetComponent<BuildUP>();
        int maxLevel = upgrades && upgrades.levels != null ? Mathf.Max(level, upgrades.levels.Length) : level;
        foreach (var troop in GetUnlockedTroops(line))
        {
            if (troop == current || troop.UnlockLevel > maxLevel || !CanFundTroop(troop, newLine ? null : line)) continue;
            // 已有线的同级换兵由轮换周期处理。只为确实优于现有产出的兵种升级忙碌生产线。
            int score = ScoreTroop(troop, opponent, null, newLine ? null : line);
            if (current && (troop.UnlockLevel <= level || score <= ScoreTroop(current, opponent, null, line) + 10)) continue;
            int steps = Mathf.Max(0, troop.UnlockLevel - level);
            if (newLine && line.IsDarkBarracks && !UpgradeLevelRules.CanBuildDarkBarracksForSide(TeamId)) steps++;
            // 开局先落可直接出兵的一线；成军后允许为优先兵种投资科技。
            score -= steps * (opening ? 320 : 18);
            if (newLine) score -= 24;
            if (score <= best) continue;
            best = score;
            _goalTroop = troop;
            _goalType = line.IsDarkBarracks ? BuildingType.DarkBarracks : BuildingType.Barracks;
            _goalLine = newLine ? null : line;
            _needsNewLine = newLine;
        }
    }

    private void AdvanceProductionUpgrade(BuildUP upgrade)
    {
        if (!upgrade || !upgrade.CanUpgrade) return;
        _productionReserve = Mathf.Max(0, upgrade.Cost);
        if (Time.time >= _nextUpgradeTime && _gold >= _productionReserve && upgrade.TryUpgradeByTeam())
        {
            _nextUpgradeTime = Time.time + UnityEngine.Random.Range(3f, 6f);
            _productionReserve = 0;
        }
    }

    private bool TryBuildType(BuildingType type)
    {
        foreach (int i in _slotOrder)
        {
            var slot = _config.buildSlots[i];
            if (slot == null || slot.buildingType != type || _builtOrSkippedSlots.Contains(i)) continue;
            if (_slotRetryAt.TryGetValue(i, out float retry) && Time.time < retry) continue;
            if (TryBuildSlot(i)) return true;
        }
        return TryBuildDynamic(type);
    }

    // 回防改变优先级，不开第二份账本。每次按实际余额重算，补塔、升塔、施法共用同一笔可花金币。
    private float GoldBeyondPlan => Mathf.Max(0f, _gold - _productionReserve);

    private bool LeavesProductionIncome(int addedUpkeep)
    {
        if (!_goalTroop) return true;
        int currentUpkeep = _goalLine && _goalLine.CurrentTroop ? _goalLine.CurrentTroop.Upkeep : 0;
        int reservedUpkeep = Mathf.Max(0, _goalTroop.Upkeep - currentUpkeep);
        return CurrentCoinPerSec - _totalUpkeep - addedUpkeep - reservedUpkeep >= Mathf.Max(1, _config.reserve);
    }

    private void PlanSupportBuildings()
    {
        if (_slotOrder.Count == 0 || Time.time < _nextBuildTime) return;
        bool hasProduction = HasTrainingBarracks();
        // 龟缩策略首批出兵后可以并行补塔，但不能挪用目标兵种的经费和维护费。
        bool defensiveExpansion = _config.strategy == EnemyStrategy.Defensive && hasProduction;
        if (!_defending && (IsWaitingForFirstProduction() || (_goalTroop && !defensiveExpansion))) return;
        if (!_defending && !hasProduction && _config.troopUnlocks != null &&
            _config.troopUnlocks.Exists(unlock => unlock?.Troop && !unlock.Troop.HeroOnly && unlock.UnlockTime > LevelTime))
            return;
        var tower = BuildingButton.TryResolveBuilding(_config.raceId, BuildingType.Sentry, false);
        if (tower && CanBuildSentry(tower))
        {
            int towerUpkeep = tower.TryGetComponent(out BuildingUpkeep upkeep) ? upkeep.GetUpkeepForLevel(0) : 0;
            if (!IsSlotTypeAtCap(BuildingType.Sentry) && LeavesProductionIncome(towerUpkeep) &&
                GoldBeyondPlan >= GetBuildCost(tower) &&
                (!_buildTypeRetryAt.TryGetValue(BuildingType.Sentry, out float next) || Time.time >= next))
            {
                if (TryBuildType(BuildingType.Sentry)) return;
                _buildTypeRetryAt[BuildingType.Sentry] = Time.time + 5f;
            }
        }
        if (_goalTroop) return;
        foreach (int i in _slotOrder)
        {
            var slot = _config.buildSlots[i];
            if (slot == null || slot.buildingType != BuildingType.MainBase || _builtOrSkippedSlots.Contains(i)) continue;
            if (_slotRetryAt.TryGetValue(i, out float retry) && Time.time < retry) continue;
            if (TryBuildSlot(i)) return;
        }
    }

    private void TryUpgradeSentry()
    {
        if (Time.time < _nextUpgradeTime || (_goalTroop && !_defending) || IsWaitingForFirstProduction()) return;
        foreach (var building in _buildings)
        {
            if (!building.IsCompleted || !building.TryGetComponent(out BuildingTowerAI tower) ||
                !tower.TryGetComponent(out BuildUP upgrade) || !upgrade.CanUpgrade || upgrade.Cost > GoldBeyondPlan) continue;
            var upkeep = building.GetComponent<BuildingUpkeep>();
            int next = upgrade.CurrentLevel + 1;
            int extra = upkeep ? upkeep.GetUpkeepForLevel(next) - upkeep.GetUpkeepForLevel(next - 1) : 0;
            if (extra > 0 && (!CanOpenUpkeep(extra, true) || !LeavesProductionIncome(extra))) continue;
            if (!upgrade.TryUpgradeByTeam()) continue;
            if (upkeep) upkeep.CommitUpgrade(next);
            _nextUpgradeTime = Time.time + UnityEngine.Random.Range(3f, 6f);
            return;
        }
    }

    /// <summary>
    /// 兵种轮换：轮换周期到点（或升级后）逐兵营重评当前出兵。
    /// 评分制：克制玩家主力 +100、每阶 +10、与其它兵营定位不重复 +5；
    /// 仅在刚完成生产且新兵种评分更高时转产。每轮只转一座，避免同帧大换血。
    /// </summary>
    private void RotateTroops(TroopTag dominantPlayerTag)
    {
        if (Time.time < _nextRotationTime)
            return;

        _nextRotationTime = Time.time + UnityEngine.Random.Range(
            _defending ? 8f : 15f, _defending ? 12f : 25f);

        for (int i = 0; i < _barracks.Count; i++)
        {
            BuildingTraining barracks = _barracks[i];
            if (barracks == null || !barracks.IsTraining || barracks == _goalLine)
                continue;

            TroopDefinition current = barracks.CurrentTroop;
            bool capped = RemainingDeploymentSlots(current) <= 0;
            if (capped) _plannedTroops.Remove(barracks);
            else if (_plannedTroops.ContainsKey(barracks)) continue;

            // 其它兵营正在训练的定位（阵容多样性参考）。
            var otherTags = new HashSet<TroopTag>();
            for (int j = 0; j < _barracks.Count; j++)
            {
                if (j == i)
                    continue;

                BuildingTraining other = _barracks[j];
                if (other != null && other.IsTraining && other.CurrentTroop != null)
                    otherTags.Add(other.CurrentTroop.Tag);
            }

            TroopDefinition best = PickBestTroop(barracks, dominantPlayerTag, otherTags);
            if (best == null || best == current)
                continue;

            // 满员中的生产线不会再触发完成事件；直接切到可部署的替代兵种。
            if (capped)
            {
                if (barracks.TryStartTraining(best)) return;
                continue;
            }

            // 同分不转产，避免无收益地重置训练。
            if (ScoreTroop(best, dominantPlayerTag, otherTags, barracks) <=
                ScoreTroop(current, dominantPlayerTag, otherTags, barracks) + 10)
                continue;

            // TryStartTraining 会先校验，再替换原训练；失败时保留原生产线。
            _plannedTroops[barracks] = best;
            return;
        }
    }

    private void OnProductionCompleted(BuildingTraining barracks)
    {
        if (!_plannedTroops.TryGetValue(barracks, out var troop)) return;
        _plannedTroops.Remove(barracks);
        if (_config == null || !IsLiveFacility(barracks) || troop == null || RemainingDeploymentSlots(troop) <= 0 ||
            (!troop.StageEnemyOnly && !IsTroopUnlocked(troop.Id))) return;
        int oldCost = barracks.CurrentTroop != null ? barracks.CurrentTroop.Upkeep : 0;
        if (_savingForHeadquarters && troop.Upkeep > oldCost) return;
        if (CurrentCoinPerSec - _totalUpkeep + oldCost - troop.Upkeep < Mathf.Max(0, _config.reserve)) return;
        barracks.TryStartTraining(troop);
    }

    private void RefreshArmySnapshot()
    {
        Array.Clear(_armyRoles, 0, _armyRoles.Length);
        _friendlyDefense = 0f;

        // 复用指挥官共享快照：本周期内全图只扫描一次，多队共享。
        TeamArmyScan.EnsureFresh(TickInterval);
        var entries = TeamArmyScan.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            GameObjectProperty prop = entries[i].prop;
            if (prop == null || prop.side != TeamId) continue;
            if ((prop.objectType & GameObjectType.Building) != 0 && !prop.isDead &&
                prop.TryGetComponent(out BuildingBase facility) && !facility.IsPlacementPreview && !_buildings.Contains(facility) &&
                (facility.GetComponent<BuildingTraining>() || facility.GetComponent<BuildingTowerAI>()))
            {
                _buildings.Add(facility);
                _pending.Add(facility);
            }
            if ((prop.objectType & GameObjectType.Building) == 0 && (int)prop.troopTag < _armyRoles.Length)
                _armyRoles[(int)prop.troopTag]++;
            float dx = Mathf.Abs(prop.transform.position.x - _config.homeGridPosition.x);
            float dy = Mathf.Abs(prop.transform.position.y - _config.homeGridPosition.y);
            if (dx <= _config.defendRadius && dy <= _config.defendRadius)
                _friendlyDefense += (prop.atk + prop.magicAtk) * Mathf.Max(.5f, prop.threatScore) / (dx + 1f)
                    * (((prop.objectType & GameObjectType.Building) != 0) ? 4f : 1f);
        }
    }

    private bool IsLiveFacility(Component facility)
    {
        return facility && facility.gameObject.activeInHierarchy && facility.TryGetComponent(out GameObjectProperty prop) &&
            prop.side == TeamId && !prop.isDead;
    }

    private void Sweep()
    {
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            BuildingBase building = _pending[i];
            if (!IsLiveFacility(building))
            {
                _pending.RemoveAt(i);
                continue;
            }
            if (!building.IsCompleted)
                continue;

            _pending.RemoveAt(i);
            BuildingTraining training = building.GetComponent<BuildingTraining>();
            if (training != null && !_barracks.Contains(training))
            {
                _barracks.Add(training);
                training.ProductionCompleted += OnProductionCompleted;
            }
        }

        for (int i = _buildings.Count - 1; i >= 0; i--)
        {
            if (!IsLiveFacility(_buildings[i]))
                _buildings.RemoveAt(i);
        }
        for (int i = _barracks.Count - 1; i >= 0; i--)
        {
            if (!IsLiveFacility(_barracks[i]))
            {
                if (_barracks[i] != null) _barracks[i].ProductionCompleted -= OnProductionCompleted;
                _plannedTroops.Remove(_barracks[i]);
                _barracks.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 该类型的槽位是否已达上限（普通兵营 / 黑暗兵营 / 哨塔各算各的，互不占名额）。
    /// 大本营等没有上限字段的类型恒为 false。
    /// </summary>
    private bool IsSlotTypeAtCap(BuildingType type)
    {
        if (_config == null)
            return false;

        switch (type)
        {
            case BuildingType.Barracks: return CountBarracks(false) >= _config.maxBarracks;
            case BuildingType.DarkBarracks: return CountBarracks(true) >= _config.maxDarkBarracks;
            case BuildingType.Sentry: return CountSentries() >= _config.maxSentries;
            default: return false;
        }
    }

    /// <summary>
    /// 已建造的兵营数量（含施工中与动态扩张）。
    /// dark = false 数**普通兵营**、true 数**黑暗兵营** —— 两者分开计数，各受各的上限约束
    /// （BuildingTraining.IsDarkBarracks 是预制体上的分类标记，与建筑编辑器里那一栏同源）。
    /// </summary>
    private int CountBarracks(bool dark)
    {
        int count = 0;
        for (int i = 0; i < _buildings.Count; i++)
        {
            BuildingBase building = _buildings[i];
            BuildingTraining training = building != null ? building.GetComponent<BuildingTraining>() : null;
            if (training != null && training.IsDarkBarracks == dark)
                count++;
        }
        return count;
    }

    /// <summary>已建造的哨塔总数（含施工中与动态扩张）。</summary>
    private int CountSentries()
    {
        int count = 0;
        for (int i = 0; i < _buildings.Count; i++)
        {
            BuildingBase building = _buildings[i];
            if (building != null && building.GetComponent<BuildingTowerAI>() != null)
                count++;
        }
        return count;
    }

    /// <summary>
    /// 动态扩张：槽位表用完后，在阵地锚点附近（向敌方半场方向、含上下偏移）寻找可用位置建造。
    /// 受建筑区域规则约束：候选格不得越过敌我大本营中点。
    /// 错落策略：先按“锚点由近及远、行顺序随机”收集若干合法候选格，
    /// 再从中随机挑一个开建——阵地错落有致，不再一排排整齐推进。
    /// </summary>
    private bool TryBuildDynamic(BuildingType type)
    {
        if (_config == null || MapCells.Instance == null || GameObjectPool.Instance == null)
            return false;

        GameObject prefab = BuildingButton.TryResolveBuilding(_config.raceId, type);
        if (prefab == null)
            return false;
        if (type == BuildingType.Sentry && !CanBuildSentry(prefab))
            return false;

        int buildCost = GetBuildCost(prefab);
        if (buildCost > 0 && _gold < buildCost)
            return false;

        GameObjectProperty prefabProp = prefab.GetComponent<GameObjectProperty>();
        Vector2Int anchor = _config.homeGridPosition;
        int minX = Mathf.Max(0, MinBuildX);
        int maxX = MapCells.Instance.width - 1;
        if (minX > maxX) return false;
        int firstX = Mathf.Clamp(anchor.x - 1, minX, maxX);

        // 候选收集：锚点由近及远；每步内的行扫描顺序随机（错落感来源之一）。
        var candidates = _buildCandidates;
        candidates.Clear();
        const int maxCandidates = 6;
        var rows = BuildRowOrder(anchor.y);
        for (int column = 0; column <= maxX - minX && candidates.Count < maxCandidates; column++)
        {
            // 先向前线找；前方放不下时也检查锚点后方，而不是重复卡在同一列。
            int x = column <= firstX - minX ? firstX - column : minX + column;
            foreach (int y in rows)
            {
                Vector2Int cell = new Vector2Int(x, y);
                if (IsCellPlaceable(prefabProp, cell))
                {
                    candidates.Add(cell);
                    if (candidates.Count >= maxCandidates)
                        break;
                }
            }
        }

        // 随机挑一个候选（错落感来源之二）；候选失效（单位路过等）时顺延尝试下一个。
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            Vector2Int tmp = candidates[i];
            candidates[i] = candidates[j];
            candidates[j] = tmp;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (TryPlaceAt(-1, null, prefab, candidates[i]))
                return true;
        }

        return false;
    }

    /// <summary>生成锚点周围的行扫描顺序：锚点行优先，两侧行随机打乱（每次调用顺序不同）。</summary>
    private List<int> BuildRowOrder(int centerY)
    {
        MapCells map = MapCells.Instance;
        int height = map != null ? map.height : 8;

        var offsets = _rowOffsets;
        offsets.Clear();
        int maxOffset = Mathf.Max(4, height);
        for (int d = 1; d <= maxOffset; d++)
        {
            offsets.Add(d);
            offsets.Add(-d);
        }

        for (int i = offsets.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            int tmp = offsets[i];
            offsets[i] = offsets[j];
            offsets[j] = tmp;
        }

        var rows = _rowOrder;
        rows.Clear();
        if (centerY >= 0 && centerY < height)
            rows.Add(centerY);

        for (int i = 0; i < offsets.Count; i++)
        {
            int y = centerY + offsets[i];
            if (y >= 0 && y < height && !rows.Contains(y))
                rows.Add(y);
        }

        return rows;
    }

    /// <summary>纯校验（不生成实例）：半场规则 + 建筑间距 + 越界/占位，供动态找位候选收集。</summary>
    private bool IsCellPlaceable(GameObjectProperty prefabProp, Vector2Int gridPos)
    {
        if (gridPos.x < MinBuildX)
            return false;
        if (HasBuildingNeighbor(prefabProp, gridPos, 1))
            return false;

        MapCells map = MapCells.Instance;
        if (map == null)
            return false;

        Vector2Int occupy = prefabProp != null ? prefabProp.occupySpace : Vector2Int.one;
        for (int x = 0; x < occupy.x; x++)
        {
            for (int y = 0; y < occupy.y; y++)
            {
                int cx = gridPos.x + x;
                int cy = gridPos.y + y;
                if (!map.IsInRange(cx, cy) || map.GetOccupierCount(cx, cy) > 0)
                    return false;
            }
        }

        return true;
    }

    /// <summary>建筑建造费用 = 预制体 BuildUP 三个等级中 Element 0（第一级）的 Cost。</summary>
    private static int GetBuildCost(GameObject instance)
    {
        BuildUP buildUp = instance != null ? instance.GetComponent<BuildUP>() : null;
        if (buildUp != null && buildUp.levels != null && buildUp.levels.Length > 0)
            return Mathf.Max(0, buildUp.levels[0].cost);

        return 0;
    }

    /// <summary>是否存在完工但未在训练的兵营（经济紧张、开训等待预算）。</summary>
    private bool HasIdleBarracks(bool dark)
    {
        for (int i = 0; i < _barracks.Count; i++)
        {
            BuildingTraining barracks = _barracks[i];
            if (barracks != null && !barracks.IsTraining && barracks.IsDarkBarracks == dark)
                return true;
        }
        return false;
    }

    /// <summary>新增哨塔的维护费遵守净收入保留额和防守预算。</summary>
    private bool CanBuildSentry(GameObject prefab)
    {
        if (prefab == null || _config.defenseSpendRatio <= 0f)
            return false;

        var upkeep = prefab.GetComponent<BuildingUpkeep>();
        return CanOpenUpkeep(upkeep != null ? upkeep.GetUpkeepForLevel(0) : 0, isDefense: true);
    }

    private bool TryBuildSlot(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _config.buildSlots.Count ||
            _builtOrSkippedSlots.Contains(slotIndex))
            return false;

        EnemyBuildSlot slot = _config.buildSlots[slotIndex];
        if (slot == null)
        {
            _builtOrSkippedSlots.Add(slotIndex);
            return false;
        }

        // 重试也要重新检查上限，期间其它施工可能已占用名额。
        if (IsSlotTypeAtCap(slot.buildingType))
            return false;

        // 黑暗兵营解锁限制（局内规则）：本方大本营局内等级 ≥2 才可建；未达标时本槽位暂缓（升级后自动续建）。
        if (slot.buildingType == BuildingType.DarkBarracks &&
            !UpgradeLevelRules.CanBuildDarkBarracksForSide(TeamId))
            return false;

        GameObject prefab = BuildingButton.TryResolveBuilding(_config.raceId, slot.buildingType);
        if (prefab == null)
        {
            if (!_warnedRace)
            {
                _warnedRace = true;
                Debug.LogWarning(
                    $"[TeamCommander] 队伍 {TeamId} 的种族 {_config.raceId} 未配置建筑类型 {slot.buildingType}，槽位 {slotIndex} 跳过。");
            }
            _builtOrSkippedSlots.Add(slotIndex);
            return false;
        }

        if (GameObjectPool.Instance == null)
            return false;
        if (slot.buildingType == BuildingType.Sentry && !CanBuildSentry(prefab))
            return false;

        // 建造费用（预制体 BuildUP 一级 Cost）从队伍账本扣除；余额不足先攒钱，下个 tick 再评估。
        int buildCost = GetBuildCost(prefab);
        if (buildCost > 0 && _gold < buildCost)
            return false;

        // 位置随机：在槽位坐标周围 ±positionJitter 格内随机偏移（打破呆板），
        // 偏移位置非法时回落槽位精确位置；仍非法则 5 秒后重试。
        Vector2Int exact = slot.gridPosition;
        if (_config.positionJitter > 0)
        {
            int jitter = Mathf.Max(1, _config.positionJitter);
            Vector2Int jittered = new Vector2Int(
                exact.x + UnityEngine.Random.Range(-jitter, jitter + 1),
                exact.y + UnityEngine.Random.Range(-jitter, jitter + 1));
            if (jittered != exact && TryPlaceAt(slotIndex, slot, prefab, jittered))
                return true;
        }

        // 建筑区域规则：槽位精确位置越过敌我大本营中点（中点往左）→ 本局不可建，跳过该槽位。
        if (exact.x < MinBuildX)
        {
            if (!_warnedInvalidSlots.Contains(slotIndex))
            {
                _warnedInvalidSlots.Add(slotIndex);
                Debug.LogWarning(
                    $"[TeamCommander] 队伍 {TeamId} 槽位 {slotIndex}（{slot.buildingType} @ {exact}）位于敌我大本营中点左侧，违反“只能修建在中点往右”的建筑规则，本局跳过。");
            }
            _builtOrSkippedSlots.Add(slotIndex);
            return false;
        }

        if (TryPlaceAt(slotIndex, slot, prefab, exact))
            return true;

        // 精确位置不满足间距/占位/半场规则：在槽位周边环形搜索一个满足规则的落点
        // （最多 3 圈），保持间距的同时不浪费设计好的槽位锚点。
        if (TryPlaceNearSlot(slotIndex, slot, prefab, exact, 3))
            return true;

        // 精确位置也非法：持续重试前给出一次性警告（通常是槽位坐标与其它建筑重叠）。
        if (!_warnedInvalidSlots.Contains(slotIndex))
        {
            _warnedInvalidSlots.Add(slotIndex);
            Debug.LogWarning(
                $"[TeamCommander] 队伍 {TeamId} 槽位 {slotIndex}（{slot.buildingType} @ {exact}）位置非法（越界/被占），将每 5 秒重试。请检查槽位坐标是否与其它建筑占地重叠。");
        }

        _slotRetryAt[slotIndex] = Time.time + 5f;
        return false;
    }

    /// <summary>在指定网格基准位置放置并开工一座槽位建筑（同一套玩家施工流程）。</summary>
    private bool TryPlaceAt(int slotIndex, EnemyBuildSlot slot, GameObject prefab, Vector2Int gridPos)
    {
        // 建筑区域规则：只能修建在敌我大本营中点往右（含偏移/动态找位一律在此拦截）。
        if (gridPos.x < MinBuildX)
            return false;

        // 黑暗兵营解锁限制（防御性拦截，局内规则）：本方大本营局内等级 ≥2 才可建。
        BuildingTraining prefabTraining = prefab != null ? prefab.GetComponent<BuildingTraining>() : null;
        if (prefabTraining != null)
        {
            if (!_goalTroop || !_needsNewLine || prefabTraining.IsDarkBarracks != (_goalType == BuildingType.DarkBarracks) ||
                !CanFundTroop(_goalTroop, null)) return false;
        }
        if (prefabTraining != null && prefabTraining.IsDarkBarracks &&
            !UpgradeLevelRules.CanBuildDarkBarracksForSide(TeamId))
            return false;

        // 先校验配置网格，再实例化。负坐标在转回整数网格时可能被截到地图内。
        GameObjectProperty prefabProp = prefab != null ? prefab.GetComponent<GameObjectProperty>() : null;
        if (!IsCellPlaceable(prefabProp, gridPos))
            return false;

        GameObject instance = GameObjectPool.Instance.Get(prefab);
        if (instance == null)
            return false;

        GameObjectProperty prop = instance.GetComponent<GameObjectProperty>();
        if (prop != null)
            prop.side = TeamId;   // 偶数队 = 敌方。

        // 网格吸附（与放置系统一致的基准→中心换算）。
        Vector2Int occupy = prop != null ? prop.occupySpace : Vector2Int.one;
        Vector2 center = new Vector2(
            gridPos.x + occupy.x / 2f,
            gridPos.y + occupy.y / 2f);
        instance.transform.position = new Vector3(center.x, center.y, 0f);

        // 注入本关敌方等级（建筑统计 + Buff 等级上下文）。
        if (_stageConfig != null)
            StageObjectInstantiator.ApplyEnemyLevels(instance, _stageConfig);

        BuildingBase building = instance.GetComponent<BuildingBase>();
        if (building == null)
        {
            GameObjectPool.Instance.Release(instance);
            return false;
        }

        building.RefreshOccupancy();

        if (!building.ChechValid())
        {
            // 位置被占/越界：归还实例（由调用方决定回落或重试）。
            GameObjectPool.Instance.Release(instance);
            return false;
        }

        building.StartBuild();
        if (instance.TryGetComponent(out BuildingUpkeep upkeep))
            upkeep.SyncUpkeep();
        _gold -= GetBuildCost(instance);   // 扣除建造费用（0 费用建筑跳过）。
        if (slotIndex >= 0)
            _builtOrSkippedSlots.Add(slotIndex);
        _buildings.Add(building);
        _pending.Add(building);
        if (prefabTraining)
        {
            _goalLine = instance.GetComponent<BuildingTraining>();
            _needsNewLine = false;
            _productionReserve = 0;
        }

        // 下次开工的随机间隔（配置的范围内抖动）。
        float minGap = Mathf.Max(0f, _config.buildGapRange.x);
        float maxGap = Mathf.Max(minGap, _config.buildGapRange.y);
        _nextBuildTime = Time.time + UnityEngine.Random.Range(minGap, maxGap);
        return true;
    }

    /// <summary>
    /// 敌方建筑间距规则：候选占地外沿 margin 圈内是否已有建筑。
    /// 只统计建筑（兵种游走不计），避免交战期永远找不到落点。
    /// </summary>
    private static bool HasBuildingNeighbor(GameObjectProperty prop, Vector2Int gridPos, int margin)
    {
        MapCells map = MapCells.Instance;
        if (map == null || prop == null)
            return false;

        Vector2Int occupy = prop.occupySpace;
        int minX = gridPos.x - margin;
        int minY = gridPos.y - margin;
        int maxX = gridPos.x + occupy.x - 1 + margin;
        int maxY = gridPos.y + occupy.y - 1 + margin;

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                // 占地本身由 ChechValid 检查，这里只查外沿的间隔圈。
                if (x >= gridPos.x && x < gridPos.x + occupy.x &&
                    y >= gridPos.y && y < gridPos.y + occupy.y)
                    continue;

                List<GameObject> occupiers = map.GetOccupiers(x, y);
                if (occupiers == null)
                    continue;

                for (int i = 0; i < occupiers.Count; i++)
                {
                    GameObject obj = occupiers[i];
                    if (obj == null)
                        continue;

                    GameObjectProperty other = obj.GetComponent<GameObjectProperty>();
                    if (other != null && (other.objectType & GameObjectType.Building) != 0)
                        return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 在 anchor 周围环形范围（半径 radius）内找可放置位置；间距/半场/占位全部规则生效。
    /// 候选格收集后随机打乱再尝试——槽位周边不再固定取第一个格子，摆放更自然。
    /// </summary>
    private bool TryPlaceNearSlot(int slotIndex, EnemyBuildSlot slot, GameObject prefab, Vector2Int anchor, int radius)
    {
        var cells = new List<Vector2Int>();
        for (int r = 1; r <= radius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r)
                        continue;
                    cells.Add(new Vector2Int(anchor.x + dx, anchor.y + dy));
                }
            }
        }

        for (int i = cells.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            Vector2Int tmp = cells[i];
            cells[i] = cells[j];
            cells[j] = tmp;
        }

        for (int i = 0; i < cells.Count; i++)
        {
            if (TryPlaceAt(slotIndex, slot, prefab, cells[i]))
                return true;
        }

        return false;
    }

    /// <summary>从队伍账本扣除金币（升级/建造等支出）；余额不足返回 false。金额 ≤0 直接通过。</summary>
    public bool TrySpendGold(int amount)
    {
        if (amount <= 0)
            return true;
        if (_gold < amount)
            return false;

        _gold -= amount;
        return true;
    }

    private bool HasTrainingBarracks()
    {
        foreach (var barracks in _barracks)
            if (barracks != null && barracks.IsTraining) return true;
        return false;
    }

    private bool IsWaitingForFirstProduction()
    {
        bool training = false;
        foreach (var barracks in _barracks)
        {
            if (barracks == null || !barracks.IsTraining) continue;
            if (!float.IsNegativeInfinity(barracks.LastProductionTime)) return false;
            training = true;
        }
        if (training) return true;
        foreach (var building in _pending)
            if (building != null && building.gameObject.activeInHierarchy &&
                building.GetComponent<BuildingTraining>() != null) return true;
        return false;
    }

    /// <summary>
    /// 在兵营可训练兵种中（白名单 + 建筑等级 + 时间门槛）取评分最高者；
    /// 平分时随机取舍，让同等优秀的兵种随轮换周期自然轮替（阵容不固化）。
    /// </summary>
    private TroopDefinition PickBestTroop(BuildingTraining barracks, TroopTag dominantPlayerTag, HashSet<TroopTag> otherTrainedTags)
    {
        TroopDefinition best = null;
        int bestScore = int.MinValue;
        foreach (TroopDefinition troop in GetUnlockedTroops(barracks))
        {
            if (troop.UnlockLevel > barracks.Level)
                continue;

            // 转产只计算维护费差额，不能把当前生产线的费用重复计算。
            int oldUpkeep = barracks.CurrentTroop != null ? barracks.CurrentTroop.Upkeep : 0;
            if (_savingForHeadquarters && troop.Upkeep > oldUpkeep) continue;
            int projectedUpkeep = _totalUpkeep - oldUpkeep + troop.Upkeep;
            if (CurrentCoinPerSec - projectedUpkeep < Mathf.Max(0, _config.reserve) ||
                !barracks.CanTrain(troop))
                continue;

            int score = ScoreTroop(troop, dominantPlayerTag, otherTrainedTags, barracks);
            if (score > bestScore || (score == bestScore && UnityEngine.Random.value < 0.5f))
            {
                bestScore = score;
                best = troop;
            }
        }

        return best;
    }

    /// <summary>「此关优先」的评分加成：白名单里勾了 preferred 的兵种，产量上强压其它候选。</summary>
    private const int PreferredTroopBonus = 200;

    /// <summary>
    /// 兵种评分：每阶 +6；克制玩家主力 +30；定位与其它兵营不重复 +20；前排/后排缺口加权；
    /// 重复生产扣分；「此关优先」+200。
    /// </summary>
    private int ScoreTroop(TroopDefinition troop, TroopTag dominantPlayerTag, HashSet<TroopTag> otherTrainedTags, BuildingTraining self)
    {
        if (troop == null)
            return int.MinValue;

        TroopTag counter = dominantPlayerTag != TroopTag.None
            ? CounterTag(dominantPlayerTag)
            : TroopTag.None;

        int score = Mathf.Max(0, troop.Tier) * 6;
        if (counter != TroopTag.None && troop.Tag == counter)
            score += 30;
        if (otherTrainedTags != null && !otherTrainedTags.Contains(troop.Tag))
            score += 20;

        // 关卡编辑器里勾了「此关优先」的兵种：只要它在可训练列表内，就让 AI 优先造它。
        // 是「优先」不是「强制」：重复生产、经济、阵型缺口的扣分仍可能把它压下去。
        if (IsTroopPreferred(troop.Id))
            score += PreferredTroopBonus;

        float[] roles = _scoredRoles;
        Array.Copy(_armyRoles, roles, roles.Length);
        int duplicates = 0;
        foreach (var other in _barracks)
        {
            if (other == null || other == self || !other.IsTraining) continue;
            TroopDefinition planned = _plannedTroops.TryGetValue(other, out var next) ? next : other.CurrentTroop;
            roles[(int)planned.Tag] += planned.TrainCount * Mathf.Clamp(15f / Mathf.Max(.1f, planned.Cooldown), .5f, 3f);
            if (planned.Id == troop.Id) duplicates++;
        }
        score -= duplicates * 35;
        float front = roles[(int)TroopTag.Melee] + roles[(int)TroopTag.Tank];
        float output = roles[(int)TroopTag.Ranged] + roles[(int)TroopTag.Siege];
        if ((troop.Tag == TroopTag.Melee || troop.Tag == TroopTag.Tank) && front < Mathf.Max(1f, output * .6f)) score += 60;
        if ((troop.Tag == TroopTag.Ranged || troop.Tag == TroopTag.Siege) && output < Mathf.Max(1f, front)) score += 50;
        score -= Mathf.RoundToInt(roles[(int)troop.Tag] * 3f);
        score += Mathf.RoundToInt(10f * troop.TrainCount / Mathf.Max(1f, troop.Cooldown));
        score -= Mathf.RoundToInt(troop.Upkeep * .1f);
        if (_config.strategy == EnemyStrategy.Aggressive && (troop.Tag == TroopTag.Melee || troop.Tag == TroopTag.Siege)) score += 12;
        if (_config.strategy == EnemyStrategy.Defensive && (troop.Tag == TroopTag.Tank || troop.Tag == TroopTag.Ranged)) score += 12;

        return score;
    }

    private IEnumerable<TroopDefinition> GetUnlockedTroops(BuildingTraining barracks)
    {
        if (!barracks) yield break;

        foreach (TroopDefinition troop in barracks.Troops ?? Array.Empty<TroopDefinition>())
        {
            if (troop && !troop.HeroOnly && !troop.StageEnemyOnly && IsTroopUnlocked(troop.Id) && RemainingDeploymentSlots(troop) > 0)
                yield return troop;
        }

        var unlocks = _config?.troopUnlocks;
        if (unlocks == null || unlocks.Count == 0) yield break;
        HashSet<TroopDefinition> seen = null;
        foreach (var unlock in unlocks)
        {
            TroopDefinition troop = unlock?.Troop;
            if (!troop || troop.HeroOnly || !troop.StageEnemyOnly || LevelTime < unlock.UnlockTime ||
                RemainingDeploymentSlots(troop) <= 0) continue;
            if (seen == null) seen = new HashSet<TroopDefinition>();
            if (seen.Add(troop)) yield return troop;
        }
    }

    internal int RemainingDeploymentSlots(TroopDefinition troop)
    {
        if (!_deploymentLimits.TryGetValue(troop.Id, out var entry)) return int.MaxValue;
        for (int i = entry.units.Count - 1; i >= 0; i--)
        {
            var ticket = entry.units[i];
            // A reforming follower stays active and keeps its slot even while absent from combat occupancy.
            if (!ticket.unit || !ticket.unit.gameObject.activeInHierarchy || ticket.unit.side != TeamId ||
                ticket.unit.SpawnVersion != ticket.spawnVersion)
                entry.units.RemoveAt(i);
        }
        return Mathf.Max(0, entry.limit - entry.units.Count);
    }

    internal void RecordTrainingDeployment(TroopDefinition troop, GameObjectProperty unit)
    {
        if (_deploymentLimits.TryGetValue(troop.Id, out var entry))
            entry.units.Add((unit, unit.SpawnVersion));
    }

    internal bool IsStageEnemyTroopUnlocked(TroopDefinition troop)
    {
        if (!troop || !troop.StageEnemyOnly) return false;
        var unlocks = _config?.troopUnlocks;
        if (unlocks == null) return false;
        foreach (var unlock in unlocks)
        {
            if (unlock != null && unlock.Troop == troop && LevelTime >= unlock.UnlockTime)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 常规兵种白名单判定：白名单为空时，兵营的常规兵种默认可用；
    /// 存在有效条目 ＝ 本局只能训练列表内兵种（拖入的 TroopDefinition 资产，按 Id 匹配），
    /// 且局内时间到达该兵种 unlockTime 门槛后才可生产。
    /// </summary>
    private bool IsTroopUnlocked(string troopId)
    {
        if (_config == null || _config.troopUnlocks == null || _config.troopUnlocks.Count == 0)
            return true;

        bool hasValidEntry = false;
        for (int i = 0; i < _config.troopUnlocks.Count; i++)
        {
            EnemyTroopUnlock unlock = _config.troopUnlocks[i];
            if (unlock == null || unlock.Troop == null)
                continue;   // 空条目（未拖入兵种）不算白名单限制。

            hasValidEntry = true;
            if (!unlock.Troop.StageEnemyOnly && unlock.Troop.Id == troopId && LevelTime >= unlock.UnlockTime)
                return true;
        }

        return !hasValidEntry;   // 列表全是空条目 = 视为未配置白名单，全部兵种可用。
    }

    /// <summary>
    /// 兵种白名单里该兵种是否勾了「此关优先」（关卡编辑器的「此关优先」列）。
    /// 只在 PickBestTroop 已通过 IsTroopUnlocked 的候选上调用，因此不必重复判时间门槛。
    /// </summary>
    private bool IsTroopPreferred(string troopId)
    {
        if (_config == null || _config.troopUnlocks == null || string.IsNullOrEmpty(troopId))
            return false;

        for (int i = 0; i < _config.troopUnlocks.Count; i++)
        {
            EnemyTroopUnlock unlock = _config.troopUnlocks[i];
            if (unlock == null || !unlock.Preferred || unlock.Troop == null)
                continue;
            if (unlock.Troop.Id == troopId)
                return true;
        }

        return false;
    }

    /// <summary>默认克制表：攻城→近战突进、远程→肉盾、肉盾→攻城、近战→远程。</summary>
    private static TroopTag CounterTag(TroopTag tag)
    {
        switch (tag)
        {
            case TroopTag.Siege: return TroopTag.Melee;
            case TroopTag.Ranged: return TroopTag.Tank;
            case TroopTag.Tank: return TroopTag.Siege;
            case TroopTag.Melee: return TroopTag.Ranged;
            default: return TroopTag.None;
        }
    }

    /// <summary>
    /// 一次遍历阵地半径内玩家单位，同时统计：
    /// threat = Σ（攻+魔攻）×威胁权重×距离衰减（建筑 ×4）；
    /// dominantTag = 数量最多的玩家定位标签。
    /// 数据来自指挥官共享快照（<see cref="TeamArmyScan"/>），不在本方法内重复扫描全图。
    /// </summary>
    private void EvaluatePlayerPresence(out float threat, out TroopTag dominantTag)
    {
        float threatAccum = 0f;   // out 参数不能进 lambda，先累计再写回。
        if (_config == null)
        {
            threat = 0f;
            dominantTag = TroopTag.None;
            return;
        }

        float[] counts = new float[6];
        int best = 0;
        float bestCount = 0;
        int radius = Mathf.Max(1, Mathf.CeilToInt(_config.defendRadius));
        Vector2Int home = _config.homeGridPosition;

        var entries = TeamArmyScan.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            GameObjectProperty prop = entries[i].prop;
            if (prop == null || prop.side % 2 != 1)
                continue;   // 只统计玩家（奇数队）。

            float dx = Mathf.Abs(prop.transform.position.x - home.x);
            float dy = Mathf.Abs(prop.transform.position.y - home.y);
            if (Mathf.Max(dx, dy) > radius)
                continue;   // 保持在阵地半径内（方形范围，与原网格遍历一致）。

            float falloff = 1f / (dx + 1f);
            float score = (prop.atk + prop.magicAtk) * Mathf.Max(0.5f, prop.threatScore) * falloff;
            if ((prop.objectType & GameObjectType.Building) != 0)
                score *= 4f;
            threatAccum += score;

            if (prop.troopTag != TroopTag.None && (int)prop.troopTag < counts.Length)
            {
                counts[(int)prop.troopTag] += score;
                if (counts[(int)prop.troopTag] > bestCount)
                {
                    bestCount = counts[(int)prop.troopTag];
                    best = (int)prop.troopTag;
                }
            }
        }

        threat = threatAccum;
        dominantTag = (TroopTag)best;
    }
    #endregion
}

/// <summary>
/// 经济路由：偶数队（敌方）的维护费/收入查询走对应 TeamCommander 账本，
/// 奇数队（玩家）走全局 Coins。建筑与训练系统经本路由切换，不感知敌我。
/// </summary>
public static class TeamEconomy
{
    public static int TotalUpkeep(GameObjectProperty prop)
    {
        if (prop != null && TeamRules.IsEnemySide(prop.side))
        {
            TeamCommander commander = TeamCommander.GetForSide(prop.side);
            return commander != null ? commander.TotalUpkeep : 0;
        }
        return Coins.Instance != null ? Coins.Instance.TotalUpkeep : 0;
    }

    public static int CurrentCoinPerSec(GameObjectProperty prop)
    {
        if (prop != null && TeamRules.IsEnemySide(prop.side))
        {
            TeamCommander commander = TeamCommander.GetForSide(prop.side);
            return commander != null ? commander.CurrentCoinPerSec : 0;
        }
        return Coins.Instance != null ? Coins.Instance.CurrentCoinPerSec : 0;
    }

    public static bool RegisterUpkeep(GameObjectProperty prop, object source, int amount, bool isDefense = false)
    {
        if (prop != null && TeamRules.IsEnemySide(prop.side))
        {
            TeamCommander commander = TeamCommander.GetForSide(prop.side);
            return commander != null && commander.RegisterUpkeep(source, amount, isDefense);
        }
        return Coins.Instance != null && Coins.Instance.RegisterUpkeep(source, amount);
    }

    public static void UnregisterUpkeep(GameObjectProperty prop, object source)
    {
        UnregisterUpkeep(prop != null ? prop.side : 1, source);
    }

    internal static void UnregisterUpkeep(int side, object source)
    {
        if (TeamRules.IsEnemySide(side))
        {
            TeamCommander commander = TeamCommander.GetForSide(side);
            if (commander != null)
                commander.UnregisterUpkeep(source);
            return;
        }

        if (Coins.Instance != null)
            Coins.Instance.UnregisterUpkeep(source);
    }

    /// <summary>按阵营路由扣费：敌方走队伍账本（TrySpendGold），玩家走全局金币；成功返回 true。</summary>
    public static bool TrySpend(GameObjectProperty prop, int amount)
    {
        if (prop != null && TeamRules.IsEnemySide(prop.side))
        {
            TeamCommander commander = TeamCommander.GetForSide(prop.side);
            return commander != null && commander.TrySpendGold(amount);
        }

        return Coins.Instance != null && Coins.Instance.ConsumeCoins(amount);
    }
}
