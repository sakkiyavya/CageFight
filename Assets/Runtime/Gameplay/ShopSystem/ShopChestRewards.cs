using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>The same effective odds snapshot powers committed draws and the shop disclosure.</summary>
internal sealed class ShopChestRewards
{
    internal enum Kind { Gold, Diamonds, BrassKey, CrystalKey, StandardTroop, RareTroop, Spell, Engineer }
    internal readonly struct Prize
    {
        internal readonly Kind Type;
        internal readonly int Amount;
        internal readonly ShopProductDefinition Product;
        internal Prize(Kind type, int amount, ShopProductDefinition product)
        { Type = type; Amount = amount; Product = product; }
    }

    private static readonly int[] Wood = { 40, 25, 4, 1, 18, 4, 5, 3 };
    private static readonly int[] Crystal = { 14, 22, 4, 4, 23, 16, 10, 7 };
    private static readonly string[] Labels = { "金条", "钻石", "黄铜钥匙", "水晶钥匙", "1–4 星兵种", "5–7 星兵种", "法术", "工程师" };
    private readonly int[] _weights;
    private readonly List<ShopProductDefinition>[] _products;
    private readonly int _gold, _diamonds;
    internal readonly bool HasGoldRoom;
    internal const string RaceRule = "未解锁某个种族时，无法抽到该种族的兵种（掉率 0%）。";

    internal ShopChestRewards(UserGlobalInfo user, bool crystal, bool consumesKey = true)
    {
        _weights = (int[])(crystal ? Crystal : Wood).Clone();
        _gold = crystal ? 450 : 130;
        _diamonds = crystal ? 45 : 8;
        HasGoldRoom = user.GoldBarCount <= int.MaxValue - _gold;
        _products = new List<ShopProductDefinition>[Labels.Length];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in ShopProductCatalog.Products)
        {
            if (!entry.chestEligible ||
                !ShopProductCatalog.TryGetProduct(entry.productId, out var product) ||
                user.IsProductOwned(product.kind, product.contentId)) continue;
            int bucket;
            switch (product.kind)
            {
                case ShopProductKind.Troop:
                    if (!RaceAvailable(user, product.chestRaceId) || product.chestStar < 1 || product.chestStar > 7 ||
                        (product.recruitAfterStage > 0 && !user.IsStageCleared(product.recruitAfterStage, false)
                            && !user.IsStageCleared(product.recruitAfterStage, true))) continue;
                    bucket = product.chestStar < 5 ? (int)Kind.StandardTroop : (int)Kind.RareTroop;
                    break;
                case ShopProductKind.Spell:
                    bucket = (int)Kind.Spell;
                    break;
                case ShopProductKind.Engineer:
                    bucket = (int)Kind.Engineer;
                    break;
                default: continue;
            }
            if (seen.Add(((int)product.kind) + ":" + product.contentId))
                (_products[bucket] ??= new List<ShopProductDefinition>()).Add(product);
        }

        for (int i = (int)Kind.StandardTroop; i < _products.Length; i++)
            if (_products[i] == null) TransferToGold(i);
        if (user.DiamondCount > int.MaxValue - _diamonds) TransferToGold((int)Kind.Diamonds);
        // The key used to open the box frees a slot for a reward of the same key.
        if ((crystal || !consumesKey) && user.BrassKeyCount == int.MaxValue) TransferToGold((int)Kind.BrassKey);
        if ((!crystal || !consumesKey) && user.CrystalKeyCount == int.MaxValue) TransferToGold((int)Kind.CrystalKey);
    }

    private static bool RaceAvailable(UserGlobalInfo user, string race)
    {
        // Fail closed for unconfigured races. CanSelectRace currently only checks the cat gate.
        if (race != "mouse_race_1" && race != "Cat") return false;
        return user.CanSelectRace(race);
    }

    private void TransferToGold(int i) { _weights[0] += _weights[i]; _weights[i] = 0; }
    internal int Weight(Kind kind) => _weights[(int)kind];

    internal Prize Pick(int roll, Func<int, int> select)
    {
        if (roll < 0 || roll >= 100) throw new ArgumentOutOfRangeException(nameof(roll));
        for (int i = 0; i < _weights.Length; i++)
        {
            if (roll >= _weights[i]) { roll -= _weights[i]; continue; }
            var list = _products[i];
            return new Prize((Kind)i, Amount(i), list == null ? null : list[select(list.Count)]);
        }
        throw new InvalidOperationException("Chest probability weights must total 100.");
    }

    private int Amount(int i) => i == 0 ? _gold : i == 1 ? _diamonds : 1;

    internal static string PrizeLabel(Prize reward)
    {
        if (reward.Product == null) return Labels[(int)reward.Type] + " ×" + reward.Amount;
        string name = ShopGiftPackCatalog.Offer.ProductName(reward.Product);
        if (reward.Type == Kind.Engineer && ResourceManager.Instance)
            foreach (var engineer in ResourceManager.Instance.EngineerDefinitions)
                if (engineer && engineer.Id == reward.Product.contentId) { name = engineer.DisplayName; break; }
        return reward.Type == Kind.StandardTroop || reward.Type == Kind.RareTroop
            ? $"{reward.Product.chestStar}星 · {name}" : name;
    }

    internal string CategoryLabel(Kind kind)
    {
        int index = (int)kind;
        return index <= (int)Kind.CrystalKey ? $"{Labels[index]} ×{Amount(index)}" : Labels[index];
    }
}

