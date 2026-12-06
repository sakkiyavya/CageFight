using System;
using System.Collections.Generic;
using UnityEngine;

public class Coins : MonoBehaviour
{
    public static Coins Instance { get; private set; }

    [SerializeField] int coins = 0;                 // 当前持有的金币数量。
    private int _defaultStartCoins;                // 场景配置的开局余额，不能被局内收支覆盖。
    [SerializeField] int coinPerSec = 100;          // 初始阶段每秒增加的金币数量。

    [Header("时间阶梯产量（按局内时间递增）")]
    [SerializeField, Tooltip("各阶段开始时刻（秒）")]
    private float[] phaseTimes = new float[] { 60f, 120f, 180f };
    [SerializeField, Tooltip("对应阶段每秒产量（依次对应各阶段）")]
    private int[] phaseCoinPerSec = new int[] { 150, 400, 600 };

    public int CurrentCoins => coins;              // 对外只读的当前金币总量。

    // ── 经济增长曲线（关卡配置驱动；useIncomeCurve 启用时优先于下方时间阶梯）──────────
    private bool _useCurve;                        // 是否使用 StageConfig 的经济增长曲线。
    private float _curveBase;                      // 曲线基础每秒产量（关卡配置）。
    private IncomeGrowthPhase[] _curvePhases;      // 曲线阶段列表（关卡配置，已过滤空项）。
    private float _levelStartTime;                 // 本局开始打点（GameplayState 进入局内时写入）。
    private int _matchBonusPerSec;                 // 全局规则本局每秒金币加成（如 Strengthen1 +80；每局开始重置）。

    /// <summary>当前局内时间（关卡开始后的秒数）。</summary>
    private float LevelTime => Time.time - _levelStartTime;

    /// <summary>
    /// 对外只读的每秒金币产量：
    /// 关卡启用增长曲线时 = 基础值 + 各阶段内已触发步数 × 每步增量；
    /// 未启用时沿用场景时间阶梯（0~60s 取初始值，60~120s 取第一阶段值，依次类推）。
    /// </summary>
    public int CurrentCoinPerSec
    {
        get
        {
            int value;
            if (_useCurve)
                value = ComputeCurveIncome(LevelTime);
            else
            {
                value = coinPerSec;
                for (int i = 0; i < phaseTimes.Length && i < phaseCoinPerSec.Length; i++)
                {
                    if (LevelTime >= phaseTimes[i])
                        value = phaseCoinPerSec[i];
                }
            }

            return value + _matchBonusPerSec + GlobalRuleManager.PlayerHeroIncomeBonus;
        }
    }

    /// <summary>全局规则本局每秒金币加成（如 Strengthen1 +80）；每局开始自动重置。</summary>
    public void AddMatchBonusPerSec(int amount)
    {
        _matchBonusPerSec = Mathf.Max(0, _matchBonusPerSec + amount);
    }

    // 维护费登记表：键为登记来源（训练建筑/哨塔等组件实例），值为该来源每秒抵扣的金币量。
    private readonly Dictionary<object, int> _upkeepSources = new Dictionary<object, int>();
    private int _totalUpkeep;                      // 全部来源维护费每秒抵扣的总量。

    /// <summary>全部维护费每秒抵扣的金币总量。</summary>
    public int TotalUpkeep => _totalUpkeep;

    /// <summary>
    /// 每秒净产量：当前阶段毛产量减去全部维护费，最小为 0
    /// （维护费只抵扣收入流速，不欠费、不动已有余额）。
    /// </summary>
    public int NetCoinPerSec => Mathf.Max(0, CurrentCoinPerSec - _totalUpkeep);

    public Action<int> OnGainCoins;                // 金币增加成功后发布增加量的事件。
    public Action<int> OnConsumeCoins;             // 金币扣除成功后发布扣除量的事件。
    /// <summary>维护费登记变化（新增/修改/注销）后发布，供经济界面即时刷新每秒产量。</summary>
    public Action OnUpkeepChanged;

    float nextGainTime = -1;                       // 下一次自动结算金币的游戏时间。

    #region 生命周期与回调
    /// <summary>
    /// 建立金币系统单例；场景中存在重复实例时销毁后创建的对象。
    /// </summary>
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            _defaultStartCoins = Mathf.Max(0, coins);
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// 到达下一次结算时间时按净产量（阶段产量扣除全部维护费）增加金币，并将下一次结算安排到一秒后。
    /// </summary>
    private void Update()
    {
        if (MainBaseHeroSummoning.IsSelectionPending || Time.time < nextGainTime) return;
        nextGainTime = Time.time + 1f;
        GainCoins(NetCoinPerSec);
    }
    #endregion

