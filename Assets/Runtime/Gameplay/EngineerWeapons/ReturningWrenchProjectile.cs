using System.Collections.Generic;
using UnityEngine;

/// <summary>One hit per enemy per leg; return follows the live dock even after the target dies.</summary>
public sealed class ReturningWrenchProjectile : InterceptableFlight
{
    protected override int? FlightSide => launched ? damage.side : (int?)null;

    public float radius = .14f;
    public float spinSpeed = 900;
    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(32);
    readonly HashSet<GameObjectProperty> outboundHits = new HashSet<GameObjectProperty>();
    readonly HashSet<GameObjectProperty> inboundHits = new HashSet<GameObjectProperty>();
    HoverWrenchWeapon weapon;
    EngineerController owner;
    Vector2 heading;
    float speed, remaining, age;
    Damage damage;
    ContactFilter2D filter;
    bool launched;
    CompanionProjectileFeedback presentation;
    void Awake() { presentation = GetComponent<CompanionProjectileFeedback>(); }
    public bool Returning { get; private set; }
    protected override void OnEnable() {
        base.OnEnable();
        launched = false; Returning = false; weapon = null; owner = null; age = 0; outboundHits.Clear(); inboundHits.Clear();
    }
    protected override void OnDisable()
    {
        base.OnDisable();
        if (weapon && AudioManager.Instance) AudioManager.Instance.StopEffectsAt(transform);
        launched = false;
        if (weapon) weapon.ProjectileReturned(this);
        weapon = null; owner = null; outboundHits.Clear(); inboundHits.Clear();
    }
    public void Launch(HoverWrenchWeapon shooter, EngineerController caster, Vector2 direction,
        int amount, float velocity, float distance, float repel, LayerMask layers)
    {
        weapon = shooter; owner = caster; heading = direction.normalized;
        speed = Mathf.Max(.1f, velocity); remaining = Mathf.Max(.1f, distance);
        damage = Damage.DefaultDamage; damage.source = caster.gameObject; damage.side = caster.Side;
        damage.initialDamage = amount; damage.repel = repel;
        filter = new ContactFilter2D { useTriggers = true }; filter.SetLayerMask(layers);
        age = 0; Returning = false; outboundHits.Clear(); inboundHits.Clear(); launched = true;
        var renderer = GetComponent<SpriteRenderer>(); var source = caster.GetComponent<SpriteRenderer>();
        renderer.sortingLayerID = source.sortingLayerID; renderer.sortingOrder = source.sortingOrder + 12;
        if (presentation) presentation.Begin(shooter.feedback);
        if (shooter.feedback) shooter.feedback.PlayWrench(shooter.feedback.wrenchSounds.outbound, transform, remaining / speed);
    }
    void Update()
    {
        if (!launched || GlobalRuleManager.WeaponDeltaTime <= 0) return;
        if (!owner || !owner.isActiveAndEnabled || !weapon || !weapon.isActiveAndEnabled || !weapon.muzzle)
        { ReturnToPool(); return; }
        age += GlobalRuleManager.WeaponDeltaTime;
        if (age > 8) { ReturnToPool(); return; }
        Vector2 start = transform.position;
        float step;
        bool caught = false;
        if (Returning)
        {
            Vector2 delta = (Vector2)weapon.muzzle.position - start;
            float distance = delta.magnitude;
            heading = distance > .001f ? delta / distance : Vector2.right;
            // Faster return catches a moving owner; hard lifetime handles teleports or extreme buffs.
            step = Mathf.Min(distance, Mathf.Max(speed * 1.35f, owner.moveSpeed + 3) * GlobalRuleManager.WeaponDeltaTime);
            caught = distance - step < .10f;
        }
        else step = Mathf.Min(remaining, speed * GlobalRuleManager.WeaponDeltaTime);
        Physics2D.CircleCast(start, radius, heading, filter, hits, step);
        var hitSet = Returning ? inboundHits : outboundHits;
        foreach (var hit in hits)
        {
            if (!hit.collider) continue;
            var prop = hit.collider.GetComponentInParent<GameObjectProperty>();
            if (!HoverRivetWeapon.IsEnemy(prop, damage.side) || hitSet.Contains(prop)) continue;
            var receiver = prop.GetComponent<ICollide>();
            if (receiver == null || receiver.IsFriendly(damage)) continue;
            hitSet.Add(prop); damage.target = prop.gameObject; damage.collideDir = heading.x < 0 ? -1 : 1;
            var impact = hit.collider.GetComponentInParent<IProjectileImpactHandler>();
            receiver.OnCollide(damage);
            if (presentation) presentation.Impact(start + heading * hit.distance, heading);
            if (impact is Component component && component) impact.OnProjectileDamageTriggered(start + heading * hit.distance);
        }
        Vector2 next = start + heading * step;
        transform.position = new Vector3(next.x, next.y, transform.position.z);
        float dockDistance = Vector2.Distance(transform.position, weapon.muzzle.position);
        if (Returning && dockDistance < 1.1f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, weapon.barrelPivot.rotation * Quaternion.Euler(0, 0, 90), 1440 * GlobalRuleManager.WeaponDeltaTime);
        else transform.Rotate(0, 0, spinSpeed * GlobalRuleManager.WeaponDeltaTime);
        if (Returning) { if (caught) { if (weapon.feedback) weapon.feedback.Docked(); ReturnToPool(); } }
        else
        {
            remaining -= step;
            if (remaining <= .001f)
            {
                Returning = true;
                var fx = weapon.feedback;
                if (fx)
                {
                    if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(transform);
                    fx.WrenchTurn(transform.position, heading);
                    fx.PlayWrench(fx.wrenchSounds.turn, transform);
                    float returnSpeed = Mathf.Max(speed * 1.35f, owner.moveSpeed + 3);
                    fx.PlayWrench(fx.wrenchSounds.inbound, transform, dockDistance / returnSpeed);
                }
            }
        }
    }
    public void ReturnToPool()
    {
        if (!gameObject.activeSelf) return;
        launched = false;
        if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
        else gameObject.SetActive(false);
    }
}

