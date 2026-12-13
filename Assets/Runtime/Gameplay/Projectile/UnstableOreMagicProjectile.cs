using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Unstable ore Magic 抛射法术执行器（直伤类）：
/// - 抛射：从施法点沿弧线（ArcHeight）飞向落点，抛射期间显示弹幕素材（矿石贴图）；
/// - 落地：隐藏弹幕素材，播放爆炸动画（复用 "Unstable ore" 动画，事件链：
///   PlayExplosionAudio → DealExplosionDamage → FinishExplosion），
///   对落点半径内敌方造成直伤与击退（经 DamageComputor 完整结算）。
/// - 使用玩家总等级缩放爆炸伤害。
/// 实现 IEngineerAimedSpellInstance，由 EngineerSpellCaster 以对象池方式生成并初始化。
/// </summary>
[RequireComponent(typeof(Animator))]
public sealed class UnstableOreMagicProjectile : InterceptableFlight, IEngineerAimedSpellInstance, ISpellWarningArea, IActiveSpellWarning
{
    protected override int? FlightSide => initialized && !finished && !exploding ? casterSide : (int?)null;

    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(explosionRadius);

    [Header("直伤")]
    [SerializeField, Min(0)]
    private int baseDamage = 30;            // 基础伤害（等级跟随的基准）。
    [SerializeField]
    private float repel = 6f;               // 爆炸击退强度。
    [SerializeField]
    private DamageType damageType = DamageType.magic;

    [Header("抛射")]
    [SerializeField, Min(0f)]
    private float spinSpeed = 720f;         // 抛射期间自旋角速度（度/秒），与 Crowbar Magic 一致。

    [Header("爆炸")]
    [SerializeField, Min(0.1f)]
    private float explosionRadius = 2f;     // 爆炸伤害半径。
    [SerializeField]
    private LayerMask targetLayers = ~0;    // 参与爆炸判定的层。
    [SerializeField]
    private string explosionStateName = "Unstable ore"; // 爆炸动画状态名（与控制器一致）。
    [SerializeField, Min(0.01f)]
    private float fallbackExplosionDuration = 2f;       // 无动画/动画卡死时的兜底回收秒。

    [Header("音效")]
    [SerializeField]
    private AudioSource audioSource;        // 爆炸音效源（未配置时自动获取/创建）。
    [SerializeField, ResourceKey(typeof(AudioClip))]
    private string explosionAudioKey = "BOOM.LV.3"; // 爆炸音效资源键。

    private UnstableOreSpectacle spectacle;
    private Animator animator;
    private SpriteRenderer body;
    private Sprite flightSprite;            // 抛射飞行贴图（对象池复用后还原，防止爆炸帧残留）。

    private Vector3 start;                  // 抛射起点（施法点）。
    private Vector3 target;                 // 落点。
    private Quaternion launchRotation;      // 发射时的初始旋转（自旋基准）。
    private float elapsed;
    private float flightTime;
    private float arcHeight;
    private bool initialized;
    private bool exploding;
    private bool finished;
    private bool damageDealt;

    private int casterSide;                 // 施法者阵营（爆炸敌我判定）。
    private GameObject casterObject;        // 施法者对象（伤害归属）。

    private static readonly Collider2D[] hitBuffer = new Collider2D[32];   // 复用的爆炸扫描缓冲。
    private readonly HashSet<Component> damagedTargets = new HashSet<Component>(); // 本次爆炸已结算目标。
    private Coroutine fallbackRoutine;

