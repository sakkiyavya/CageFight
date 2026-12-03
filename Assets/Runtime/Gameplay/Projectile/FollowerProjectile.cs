using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(ProjectileDirector), typeof(BoxCollider2D))]
public sealed class FollowerProjectile : DamageSource
{
    private const float PullDistance = 1.8f;
    private const float PullDuration = .28f;
    private const float GripDuration = .36f;

    [SerializeField] private SpriteRenderer visual;
    [SerializeField] private Sprite grabHand;

    private ProjectileDirector flight;
    private Collider2D triggerCollider;
    private Sprite flightSprite;
    private Vector3 flightScale;
    private Color flightColor;
    private bool flightFlipX;
    private GameObjectProperty shooter;
    private int shooterSpawn;
    private EternalFollowAbility eternal;
    private Component grabbed;
    private GameObjectProperty grabbedUnit;
    private int grabbedSpawn;
    private Vector3 gripOffset;
    private float releaseAt;

    protected override bool CaptureResolvedHit => true;

    private void Awake()
    {
        flight = GetComponent<ProjectileDirector>();
        triggerCollider = GetComponent<Collider2D>();
        flightSprite = visual.sprite;
        flightScale = visual.transform.localScale;
        flightColor = visual.color;
        flightFlipX = visual.flipX;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        shooter = null;
        eternal = null;
        grabbed = null;
        grabbedUnit = null;
        visual.sprite = flightSprite;
        visual.transform.localScale = flightScale;
        visual.color = flightColor;
        visual.flipX = flightFlipX;
        visual.flipY = false;
        visual.sortingOrder = 0;
        triggerCollider.enabled = true;
        flight.enabled = true;
    }

    internal void BindShooter(GameObjectProperty unit)
    {
        shooter = unit;
        shooterSpawn = unit.SpawnVersion;
        if (!grabHand) unit.TryGetComponent(out eternal);
    }

    protected override bool CanHit(ICollide receiver)
    {
        return receiver is not Component component ||
            !component.TryGetComponent(out GameObjectProperty unit) || (!unit.isDead && !unit.isUntargetable);
    }

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        bool validShooter = shooter && shooter.isActiveAndEnabled && shooter.SpawnVersion == shooterSpawn &&
            result.source == shooter.gameObject;
        bool landed = !result.missed && result.finalDamage > 0;
        if (!grabHand)
        {
            if (validShooter && landed && eternal && receiver is CharacterHealth health)
                eternal.StealMaxHp(health, Mathf.Min(previousHp, result.finalDamage));
            return;
        }

        if (!lastHit || receiver is not Component hit) return;

        grabbed = hit;
        hit.TryGetComponent(out grabbedUnit);
        if (grabbedUnit) grabbedSpawn = grabbedUnit.SpawnVersion;
        if (validShooter && landed && receiver is CharacterHealth && grabbedUnit &&
            !grabbedUnit.isDead && !grabbedUnit.isUntargetable && !grabbedUnit.RootSpell)
            PullTowardShooter(grabbedUnit);

        bool facesRight = transform.right.x >= 0f;
        Vector3 reach = Vector3.right * (facesRight ? .6f : -.6f);
        gripOffset = contact - hit.transform.position - reach;
        transform.SetPositionAndRotation(hit.transform.position + gripOffset, Quaternion.identity);
        triggerCollider.enabled = false;
        flight.enabled = false;
        visual.sprite = grabHand;
        visual.transform.localScale = Vector3.one;
        visual.flipX = !facesRight;
        visual.flipY = false;
        visual.sortingOrder = 1;
        releaseAt = Time.time + GripDuration;
    }

    private void PullTowardShooter(GameObjectProperty victim)
    {
        Vector3 start = victim.transform.position;
        Vector2 offset = shooter.transform.position - start;
        float clearance = .5f * (shooter.occupySpace.x + victim.occupySpace.x);
        float distance = Mathf.Min(PullDistance, offset.magnitude - clearance);
        if (distance <= .001f) return;

        Vector3 end = start + (Vector3)(offset.normalized * distance);
        if (MapCells.Instance) end = MapCells.Instance.ClampToMap(end, victim.occupySpace);
        if ((end - start).sqrMagnitude < .000001f) return;

        victim.StartRepel(start, end.x - start.x);
        victim.repelEnd = end;
        victim.repelControl = (victim.repelStart + end) * .5f;
        victim.repelDuration = PullDuration;
        victim.isRepel = true;
    }

    protected override void FinishHitLimit()
    {
        if (!grabbed) base.FinishHitLimit();
    }

    protected override void Update()
    {
        if (flight.enabled) base.Update();
    }

    private void LateUpdate()
    {
        if (flight.enabled)
        {
            visual.flipY = transform.right.x < 0f;
            return;
        }

        if (!grabbed || !grabbed.gameObject.activeInHierarchy || Time.time >= releaseAt ||
            (grabbedUnit && grabbedUnit.SpawnVersion != grabbedSpawn))
        {
            base.FinishHitLimit();
            return;
        }

        transform.position = grabbed.transform.position + gripOffset;
        Color tint = visual.color;
        tint.a = flightColor.a * Mathf.Clamp01((releaseAt - Time.time) / (GripDuration - PullDuration));
        visual.color = tint;
    }
}
