using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 须臾之烬：数值类增益 Buff，每层获得“基础最大生命的 7%”临时生命值，
/// 并受“目标单位防御魔法等级”影响（敌方取关卡配置、玩家取玩家成长）——每一级额外增加 0.7%。
/// 叠加公式与“巨化”一致：层管理、无层数上限、加法叠加、每层独立计时与快照、逐层到期；
/// 每层加入时把最大生命抬升对应数值，差值补齐为当前生命（临时生命），
/// 该层消失（时限到期/取消）时同步扣回其临时生命。
/// 被击破：当前生命降到不含临时生命的数值及以下（临时生命全部被打光）时，全部层一起消失，
/// 只还原最大生命，不再额外扣血。
/// 每层以一道蓝绿色环绕流光显示。
/// </summary>
public class TransientAshBuff : BuffBase
{
    [Header("须臾之烬数值")]
    [SerializeField, Min(0f)]
    private float basePercent = 0.07f;      // 每层基础临时生命比例（7% 基础最大生命）。
    [SerializeField, Min(0f)]
    private float levelPercent = 0.007f;    // 每级局外防御魔法等级额外比例（0.7%）。
    [SerializeField, Min(0.1f)]
    private float duration = 10f;           // 每层持续时间秒。

    public override float buffSustainTime => duration;
    public override bool isDeBuff => false;

    /// <summary>每层持续时间，供层管理器读取。</summary>
    public float Duration => duration;
    /// <summary>供运行时创建/配置实例时设置每层持续时间。</summary>
    public void SetDuration(float seconds)
    {
        duration = Mathf.Max(0.1f, seconds);
    }

    #region Buff 生命周期
    /// <summary>
    /// 叠加一层须臾之烬；不设层数上限，每层独立计时与快照。
    /// </summary>
    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop == null || prop.isDead)
            return false;

        TransientAshState state = prop.GetComponent<TransientAshState>();
        if (state == null)
            state = prop.gameObject.AddComponent<TransientAshState>();

        return state.AddLayer(this);
    }

    /// <summary>
    /// 从层管理器移除由当前实例施加的一层须臾之烬。
    /// </summary>
    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        TransientAshState state = prop.GetComponent<TransientAshState>();
        return state != null && state.RemoveLayer(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
    #endregion

    #region 内部辅助
    /// <summary>
    /// 计算单层临时生命比例：基础 7% + 目标单位防御魔法等级 × 0.7%。
    /// （敌方单位等级取关卡配置，玩家单位等级取玩家成长。）
    /// </summary>
    public float GetTotalPercent(GameObjectProperty prop)
    {
        int level = prop != null ? prop.defenseMagicLevel : 1;
        return basePercent + level * levelPercent;
    }
    #endregion
}

/// <summary>
/// 目标身上的须臾之烬层管理器：无限叠加、每层独立到期，
/// 每层快照临时生命并在消失时同步扣回；临时生命全部耗尽时
/// （临时生命被击破）清除全部层并只还原最大生命；
/// 剩余层数供环绕光效读取。
/// </summary>
internal class TransientAshState : MonoBehaviour
{
    /// <summary>单层须臾之烬快照，施加瞬间锁定临时生命与到期时间。</summary>
    private class Layer
    {
        public TransientAshBuff source; // 施加该层的实例，用于取消时匹配。
        public float orbitPhase;
        public float born;
        public int tempHp;              // 本层提供的临时生命（基础最大生命的百分比，施加瞬间快照）。
        public float expireTime;        // 本层到期时间。
    }

    private readonly List<Layer> layers = new List<Layer>();

    private float nextOrbitPhase;
    internal int LayerCount => layers.Count;
    internal float OrbitPhase(int index) => layers[index].orbitPhase;
    internal float Age(int index, float now) => now - layers[index].born;
    internal float Remaining(int index, float now) => layers[index].expireTime - now;
    private int hpWithoutAsh;
    private GameObjectProperty prop;
    private CharacterHealth health;

    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
    }

    /// <summary>
    /// 无限叠加一层须臾之烬：按基础最大生命快照临时生命，抬升最大生命并补齐当前生命。
    /// </summary>
    public bool AddLayer(TransientAshBuff source)
    {
        if (source == null || prop == null)
            return false;

        enabled = true;

        if (layers.Count == 0)
            hpWithoutAsh = prop.currentHp;

        int tempHp = Mathf.Max(1, Mathf.RoundToInt(prop.BaseMaxHp * source.GetTotalPercent(prop)));

        layers.Add(new Layer
        {
            source = source,
            tempHp = tempHp,
            born = Time.time,
            orbitPhase = nextOrbitPhase,
            expireTime = Time.time + source.Duration,
        });

        nextOrbitPhase = Mathf.Repeat(nextOrbitPhase + 2.399963f, Mathf.PI * 2f);
        prop.AshHp += tempHp;
        health.SetHpKeepDeadState(prop.currentHp + tempHp);
        return true;
    }

    /// <summary>
    /// 移除由指定实例施加的一层，用于 Buff 取消流程。
    /// </summary>
    public bool RemoveLayer(TransientAshBuff source)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            if (layers[i].source != source)
                continue;

            RemoveAt(i);
            return true;
        }

        return false;
    }

    private void Update()
    {
        if (layers.Count == 0 || prop == null)
            return;

        // 普通治疗填补了基础生命时，也更新临时生命的起点。
        hpWithoutAsh = Mathf.Clamp(Mathf.Max(hpWithoutAsh, prop.currentHp - prop.AshHp), 0, prop.MaxHpWithoutAsh);

        // 倒序清理到期层；到期层扣回其临时生命。
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (Time.time >= layers[i].expireTime)
                RemoveAt(i);
        }

        // 被击破：当前生命降到不含临时生命的数值及以下（临时生命全部被打光），
        // 清除全部层并只还原最大生命，不额外扣血。
        if (layers.Count > 0 && prop.currentHp <= hpWithoutAsh)
        {
            foreach (var layer in layers) health.RemoveBuff(layer.source);
            if (TryGetComponent<StatusEngravings>(out var marks)) marks.ShatterAsh(this);
            layers.Clear();
            prop.AshHp = 0;
            health.SetHpKeepDeadState(prop.currentHp);
            enabled = false;
            return;
        }
    }

    private void RemoveAt(int index)
    {
        Layer layer = layers[index];
        layers.RemoveAt(index);
        if (!layers.Exists(remaining => remaining.source == layer.source))
            GetComponent<CharacterHealth>()?.RemoveBuff(layer.source);

        // 重算剩余层提供的最大生命并扣回本层临时生命。
        prop.AshHp -= layer.tempHp;
        int remainingTempHp = Mathf.Max(0, prop.currentHp - hpWithoutAsh);
        health.SetHpKeepDeadState(prop.currentHp - Mathf.Min(layer.tempHp, remainingTempHp));

        if (layers.Count == 0)
            enabled = false;
    }

    private void OnDisable()
    {
        var ownerHealth = GetComponent<CharacterHealth>();
        if (ownerHealth != null)
            foreach (var layer in layers)
                ownerHealth.RemoveBuff(layer.source);

        RestoreEverything();
    }

    /// <summary>
    /// 还原基础最大生命（保留当前生命在有效范围内）并清空层。
    /// </summary>
    private void RestoreEverything()
    {
        if (prop != null && layers.Count > 0)
        {
            prop.AshHp = 0;
            health.SetHpKeepDeadState(prop.currentHp);
        }

        layers.Clear();
    }
}
