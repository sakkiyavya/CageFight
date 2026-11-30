using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 巨化增益：体型（根物体缩放）与最大生命按比例增大，差值补齐为临时生命值
/// （层消失时临时生命同步扣除），并获得抗击退加成。
/// 基础：体型/最大生命 +7%、抗击退 +0.5；受局外“防御魔法等级”
/// （目标单位防御魔法等级，敌方取关卡配置、玩家取玩家成长）影响——每级额外 +0.7% 体型/生命、+0.1 抗击退。
/// 可无限叠加：每层独立计时、独立快照加成，总效果为各层比例相加（如 2 层 = 7% + 7% = 14%）。
/// 每获得一层巨化时，目标弹动一下并播放配置的获得音效（默认 Huge buff）。
/// </summary>
public class GiantBuff : BuffBase
{
    [Header("巨化数值")]
    [SerializeField, Min(0f)]
    private float basePercent = 0.07f;      // 基础体型/最大生命加成比例（7%）。
    [SerializeField, Min(0f)]
    private float levelPercent = 0.007f;    // 每级局外防御魔法等级额外加成比例（0.7%）。
    [SerializeField, Min(0f)]
    private float baseAntiRepel = 0.5f;     // 基础抗击退加成。
    [SerializeField, Min(0f)]
    private float levelAntiRepel = 0.1f;    // 每级局外防御魔法等级额外抗击退加成。
    [SerializeField, Min(0.1f)]
    private float duration = 10f;           // 每层持续时间秒。

    [SerializeField] internal Material growthMaterial;

    [Header("获得表现：弹动")]
    [SerializeField, Min(0.01f)]
    private float bounceDuration = 0.3f;    // 弹动持续秒。
    [SerializeField, Min(0f)]
    private float bounceAmount = 0.2f;      // 弹动最大缩放增幅。

    [Header("获得音效")]
    [SerializeField, ResourceKey(typeof(AudioClip))]
    private string buffSoundKey = ""; // 获得巨化音效键（已关闭；恢复填回 "Huge buff"）。
    [SerializeField, Range(0f, 1f)]
    private float buffSoundVolume = 1f;     // 获得音效音量。
    [SerializeField, Range(0, 256)]
    private int buffSoundPriority = 32;     // 获得音效优先级（越小越高）。

    public override float buffSustainTime => duration;
    public override bool isDeBuff => false;

    /// <summary>每层持续时间，供层管理器读取。</summary>
    public float Duration => duration;
    /// <summary>弹动持续秒，供层管理器读取。</summary>
    public float BounceDuration => bounceDuration;
    /// <summary>弹动最大缩放增幅，供层管理器读取。</summary>
    public float BounceAmount => bounceAmount;
    /// <summary>获得音效资源键，供层管理器读取。</summary>
    public string BuffSoundKey => buffSoundKey;
    /// <summary>获得音效音量，供层管理器读取。</summary>
    public float BuffSoundVolume => buffSoundVolume;
    /// <summary>获得音效优先级，供层管理器读取。</summary>
    public int BuffSoundPriority => buffSoundPriority;

    #region Buff 生命周期
    /// <summary>
    /// 叠加一层巨化；不设层数上限，每层独立计时与快照加成。
    /// </summary>
    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop == null || prop.isDead)
            return false;

        GiantState state = prop.GetComponent<GiantState>();
        if (state == null)
            state = prop.gameObject.AddComponent<GiantState>();

        return state.AddLayer(this);
    }

    /// <summary>
    /// 从层管理器移除由当前实例施加的一层巨化。
    /// </summary>
    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        GiantState state = prop.GetComponent<GiantState>();
        return state != null && state.RemoveLayer(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
    #endregion

    #region 内部辅助
    /// <summary>
    /// 计算单层体型/最大生命加成比例：基础 7% + 目标单位防御魔法等级 × 0.7%。
    /// （敌方单位等级取关卡配置，玩家单位等级取玩家成长。）
    /// </summary>
    public float GetTotalPercent(GameObjectProperty prop)
    {
        return basePercent + GetDefenseMagicLevel(prop) * levelPercent;
    }

    /// <summary>
    /// 计算单层抗击退加成：基础 0.5 + 目标单位防御魔法等级 × 0.1。
    /// </summary>
    public float GetTotalAntiRepel(GameObjectProperty prop)
    {
        return baseAntiRepel + GetDefenseMagicLevel(prop) * levelAntiRepel;
    }

    private int GetDefenseMagicLevel(GameObjectProperty prop)
    {
        return prop != null ? prop.defenseMagicLevel : 1;
    }
    #endregion
}

