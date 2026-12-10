using UnityEngine;

public sealed class RewardedAdSettings : ScriptableObject
{
    private const string ResourceName = "RewardedAdSettings";
    public const string AssetPath = "Assets/Resources/" + ResourceName + ".asset";

    public string adUnitId;
    public string homeGoldAdUnitId;
    public string homeDiamondAdUnitId;
    public string shopGoldAdUnitId;
    public string shopDiamondAdUnitId;
    public string victoryAdUnitId;
    public string recruitRefreshAdUnitId;
    public string crystalChestAdUnitId;

    public static string CrystalChestPlacement
    {
        get
        {
            var settings = Current;
            if (!settings) return string.Empty;
            if (!string.IsNullOrWhiteSpace(settings.crystalChestAdUnitId)) return settings.crystalChestAdUnitId.Trim();
            if (!string.IsNullOrWhiteSpace(settings.shopDiamondAdUnitId)) return settings.shopDiamondAdUnitId.Trim();
            if (!string.IsNullOrWhiteSpace(settings.adUnitId)) return settings.adUnitId.Trim();
            if (!string.IsNullOrWhiteSpace(settings.homeDiamondAdUnitId)) return settings.homeDiamondAdUnitId.Trim();
            if (!string.IsNullOrWhiteSpace(settings.shopGoldAdUnitId)) return settings.shopGoldAdUnitId.Trim();
            return settings.homeGoldAdUnitId?.Trim() ?? string.Empty;
        }
    }

    private static RewardedAdSettings cached;

    public static RewardedAdSettings Current
    {
        get
        {
            if (!cached) cached = Resources.Load<RewardedAdSettings>(ResourceName);
            return cached;
        }
    }

    public static string Resolve(string entryAdUnitId)
    {
        return !string.IsNullOrWhiteSpace(entryAdUnitId)
            ? entryAdUnitId.Trim()
            : Current?.adUnitId?.Trim() ?? string.Empty;
    }

    public static string Resolve(string entryAdUnitId, string originalAdUnitId)
    {
        return Resolve(string.IsNullOrWhiteSpace(entryAdUnitId) ? originalAdUnitId : entryAdUnitId);
    }
}
