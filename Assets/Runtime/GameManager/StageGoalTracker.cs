using TMPro;
using UnityEngine;

/// <summary>
/// 阶段 4：局内胜负判定器（挂 GameplayState，进入局内时 Setup）。
/// 三种模式：
///   Defense：计时结束且我方大本营存活 → 胜；提前推掉敌方大本营 → 胜；我方大本营被拆 → 败。
///   Attack ：摧毁敌方大本营 → 胜；计时到点未摧毁 → 败；我方大本营被拆 → 败。
///   Boss   ：击败 Boss → 胜；我方大本营被拆 → 败。计时归零后继续战斗。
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
    private bool _enemyBaseSpawned;
    private bool _bossSpawned;
    private bool _bossDefeated;
    private int _bossHealthBeforeOverride;
    private int _bossSpawnVersion;
    private float _levelStart;
    private float _timeLimit;
    public bool HasCountdown => _config != null && _timeLimit > 0f;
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
        _enemyHealth = null;
        _enemyBaseSpawned = false;
        _boss = null;
        _bossHealth = null;
        _bossSpawned = false;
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
                // 防守关敌方同样有基地（视觉/目标一致）；本模式胜负不取决于它。
                SpawnEnemyBase(config);
                break;
            case UserGlobalInfo.StageType.Boss:
                _timeLimit = Mathf.Max(0f, config.bossTimeLimit);
                if (config.spawnEnemyBaseInBossStage)
                    SpawnEnemyBase(config);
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
        _enemyBase = _boss = null;
        _enemyHealth = null;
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

        if (_friendlyBaseDestroyed || (_friendlyHealth != null && _friendlyHealth.IsDead()))
        {
            FinishDefeat(BattleDefeatReason.FriendlyMainBaseDestroyed, _friendlyHealth);
            return;
        }

        bool timeExpired = _timeLimit > 0f && Time.time - _levelStart >= _timeLimit;

        switch (_stageType)
        {
            case UserGlobalInfo.StageType.Defense:
                bool enemyBaseDead = _enemyBaseSpawned &&
                    (_enemyHealth == null || _enemyHealth.IsDead() ||
                     !_enemyBase.activeInHierarchy);
                if (enemyBaseDead || timeExpired)
                    FinishVictory();
                break;

            case UserGlobalInfo.StageType.Attack:
                bool enemyDead = _enemyBaseSpawned &&
                    (_enemyHealth == null || _enemyHealth.IsDead() ||
                     !_enemyBase.activeInHierarchy);
                if (enemyDead)
                    FinishVictory();
                else if (timeExpired)
                    FinishDefeat(BattleDefeatReason.AttackTimedOut, _enemyHealth);
                break;

            case UserGlobalInfo.StageType.Boss:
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

    private void OnBossDied(GameObject _) => _bossDefeated = true;

    private void OnDestroy()
    {
        UntrackFriendlyBase();
        UntrackBoss();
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
            _enemyHealth.SetPercentHp(config.enemyMainBaseStartHealth > 0f ? config.enemyMainBaseStartHealth : 1f);

        BuildingBase building = _enemyBase.GetComponent<BuildingBase>();
        if (building != null)
            building.RefreshOccupancy();

        _enemyBaseSpawned = true;
        LastEnemyMainBase = _enemyBase;   // 记录本局敌方大本营（局内等级规则等读取）。
    }

    /// <summary>按关卡配置生成 Boss（Boss 血条由预制体 CharacterHealth.alwaysShowBar 常显）。</summary>
    private void SpawnBoss(StageConfig config)
    {
        if (string.IsNullOrEmpty(config.bossPrefabKey) || ResourceManager.Instance == null)
        {
            Debug.LogWarning("[StageGoalTracker] Boss 关未配置 bossPrefabKey，Boss 无法生成（胜利条件不可达成）。");
            return;
        }

        GameObject prefab = ResourceManager.Instance.GetGameObject(config.bossPrefabKey);
        if (prefab == null)
        {
            Debug.LogWarning($"[StageGoalTracker] Boss 预制体未预载：{config.bossPrefabKey}，请登记 PrefabRegistry 并加入关卡预载清单。");
            return;
        }

        if (GameObjectPool.Instance == null)
            return;

        _boss = GameObjectPool.Instance.Get(prefab);
        if (_boss == null)
            return;

        GameObjectProperty prop = _boss.GetComponent<GameObjectProperty>();
        if (prop != null)
        {
            // 大师难度：本局敌方等级 +3（Boss 同为敌方单位）。
            int levelBonus = GlobalRuleManager.EnemyLevelBonus;

            prop.side = 2;   // 敌方。
            prop.defenseMagicLevel = Mathf.Max(1, config.enemyDefenseMagicLevel + levelBonus);
            prop.attackMagicLevel = Mathf.Max(1, config.enemyAttackMagicLevel + levelBonus);
            prop.barracksLevel = Mathf.Max(1, config.enemyBarracksLevel + levelBonus);
            if (config.bossDamageMultiplier > 0f)
                prop.damageMultiplier *= config.bossDamageMultiplier;
        }

        if (_boss.TryGetComponent(out _bossHealth))
        {
            _bossHealth.Died += OnBossDied;
            if (config.bossHealthOverride > 0 && prop)
            {
                _bossHealthBeforeOverride = prop.BaseMaxHp;
                _bossSpawnVersion = prop.SpawnVersion;
                _bossHealth.SetMaxHp(config.bossHealthOverride);
            }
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
        if (_bossHealthBeforeOverride > 0 && _bossHealth && _boss &&
            _boss.TryGetComponent(out GameObjectProperty prop) && prop.SpawnVersion == _bossSpawnVersion)
            _bossHealth.SetMaxHp(_bossHealthBeforeOverride);
        _bossHealthBeforeOverride = 0;
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return $"{total / 60:00}:{total % 60:00}";
    }
}