    private void Awake()
    {
        spectacle = GetComponent<UnstableOreSpectacle>();
        animator = GetComponent<Animator>();
        body = GetComponent<SpriteRenderer>();
        if (body != null)
            flightSprite = body.sprite;
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;
            }
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        initialized = false;
        exploding = false;
        finished = false;
        damageDealt = false;
        damagedTargets.Clear();
        CancelFallback();
        if (body != null)
        {
            // 对象池复用：还原抛射飞行贴图（上次爆炸动画会残留爆炸帧）并恢复显示。
            body.sprite = flightSprite;
            body.enabled = true;
        }
        if (animator != null)
            animator.enabled = false;
    }

    /// <summary>
    /// 由 EngineerSpellCaster 调用：以施法者阵营与落点初始化抛射数据。
    /// </summary>
    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 landingPoint)
    {
        if (!caster || !definition || !IsPooled())
        {
            DisableInvalidInstance();
            return;
        }

        start = transform.position;
        target = landingPoint;
        launchRotation = transform.rotation;
        flightTime = Mathf.Max(0.01f, definition.FlightTime);
        arcHeight = definition.ArcHeight;
        elapsed = 0f;
        casterSide = caster.Side;
        casterObject = caster.gameObject;
        initialized = true;
        if (spectacle) spectacle.Begin(target, explosionRadius, body);
    }

    private void Update()
    {
        if (finished || !initialized || exploding)
            return;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / flightTime);

        // 抛射：直线插值 + 抛物线高度，并沿发射方向自旋（与 Crowbar Magic 一致）。
        transform.position = EngineerSpellCaster.ArcPoint(start, target, arcHeight, t);
        transform.rotation = launchRotation * Quaternion.Euler(0f, 0f, spinSpeed * elapsed);

        if (t < 1f)
            return;

        BeginExplosion();
    }

    /// <summary>
    /// 落地后由专用网格绘制蓄压和爆炸，Animator 只提供伤害与回收事件。
    /// 无 Animator 时直接结算并回收。
    /// </summary>
    private void BeginExplosion()
    {
        if (exploding)
            return;

        exploding = true;
        if (spectacle) spectacle.Touchdown();

        if (animator != null)
        {
            animator.enabled = true;
            animator.Rebind();
            if (!string.IsNullOrEmpty(explosionStateName))
                animator.Play(explosionStateName, 0, 0f);
            StartFallback(fallbackExplosionDuration);
        }
        else
        {
            if (body != null)
                body.enabled = false;
            DealExplosionDamage();
            Release();
        }
    }

    /// <summary>
    /// 爆炸动画伤害帧调用（动画事件）：对落点半径内敌方结算直伤与击退，并播放爆炸音效。
    /// </summary>
    public void DealExplosionDamage()
    {
        if (!exploding || damageDealt)
            return;

        damageDealt = true;
        if (spectacle) spectacle.Detonate();

        int count = Physics2D.OverlapCircleNonAlloc(
            transform.position, explosionRadius, hitBuffer, targetLayers);

        for (int i = 0; i < count; i++)
        {
            Collider2D hit = hitBuffer[i];
            if (hit == null)
                continue;

            ICollide collide = hit.GetComponent<ICollide>();
            Component component = collide as Component;
            if (collide == null || component == null)
                continue;

            if (!damagedTargets.Add(component))
                continue;

            GameObjectProperty prop = hit.GetComponent<GameObjectProperty>();
            if (prop == null || prop.isDead || prop.isUntargetable ||
                prop.side == casterSide)
                continue;

            Damage d = Damage.DefaultDamage;
            d.side = casterSide;
            d.source = casterObject;
            d.target = hit.gameObject;
            var info = UserGlobalInfo.Instance;
            d.initialDamage = info != null ? info.ScaleDamageByTotalLevel(baseDamage) : Mathf.Max(1, baseDamage);
            d.finalDamage = 0;
            d.type = damageType;
            d.repel = repel;
            d.collideDir = transform.position.x < hit.transform.position.x ? 1 : -1;
            collide.OnCollide(d);
        }

        PlayExplosionAudio();
    }

    /// <summary>
    /// 爆炸动画结束帧调用（动画事件）：回收本实例。
    /// </summary>
    public void FinishExplosion()
    {
        Release();
    }

    /// <summary>
    /// 爆炸动画音效帧调用（动画事件）：按资源键经 ResourceManager 取得片段后播放。
    /// </summary>
    public void PlayExplosionAudio()
    {
        // The shared clip also sends an early audio event. Fire the boom on the damage frame only.
        if (!damageDealt || audioSource == null || AudioManager.Instance == null ||
            ResourceManager.Instance == null || string.IsNullOrEmpty(explosionAudioKey))
            return;

        AudioClip clip = ResourceManager.Instance.GetAudio(explosionAudioKey);
        if (clip == null)
            return;

        audioSource.clip = clip;
        audioSource.volume = 1f;
        audioSource.priority = 32;
        AudioManager.Instance.PlayEffectAt(audioSource, 32, transform);
    }

    #region 内部辅助
    private bool IsPooled()
    {
        GameObjectPool pool = GameObjectPool.Instance;
        return pool != null && pool.GetPrefab(gameObject) != null;
    }

    private void Release()
    {
        if (finished)
            return;

        finished = true;
        initialized = false;
        CancelFallback();
        GameObjectPool pool = GameObjectPool.Instance;
        if (pool != null)
            pool.Release(gameObject);
        else
            DisableInvalidInstance();
    }

    private void StartFallback(float seconds)
    {
        CancelFallback();
        fallbackRoutine = StartCoroutine(FallbackRoutine(seconds));
    }

    private IEnumerator FallbackRoutine(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        fallbackRoutine = null;
        Release();
    }

    private void CancelFallback()
    {
        if (fallbackRoutine != null)
        {
            StopCoroutine(fallbackRoutine);
            fallbackRoutine = null;
        }
    }

    private void DisableInvalidInstance()
    {
        finished = true;
        initialized = false;
        Debug.LogError("[UnstableOreMagicProjectile] 必须由 GameObjectPool 生成。", this);
        gameObject.SetActive(false);
    }
    #endregion

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.flight = f.progress = Mathf.Clamp01(elapsed / flightTime);
        f.origin = start;
        f.area.center = target;
        // Touchdown starts a fuse. The animation event, not touchdown, resolves the hit.
        if (exploding) f.height = 0f;
        return initialized && !finished && !damageDealt;
    }
}
