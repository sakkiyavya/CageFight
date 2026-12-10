using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(DamageSource))]
[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(Rigidbody2D))]
public class BOOMBroProjectile : InterceptableFlight
{
    internal override bool IsInFlight => !exploding && damageSource && damageSource.damage.source;
    protected override int? FlightSide => canBeIntercepted && IsInFlight ? damageSource.damage.side : (int?)null;

    [Header("飞行")]
    [SerializeField] private Sprite flightSprite;
    [SerializeField, Tooltip("无爆炸 Animator 的轻量弹幕，可用此图短暂呈现爆点。")]
    private Sprite impactSprite;
    [SerializeField] private float moveSpeed = 8f;
    [SerializeField] private float arriveDistance = 0.1f;

    [Header("爆炸")]
    [SerializeField] private bool canBeIntercepted = true;
    [SerializeField] private float explosionRadius = 2f;
    [SerializeField] private LayerMask targetLayers = ~0;
    [SerializeField] private Animator animator;
    [SerializeField] private string explosionStateName;
    [SerializeField, Min(0.01f)]
    private float fallbackExplosionDuration = 2f;

    [Header("音效")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip explosionAudio;

    private BOOMBroAttackVisual attackVisual;
    private DamageSource damageSource;
    private SpriteRenderer spriteRenderer;
    private Rigidbody2D body;
    private Collider2D[] projectileColliders;

    private readonly List<Collider2D> hits = new List<Collider2D>(32);

    private readonly HashSet<Component> damagedTargets =
        new HashSet<Component>();

    [SerializeField, Min(0f)] private float maxArcHeight;
    private Vector3 launchPoint;
    private Vector3 targetPoint;
    private float arcHeight, flightDuration, flightElapsed;
    private bool lobbed;
    private bool initialized;
    private bool exploding;
    private bool damageDealt;
    private bool deflected;
    private Coroutine fallbackReleaseRoutine;

    private void Awake()
    {
        TryGetComponent(out attackVisual);
        damageSource = GetComponent<DamageSource>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        body = GetComponent<Rigidbody2D>();

        projectileColliders =
            GetComponents<Collider2D>();

        if (animator == null)
            animator = GetComponent<Animator>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        foreach (Collider2D col in projectileColliders)
            col.isTrigger = true;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        CancelFallbackRelease();
        initialized = false;
        lobbed = false;
        exploding = false;
        damageDealt = false;
        deflected = false;

        body.velocity = Vector2.zero;

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.Stop();
        }

        if (spriteRenderer != null &&
            flightSprite != null)
        {
            spriteRenderer.sprite = flightSprite;
        }

        if (animator != null)
        {
            animator.speed = 1f;
            animator.enabled = false;
        }

        foreach (Collider2D col in projectileColliders)
            col.enabled = true;

        damageSource.hasSubProjectile = true;
        damageSource.enabled = false;
    }

    private void LateUpdate()
    {
        if (exploding)
            return;

        if (!initialized)
        {
            InitializeFlight();
            return;
        }

        if (maxArcHeight > 0f)
        {
            flightElapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(flightElapsed / flightDuration);
            Vector3 groundPoint = Vector3.Lerp(launchPoint, targetPoint, progress);
            Vector3 next = groundPoint + Vector3.up * (4f * arcHeight * progress * (1f - progress));
            if (InterceptFlight(next)) return;
            transform.position = next;
            if (attackVisual) attackVisual.SetFlightProgress(progress);
            if (progress >= 1f) BeginExplosion();
            return;
        }

        Vector3 nextPoint = Vector3.MoveTowards(transform.position, targetPoint, moveSpeed * Time.deltaTime);
        if (InterceptFlight(nextPoint)) return;
        transform.position = nextPoint;
        if (Vector2.Distance(transform.position, targetPoint) <= arriveDistance)
            BeginExplosion();
    }

    private bool InterceptFlight(Vector3 next)
    {
        if (!canBeIntercepted || deflected ||
            !HoverWorkshopWeapon.TryIntercept(damageSource, transform.position, next, out var contact, out var redirect))
            return false;
        if (redirect == Vector2.zero)
        {
            HoverWorkshopWeapon.ConsumeProjectile(gameObject);
            return true;
        }

        deflected = true;
        const float deflectionDistance = 3f;
        transform.position = launchPoint = contact;
        targetPoint = contact + (Vector3)redirect * deflectionDistance;
        flightElapsed = 0f;
        flightDuration = Mathf.Max(.12f, deflectionDistance / Mathf.Max(.01f, moveSpeed));
        arcHeight = Mathf.Min(maxArcHeight, .28f);
        damageSource.target = null;
        if (attackVisual) attackVisual.Launch(spriteRenderer, launchPoint, targetPoint, arcHeight, explosionRadius);
        return true;
    }

    private void InitializeFlight()
    {
        Vector3 direction =
            transform.right.normalized;

        if (direction.sqrMagnitude < 0.01f)
            direction = Vector3.right;

        float distance = 5f;

        if (damageSource.target != null)
        {
            distance =
                Vector2.Distance(
                    transform.position,
                    damageSource.target
                        .transform.position
                );
        }

        targetPoint =
            transform.position +
            direction * distance;

        StartFlight(targetPoint);
    }

