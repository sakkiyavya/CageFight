using System.Collections.Generic;
using UnityEngine;

/// <summary>Only airborne shots participate. Pool release removes them before a second laser can claim them.</summary>
public abstract class InterceptableFlight : MonoBehaviour
{
    private static readonly HashSet<InterceptableFlight> flights = new HashSet<InterceptableFlight>();
    protected abstract int? FlightSide { get; }
    internal virtual bool IsInFlight => FlightSide.HasValue;
    internal int FlightVersion { get; private set; }

    protected virtual void OnEnable()
    {
        FlightVersion++;
        flights.Add(this);
    }
    protected virtual void OnDisable() => flights.Remove(this);

    /// <summary>复用调用方的缓冲区，使屏障可以在回收弹幕前遍历稳定快照。</summary>
    internal static void CollectAirborne(List<InterceptableFlight> result)
    {
        result.Clear();
        foreach (var flight in flights)
            if (flight && flight.IsInFlight) result.Add(flight);
    }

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
