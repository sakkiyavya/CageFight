using System.Collections.Generic;
using UnityEngine;

/// <summary>Only airborne shots participate. Pool release removes them before a second laser can claim them.</summary>
public abstract class InterceptableFlight : MonoBehaviour
{
    private static readonly HashSet<InterceptableFlight> flights = new HashSet<InterceptableFlight>();
    protected abstract int? FlightSide { get; }

    protected virtual void OnEnable() => flights.Add(this);
    protected virtual void OnDisable() => flights.Remove(this);

    internal static bool TryIntercept(int defender, Vector2 center, float radius, Vector2 muzzle, out Vector3 contact)
    {
        contact = default;
        InterceptableFlight selected = null;
        float nearest = float.PositiveInfinity;
        float radiusSquared = radius * radius;
        foreach (var flight in flights)
        {
            int? side = flight.FlightSide;
            if (!side.HasValue || TeamRules.IsSameAlliance(side.Value, defender)) continue;
            Vector2 point = flight.transform.position;
            if ((point - center).sqrMagnitude > radiusSquared) continue;
            float distance = (point - muzzle).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            selected = flight;
        }
        if (!selected) return false;
        contact = selected.transform.position;
        HoverWorkshopWeapon.ConsumeProjectile(selected.gameObject);
        return true;
    }
}
