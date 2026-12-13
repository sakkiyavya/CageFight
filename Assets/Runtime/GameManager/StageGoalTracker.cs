using TMPro;
using UnityEngine;

/// <summary>
/// 阶段 4：局内胜负判定器（挂 GameplayState，进入局内时 Setup）。
/// 击破敌方大本营在任何模式下均获胜；否则我方大本营被拆时失败。
/// Defense 另可坚守至时间结束；Attack 超时失败；Boss 另可击败首领获胜，无超时。
/// 工程师无敌（失败判定不含工程师阵亡）。
/// 敌方大本营使用关卡配置坐标和第一支敌方队伍的种族；
/// Boss 按 bossPrefabKey / bossGridPosition 生成（Boss 血条由预制体 CharacterHealth.alwaysShowBar 常显）。
/// 倒计时文本在 Setup 时按模式限时显隐，结算统一走 GameOverManager.TriggerGameOver。
/// </summary>
[DisallowMultipleComponent]
public sealed class StageGoalTracker : MonoBehaviour
{
    [SerializeField, Tooltip("倒计时文本（屏幕中上方；未配置则不显示倒计时）")]
    private TMP_Text countdownText;

    private StageConfig _config;
    private UserGlobalInfo.StageType _stageType;
    private GameObject _enemyBase;
    private GameObject _boss;
    private BuildingHealth _friendlyHealth;
    private BuildingHealth _enemyHealth;
    private CharacterHealth _bossHealth;
    private bool _friendlyBaseDestroyed;
    private bool _enemyBaseDestroyed;
    private bool _bossSpawned;
    private bool _bossSpawnAttempted;
    private bool _bossDefeated;
    private float _levelStart;
    private float _timeLimit;
    public bool HasCountdown => _config != null && _timeLimit > 0f;
    internal StageConfig ActiveStage => _config;
    internal bool HasEnemyBase => _enemyHealth != null;
    public float RemainingSeconds => Mathf.Max(0f,_timeLimit-(Time.time-_levelStart));
    public TMP_Text CountdownLabel => countdownText;
    private bool _finished;
    private int _displayedSeconds = -1;

    /// <summary>
    /// 进入局内时初始化：读取模式与限时，定位我方大本营，
    /// 并按模式生成敌方大本营/Boss。
    /// </summary>
    public void Setup(StageConfig config)
    {
        UntrackBoss();
        LastEnemyMainBase = null;
        _displayedSeconds = -1;
        _timeLimit = 0f;
        _config = config;
        _finished = false;
        _enemyBase = null;
        UntrackEnemyBase();
        _enemyBaseDestroyed = false;
        _boss = null;
        _bossHealth = null;
        _bossSpawned = false;
        _bossSpawnAttempted = false;
        _bossDefeated = false;

        UntrackFriendlyBase();
        _friendlyBaseDestroyed = false;
        var friendlyBase = StageObjectInstantiator.LastFriendlyMainBase;
        if (config != null && config.hasFriendlyMainBaseGridPosition && friendlyBase != null &&
            friendlyBase.TryGetComponent(out _friendlyHealth))
            _friendlyHealth.Died += OnFriendlyBaseDied;

        if (config == null)
        {
            SetCountdownVisible(false);
            return;
        }

        _stageType = config.stageType;
        _levelStart = Time.time;

        switch (_stageType)
        {
            case UserGlobalInfo.StageType.Attack:
                _timeLimit = Mathf.Max(0f, config.attackTimeLimit);
                SpawnEnemyBase(config);
                break;
            case UserGlobalInfo.StageType.Defense:
                _timeLimit = Mathf.Max(0f, config.DefenseTime);
                // 防守关也可以通过提前击破敌方基地获胜。
                SpawnEnemyBase(config);
                break;
            case UserGlobalInfo.StageType.Boss:
                if (config.spawnEnemyBaseInBossStage)
                    SpawnEnemyBase(config);
                if (config.bossSpawnDelay <= 0f)
                    SpawnBoss(config);
                break;
        }

        SetCountdownVisible(_timeLimit > 0f);
    }

    /// <summary>局内结束/退出时隐藏倒计时并停止判定。</summary>
    public void Clear()
    {
        _finished = true;
        _config = null;
        UntrackFriendlyBase();
        UntrackBoss();
        UntrackEnemyBase();
        _enemyBase = _boss = null;
        _bossHealth = null;
        LastEnemyMainBase = null;
        _timeLimit = 0f;
        _displayedSeconds = -1;
        SetCountdownVisible(false);
    }

