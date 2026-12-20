using System.Collections.Generic;
using UnityEngine;

/// <summary>自主管理动作的单位在逃跑起止时交还动画控制；不可打断的硬控可拒绝开始。</summary>
internal interface IFearMovement
{
    bool SetFleeing(bool moving);
}

/// <summary>
/// 畏惧：减益状态。生效期间停止索敌与攻击，背离威胁逃跑，无来源时随机惊跑。
/// 可无限叠加：每层独立计时、逐层到期；效果单份（层数不影响表现）。
/// 视觉：单位重心 y 轴上方 2 格处显示一个呼吸灯效果图像
/// （默认资源键 "Buff1 AP"，指向该图集第二个子图，可在 Inspector 调整）。
/// 无等级成长、无音效。
/// 实现说明：CharacterAI.AIBehaviour 每帧 AI 决策前询问 FearState.IsActive，
/// 畏惧时跳过全部索敌/寻路/攻击行为，改由 FearState.DoFearMove 驱动逃跑。
/// </summary>
public class FearDebuff : BuffBase
{
    [Header("畏惧数值")]
    [SerializeField, Min(0.1f)]
    private float duration = 5f;            // 每层持续秒。
    [SerializeField, Min(0f)]
    private float moveSpeedBonus = 0.5f;    // 畏惧期间移速加成（50%）。
    [SerializeField, Min(0.05f)]
    private float minChangeInterval = 0.5f; // 随机换向最小间隔秒。
    [SerializeField, Min(0.05f)]
    private float maxChangeInterval = 1.5f; // 随机换向最大间隔秒。

    [Header("畏惧呼吸灯视觉")]
    [SerializeField, ResourceKey(typeof(Sprite))]
    private string fearSpriteKey = "Buff1 AP"; // 呼吸灯图像资源键（默认图集 Buff1 AP 的第二个子图）。
    [SerializeField, Min(0f)]
    private float yOffset = 2f;             // 图像相对单位重心 y 轴上的偏移（默认 2 格）。
    [SerializeField, Min(0f)]
    private float breathSpeed = 2f;         // 呼吸频率（每秒周期数）。
    [SerializeField, Range(0f, 1f)]
    private float breathMinAlpha = 0.35f;   // 呼吸透明度下限。
    [SerializeField, Range(0f, 1f)]
    private float breathMaxAlpha = 0.65f;   // 呼吸透明度上限。

    public override float buffSustainTime => duration;
    public override bool isDeBuff => true;

    /// <summary>每层持续时间，供层管理器读取。</summary>
    public float Duration => duration;
    /// <summary>畏惧期间移速加成比例，供层管理器读取。</summary>
    public float MoveSpeedBonus => moveSpeedBonus;
    /// <summary>随机换向最小间隔，供层管理器读取。</summary>
    public float MinChangeInterval => minChangeInterval;
    /// <summary>随机换向最大间隔，供层管理器读取。</summary>
    public float MaxChangeInterval => maxChangeInterval;
    /// <summary>呼吸灯图像资源键，供层管理器读取。</summary>
    public string FearSpriteKey => fearSpriteKey;
    /// <summary>图像 y 偏移，供层管理器读取。</summary>
    public float YOffset => yOffset;
    /// <summary>呼吸频率，供层管理器读取。</summary>
    public float BreathSpeed => breathSpeed;
    /// <summary>呼吸透明度下限，供层管理器读取。</summary>
    public float BreathMinAlpha => breathMinAlpha;
    /// <summary>呼吸透明度上限，供层管理器读取。</summary>
    public float BreathMaxAlpha => breathMaxAlpha;

    /// <summary>供运行时创建/配置实例时设置每层持续时间。</summary>
    public void SetDuration(float seconds)
    {
        duration = Mathf.Max(0.1f, seconds);
    }

    #region Buff 生命周期
    /// <summary>
    /// 叠加一层畏惧；不设层数上限，每层独立计时。
    /// </summary>
    protected override bool ApplyBuffInternal(GameObjectProperty prop)
        => ApplyBuffInternal(prop, Damage.DefaultDamage);

