using UnityEngine;

[RequireComponent(typeof(DamageSource))]
public class ProjectileDirector : InterceptableFlight
{
    protected override int? FlightSide => damageSource && damageSource.damage.source ? damageSource.damage.side : (int?)null;

    [Min(0.1f)]
    public float speed = 1.0f;
    [SerializeField] private float targetHeight;

    private DamageSource damageSource;
    private Vector3 moveDirection = Vector3.right;
    private bool hasSetDirection;
    private bool deflected;
    private Vector3? firstAimPoint;

    protected void Awake()
    {
        damageSource = GetComponent<DamageSource>();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        hasSetDirection = false;
        deflected = false;
        firstAimPoint = null;
        moveDirection = transform.right;
    }

    internal void AimFirstStepAt(Vector3 point) => firstAimPoint = point;

    protected void Update()
    {
        Move();
    }

    private void Move()
    {
        if (damageSource == null)
            return;

        if (!hasSetDirection)
        {
            if (firstAimPoint.HasValue || damageSource.target != null)
            {
                Vector3 point = firstAimPoint ?? (damageSource.target.transform.position + Vector3.up * targetHeight);
                Vector3 direction = point - transform.position;

                if (direction.sqrMagnitude > 0.001f)
                    moveDirection = direction.normalized;
            }
            else
            {
                // 无追踪目标（如散弹）时，使用发射方在对象池 Get 之后设置的当前朝向，
                // 而不是 OnEnable 捕获的陈旧方向（避免覆盖射手设置的弹道方向）。
                moveDirection = transform.right;
            }

            hasSetDirection = true;
            firstAimPoint = null;
            transform.right = moveDirection;
        }

        Vector3 from = transform.position;
        float step = speed * Time.deltaTime;
        Vector3 to = deflected ? from + moveDirection * step : FlightStep(from, ref moveDirection, step);
        if (!deflected && HoverWorkshopWeapon.TryIntercept(damageSource, from, to, out var contact, out var redirect))
        {
            if (redirect == Vector2.zero)
            {
                HoverWorkshopWeapon.ConsumeProjectile(gameObject);
                return;
            }
            deflected = true;
            damageSource.target = null;
            moveDirection = redirect;
            transform.right = moveDirection;
            to = contact + moveDirection * Vector3.Distance(contact, to);
        }
        transform.position = to;
    }

    protected virtual Vector3 FlightStep(Vector3 from, ref Vector3 direction, float step) =>
        from + direction * step;
}
