using System.Collections.Generic;
using UnityEngine;

// Ground attacks follow the same spawn until it leaves range, then keep its last landing point.
internal sealed class GroundWeaponAim
{
    readonly EngineerController owner;
    readonly UniversalEngineerWeaponSettings.Common settings;
    readonly List<Collider2D> contacts = new List<Collider2D>(32);
    GameObjectProperty target;
    Collider2D targetCollider;
    int targetVersion;
    public Vector3 Point { get; private set; }

    public GroundWeaponAim(EngineerController owner, UniversalEngineerWeaponSettings.Common settings)
    {
        this.owner = owner;
        this.settings = settings;
    }

    public void Release()
    {
        target = null;
        targetCollider = null;
        contacts.Clear();
    }

    public bool Acquire(float range)
    {
        Release();
        Vector3 center = owner.transform.position;
        Search(center, range);
        float nearest = range * range;
        foreach (var contact in contacts)
        {
            if (!TryEnemy(contact, out var unit, out _)) continue;
            Vector3 point = GroundPoint(unit, contact);
            float d = ((Vector2)(point - center)).sqrMagnitude;
            if (d > nearest) continue;
            nearest = d;
            target = unit;
            targetCollider = contact;
            targetVersion = unit.SpawnVersion;
            Point = point;
        }
        return target;
    }

    public bool Track(Vector3 center, float range)
    {
        if (!target || target.SpawnVersion != targetVersion || !targetCollider ||
            !targetCollider.isActiveAndEnabled || !HoverWrenchWeapon.IsEnemy(target, owner.Side)) return false;
        Vector3 point = GroundPoint(target, targetCollider);
        if (((Vector2)(point - center)).sqrMagnitude > range * range) return false;
        Point = point;
        return true;
    }

    public static Vector3 GroundPoint(GameObjectProperty unit, Collider2D contact)
    {
        var point = unit.transform.position;
        var bounds = contact.bounds;
        point.x = Mathf.Clamp(point.x, bounds.min.x, bounds.max.x);
        point.y = Mathf.Clamp(point.y, bounds.min.y, bounds.center.y);
        return MapCells.Instance ? MapCells.Instance.ClampToMap(point) : point;
    }

    public List<Collider2D> Search(Vector2 center, float radius)
    {
        Physics2D.SyncTransforms();
        Physics2D.OverlapCircle(center, radius, settings.TargetFilter(), contacts);
        return contacts;
    }

    public bool TryEnemy(Collider2D contact, out GameObjectProperty unit, out ICollide receiver)
    {
        unit = contact ? contact.GetComponentInParent<GameObjectProperty>() : null;
        receiver = null;
        if (!HoverWrenchWeapon.IsEnemy(unit, owner.Side)) return false;
        if (!unit.TryGetComponent(out receiver) && !contact.TryGetComponent(out receiver))
            receiver = unit.GetComponentInChildren<BuildingHealth>();
        var probe = Damage.DefaultDamage;
        probe.source = owner.gameObject;
        probe.side = owner.Side;
        probe.type = DamageType.magic;
        return receiver != null && !receiver.IsFriendly(probe);
    }
}