    protected override bool ApplyBuffInternal(GameObjectProperty prop, Damage damage)
    {
        if (prop == null || prop.isDead)
            return false;

        FearState state = prop.GetComponent<FearState>();
        if (state == null)
            state = prop.gameObject.AddComponent<FearState>();

        return state.AddLayer(this, damage.source);
    }

    /// <summary>
    /// 从层管理器移除由当前实例施加的一层畏惧。
    /// </summary>
    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        FearState state = prop.GetComponent<FearState>();
        return state != null && state.RemoveLayer(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
    #endregion
}

/// <summary>
/// 目标身上的畏惧层管理器：无限叠加、每层独立到期，效果单份；
/// 生效期间清除目标与路径，由 CharacterAI 调用 DoFearMove 逃跑。
/// 最新有效层提供威胁位置，全部层消失后停用并恢复正常 AI。
/// </summary>
internal class FearState : MonoBehaviour
{
    /// <summary>单层畏惧快照。</summary>
    private class Layer
    {
        public FearDebuff source;   // 施加该层的实例，用于取消时匹配。
        public float expireTime;    // 该层到期时间。
        public Vector2? threat;     // 仅保留施加瞬间的位置，不跟踪单位或池化实例。
    }

    private readonly List<Layer> layers = new List<Layer>();

    private GameObjectProperty prop;
    private CharacterBase body;
    private IFearMovement motion;
    private bool? moving;
    private Vector2? threat;
    private float yOffset = 2f;
    private float breathSpeed = 2f;
    private float breathMinAlpha = 0.35f;
    private float breathMaxAlpha = 0.65f;
    private float moveSpeedBonus = 0.5f;    // 畏惧期间移速加成比例。
    private float minChangeInterval = 0.5f;
    private float maxChangeInterval = 1.5f;

    private Vector2 fearDir = Vector2.right; // 当前逃跑方向。
    private float nextDirTime = -1f;         // 下一次随机换向的时间。

    /// <summary>畏惧状态是否生效（存在任意层）。</summary>
    public bool IsActive => layers.Count > 0;

    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        body = GetComponent<CharacterBase>();
        motion = GetComponent<IFearMovement>();
    }

    /// <summary>
    /// 无限叠加一层畏惧；首个层加入时快照配置、停止索敌并创建呼吸灯图像。
    /// </summary>
    public bool AddLayer(FearDebuff source, GameObject caster)
    {
        if (source == null || prop == null)
            return false;

        enabled = true;

        var point = HostilePosition(caster) ?? HostilePosition(prop.target);
        if (point.HasValue) threat = point;
        prop.target = null;
        if (layers.Count == 0)
        {
            yOffset = source.YOffset;
            breathSpeed = source.BreathSpeed;
            breathMinAlpha = source.BreathMinAlpha;
            breathMaxAlpha = source.BreathMaxAlpha;
            moveSpeedBonus = source.MoveSpeedBonus;
            minChangeInterval = source.MinChangeInterval;
            maxChangeInterval = source.MaxChangeInterval;
            // 停止索敌：清除当前目标与路径，禁止攻击。
            prop.path?.Clear();
            prop.currentPathSession = null;
            prop.isAttack = false;
            nextDirTime = -1f;
            // 畏惧期间移速 +50%（快照激活瞬间的基础移速，解除时还原）。
            prop.FearSpeed = moveSpeedBonus;
        }

        layers.Add(new Layer
        {
            source = source,
            threat = point,
            expireTime = Time.time + source.Duration,
        });

        return true;
    }

    private Vector2? HostilePosition(GameObject candidate)
    {
        if (!candidate || !candidate.TryGetComponent(out GameObjectProperty unit) || !unit.isActiveAndEnabled ||
            unit.isDead || unit.isUntargetable || TeamRules.IsSameAlliance(unit.side, prop.side))
            return null;
        return (Vector2)unit.transform.position;
    }

