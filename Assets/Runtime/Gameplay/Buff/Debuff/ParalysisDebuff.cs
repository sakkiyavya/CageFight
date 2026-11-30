using System.Collections.Generic;
using UnityEngine;

public class ParalysisDebuff : BuffBase
{
    [SerializeField] private Material contactAtlas;
    [SerializeField] private Material rimMaterial;

    public override float buffSustainTime => 0.5f;
    public override bool isDeBuff => true;

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop == null || prop.isDead)
            return false;

        ParalysisState state =
            prop.GetComponent<ParalysisState>();

        if (state == null)
        {
            state =
                prop.gameObject.AddComponent<ParalysisState>();
        }

        state.Apply(this, buffSustainTime, contactAtlas, rimMaterial);
        return true;
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        ParalysisState state =
            prop.GetComponent<ParalysisState>();

        if (state == null)
            return false;

        return state.RemoveSource(this);
    }
}

class ParalysisState : MonoBehaviour
{
    private const float FlashInterval = 0.06f;
    private const string ParalysisSoundKey = ""; // 麻痹触发音效键（已按需求关闭；恢复播放时填回 "paralysed dbuff"）。
    private const float SoundVolume = 1f;
    private const int SoundPriority = 32;

    private struct Source
    {
        public ParalysisDebuff buff;
        public double expiry;
        public bool statue;
    }

    private readonly List<Source> sources = new List<Source>(2);
    private GameObjectProperty prop;
    private CharacterHealth health;
    private UnitFreezeLock control;
    private Rigidbody2D body;
    private SpriteRenderer targetSprite;
    private BoxCollider2D hitBox;
    private SpriteRenderer[] renderers;
    private Color[] originalColors;
    private StatueContactVisual contact;
    private bool active, tinting;
    internal Vector3 ContactPoint => contact != null ? contact.ContactPoint : transform.position;
    private AudioSource soundAudio;                    // 触发音效音频源（首次麻痹时解析）。
    private bool warnedMissingSound;                   // 是否已输出过音效缺失警告（一次性）。

    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
        body = GetComponent<Rigidbody2D>();

        if (!TryGetComponent(out targetSprite)) targetSprite = GetComponentInChildren<SpriteRenderer>();
        hitBox = GetComponent<BoxCollider2D>();
        renderers = GetComponentsInChildren<SpriteRenderer>(true);
        originalColors = new Color[renderers.Length];
    }

    private int FindSource(ParalysisDebuff source)
    {
        for (int i = 0; i < sources.Count; i++)
            if (sources[i].buff == source) return i;
        return -1;
    }

    public void Apply(ParalysisDebuff source, float duration, Material atlas, Material outline)
    {
        enabled = true;
        bool painted = atlas && outline;
        var entry = new Source { buff = source, expiry = Time.timeAsDouble + duration, statue = painted };
        int index = FindSource(source);
        if (index < 0) sources.Add(entry);
        else sources[index] = entry;

        if (!active)
        {
            active = true;
            if (!control && !TryGetComponent(out control)) control = gameObject.AddComponent<UnitFreezeLock>();
            control.Lock();
            StopBody();
            if (!string.IsNullOrEmpty(ParalysisSoundKey))
            {
                ResolveSoundAudio();
                PlayBuffSound();
            }
        }
        if (painted && targetSprite)
        {
            RestoreColors();
            if (contact == null) contact = new StatueContactVisual(targetSprite, hitBox, atlas, outline);
            contact.Strike();
        }
    }

    private void Update()
    {
        if (!active) return;
        if (prop.isDead) { enabled = false; return; }
        bool statue = false;
        double now = Time.timeAsDouble;
        for (int i = sources.Count - 1; i >= 0; i--)
        {
            if (sources[i].expiry <= now + .000001) RemoveAt(i);
            else statue |= sources[i].statue;
        }
        if (sources.Count == 0) { enabled = false; return; }
        StopBody();
        if (statue) contact?.Draw();
        else
        {
            contact?.Hide();
            UpdateFlash();
        }
    }

    private void StopBody()
    {
        if (body == null)
            return;

        body.velocity = Vector2.zero;
        body.angularVelocity = 0f;
    }

    private void UpdateFlash()
    {
        if (!tinting)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i]) originalColors[i] = renderers[i].color;
            tinting = true;
        }
        bool showWhite =
            Mathf.FloorToInt(
                Time.time / FlashInterval
            ) % 2 == 0;

        Color flashColor =
            showWhite ? Color.white : Color.black;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null)
                continue;

            flashColor.a = originalColors[i].a;
            renderers[i].color = flashColor;
        }
    }

    /// <summary>
    /// 解析触发音效音频源：优先复用对象上的 AudioSource，没有则新建一个。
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
    /// 播放麻痹触发音效“paralysed dbuff”；资源键或片段缺失时输出一次性警告，避免静默失败。
    /// </summary>
    private void PlayBuffSound()
    {
        if (soundAudio == null || prop == null ||
            AudioManager.Instance == null || ResourceManager.Instance == null ||
            string.IsNullOrEmpty(ParalysisSoundKey))
            return;

        // 与 AudioPlayer 相同的镜头剔除：声源水平距离超出正交视野 + 半屏宽时不请求播放，
        // 避免镜头外战斗的触发音效（2D 无距离衰减）在任意位置持续可闻。
        Camera cam = AudioManager.Instance.MainCamera;
        if (cam != null)
        {
            float halfWidth = cam.orthographicSize * cam.aspect;
            float dx = Mathf.Abs(prop.transform.position.x - cam.transform.position.x);
            if (dx >= halfWidth * 1.5f)
                return;
        }

        AudioClip clip = ResourceManager.Instance.GetAudio(ParalysisSoundKey);
        if (clip == null)
        {
            if (!warnedMissingSound)
            {
                warnedMissingSound = true;
                Debug.LogWarning($"[ParalysisDebuff] 音频资源 {ParalysisSoundKey} 未加载，麻痹触发音效无法播放。", this);
            }
            return;
        }

        soundAudio.clip = clip;
        soundAudio.volume = SoundVolume;
        soundAudio.priority = SoundPriority;
        AudioManager.Instance.PlayEffectAt(
            soundAudio,
            (uint)SoundPriority,
            prop.transform);
    }

    private void RemoveAt(int i)
    {
        if (health && sources[i].buff) health.RemoveBuff(sources[i].buff);
        sources.RemoveAt(i);
    }

    public bool RemoveSource(ParalysisDebuff source)
    {
        int index = FindSource(source);
        if (index < 0) return false;
        RemoveAt(index);
        if (sources.Count == 0) enabled = false;
        else if (source && !HasStatue()) contact?.Hide();
        return true;
    }

    private bool HasStatue()
    {
        foreach (var source in sources) if (source.statue) return true;
        return false;
    }

    private void RestoreColors()
    {
        if (!tinting) return;
        tinting = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].color =
                    originalColors[i];
        }
    }

    private void OnDisable()
    {
        if (!active) return;
        active = false;
        if (control) control.Unlock();
        for (int i = sources.Count - 1; i >= 0; i--) RemoveAt(i);
        RestoreColors();
        contact?.Hide();
    }

    private void OnDestroy() => contact?.Dispose();
}