/// <summary>
/// 目标身上的巨化层管理器：无限叠加、每层独立到期，总加成按各层比例相加；
/// 每层加入时补齐的临时生命值在对应层消失时同步扣除；
/// 每获得一层时执行一次弹动表现并播放获得音效。
/// </summary>
internal class GiantState : MonoBehaviour
{
    /// <summary>单层巨化快照，施加瞬间锁定加成与临时生命。</summary>
    private struct Layer
    {
        public GiantBuff source;    // 施加该层的实例，用于取消时匹配。
        public float percent;       // 本层快照的体型/生命加成比例。
        public float antiBonus;     // 本层快照的抗击退加成。
        public int tempHp;          // 本层加入时补齐的临时生命值，本层消失时扣除。
        public float expireTime;    // 本层到期时间。
    }

    private readonly List<Layer> layers = new List<Layer>();

    private GameObjectProperty prop;
    private CharacterHealth health;
    private float baseAntiRepel;              // 首层施加时快照的基础抗击退。

    private AudioSource soundAudio;           // 获得音效音频源（首层施加时解析）。
    private Vector2 shown = Vector2.one, from = Vector2.one;
    private float destination = 1f, motionStart, motionDuration, overshoot;
    private bool growing, moving;
    private SpriteRenderer body, wave;
    private Sprite plantedPose, currentAnimationPose;
    private Vector3 plantedAt;
    private bool holdingPose;
    private MaterialPropertyBlock properties;
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly int Wave = Shader.PropertyToID("_Wave");
    private string soundKey = "";   // 巨化获得音效键（已按需求关闭；恢复播放时填回 "Huge buff"）。
    private float soundVolume = 1f;
    private int soundPriority = 32;
    private bool warnedMissingSound;          // 是否已输出过获得音效缺失警告（一次性）。

    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
    }

    /// <summary>
    /// 解析获得音效音频源：优先复用对象上的 AudioSource，没有则新建一个
    /// （仅首次生成时创建一次，不属于热路径）。
    /// </summary>
    private void ResolveSoundAudio()
    {
        if (soundAudio != null)
            return;

        soundAudio = GetComponent<AudioSource>();
        if (soundAudio == null)
        {
            soundAudio = gameObject.AddComponent<AudioSource>();
            soundAudio.playOnAwake = false;
            soundAudio.spatialBlend = 0f;
        }
    }

    /// <summary>
    /// 无限叠加一层巨化：重算最大生命并补齐差值临时生命，累加抗击退与体型，
    /// 然后执行一次弹动；获得音效仅在首层施加时播放，后续叠加不触发。
    /// </summary>
    public bool AddLayer(GiantBuff source)
    {
        if (source == null || prop == null)
            return false;

        enabled = true;

        bool isFirstLayer = layers.Count == 0;
        if (isFirstLayer)
        {
            baseAntiRepel = prop.antiRepel;
            soundKey = source.BuffSoundKey;
            soundVolume = source.BuffSoundVolume;
            soundPriority = source.BuffSoundPriority;
            if (!string.IsNullOrEmpty(soundKey)) ResolveSoundAudio();
        }

        int prevMax = prop.maxHp;
        float percent = source.GetTotalPercent(prop);

        var layer = new Layer
        {
            source = source,
            percent = percent,
            antiBonus = source.GetTotalAntiRepel(prop),
            tempHp = 0,
            expireTime = Time.time + source.Duration,
        };
        prop.GiantHealth += percent;
        int gain = Mathf.Max(0, prop.maxHp - prevMax);
        layer.tempHp = gain;
        layers.Add(layer);

        ApplyToProp(gain);
        if (isFirstLayer)
            PlayBuffSound();
        if (source.growthMaterial && !wave)
        {
            body = GetComponent<SpriteRenderer>();
            if (!body) body = GetComponentInChildren<SpriteRenderer>();
            if (body)
            {
                plantedPose = prop.giantBracePose;
                if (!plantedPose && body.TryGetComponent<StageTexture>(out var texture) && ResourceManager.Instance && !string.IsNullOrEmpty(texture.spriteKey))
                    plantedPose = ResourceManager.Instance.GetSprite(texture.spriteKey);
                var node = new GameObject("Giant growth");
                node.transform.SetParent(body.transform,false);
                wave = node.AddComponent<SpriteRenderer>();
                wave.sharedMaterial = source.growthMaterial;
                wave.enabled = false;
                properties = new MaterialPropertyBlock();
            }
        }
        StartMotion(true, Mathf.Max(.18f,source.BounceDuration), Mathf.Min(.055f,source.BounceAmount * .22f));
        return true;
    }

    /// <summary>
    /// 移除由指定实例施加的一层巨化，用于 Buff 取消流程。
    /// </summary>
    public bool RemoveLayer(GiantBuff source)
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

    private void LateUpdate()
    {
        if (moving)
        {
            float t = Mathf.Clamp01((Time.time-motionStart)/motionDuration);
            UpdatePlantedPose(t);
            if (growing)
            {
                // Width loads first at the foot pivot, then height rises above the final pose once.
                float shoulder = Mathf.SmoothStep(0f,1f,t/.66f);
                float rise = Mathf.SmoothStep(0f,1f,(t-.14f)/.52f);
                float settle = Mathf.SmoothStep(0f,1f,(t-.66f)/.34f);
                shown.x = Mathf.Lerp(from.x,destination+overshoot*.55f,shoulder)-overshoot*.55f*settle;
                shown.y = Mathf.Lerp(from.y,destination+overshoot,rise)-overshoot*settle;
                DrawWave(t);
            }
            else shown = Vector2.Lerp(from,Vector2.one*destination,Mathf.SmoothStep(0,1,t));
            if (t >= 1f)
            {
                shown = Vector2.one*destination;
                moving = false;
                if (wave) wave.enabled = false;
            }
        }
        prop.SetGiantSize(shown.x, shown.y);
        if (!moving && layers.Count == 0) enabled = false;
    }

    private void Update()
    {
        // 倒序清理到期层；全部到期后本管理器会停用并还原效果。
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (Time.time >= layers[i].expireTime)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        Layer layer = layers[index];
        layers.RemoveAt(index);
        bool stillRegistered = false;
        foreach (var remaining in layers)
            if (remaining.source == layer.source) { stillRegistered = true; break; }
        if (!stillRegistered) health.RemoveBuff(layer.source);

        prop.GiantHealth = TotalPercent();
        // 本层消失：扣除其补齐的临时生命。
        ApplyToProp(-layer.tempHp);

        StartMotion(false,.20f,0f);
    }

    /// <summary>
    /// 将当前全部层的比例求和后应用到最大生命、临时生命、抗击退与体型。
    /// </summary>
    private void ApplyToProp(int hpDelta)
    {
        prop.antiRepel = Mathf.Max(0f, baseAntiRepel + TotalAnti());
        health.SetHpKeepDeadState(prop.currentHp + hpDelta);
    }

    /// <summary>
    /// 播放获得巨化音效；资源键或片段缺失时输出一次性警告，避免静默失败。
    /// </summary>
    private void PlayBuffSound()
    {
        if (soundAudio == null || prop == null ||
            AudioManager.Instance == null || ResourceManager.Instance == null ||
            string.IsNullOrEmpty(soundKey))
            return;

        AudioClip clip = ResourceManager.Instance.GetAudio(soundKey);
        if (clip == null)
        {
            if (!warnedMissingSound)
            {
                warnedMissingSound = true;
                Debug.LogWarning($"[GiantBuff] 音频资源 {soundKey} 未加载，获得音效无法播放。", this);
            }
            return;
        }

        soundAudio.clip = clip;
        soundAudio.volume = soundVolume;
        soundAudio.priority = soundPriority;
        AudioManager.Instance.PlayEffectAt(
            soundAudio,
            (uint)soundPriority,
            prop.transform);
    }

    private void StartMotion(bool adding, float seconds, float extra)
    {
        ReleasePose();
        if (body && plantedPose && !prop.isAttack && !prop.isDead && !prop.isRepel)
        {
            plantedAt = transform.position;
            currentAnimationPose = body.sprite;
            holdingPose = true;
        }
        from = shown;
        destination = 1f + prop.GiantHealth;
        growing = adding;
        moving = true;
        motionStart = Time.time;
        motionDuration = seconds;
        overshoot = extra;
        if (wave) wave.enabled = false;
    }

    // Hold a grounded cel during the size change while the unit is standing still.
    // Combat and locomotion keep their animation events and take visual priority.
    private void UpdatePlantedPose(float t)
    {
        if (!holdingPose) return;
        if (!body || t >= 1f || prop.isAttack || prop.isDead || prop.isRepel ||
            (transform.position-plantedAt).sqrMagnitude > .0001f)
        {
            ReleasePose();
            return;
        }
        if (body.sprite != plantedPose) currentAnimationPose = body.sprite;
        body.sprite = plantedPose;
    }

    private void ReleasePose()
    {
        if (holdingPose && body && body.sprite == plantedPose && currentAnimationPose)
            body.sprite = currentAnimationPose;
        holdingPose = false;
    }

    private void DrawWave(float t)
    {
        if (!wave) return;
        wave.enabled = body && body.enabled && !body.forceRenderingOff && body.sprite && !prop.isDead;
        if (!wave.enabled) return;
        var sprite = body.sprite;
        Bounds b = sprite.bounds;
        float bottom = body.flipY ? -b.max.y : b.min.y;
        properties.SetVector(Wave,new Vector4(bottom,1f/Mathf.Max(.001f,b.size.y),t,body.flipX ? -b.center.x : b.center.x));
        properties.SetTexture(MainTex,sprite.texture);
        wave.sprite = sprite;
        wave.flipX = body.flipX;
        wave.flipY = body.flipY;
        wave.sortingLayerID = body.sortingLayerID;
        wave.sortingOrder = body.sortingOrder+1;
        wave.SetPropertyBlock(properties);
    }

    private float TotalPercent()
    {
        float total = 0f;
        for (int i = 0; i < layers.Count; i++)
            total += layers[i].percent;
        return total;
    }

    private float TotalAnti()
    {
        float total = 0f;
        for (int i = 0; i < layers.Count; i++)
            total += layers[i].antiBonus;
        return total;
    }

    private void OnDisable()
    {
        var ownerHealth = GetComponent<CharacterHealth>();
        if (ownerHealth != null)
            foreach (var layer in layers)
                ownerHealth.RemoveBuff(layer.source);

        if (wave) wave.enabled = false;
        ReleasePose();
        moving = false;
        shown = from = Vector2.one;
        destination = 1f;
        if (prop) prop.SetGiantSize(1f,1f);
        RestoreEverything();
    }

    /// <summary>
    /// 还原基础最大生命、抗击退与体型，并清空层列表。
    /// </summary>
    private void RestoreEverything()
    {
        if (prop != null && layers.Count > 0)
        {
            prop.GiantHealth = 0f;
            health.SetHpKeepDeadState(prop.currentHp);
            prop.antiRepel = baseAntiRepel;
        }

        layers.Clear();
    }
}
