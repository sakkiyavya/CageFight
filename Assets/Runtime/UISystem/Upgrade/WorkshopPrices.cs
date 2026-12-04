using System;
using System.Collections.Generic;
using UnityEngine;

public enum WorkshopUpgrade
{
    Barracks, DarkBarracks, Sentry, Weapon, AttackMagic, DefenseMagic
}

public sealed class WorkshopPrices : ScriptableObject
{
    public const string ResourceName = "WorkshopPrices";
    public const int DefaultBase = 100;

    [Serializable]
    public struct LevelPrice
    {
        public int level;
        public int cost;
    }

    [Serializable]
    public sealed class Schedule
    {
        [Min(0)] public int baseCost = DefaultBase;
        public List<LevelPrice> overrides = new List<LevelPrice>();
        [Tooltip("从指定的当前等级起使用固定费用，直到下一档。单级定价优先。")]
        public List<LevelPrice> tiers = new List<LevelPrice>();

        public int IndexOf(int level)
        {
            return overrides.FindIndex(entry => entry.level == level);
        }

        public long Cost(int level)
        {
            int index = IndexOf(level);
            if (index >= 0) return Mathf.Max(0, overrides[index].cost);

            long price = (long)Mathf.Max(0, baseCost) * Mathf.Max(1, level);
            int highestStart = -1;
            foreach (LevelPrice tier in tiers)
            {
                if (tier.level > level || tier.level <= highestStart) continue;
                highestStart = tier.level;
                price = Mathf.Max(0, tier.cost);
            }
            return price;
        }
    }

    [SerializeField] private Schedule barracks = new Schedule();
    [SerializeField] private Schedule darkBarracks = new Schedule();
    [SerializeField] private Schedule sentry = new Schedule();
    [SerializeField] private Schedule weapon = new Schedule();
    [SerializeField] private Schedule attackMagic = new Schedule();
    [SerializeField] private Schedule defenseMagic = new Schedule();

    private static WorkshopPrices instance;

    public Schedule For(WorkshopUpgrade item)
    {
        switch (item)
        {
            case WorkshopUpgrade.Barracks: return barracks;
            case WorkshopUpgrade.DarkBarracks: return darkBarracks;
            case WorkshopUpgrade.Sentry: return sentry;
            case WorkshopUpgrade.Weapon: return weapon;
            case WorkshopUpgrade.AttackMagic: return attackMagic;
            case WorkshopUpgrade.DefenseMagic: return defenseMagic;
            default: throw new ArgumentOutOfRangeException(nameof(item));
        }
    }

    public static long GetCost(WorkshopUpgrade item, int level)
    {
        if (instance == null) instance = Resources.Load<WorkshopPrices>(ResourceName);
        return instance != null ? instance.For(item).Cost(level) : (long)DefaultBase * Mathf.Max(1, level);
    }
}
