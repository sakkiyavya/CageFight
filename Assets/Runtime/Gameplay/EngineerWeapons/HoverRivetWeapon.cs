using System.Collections.Generic;
using UnityEngine;

/// <summary>Engineer weapon with pooled projectiles. World offset never flips with the owner.</summary>
[DefaultExecutionOrder(100), DisallowMultipleComponent]
public sealed class HoverRivetWeapon : MonoBehaviour
{
    [Header("外观与资源")]
    public Transform visualRoot;
    public Transform barrelPivot;
    public Transform barrel;
    public Transform muzzle;
    public SpriteRenderer flash;
    public GameObject projectilePrefab;
    public CompanionFeedback feedback;
    [Header("跟随与瞄准")]
    public Vector2 followOffset = new Vector2(-.95f, 2.5f);
    [Min(.01f)] public float followSmoothTime = .09f;
    [Min(0)] public float bobHeight = .045f;
    [Min(0)] public float bobFrequency = 1.5f;
    [Min(1)] public float turnSpeed = 720;
    [Header("攻击参数")]
    public LayerMask targetLayers = ~0;
    [Min(.1f)] public float range = 7;
    [Min(.02f)] public float scanInterval = .2f;
    [Min(1)] public int burstCount = 3;
    [Min(.02f)] public float shotInterval = .1f;
    [Min(.05f)] public float burstCooldown = 1.5f;
    [Min(1)] public float baseDamage = 19f;
    [Min(0)] public float damageMultiplier = 1f;
    [Min(.1f)] public float projectileSpeed = 16;
    [Min(0)] public float knockback = .15f;

    public int ShotsFired { get; private set; }
    public GameObjectProperty CurrentTarget => target;
    public int ActiveProjectileCount => projectiles.Count;
    readonly List<Collider2D> candidates = new List<Collider2D>(64);
    readonly HashSet<RivetProjectile> projectiles = new HashSet<RivetProjectile>();
    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D targetCollider;
    SpriteRenderer ownerRenderer;
    SpriteRenderer[] renderers;
    Vector3 velocity, barrelRest, followPosition;
    float nextScan, nextShot, recoil, flashUntil;
    int shotsRemaining;
    bool positioned;
    bool feeding;

    void Awake()
    {
        owner = GetComponentInParent<EngineerController>();
        stats = owner.GetComponent<GameObjectProperty>();
        ownerRenderer = owner.GetComponent<SpriteRenderer>();
        if (visualRoot) renderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
        if (barrel) barrelRest = barrel.localPosition;
    }

    void OnEnable()
    {
        feeding = false;
        target = null; targetCollider = null; velocity = Vector3.zero;
        nextScan = GlobalRuleManager.WeaponTime; nextShot = float.PositiveInfinity; recoil = 0; flashUntil = -1;
        shotsRemaining = ShotsFired = 0; positioned = false;
        if (flash) flash.enabled = false;
    }

    void OnDisable()
    {
        if (feedback) feedback.ClearStrokes();
        target = null; targetCollider = null; shotsRemaining = 0;
        // Return callbacks remove entries; copy before iterating.
        var active = new List<RivetProjectile>(projectiles);
        foreach (var projectile in active) if (projectile) projectile.ReturnToPool();
        projectiles.Clear();
        if (visualRoot) visualRoot.gameObject.SetActive(false);
    }

    public static bool IsEnemy(GameObjectProperty candidate, int side)
    {
        return candidate && candidate.gameObject.activeInHierarchy && !candidate.isDead &&
            !candidate.isUntargetable && !TeamRules.IsSameAlliance(candidate.side, side);
    }

    bool TargetValid() => IsEnemy(target, owner.Side) && targetCollider && targetCollider.enabled &&
        ((Vector2)(targetCollider.bounds.center - visualRoot.position)).sqrMagnitude <= range * range;

    void FindTarget()
    {
        target = null; targetCollider = null;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(targetLayers);
        Physics2D.OverlapCircle(visualRoot.position, range, filter, candidates);
        float nearest = range * range;
        foreach (var hit in candidates)
        {
            var prop = hit.GetComponentInParent<GameObjectProperty>();
            if (!IsEnemy(prop, owner.Side) || prop.GetComponent<ICollide>() == null) continue;
            float distance = ((Vector2)(hit.bounds.center - visualRoot.position)).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance; target = prop; targetCollider = hit;
        }
    }

    void LateUpdate()
    {
        if (!visualRoot || !barrelPivot || !barrel || !muzzle || !projectilePrefab) return;
        bool alive = owner.enabled && !stats.isDead && owner.CurrentHp > 0;
        if (visualRoot.gameObject.activeSelf != alive) visualRoot.gameObject.SetActive(alive);
        if (!alive) { target = null; shotsRemaining = 0; feeding = false; return; }
        if (GlobalRuleManager.WeaponDeltaTime <= 0f ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextShot, burstCooldown)) return;