    /// <summary>移除由指定实例施加的一层，用于 Buff 取消流程。</summary>
    public bool RemoveLayer(FearDebuff source)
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
        // 倒序清理到期层；全部到期后本管理器会停用。
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (Time.time >= layers[i].expireTime)
                RemoveAt(i);
        }

        if (layers.Count == 0)
            return;

        // 防御性保持不索敌（避免其他逻辑重新赋目标）。
        if (prop != null && prop.target != null)
            prop.target = null;
    }

    /// <summary>
    /// 换向时沿用原有随机向量。若朝向威胁则取反，确保不因重新抽样改变战斗随机序列。
    /// </summary>
    public void DoFearMove(GameObject self, GameObjectProperty ownerProp, CharacterHealth health)
    {
        if (self == null || ownerProp == null || ownerProp.isDead)
            return;

        ownerProp.isAttack = false;
        if (ownerProp.RootSpell || ownerProp.isRepel || ownerProp.IsDarkTimeStopped || ownerProp.moveSpeed <= 0f)
        {
            SetRunning(false);
            return;
        }

        if (Time.time >= nextDirTime)
        {
            nextDirTime = Time.time + Random.Range(minChangeInterval, maxChangeInterval);
            fearDir = Random.insideUnitCircle;
            if (fearDir.sqrMagnitude < 0.01f)
                fearDir = Vector2.right;
            fearDir.Normalize();
        }

        // 先按占地裁到战场内，朝向、动画和占格只跟随真实位移。
        SetRunning(true);
        if (moving != true) return;
        Vector3 start = self.transform.position;
        Vector2 away = threat.HasValue ? (Vector2)start - threat.Value : Vector2.zero;
        if (Vector2.Dot(away, fearDir) < 0f) fearDir = -fearDir;
        float step = ownerProp.moveSpeed * Time.deltaTime;
        Vector3 requested = start + (Vector3)fearDir * step;
        var map = MapCells.Instance;
        Vector3 end = map ? map.ClampToMap(requested, ownerProp.occupySpace) : requested;
        // 贴边时被裁掉的分量可能恰好是远离威胁的分量，改沿可用的边继续逃跑。
        if (map && threat.HasValue && end != requested && (end == start || Vector2.Dot(away, end - start) < 0f))
        {
            Vector3 along = end.x != requested.x ? Vector3.up : Vector3.right;
            if (Vector2.Dot(away, along) < 0f) along = -along;
            end = map.ClampToMap(start + along * step, ownerProp.occupySpace);
        }
        if (end == start)
        {
            SetRunning(false);
            if (!threat.HasValue) nextDirTime = -1f;
            return;
        }
        self.transform.position = end;
        if (end.x != start.x) ownerProp.isFacingLeft = end.x < start.x;
        ownerProp.ApplyFacingToScale();
        if (body) body.RefreshOccupancy();
        ownerProp.OnMove?.Invoke();
    }

    // 普通兵沿用 IsAtt，带攻击槽的单位使用自身移动参数，直接播动作的单位由 OnMove 接手。
    private void SetRunning(bool value)
    {
        if (moving == value) return;
        moving = false;
        if (!prop || prop.isDead || !gameObject.activeInHierarchy) return;
        if (motion == null || motion.SetFleeing(value)) moving = value;
    }

    private void RemoveAt(int index)
    {
        var layer = layers[index];
        layers.RemoveAt(index);
        if (layer.threat.HasValue)
            threat = layers.FindLast(active => active.threat.HasValue)?.threat;
        if (!layers.Exists(remaining => remaining.source == layer.source))
            GetComponent<CharacterHealth>()?.RemoveBuff(layer.source);

        if (layers.Count == 0)
        {
            // 畏惧结束：还原移速。
            if (prop != null)
                prop.FearSpeed = 0f;
            enabled = false;
        }
    }

    private void OnDisable()
    {
        if (moving == true) SetRunning(false);
        moving = null;
        threat = null;
        var ownerHealth = GetComponent<CharacterHealth>();
        if (ownerHealth != null)
            foreach (var layer in layers)
                ownerHealth.RemoveBuff(layer.source);

        // 停用/回收时还原移速。
        if (prop != null && layers.Count > 0)
            prop.FearSpeed = 0f;
        layers.Clear();
    }

}
