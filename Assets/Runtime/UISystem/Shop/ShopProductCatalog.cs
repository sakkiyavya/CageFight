using System;
using System.Collections.Generic;
using UnityEngine;

public enum ShopProductKind
{
    Troop = 0,
    Engineer = 1,
    Spell = 2,
}

public enum ShopCurrency
{
    Diamond = 0,
}

// The shop can open before battle prefabs load. Mirror the training rosters here,
// with chest-eligible heroes sharing the dark troop pool.
public enum ChestTroopPool { None = 0, Standard = 1, Dark = 2 }

/// <summary>商店商品的稳定数据；购买与所有权逻辑后续再接入。</summary>
[Serializable]
public sealed class ShopProductDefinition
{
    public string productId;
    public string contentId;
    public int recruitDiamondPrice;
    public int recruitAfterStage;
    public string recruitName;
    public string recruitIcon;
    public int recruitRole;
    public int recruitTrainingLevel;
    public int catStar;
    public string bookEntryId;
    public bool chestEligible;
    public string chestRaceId;
    public ChestTroopPool chestTroopPool;
    public ShopProductKind kind;
    public ShopCurrency currency;
    [Min(1)] public int diamondPrice = ShopProductCatalog.DefaultDiamondPrice;
}

[Serializable]
public sealed class WeaponUnlockPrice
{
    public int weaponIndex;
    public int diamondPrice;
}

[Serializable]
public sealed class ShopProductCatalogData
{
    public int schemaVersion = 1;
    public string recruitRefreshAdUnitId;
    public List<ShopProductDefinition> products = new List<ShopProductDefinition>();
    // Only edited prices are stored. Use the save index, never the display order or migrated slots.
    public List<WeaponUnlockPrice> weaponPrices;

    public int GetWeaponPrice(int index)
    {
        int fallback = EngineerWeaponEquipment.DefaultUnlockDiamondPrice(index);
        if (fallback > 0 && weaponPrices != null)
            foreach (var price in weaponPrices)
                if (price != null && price.weaponIndex == index && price.diamondPrice > 0)
                    return price.diamondPrice;
        return fallback;
    }
}

/// <summary>
/// 当前商店商品目录。内容 ID 与现有 Troop/Engineer/Spell Definition 的稳定 ID 对应。
/// </summary>
public static class ShopProductCatalog
{
    public const int DefaultDiamondPrice = 100;
    public static string RecruitRefreshAdUnitId
    {
        get
        {
            EnsureLoaded();
            return RewardedAdSettings.Resolve(RewardedAdSettings.Current?.recruitRefreshAdUnitId, data.recruitRefreshAdUnitId);
        }
    }

    public static bool RequiresRecruitment(string troopId) =>
        TryGetProduct("troop/" + troopId, out var product) && product.recruitDiamondPrice > 0;
    private const string ResourcePath = "Shop/ShopProductCatalog";

    private static ShopProductCatalogData data;
    private static Dictionary<string, ShopProductDefinition> byProductId;
    private static Dictionary<string, ShopProductDefinition> troopBookEntries;

    internal static int WeaponUnlockPrice(int index)
    {
        EnsureLoaded();
        return data.GetWeaponPrice(index);
    }

#if UNITY_EDITOR
    // The editor can enter Play Mode without reloading the scripting domain.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void InvalidateEditorCache()
    {
        data = null;
        byProductId = null;
        troopBookEntries = null;
    }
#endif

    internal static bool TryGetBookProduct(string entryId, out ShopProductDefinition product)
    {
        EnsureLoaded();
        return troopBookEntries.TryGetValue(entryId, out product);
    }

    public static IReadOnlyList<ShopProductDefinition> Products
    {
        get
        {
            EnsureLoaded();
            return data.products;
        }
    }

    public static bool TryGetProduct(string productId, out ShopProductDefinition product)
    {
        EnsureLoaded();
        product = null;
        if (string.IsNullOrWhiteSpace(productId) || !byProductId.TryGetValue(productId, out var candidate) ||
            (candidate.kind == ShopProductKind.Spell && !IsSelectableSpell(candidate.contentId, ResourceManager.Instance)))
            return false;

        product = candidate;
        return true;
    }

    internal static bool IsSelectableSpell(string spellId, ResourceManager resources) =>
        !string.IsNullOrWhiteSpace(spellId) && !UserGlobalInfo.IsRetiredSpell(spellId) &&
        !IsEngineerInnateSpell(spellId, resources);

    internal static bool IsEngineerInnateSpell(string spellId, ResourceManager resources)
    {
        if (resources == null || string.IsNullOrWhiteSpace(spellId))
            return false;

        foreach (var engineer in resources.EngineerDefinitions)
            if (engineer != null && string.Equals(engineer.InnateSpellId, spellId, StringComparison.Ordinal))
                return true;

        return false;
    }

    public static IEnumerable<ShopProductDefinition> GetProducts(ShopProductKind kind)
    {
        EnsureLoaded();
        for (int i = 0; i < data.products.Count; i++)
        {
            ShopProductDefinition product = data.products[i];
            if (product != null && product.kind == kind &&
                (kind != ShopProductKind.Spell || IsSelectableSpell(product.contentId, ResourceManager.Instance)))
                yield return product;
        }
    }

    private static void EnsureLoaded()
    {
        if (data != null)
            return;

        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        data = asset != null ? JsonUtility.FromJson<ShopProductCatalogData>(asset.text) : null;
        if (data == null)
        {
            data = new ShopProductCatalogData();
            Debug.LogError($"[ShopProductCatalog] 缺少或无法解析 Resources/{ResourcePath}.json。");
        }

        if (data.products == null)
            data.products = new List<ShopProductDefinition>();

        byProductId = new Dictionary<string, ShopProductDefinition>(StringComparer.Ordinal);
        troopBookEntries = new Dictionary<string, ShopProductDefinition>(StringComparer.Ordinal);
        for (int i = 0; i < data.products.Count; i++)
        {
            ShopProductDefinition product = data.products[i];
            if (product == null || string.IsNullOrWhiteSpace(product.productId) ||
                string.IsNullOrWhiteSpace(product.contentId) || product.diamondPrice < 1)
            {
                Debug.LogError($"[ShopProductCatalog] 第 {i} 个商品配置无效。");
                continue;
            }

            if (byProductId.ContainsKey(product.productId))
                Debug.LogError($"[ShopProductCatalog] 商品 ID 重复：{product.productId}");
            else
                byProductId.Add(product.productId, product);
            if (product.kind == ShopProductKind.Troop && !string.IsNullOrEmpty(product.bookEntryId))
                troopBookEntries.Add(product.bookEntryId, product);
        }
    }
}
