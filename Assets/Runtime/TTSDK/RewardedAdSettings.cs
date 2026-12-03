using UnityEngine;

public sealed class RewardedAdSettings : ScriptableObject
{
    private const string ResourceName = "RewardedAdSettings";
    public const string AssetPath = "Assets/Resources/" + ResourceName + ".asset";

    public string adUnitId;

    private static RewardedAdSettings cached;

    public static string Resolve(string legacyAdUnitId)
    {
        if (!cached) cached = Resources.Load<RewardedAdSettings>(ResourceName);
        string id = cached && !string.IsNullOrWhiteSpace(cached.adUnitId) ? cached.adUnitId : legacyAdUnitId;
        return id?.Trim() ?? string.Empty;
    }
}