        Vector3 desired = owner.transform.position + (Vector3)followOffset;
        desired.y += Mathf.Sin(GlobalRuleManager.WeaponTime * bobFrequency * Mathf.PI * 2) * bobHeight;
        // Compensation keeps the companion stable when the owner squashes or scales negatively.
        Vector3 parentScale = visualRoot.parent ? visualRoot.parent.lossyScale : Vector3.one;
        visualRoot.localScale = new Vector3(1 / SafeScale(parentScale.x), 1 / SafeScale(parentScale.y), 1);
        visualRoot.rotation = Quaternion.identity;
        if (!positioned || (desired - followPosition).sqrMagnitude > 16)
        { followPosition = desired; velocity = Vector3.zero; positioned = true; }
        else followPosition = Vector3.SmoothDamp(followPosition, desired, ref velocity, followSmoothTime);
        visualRoot.position = followPosition;
        for (int i = 0; renderers != null && i < renderers.Length; i++)
        {
            renderers[i].sortingLayerID = ownerRenderer.sortingLayerID;
            renderers[i].sortingOrder = ownerRenderer.sortingOrder + 5 + i;
        }

        if (!TargetValid()) { target = null; targetCollider = null; shotsRemaining = 0; }
        if (owner.IsStunned)
        {
            target = null; shotsRemaining = 0;
            nextShot = GlobalRuleManager.WeaponTime + burstCooldown;
        }
        else if (!target && GlobalRuleManager.WeaponTime >= nextScan)
        { nextScan = GlobalRuleManager.WeaponTime + scanInterval; FindTarget(); }

        Vector2 direction = targetCollider ? (Vector2)(targetCollider.bounds.center - barrelPivot.position) : Vector2.right;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        float current = Mathf.MoveTowardsAngle(barrelPivot.eulerAngles.z, angle, turnSpeed * GlobalRuleManager.WeaponDeltaTime);
        barrelPivot.rotation = Quaternion.Euler(0, 0, current);
        recoil = Mathf.MoveTowards(recoil, 0, GlobalRuleManager.WeaponDeltaTime * .6f);
        barrel.localPosition = barrelRest + Vector3.left * recoil;
        if (flash) { flash.enabled = GlobalRuleManager.WeaponTime < flashUntil; flash.transform.localScale = Vector3.one * Mathf.Lerp(.7f, 1.15f, Mathf.Clamp01((flashUntil - GlobalRuleManager.WeaponTime) / .055f)); }
        if (feedback)
        {
            float feed = target && shotsRemaining == 0 ? Mathf.InverseLerp(.21f, .025f, nextShot - GlobalRuleManager.WeaponTime) : 0f;
            if (feed > 0f && !feeding) feedback.FeedRivet();
            feeding = feed > 0f;
            feedback.Pose(feed, velocity);
        }
        if (!owner.IsStunned && target && GlobalRuleManager.WeaponTime >= nextShot && Mathf.Abs(Mathf.DeltaAngle(current, angle)) < 8)
            Fire();
    }

    static float SafeScale(float value) => Mathf.Abs(value) < .001f ? 1 : value;

    void Fire()
    {
        var pool = GameObjectPool.Instance;
        if (!pool) return;
        GameObject shot = pool.Get(projectilePrefab);
        if (!shot) return;
        var projectile = shot.GetComponent<RivetProjectile>();
        if (!projectile) { pool.Release(shot); return; }
        bool firstInBurst = shotsRemaining <= 0;
        if (firstInBurst) shotsRemaining = Mathf.Max(1, burstCount);
        shot.transform.SetPositionAndRotation(muzzle.position, barrelPivot.rotation);
        projectile.Launch(this, owner, barrelPivot.right, EngineerWeaponEquipment.AttackDamage(stats.side, baseDamage, damageMultiplier),
            projectileSpeed, range + 1, knockback, targetLayers);
        projectiles.Add(projectile);
        ShotsFired++; shotsRemaining--;
        nextShot = GlobalRuleManager.WeaponTime + (shotsRemaining > 0 ? Mathf.Max(.02f, shotInterval) : Mathf.Max(.05f, burstCooldown));
        recoil = .055f; flashUntil = GlobalRuleManager.WeaponTime + .055f;
        if (flash) flash.enabled = true;
        feeding = false;
        if (feedback) feedback.Fired(firstInBurst, shotsRemaining == 0);
        stats.OnAtt?.Invoke();
    }

    internal void ProjectileReturned(RivetProjectile projectile) => projectiles.Remove(projectile);
}

