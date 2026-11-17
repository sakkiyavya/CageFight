using System.Collections.Generic;
using UnityEngine;

/// <summary>Swept single-hit projectile. Uses the existing ICollide/Damage pipeline and object pool.</summary>
public sealed class RivetProjectile : MonoBehaviour
{
    [Min(.001f)] public float radius = .045f;
    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(32);
    HoverRivetWeapon weapon;
    EngineerController owner;
    Vector2 direction;
    float speed, remaining;
    Damage damage;
    ContactFilter2D filter;
    bool launched;
    CompanionProjectileFeedback presentation;
    void Awake() { presentation = GetComponent<CompanionProjectileFeedback>(); }

    void OnEnable() { launched = false; weapon = null; owner = null; }
    void OnDisable()
    {
        launched = false;
        if (weapon) weapon.ProjectileReturned(this);
        weapon = null; owner = null;
    }

    public void Launch(HoverRivetWeapon shooter, EngineerController caster, Vector2 heading,
        int amount, float velocity, float distance, float repel, LayerMask layers)
    {
        weapon = shooter; owner = caster; direction = heading.normalized;
        speed = Mathf.Max(.1f, velocity); remaining = Mathf.Max(.01f, distance);
        damage = Damage.DefaultDamage;
        damage.source = caster.gameObject; damage.side = caster.Side;
        damage.initialDamage = amount; damage.repel = repel;
        filter = new ContactFilter2D { useTriggers = true }; filter.SetLayerMask(layers);
        launched = true;
        var sprite = GetComponent<SpriteRenderer>();
        var ownerSprite = caster.GetComponent<SpriteRenderer>();
        sprite.sortingLayerID = ownerSprite.sortingLayerID; sprite.sortingOrder = ownerSprite.sortingOrder + 12;
        if (presentation) presentation.Begin(shooter.feedback);
    }

    void Update()
    {
        if (!launched || Time.deltaTime <= 0) return;
        if (!owner || !owner.isActiveAndEnabled) { ReturnToPool(); return; }
        float step = Mathf.Min(remaining, speed * Time.deltaTime);
        Vector2 start = transform.position;
        Physics2D.CircleCast(start, radius, direction, filter, hits, step);
        ICollide receiver = null;
        Collider2D selected = null;
        GameObjectProperty selectedProp = null;
        float closest = float.PositiveInfinity;
        foreach (var hit in hits)
        {
            var prop = hit.collider.GetComponentInParent<GameObjectProperty>();
            if (!HoverRivetWeapon.IsEnemy(prop, damage.side)) continue;
            var candidate = prop.GetComponent<ICollide>();
            if (candidate == null || candidate.IsFriendly(damage) || hit.distance >= closest) continue;
            receiver = candidate; selected = hit.collider; selectedProp = prop; closest = hit.distance;
        }
        if (receiver != null)
        {
            transform.position = start + direction * closest;
            damage.target = selectedProp.gameObject;
            damage.collideDir = direction.x < 0 ? -1 : 1;
            receiver.OnCollide(damage);
            if (presentation) presentation.Impact(transform.position, direction);
            var impact = selected.GetComponentInParent<IProjectileImpactHandler>();
            impact?.OnProjectileDamageTriggered(transform.position);
            ReturnToPool(); return;
        }
        transform.position = start + direction * step;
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