    private void Update()
    {
        if (_finished || _config == null || GameOverManager.Instance == null)
            return;

        if (countdownText != null && _timeLimit > 0f)
        {
            float remaining = Mathf.Max(0f, _timeLimit - (Time.time - _levelStart));
            int seconds = Mathf.CeilToInt(remaining);
            if (seconds != _displayedSeconds)
            {
                _displayedSeconds = seconds;
                countdownText.text = FormatTime(remaining);
            }
        }

        if (_enemyBaseDestroyed || (_enemyHealth != null && _enemyHealth.IsDead()))
        {
            FinishVictory();
            return;
        }

        if (_friendlyBaseDestroyed || (_friendlyHealth != null && _friendlyHealth.IsDead()))
        {
            FinishDefeat(BattleDefeatReason.FriendlyMainBaseDestroyed, _friendlyHealth);
            return;
        }

        bool timeExpired = _timeLimit > 0f && Time.time - _levelStart >= _timeLimit;

        switch (_stageType)
        {
            case UserGlobalInfo.StageType.Defense:
                if (timeExpired)
                    FinishVictory();
                break;

            case UserGlobalInfo.StageType.Attack:
                if (timeExpired)
                    FinishDefeat(BattleDefeatReason.AttackTimedOut, _enemyHealth);
                break;

            case UserGlobalInfo.StageType.Boss:
                if (!_bossSpawnAttempted && Time.time - _levelStart >= _config.bossSpawnDelay)
                    SpawnBoss(_config);
                // 有复活机制的首领在复活期间也会暂时标记为死亡。
                if (_bossSpawned && (_bossDefeated || !_boss || !_boss.activeInHierarchy))
                    FinishVictory();
                break;
        }
    }

    private void FinishVictory()
    {
        _finished = true;
        SetCountdownVisible(false);
        GameOverManager.Instance.TriggerGameOver(true);
    }

    private void FinishDefeat(BattleDefeatReason reason, BuildingHealth focus)
    {
        _finished = true;
        SetCountdownVisible(false);
        GameOverManager.Instance.TriggerDefeat(reason, focus);
    }

    private void OnFriendlyBaseDied(GameObject _) => _friendlyBaseDestroyed = true;

    private void OnEnemyBaseDied(GameObject _) => _enemyBaseDestroyed = true;

    private void OnBossDied(GameObject _) => _bossDefeated = true;

    private void OnDestroy()
    {
        UntrackFriendlyBase();
        UntrackEnemyBase();
        UntrackBoss();
    }

    private void UntrackEnemyBase()
    {
        if (_enemyHealth != null)
            _enemyHealth.Died -= OnEnemyBaseDied;
        _enemyHealth = null;
    }

    private void UntrackFriendlyBase()
    {
        if (_friendlyHealth != null)
            _friendlyHealth.Died -= OnFriendlyBaseDied;
        _friendlyHealth = null;
    }

    private void SetCountdownVisible(bool visible)
    {
        if (countdownText != null && countdownText.gameObject.activeSelf != visible)
            countdownText.gameObject.SetActive(visible);
    }

    /// <summary>本局敌方大本营实例（第一支敌方队伍种族；供局内等级规则等读取，未生成时为 null）。</summary>
    public static GameObject LastEnemyMainBase { get; private set; }

    /// <summary>
    /// 敌方大本营 = 第一支敌方队伍种族的大本营预制体，
    /// 未指定独立坐标时使用我方大本营同一行的默认距离。
    /// </summary>
    private void SpawnEnemyBase(StageConfig config)
    {
        EnemyTeamConfig team = config.enemyTeams != null && config.enemyTeams.Count > 0
            ? config.enemyTeams[0]
            : null;
        if (team == null || string.IsNullOrEmpty(team.raceId))
        {
            Debug.LogWarning("[StageGoalTracker] 进攻关未配置敌方队伍/种族，敌方大本营无法生成（胜利条件不可达成）。");
            return;
        }

        GameObject prefab = BuildingButton.TryResolveBuilding(team.raceId, BuildingType.MainBase);
        if (prefab == null)
        {
            Debug.LogWarning($"[StageGoalTracker] 种族 {team.raceId} 未配置 MainBase 建筑，敌方大本营无法生成。");
            return;
        }

        if (GameObjectPool.Instance == null)
            return;

        _enemyBase = GameObjectPool.Instance.Get(prefab);
        if (_enemyBase == null)
            return;

        GameObjectProperty prop = _enemyBase.GetComponent<GameObjectProperty>();
        int side = Mathf.Max(2, team.teamId);
        if (prop != null)
            prop.side = side;   // 偶数队 = 敌方。

        Vector2Int occupy = prop != null ? prop.occupySpace : Vector2Int.one;
        Vector2Int grid = config.EnemyMainBaseGridPosition;
        _enemyBase.transform.position = new Vector3(
            grid.x + occupy.x / 2f,
            grid.y + occupy.y / 2f,
            0f);

        StageObjectInstantiator.ApplyEnemyLevels(_enemyBase, config);
        if (config.enemyMainBaseStartLevel > 1 && _enemyBase.TryGetComponent(out BuildUP startingLevel))
            startingLevel.SetStageStartLevel(config.enemyMainBaseStartLevel, false);

        _enemyHealth = _enemyBase.GetComponent<BuildingHealth>();
        if (_enemyHealth != null)
        {
            _enemyHealth.SetPercentHp(config.enemyMainBaseStartHealth > 0f ? config.enemyMainBaseStartHealth : 1f);
            _enemyHealth.Died += OnEnemyBaseDied;
        }

        BuildingBase building = _enemyBase.GetComponent<BuildingBase>();
        if (building != null)
            building.RefreshOccupancy();

        LastEnemyMainBase = _enemyBase;   // 记录本局敌方大本营（局内等级规则等读取）。
    }

