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
