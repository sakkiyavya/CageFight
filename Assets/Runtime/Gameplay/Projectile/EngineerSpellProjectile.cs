using UnityEngine;

[RequireComponent(typeof(DamageSource))]
/// <summary>由对象池复用的工程师抛射法术实例，命中数据继承施法工程师阵营。</summary>
public sealed class EngineerSpellProjectile : InterceptableFlight, IEngineerAimedSpellInstance, ISpellRangePreview, IActiveSpellWarning
{
    protected override int? FlightSide => initialized && !finished ? source.damage.side : (int?)null;

    public void SetWarningGeometry(EngineerController caster, Vector3 landing, ref SpellRangeGeometry area)
    {
        var hitbox = GetComponent<BoxCollider2D>();
        float reach = hitbox ? Vector2.Scale(hitbox.size, transform.lossyScale).magnitude * .5f : .5f;
        area = SpellRangeGeometry.Lane(caster.ShootPoint, landing, reach * 2f);
    }

    [SerializeField, Min(0)] private int damage = 20;
    [SerializeField] private float spinSpeed = 720f;
    [SerializeField] private float repel;
    [SerializeField] private DamageType damageType = DamageType.magic;
    [SerializeField] private Material feedbackMaterial;

    Vector3 start, target;
    Quaternion launchRotation;
    float elapsed, flightTime, arcHeight;
    bool finished, initialized;
    DamageSource source;
    PaintedSpellVisual artwork;
    float nextGlint;

    void Awake()
    {
        source = GetComponent<DamageSource>();
        TryGetComponent(out artwork);
        if (feedbackMaterial) source.DamagingHit += ShowImpact;
    }

    void OnDestroy()
    {
        if (source) source.DamagingHit -= ShowImpact;
    }

    void ShowImpact(Vector3 position)
    {
        if (initialized)
        {
            if (artwork) artwork.ProjectileContact(position, target - start);
            SpellImpactBatch.Show(SpellImpactStyle.Crowbar, position, target - start);
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        elapsed = 0f;
        finished = false;
        initialized = false;
    }

    /// <summary>重置池化状态，并以施法者阵营和落点初始化飞行数据。</summary>
    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 landingPoint)
    {
        if (!caster || !definition || !source || !TryGetPool(out _))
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
        nextGlint = 0f;
        SpellImpactBatch.Prepare(feedbackMaterial);

        source.damage.side = caster.Side;
        source.damage.source = caster.gameObject;
        source.damage.initialDamage = EngineerSpellCaster.ScaleDirectSpellDamage(caster.Side, damage);
        source.damage.finalDamage = 0;
        source.damage.target = null;
        source.damage.type = damageType;
        source.damage.repel = repel;
        source.target = null;
        source.Init();
        initialized = true;
        if (artwork) artwork.Begin(1.2f);
    }

    void Update()
    {
        if (finished || !initialized) return;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / flightTime);
        transform.position = EngineerSpellCaster.ArcPoint(start, target, arcHeight, t);
        transform.rotation = launchRotation * Quaternion.Euler(0f, 0f, spinSpeed * elapsed);
        if (feedbackMaterial && elapsed >= nextGlint && Time.deltaTime > 0)
        {
            nextGlint = elapsed + .05f;
            Vector3 tangent = spinSpeed >= 0 ? -transform.right : transform.right;
            SpellImpactBatch.Show(SpellImpactStyle.CrowbarTrail,
                transform.position + transform.up * .62f, tangent);
        }

        if (t < 1f) return;
        ReturnToPool();
    }

    bool TryGetPool(out GameObjectPool pool)
    {
        pool = GameObjectPool.Instance;
        return pool && pool.GetPrefab(gameObject);
    }

    void ReturnToPool()
    {
        if (finished) return;

        finished = true;
        initialized = false;
        if (TryGetPool(out GameObjectPool pool))
            pool.Release(gameObject);
        else
            DisableInvalidInstance();
    }

    void DisableInvalidInstance()
    {
        finished = true;
        initialized = false;
        Debug.LogError("[EngineerSpellProjectile] 必须由 GameObjectPool 生成。", this);
        gameObject.SetActive(false);
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.flight = f.progress = Mathf.Clamp01(elapsed / flightTime);
        f.origin = start;
        f.area.center = target;
        return initialized && !finished;
    }
}
