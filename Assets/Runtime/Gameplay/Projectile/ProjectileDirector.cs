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

    private void Awake()
    {
        damageSource = GetComponent<DamageSource>();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        hasSetDirection = false;
        deflected = false;
        moveDirection = transform.right;
    }

    private void Update()
    {
        Move();
    }

    private void Move()
    {
        if (damageSource == null)
            return;

        if (!hasSetDirection)
        {
            if (damageSource.target != null)
            {
                Vector3 direction =
                    damageSource.target.transform.position + Vector3.up * targetHeight - transform.position;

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
            transform.right = moveDirection;
        }

        Vector3 from = transform.position;
        Vector3 to = from + moveDirection * speed * Time.deltaTime;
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
}
