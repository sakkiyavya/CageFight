using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 坚毅：格挡类增益 Buff。每层代表一次格挡机会（可无限叠加），
/// 目标受到伤害时消耗一层：本次伤害变为 1 点且完全免疫击退。
/// 层默认不被时间消耗（duration 为 0 时永久存在，直到被伤害消耗殆尽）；
/// 配置 duration &gt; 0 时层也会随时间逐层到期。
/// 无等级成长、无音效。
/// 视觉：目标图像重心 y 轴上方 1 格处出现一个棱形透明白色呼吸护盾
/// （贴图直接使用 UnitVisualFollower 预制体自带图片，不再按资源键解析），每叠加一层按配置比例变大。
/// 仅新增本脚本即可生效，不改动任何既有脚本。
/// </summary>
public class ResoluteBuff : BuffBase
{
    [Header("坚毅数值")]
    [SerializeField, Min(0f)]
    private float duration = 0f;        // 每层持续秒；0 = 永久（只被伤害消耗）。

    [Header("棱形护盾视觉")]
    [SerializeField, ResourceKey(typeof(GameObject)), Tooltip("护盾视觉预制体资源键（UnitVisualFollower，池化生成）")]
    private string shieldVisualPrefabKey = "UnitVisualFollower";
    [SerializeField, Min(0f)]
    private float shieldHeight = 1f;    // 护盾相对图像重心 y 轴上的偏移（默认 1 格）。
    [SerializeField, Min(0.01f)]
    private float baseScale = 1f;       // 单层护盾的基础缩放。
    [SerializeField, Min(0f)]
    private float growPerLayer = 0.2f;  // 每多叠加一层，护盾缩放的累加增幅（如 2 层 = 1 + 0.2）。
    [SerializeField, Min(0f)]
    private float breathSpeed = 2f;     // 护盾透明度呼吸频率（每秒周期数）。
    [SerializeField, Range(0f, 1f)]
    private float breathMinAlpha = 0.35f; // 呼吸透明度下限。
    [SerializeField, Range(0f, 1f)]
    private float breathMaxAlpha = 0.65f; // 呼吸透明度上限。

    public override float buffSustainTime => duration > 0f ? duration : 9999f;
    public override bool isDeBuff => false;

    /// <summary>每层持续秒（0 = 永久），供层管理器读取。</summary>
    public float Duration => duration;
    /// <summary>护盾视觉预制体资源键，供层管理器读取。</summary>
    public string ShieldVisualPrefabKey => shieldVisualPrefabKey;

    /// <summary>供运行时创建/配置实例时设置每层持续秒（0 = 永久，只被伤害消耗）。</summary>
    public void SetDuration(float seconds)
    {
        duration = Mathf.Max(0f, seconds);
    }

    /// <summary>护盾 y 偏移，供层管理器读取。</summary>
    public float ShieldHeight => shieldHeight;    /// <summary>单层护盾基础缩放，供层管理器读取。</summary>
    public float BaseScale => baseScale;
    /// <summary>每层护盾缩放增幅，供层管理器读取。</summary>
    public float GrowPerLayer => growPerLayer;
    /// <summary>呼吸频率，供层管理器读取。</summary>
    public float BreathSpeed => breathSpeed;
    /// <summary>呼吸透明度下限，供层管理器读取。</summary>
    public float BreathMinAlpha => breathMinAlpha;
    /// <summary>呼吸透明度上限，供层管理器读取。</summary>
    public float BreathMaxAlpha => breathMaxAlpha;

    #region Buff 生命周期
    /// <summary>
    /// 叠加一层坚毅；不设层数上限。
    /// </summary>
    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop == null || prop.isDead)
            return false;

        ResoluteState state = prop.GetComponent<ResoluteState>();
        if (state == null)
            state = prop.gameObject.AddComponent<ResoluteState>();

        return state.AddLayer(this);
    }

    /// <summary>
    /// 从层管理器移除由当前实例施加的一层坚毅。
    /// </summary>
    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        ResoluteState state = prop.GetComponent<ResoluteState>();
        return state != null && state.RemoveLayer(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
    #endregion
}

/// <summary>
/// 目标身上的坚毅层管理器：层数即剩余格挡次数（写入 prop.blockHits，
/// 由 CharacterHealth 受伤时消耗），驱动棱形透明白色呼吸护盾视觉，
/// 护盾缩放随层数累加变大。
/// </summary>
internal class ResoluteState : MonoBehaviour
{
    /// <summary>单层坚毅快照。</summary>
    private class Layer
    {
        public ResoluteBuff source;     // 施加该层的实例，用于取消时匹配。
        public float expireTime;        // 到期时间（duration 为 0 时不会到期）。
    }

    private readonly List<Layer> layers = new List<Layer>();

    private GameObjectProperty prop;
    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
    }

    /// <summary>
    /// 无限叠加一层坚毅：格挡次数 +1。每次施加都核对/创建护盾并刷新贴图——
    /// 资源晚加载或贴图被替换时，在下一次施加即自愈，不会永久停留在旧图/空图。
    /// </summary>
    public bool AddLayer(ResoluteBuff source)
    {
        if (source == null || prop == null)
            return false;

        RemoveSpentLayers();
        enabled = true;

        layers.Add(new Layer
        {
            source = source,
            expireTime = source.Duration > 0f ? Time.time + source.Duration : float.PositiveInfinity,
        });

        prop.blockHits++;
        return true;
    }

    /// <summary>
    /// 移除由指定实例施加的一层，用于 Buff 取消流程。
    /// </summary>
    public bool RemoveLayer(ResoluteBuff source)
    {
        RemoveSpentLayers();
        for (int i = 0; i < layers.Count; i++)
        {
            if (layers[i].source != source)
                continue;

            RemoveAt(i, true);
            return true;
        }

        return false;
    }

    private void Update()
    {
        // 同一帧既受击又到期时，先结清已消耗的层，避免到期逻辑再扣一次。
        RemoveSpentLayers();
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (Time.time >= layers[i].expireTime)
                RemoveAt(i, true);
        }
    }

    private void RemoveSpentLayers()
    {
        if (!prop) return;
        while (layers.Count > prop.blockHits)
        {
            if (TryGetComponent<StatusEngravings>(out var marks)) marks.Pulse(StatusEngravings.Mark.Guard);
            RemoveAt(0, false);
        }
    }

    private void RemoveAt(int index, bool decrementBlock)
    {
        var layer = layers[index];
        layers.RemoveAt(index);
        if (!layers.Exists(remaining => remaining.source == layer.source))
            GetComponent<CharacterHealth>()?.RemoveBuff(layer.source);

        if (prop != null && decrementBlock)
            prop.blockHits = Mathf.Max(0, prop.blockHits - 1);

        if (layers.Count == 0) enabled = false;
    }

    private void OnDisable()
    {
        var ownerHealth = GetComponent<CharacterHealth>();
        if (ownerHealth != null)
            foreach (var layer in layers)
                ownerHealth.RemoveBuff(layer.source);

        if (prop != null)
            prop.blockHits = Mathf.Max(0, prop.blockHits - layers.Count);
        layers.Clear();
    }
}
