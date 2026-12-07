using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Highest headquarters tier earned by each team during this battle.</summary>
internal static class BattleHeadquarters
{
    private static readonly Dictionary<int, int> tiers = new Dictionary<int, int>();
    internal static event Action<int> Changed;

    internal static int Tier(int side) => tiers.TryGetValue(side, out int tier) ? tier : 1;
    internal static float WeaponMultiplier(int tier) => tier >= 3 ? 2f : tier == 2 ? 1.4f : 1f;
    internal static float TroopMultiplier(int tier) => tier >= 3 ? 1.21f : tier == 2 ? 1.1f : 1f;

    internal static void Advance(int side, int tier)
    {
        tier = Mathf.Clamp(tier, 1, 3);
        if (side <= 0 || tier <= Tier(side)) return;
        tiers[side] = tier;
        Changed?.Invoke(side);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void Reset()
    {
        if (tiers.Count == 0) return;
        tiers.Clear();
        Changed?.Invoke(0);
    }
}