    // The attack animation locks the landing point before flight starts.
    public void LaunchAt(Vector3 landing)
    {
        lobbed = true;
        StartFlight(landing);
    }

    private void StartFlight(Vector3 landing)
    {
        targetPoint = landing;
        float distance = Vector2.Distance(transform.position, landing);
        initialized = true;
        launchPoint = transform.position;
        flightElapsed = 0f;
        flightDuration = Mathf.Max(.12f, distance / Mathf.Max(.01f, moveSpeed));
        arcHeight = Mathf.Min(maxArcHeight, distance * .32f);
        if (attackVisual) attackVisual.Launch(spriteRenderer, launchPoint, targetPoint, arcHeight, explosionRadius);
    }

    private void OnTriggerEnter2D(
        Collider2D other)
    {
        if (!initialized || lobbed || !canBeIntercepted || exploding)
            return;

        ICollide target =
            other.GetComponent<ICollide>();

        if (target == null)
            return;

        if (target.IsFriendly(
                damageSource.damage))
        {
            return;
        }

        BeginExplosion();
    }

    private void BeginExplosion()
    {
        if (exploding)
            return;

        exploding = true;
        if (attackVisual) attackVisual.Impact(transform.position);
        body.velocity = Vector2.zero;

        foreach (Collider2D col in projectileColliders)
            col.enabled = false;

        if (animator == null)
        {
            DealExplosionDamage();
            PlayExplosionAudio();
            if (impactSprite && spriteRenderer)
            {
                spriteRenderer.sprite = impactSprite;
                transform.rotation = Quaternion.identity;
                StartFallbackRelease(fallbackExplosionDuration);
            }
            else StartFallbackRelease(0.01f);
            return;
        }

        animator.enabled = true;
        if (lobbed) animator.speed = 4f; // Shorten the fuse, retaining the authored damage frame.

        if (!string.IsNullOrEmpty(
                explosionStateName))
        {
            animator.Play(
                explosionStateName,
                0,
                0f
            );
        }

        StartFallbackRelease(fallbackExplosionDuration);
    }

    // 爆炸动画伤害帧调用
    public void DealExplosionDamage()
    {
        if (!exploding || damageDealt)
            return;

        damageDealt = true;
        if (lobbed && animator) animator.speed = 1f;
        if (attackVisual) attackVisual.Detonate();

        /*
         * 先通知攻击来源施加专属效果。
         * BabaDoctorC1会先让敌我全部晶化，
         * 然后才结算敌方伤害。
         */
        NotifyAttackSource();

        damagedTargets.Clear();

        var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(targetLayers);
        Physics2D.OverlapCircle(transform.position, explosionRadius, filter, hits);

        for (int i = 0; i < hits.Count; i++)
        {
            Collider2D hit = hits[i];
            ICollide target = hit.GetComponentInParent<ICollide>();

            Component component =
                target as Component;

            if (target == null ||
                component == null)
            {
                continue;
            }

            if (!damagedTargets.Add(component))
                continue;

            // 友方只获得晶化，不受到伤害
            if (target.IsFriendly(
                    damageSource.damage))
            {
                continue;
            }

            Damage damage =
                damageSource.damage;

            damage.target = component.gameObject;

            damage.collideDir =
                transform.position.x <
                hit.transform.position.x
                    ? 1
                    : -1;

            target.OnCollide(damage);

            // 弹幕命中通知：被命中的目标实现 IProjectileImpactHandler 时回调
            // （如 General Cat 每次受到弹幕攻击获得一层护甲）。
            IProjectileImpactHandler impact =
                component.GetComponent<IProjectileImpactHandler>();

            impact?.OnProjectileDamageTriggered(
                hit.transform.position);
        }
    }

    private void NotifyAttackSource()
    {
        GameObject source =
            damageSource.damage.source;

        if (source == null)
            return;

        IProjectileImpactHandler handler =
            source.GetComponent<IProjectileImpactHandler>();

        handler?.OnProjectileDamageTriggered(transform.position);
    }

    // 爆炸动画音效帧调用
    public void PlayExplosionAudio()
    {
        if (audioSource == null ||
            explosionAudio == null)
        {
            return;
        }

        audioSource.clip = explosionAudio;

        // 仅经 AudioManager 调度；音频服务不可用时跳过音效（规范禁止直接 PlayOneShot 绕过）。
        if (AudioManager.Instance == null)
            return;

        AudioManager.Instance.PlayEffectAt(
            audioSource,
            (uint)audioSource.priority,
            transform
        );
    }

    // 爆炸动画最后一帧调用
    public void FinishExplosion()
    {
        CancelFallbackRelease();
        GameObjectPool.Instance.Release(gameObject);
    }

    private void StartFallbackRelease(float duration)
    {
        CancelFallbackRelease();
        fallbackReleaseRoutine =
            StartCoroutine(ReleaseAfterDelay(duration));
    }

    private void CancelFallbackRelease()
    {
        if (fallbackReleaseRoutine == null)
            return;

        StopCoroutine(fallbackReleaseRoutine);
        fallbackReleaseRoutine = null;
    }

    private System.Collections.IEnumerator ReleaseAfterDelay(
        float duration)
    {
        yield return new WaitForSeconds(duration);
        fallbackReleaseRoutine = null;

        if (exploding)
            FinishExplosion();
    }
}