    internal static bool IsValidBossPrefab(GameObject prefab) =>
        prefab && prefab.TryGetComponent<GameObjectProperty>(out _) &&
        prefab.TryGetComponent<CharacterHealth>(out _);

    /// <summary>Boss 资源异常不结算；经流程状态机离开，并走 GameplayState 的正常清理。</summary>
    private void AbortBossSpawn(StageConfig config, string reason)
    {
        _finished = true;
        SetCountdownVisible(false);
        Debug.LogError($"[StageGoalTracker] 关卡 {config.stageId} 的 Boss {config.bossPrefabKey} 无法登场（{reason}）；本局不结算。");
        var flow = SceneFSM.Instance;
        if (flow && flow.CurrentStateEnum == GameState.Gameplay && flow.CurrentStageConfig == config)
            flow.LoadState(GameState.Menu);
    }

    /// <summary>按关卡配置生成 Boss（Boss 血条由预制体 CharacterHealth.alwaysShowBar 常显）。</summary>
    private void SpawnBoss(StageConfig config)
    {
        _bossSpawnAttempted = true;
        var resources = ResourceManager.Instance;
        GameObject prefab = resources && !string.IsNullOrWhiteSpace(config.bossPrefabKey)
            ? resources.GetGameObject(config.bossPrefabKey) : null;
        if (!IsValidBossPrefab(prefab))
        {
            AbortBossSpawn(config, "预制体未预载或缺少角色组件");
            return;
        }

        var pool = GameObjectPool.Instance;
        _boss = pool ? pool.Get(prefab) : null;
        if (!_boss || !_boss.activeInHierarchy || !IsValidBossPrefab(_boss))
        {
            if (_boss && pool) pool.Release(_boss);
            _boss = null;
            AbortBossSpawn(config, "对象池未返回有效角色");
            return;
        }

        GameObjectProperty prop = _boss.GetComponent<GameObjectProperty>();
        if (prop != null)
        {
            // 大师难度：本局敌方等级 +3（Boss 同为敌方单位）。
            int levelBonus = GlobalRuleManager.EnemyLevelBonus;

            prop.side = 2;   // 敌方。
            prop.defenseMagicLevel = Mathf.Max(1, config.enemyDefenseMagicLevel + levelBonus);
            prop.attackMagicLevel = Mathf.Max(1, config.enemyAttackMagicLevel + levelBonus);
            int bossLevel = LevelScale.WithBonus(config.EnemyTotalLevel, levelBonus);
            prop.barracksLevel = bossLevel;
            prop.ApplyStageBossLevel(bossLevel, config.bossHealthOverride);
            if (config.bossDamageMultiplier > 0f)
                prop.damageMultiplier *= config.bossDamageMultiplier;
        }

        if (_boss.TryGetComponent(out _bossHealth))
        {
            _bossHealth.Died += OnBossDied;
            _bossHealth.SetPercentHp(1f);
        }

        Vector2Int occupy = prop != null ? prop.occupySpace : Vector2Int.one;
        _boss.transform.position = new Vector3(
            config.bossGridPosition.x + occupy.x / 2f,
            config.bossGridPosition.y + occupy.y / 2f,
            0f);

        if (_boss.TryGetComponent(out CharacterBase character)) character.RefreshOccupancy();
        _bossSpawned = true;
        BookProgress.MarkEncountered(config.bossPrefabKey);
    }

    private void UntrackBoss()
    {
        if (_bossHealth) _bossHealth.Died -= OnBossDied;
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return $"{total / 60:00}:{total % 60:00}";
    }
}
