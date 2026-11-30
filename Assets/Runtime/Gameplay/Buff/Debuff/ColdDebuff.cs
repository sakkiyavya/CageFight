using System.Collections.Generic;
using UnityEngine;

public class ColdDebuff : BuffBase
{
    [Min(0.1f)]
    public float duration = 5f;

    [SerializeField] private Material frostMaterial;
    [SerializeField] private Material shellMaterial;
    private double fieldExpiry;

    internal void ApplyFieldPulse(CharacterHealth target, double expiresAt)
    {
        double previous = fieldExpiry;
        fieldExpiry = expiresAt;
        try { target.ApplyBuff(this); }
        finally { fieldExpiry = previous; }
    }

    [Header("获得音效（仅首次施加触发，叠加不触发）")]
    [SerializeField, ResourceKey(typeof(AudioClip))]
    private string buffSoundKey = ""; // 首次获得寒冷音效键（已关闭；恢复填回 "Cold dbuff"）。
    [SerializeField, Range(0f, 1f)]
    private float buffSoundVolume = 1f;         // 获得音效音量。
    [SerializeField, Range(0, 256)]
    private int buffSoundPriority = 32;         // 获得音效优先级（越小越高）。

    public override float buffSustainTime => duration;
    public override bool isDeBuff => true;

    /// <summary>获得音效资源键，供层管理器读取。</summary>
    public string BuffSoundKey => buffSoundKey;
    /// <summary>获得音效音量，供层管理器读取。</summary>
    public float BuffSoundVolume => buffSoundVolume;
    /// <summary>获得音效优先级，供层管理器读取。</summary>
    public int BuffSoundPriority => buffSoundPriority;

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        ColdState state = prop.GetComponent<ColdState>();

        if (state == null)
            state = prop.gameObject.AddComponent<ColdState>();

        double expiresAt = fieldExpiry > 0 ? fieldExpiry : Time.timeAsDouble + duration;
        state.AddLayer(this, expiresAt, frostMaterial, shellMaterial);
        return true;
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        ColdState state = prop.GetComponent<ColdState>();

        return state != null && state.RemoveLayer(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
}

class ColdState : MonoBehaviour
{
    private struct ColdLayer
    {
        public ColdDebuff source;
        public double expireTime;
        public bool painted;
    }

    private const float SlowPerLayer = 0.07f;
    private const float ColorPerLayer = 0.1f;
    private const float MinimumSpeed = 0.1f;
    private const int FreezeLayers = 10;    // 冻结所需寒冷层数（10 层触发）。

    private static readonly Color ColdColor =
        new Color(0.1f, 0.85f, 1f, 1f);

    private readonly List<ColdLayer> layers =
        new List<ColdLayer>();

    private GameObjectProperty prop;
    private CharacterHealth health;
    private Animator animator;

    private SpriteRenderer[] renderers;
    private Color[] originalColors;

    private IceCoatingVisual coating;
    private int paintedLayers;
    private bool dirty, frozen, tintedByCold;
    private AudioSource soundAudio;            // 获得音效音频源（首层施加时解析）。
    private string soundKey = "";   // 寒冷获得音效键（已按需求关闭；恢复播放时填回 "Cold dbuff"）。
    private float soundVolume = 1f;
    private int soundPriority = 32;
    private bool warnedMissingSound;           // 是否已输出过获得音效缺失警告（一次性）。

    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
        animator = GetComponent<Animator>();

        renderers =
            GetComponentsInChildren<SpriteRenderer>(true);

        originalColors = new Color[renderers.Length];

        for (int i = 0; i < renderers.Length; i++)
            originalColors[i] = renderers[i].color;
    }

    /// <summary>
    /// 解析获得音效音频源：优先复用对象上的 AudioSource，没有则新建一个。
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

    public void AddLayer(
        ColdDebuff source,
        double expiresAt, Material frostMaterial, Material shellMaterial)
    {
        enabled = true;

        bool isFirstLayer = layers.Count == 0;
        if (isFirstLayer)
        {
            soundKey = source.BuffSoundKey;
            soundVolume = source.BuffSoundVolume;
            soundPriority = source.BuffSoundPriority;
            if (!string.IsNullOrEmpty(soundKey)) ResolveSoundAudio();
        }

        bool painted = frostMaterial && shellMaterial;
        if (painted && !coating)
        {
            if (!TryGetComponent(out coating)) coating = gameObject.AddComponent<IceCoatingVisual>();
            coating.Prepare(frostMaterial, shellMaterial);
        }
        if (painted) paintedLayers++;
        layers.Add(new ColdLayer
        {
            source = source,
            expireTime = expiresAt,
            painted = painted
        });

        if (painted) dirty = true;
        else UpdateState();

        if (isFirstLayer)
            PlayBuffSound();
    }

