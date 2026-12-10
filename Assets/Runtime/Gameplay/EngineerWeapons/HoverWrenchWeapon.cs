using System.Collections.Generic;
using UnityEngine;

/// <summary>Mouse engineer's magnetic pooled-projectile companion. World offset never flips with the owner.</summary>
[DefaultExecutionOrder(100), DisallowMultipleComponent]
public sealed class HoverWrenchWeapon : MonoBehaviour
{
    [Header("外观与资源")]
    public Transform visualRoot;
    public Transform barrelPivot;
    public Transform barrel;
    public Transform muzzle;
    public SpriteRenderer flash;
    public SpriteRenderer dockedWrench;
    public float chargeTime = .22f;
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
    [Min(1)] public int burstCount = 1;
    [Min(.02f)] public float shotInterval = .1f;
    [Min(.05f)] public float burstCooldown = .85f;
    [Min(1)] public float baseDamage = 40f;
    [Min(0)] public float damageMultiplier = 1f;
    [Min(.1f)] public float projectileSpeed = 9;
    [Min(0)] public float knockback = .15f;

    public int ShotsFired { get; private set; }
    public GameObjectProperty CurrentTarget => target;
    public int ActiveProjectileCount => projectiles.Count;
    readonly List<Collider2D> candidates = new List<Collider2D>(64);
    readonly HashSet<ReturningWrenchProjectile> projectiles = new HashSet<ReturningWrenchProjectile>();
    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D targetCollider;
    SpriteRenderer ownerRenderer;
    SpriteRenderer[] renderers;
    Vector3 velocity, barrelRest, followPosition;
    float nextScan, nextShot, recoil, flashUntil, chargedAt = -1;
    int shotsRemaining;
    bool positioned;

    void Awake()
    {
        owner = GetComponentInParent<EngineerController>();
        if (!owner) return;
        stats = owner.GetComponent<GameObjectProperty>();
        ownerRenderer = owner.GetComponent<SpriteRenderer>();
        if (visualRoot) renderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
        if (barrel) barrelRest = barrel.localPosition;
    }

    void OnEnable()
    {
        target = null; targetCollider = null; velocity = Vector3.zero;
        nextScan = GlobalRuleManager.WeaponTime; nextShot = float.PositiveInfinity; recoil = 0; flashUntil = -1;
        shotsRemaining = ShotsFired = 0; positioned = false; chargedAt = -1;
        if (flash) flash.enabled = false;
    }

    void OnDisable()
    {
        CancelCharge();
        if (feedback) feedback.ClearStrokes();
        target = null; targetCollider = null; shotsRemaining = 0;
        // Return callbacks remove entries; copy before iterating.
        var active = new List<ReturningWrenchProjectile>(projectiles);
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
        if (!owner || !stats || !visualRoot || !barrelPivot || !barrel || !muzzle || !projectilePrefab) return;
        bool alive = owner.enabled && !stats.isDead && owner.CurrentHp > 0;
        if (visualRoot.gameObject.activeSelf != alive) visualRoot.gameObject.SetActive(alive);
        if (!alive) { CancelCharge(); target = null; shotsRemaining = 0; return; }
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

        if (!TargetValid()) { target = null; targetCollider = null; shotsRemaining = 0; CancelCharge(); }
        if (owner.IsStunned)
        {
            target = null; shotsRemaining = 0; CancelCharge();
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
        if (dockedWrench) dockedWrench.enabled = projectiles.Count == 0;
        float charge = chargedAt < 0 ? 0 : Mathf.Clamp01((GlobalRuleManager.WeaponTime - chargedAt) / Mathf.Max(.02f, chargeTime));
        barrel.localScale = Vector3.one * (1 + .08f * charge);
        if (flash) { flash.enabled = charge > 0; flash.color = new Color(.25f, .8f, 1, charge * .4f); }
        if (feedback) feedback.Pose(charge, velocity);
        if (projectiles.Count == 0 && !owner.IsStunned && target && GlobalRuleManager.WeaponTime >= nextShot && Mathf.Abs(Mathf.DeltaAngle(current, angle)) < 8)
        {
            if (chargedAt < 0)
            {
                chargedAt = GlobalRuleManager.WeaponTime;
                if (feedback) feedback.BeginWrenchCharge();
            }
            if (GlobalRuleManager.WeaponTime - chargedAt >= chargeTime) { Fire(); chargedAt = -1; }
        }
    }

    static float SafeScale(float value) => Mathf.Abs(value) < .001f ? 1 : value;

    void CancelCharge()
    {
        if (chargedAt >= 0 && AudioManager.Instance) AudioManager.Instance.StopEffectsAt(muzzle);
        chargedAt = -1;
    }

    void Fire()
    {
        var pool = GameObjectPool.Instance;
        if (!pool) return;
        GameObject shot = pool.Get(projectilePrefab);
        if (!shot) return;
        var projectile = shot.GetComponent<ReturningWrenchProjectile>();
        if (!projectile) { pool.Release(shot); return; }
        if (shotsRemaining <= 0) shotsRemaining = Mathf.Max(1, burstCount);
        shot.transform.SetPositionAndRotation(muzzle.position, barrelPivot.rotation);
        projectile.Launch(this, owner, barrelPivot.right, EngineerWeaponEquipment.AttackDamage(stats.side, baseDamage, damageMultiplier),
            projectileSpeed, range, knockback, targetLayers);
        projectiles.Add(projectile);
        if (dockedWrench) dockedWrench.enabled = false;
        ShotsFired++; shotsRemaining--;
        nextShot = GlobalRuleManager.WeaponTime + (shotsRemaining > 0 ? Mathf.Max(.02f, shotInterval) : Mathf.Max(.05f, burstCooldown));
        recoil = .055f; flashUntil = GlobalRuleManager.WeaponTime + .055f;
        if (flash) flash.enabled = false;
        if (feedback) feedback.Fired();

        stats.OnAtt?.Invoke();
    }

    internal void ProjectileReturned(ReturningWrenchProjectile projectile)
    { projectiles.Remove(projectile); nextShot = GlobalRuleManager.WeaponTime + burstCooldown; if (dockedWrench) dockedWrench.enabled = true; }
}



