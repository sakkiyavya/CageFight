using System.Collections.Generic;
using UnityEngine;

/// <summary>A swept wind blade hits up to three distinct enemies once each, including compound hurtboxes.</summary>
public sealed class WindBladeProjectile : InterceptableFlight
{
    protected override int? FlightSide => launched ? damage.side : (int?)null;

    [Min(.01f)] public float radius = .20f;
    [Min(1)] public int maxTargets = 3;
    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    HoverBroomWeapon weapon;
    EngineerController owner;
    Vector2 direction;
    float speed, remaining;
    float lastContact;
    Damage damage;
    ContactFilter2D filter;
    bool launched;
    CompanionProjectileFeedback presentation;
    void Awake() { presentation = GetComponent<CompanionProjectileFeedback>(); }
    static readonly System.Comparison<RaycastHit2D> ByDistance = (a, b) => a.distance.CompareTo(b.distance);
    protected override void OnEnable() {
        base.OnEnable();
        launched = false; struck.Clear(); weapon = null; owner = null;
    }
    protected override void OnDisable()
    {
        base.OnDisable();
        if (weapon && AudioManager.Instance) AudioManager.Instance.StopEffectsAt(transform);
        launched = false; struck.Clear();
        if (weapon) weapon.ProjectileReturned(this);
        weapon = null; owner = null;
    }
    public void Launch(HoverBroomWeapon shooter, EngineerController caster, Vector2 heading,
        int amount, float velocity, float distance, float repel, LayerMask layers)
    {
        weapon = shooter; owner = caster; direction = heading.normalized;
        speed = Mathf.Max(.1f, velocity); remaining = Mathf.Max(.01f, distance);
        damage = Damage.DefaultDamage; damage.source = caster.gameObject; damage.side = caster.Side;
        damage.initialDamage = amount; damage.repel = repel; damage.type = DamageType.magic;
        filter = new ContactFilter2D { useTriggers = true }; filter.SetLayerMask(layers);
        struck.Clear(); launched = true;
        lastContact = float.NegativeInfinity;
        if (shooter.feedback) shooter.feedback.LaunchWindBlade(transform);
        var sprite = GetComponent<SpriteRenderer>(); var reference = caster.GetComponent<SpriteRenderer>();
        sprite.sortingLayerID = reference.sortingLayerID; sprite.sortingOrder = reference.sortingOrder + 12;
        sprite.color = Color.white;
        if (presentation) presentation.Begin(shooter.feedback);
    }
    void Update()
    {
        if (!launched || Time.deltaTime <= 0) return;
        if (!owner || !owner.isActiveAndEnabled) { ReturnToPool(); return; }
        float step = Mathf.Min(remaining, speed * Time.deltaTime);
        Vector2 start = transform.position;
        Physics2D.CircleCast(start, radius, direction, filter, hits, step);
        hits.Sort(ByDistance);
        foreach (var hit in hits)
        {
            if (!hit.collider) continue;
            var prop = hit.collider.GetComponentInParent<GameObjectProperty>();
            if (!HoverRivetWeapon.IsEnemy(prop, damage.side) || struck.Contains(prop)) continue;
            var receiver = prop.GetComponent<ICollide>();
            if (receiver == null || receiver.IsFriendly(damage)) continue;
            struck.Add(prop);
            damage.target = prop.gameObject; damage.collideDir = direction.x < 0 ? -1 : 1;
            var impact = hit.collider.GetComponentInParent<IProjectileImpactHandler>();
            if (weapon.feedback) weapon.feedback.BroomContact(prop.transform, Time.time - lastContact < .24f);
            lastContact = Time.time;
            receiver.OnCollide(damage);
            if (presentation) presentation.Impact(start + direction * hit.distance, direction);
            if (impact is Component component && component) impact.OnProjectileDamageTriggered(start + direction * hit.distance);
            if (struck.Count >= Mathf.Max(1, maxTargets)) { ReturnToPool(); return; }
        }
        transform.position = new Vector3(start.x + direction.x * step, start.y + direction.y * step, transform.position.z);
        remaining -= step;
        if (remaining <= .001f) ReturnToPool();
    }
    public void ReturnToPool()
    {
        if (!gameObject.activeSelf) return;
        launched = false;
        if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
        else gameObject.SetActive(false);
    }
}