    /// <summary>
    /// 播放首次获得寒冷音效；资源键或片段缺失时输出一次性警告，避免静默失败。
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
                Debug.LogWarning($"[ColdDebuff] 音频资源 {soundKey} 未加载，获得音效无法播放。", this);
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

    public bool RemoveLayer(ColdDebuff source)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            if (layers[i].source != source)
                continue;

            RemoveAt(i);
            CommitLayers();
            return true;
        }

        return false;
    }

    // Apply incoming field pulses and natural expirations as one state transition.
    private void LateUpdate()
    {
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (Time.timeAsDouble + .00001 >= layers[i].expireTime)
                RemoveAt(i);
        }
        if (dirty) CommitLayers();
    }

    /// <summary>判断该来源是否仍有剩余层（多层同实例时，仅最后一层结束时注销登记）。</summary>
    private bool HasRemainingLayer(ColdDebuff source)
    {
        for (int i = 0; i < layers.Count; i++)
            if (layers[i].source == source)
                return true;
        return false;
    }

    private void RemoveAt(int index)
    {
        ColdDebuff source = layers[index].source;

        if (layers[index].painted) paintedLayers--;
        layers.RemoveAt(index);
        dirty = true;

        // 仅当该来源不再有剩余层时注销登记（多层同实例不得提前摘除）。
        if (health != null && source != null && !HasRemainingLayer(source))
            health.RemoveBuff(source);
    }

    private void CommitLayers()
    {
        dirty = false;
        UpdateState();
        if (layers.Count == 0)
            enabled = false;
    }

    private void UpdateState()
    {
        UpdateSpeed(layers.Count);
        UpdateColor();
        UpdateFreeze();
        if (coating && (paintedLayers > 0 || coating.enabled)) coating.SetState(paintedLayers, frozen);
    }

    private void UpdateSpeed(int newCount)
    {
        prop.ColdSpeed = GetMultiplier(newCount);
    }

    private float GetMultiplier(int count)
    {
        return Mathf.Max(
            MinimumSpeed,
            1f - SlowPerLayer * count
        );
    }

    private void UpdateColor()
    {
        float strength = Mathf.Clamp01((layers.Count - paintedLayers) * ColorPerLayer);
        if (strength <= 0f && !tintedByCold) return;
        tintedByCold = strength > 0f;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null)
                continue;

            Color color = Color.Lerp(
                originalColors[i],
                ColdColor,
                strength
            );

            color.a = originalColors[i].a;
            renderers[i].color = color;
        }
    }

    private void UpdateFreeze()
    {
        if (layers.Count >= FreezeLayers)
            Freeze();
        else
            Unfreeze();
    }

    private void Freeze()
    {
        if (frozen)
            return;

        frozen = true;
        prop.isAttack = false;

        if (animator != null)
            animator.SetBool("IsAtt", false);

        // 经共享控制锁冻结 AI/动画：与其他硬控（麻痹）引用计数协调，避免互相覆盖恢复值。
        GetFreezeLock().Lock();
    }

    private void Unfreeze()
    {
        if (!frozen)
            return;

        frozen = false;
        GetFreezeLock().Unlock();
    }

    /// <summary>取得单位上的共享控制锁；缺失时按 Buff 状态组件模式补挂。</summary>
    private UnitFreezeLock GetFreezeLock()
    {
        UnitFreezeLock freezeLock = GetComponent<UnitFreezeLock>();
        if (freezeLock == null)
            freezeLock = gameObject.AddComponent<UnitFreezeLock>();
        return freezeLock;
    }

    private void OnDisable()
    {
        var ownerHealth = GetComponent<CharacterHealth>();
        if (ownerHealth != null)
            foreach (var layer in layers)
                ownerHealth.RemoveBuff(layer.source);

        RestoreEverything();
    }

    private void RestoreEverything()
    {
        Unfreeze();

        if (prop != null && layers.Count > 0)
        {
            prop.ColdSpeed = 1f;
        }

        layers.Clear();
        paintedLayers = 0;
        dirty = false;
        if (coating && coating.enabled)
        {
            if (gameObject.activeInHierarchy) coating.SetState(0, false);
            else coating.enabled = false;
        }

        if (renderers == null || !tintedByCold) return;
        tintedByCold = false;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].color = originalColors[i];
        }
    }
}