    #region 经济增长曲线
    /// <summary>
    /// 局内开始打点（GameplayState 进入局内时调用）：
    /// 记录局内时间起点，并读取当前关卡的经济增长曲线配置（未启用时回落场景时间阶梯）。
    /// </summary>
    public void OnLevelStart()
    {
        _levelStartTime = Time.time;
        nextGainTime = -1f;   // 立即进入下一次自动结算。
        _matchBonusPerSec = 0;   // 全局规则本局加成随每局开始重置（由 GameplayState 重新应用）。

        StageConfig config = SceneFSM.Instance != null ? SceneFSM.Instance.CurrentStageConfig : null;
        _useCurve = config != null && config.useIncomeCurve;
        if (_useCurve)
        {
            _curveBase = Mathf.Max(0f, config.baseGoldPerSecond);
            _curvePhases = config.incomeGrowth != null
                ? config.incomeGrowth.FindAll(phase => phase != null).ToArray()
                : Array.Empty<IncomeGrowthPhase>();
        }

        ApplyStageStartGold(config);
    }

    /// <summary>
    /// 应用本关的初始金币：
    ///   · 关卡勾了 `hasPlayerStartGold` → 用关卡自己的 `playerStartGold`（**每关可以不同**）；
    ///   · 没勾 → 恢复 Awake 时保存的场景初始金币，不继承上一局余额。
    /// 直接改余额时**手动补发一次事件**，让金币界面立刻刷新到开局值（否则要等下一次每秒结算，界面会先显示旧值）。
    /// </summary>
    private void ApplyStageStartGold(StageConfig config)
    {
        int target = config != null && config.hasPlayerStartGold
            ? Mathf.Max(0, config.playerStartGold)
            : _defaultStartCoins;
        if (target == coins)
            return;

        int delta = target - coins;
        coins = target;

        if (delta > 0)
            OnGainCoins?.Invoke(delta);
        else
            OnConsumeCoins?.Invoke(-delta);
    }

    /// <summary>
    /// 按经济增长曲线计算 t 时刻的每秒产量：
    /// 基础值 + 各阶段内已触发的步数（向下取整） × 每步增量；阶段外不再增长。
    /// </summary>
    /// <param name="t">局内时间（秒）。</param>
    private int ComputeCurveIncome(float t)
    {
        float income = _curveBase;
        if (_curvePhases != null)
        {
            for (int i = 0; i < _curvePhases.Length; i++)
            {
                IncomeGrowthPhase phase = _curvePhases[i];
                if (phase == null || t <= phase.startTime)
                    continue;

                float windowEnd = phase.endTime > phase.startTime
                    ? Mathf.Min(t, phase.endTime)
                    : t;
                float span = Mathf.Max(0f, windowEnd - phase.startTime);
                float interval = Mathf.Max(0.1f, phase.stepInterval);
                int steps = Mathf.FloorToInt(span / interval);
                income += steps * Mathf.Max(0f, phase.stepAmount);
            }
        }

        return Mathf.Max(0, Mathf.RoundToInt(income));
    }
    #endregion

    #region 公开接口
    /// <summary>
    /// 在数量为正时增加金币，并向订阅者发布本次增加量。
    /// </summary>
    /// <param name="amount">需要增加的金币数量。</param>
    public void GainCoins(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        coins += amount;
        OnGainCoins?.Invoke(amount);
    }

    /// <summary>
    /// 在数量合法且余额充足时扣除金币，并向订阅者发布本次扣除量。
    /// </summary>
    /// <param name="amount">准备消耗的金币数量，不能为负数。</param>
    /// <returns>余额是否足够且扣除成功。</returns>
    public bool ConsumeCoins(int amount)
    {
        if (amount < 0)
        {
            return false;
        }

        if (coins < amount)
        {
            return false;
        }

        coins -= amount;
        OnConsumeCoins?.Invoke(amount);
        return true;
    }

    /// <summary>
    /// 登记一个每秒维护费抵扣来源；同一来源重复登记时按新数量覆盖并修正总量。
    /// 数量非正时按注销处理。供训练建筑（兵种维护费）与哨塔（等级维护费）等调用。
    /// </summary>
    /// <param name="source">登记来源（通常为组件实例）。</param>
    /// <param name="amount">该来源每秒抵扣的金币量。</param>
    /// <returns>维护费总量是否发生变化。</returns>
    public bool RegisterUpkeep(object source, int amount)
    {
        if (source == null)
        {
            return false;
        }

        if (amount <= 0)
        {
            return UnregisterUpkeep(source);
        }

        if (_upkeepSources.TryGetValue(source, out int oldAmount))
        {
            if (oldAmount == amount)
            {
                return false;
            }

            _totalUpkeep += amount - oldAmount;
            _upkeepSources[source] = amount;
            OnUpkeepChanged?.Invoke();
            return true;
        }

        _upkeepSources.Add(source, amount);
        _totalUpkeep += amount;
        OnUpkeepChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 注销一个维护费来源（取消训练、更换兵种、建筑被摧毁等）；未登记时无事发生。
    /// </summary>
    /// <param name="source">登记来源。</param>
    /// <returns>是否确实注销了维护费。</returns>
    public bool UnregisterUpkeep(object source)
    {
        if (source == null || !_upkeepSources.TryGetValue(source, out int amount))
        {
            return false;
        }

        _upkeepSources.Remove(source);
        _totalUpkeep -= amount;
        OnUpkeepChanged?.Invoke();
        return true;
    }
    #endregion
}
