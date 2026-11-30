using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public sealed class ShopGiftPackCatalog : ScriptableObject
{
    public const string ResourcePath = "Shop/ShopGiftPackCatalog";
    [FormerlySerializedAs("showTab")] public bool showAdventure = true;
    public string tabTitle = "礼包";
    public string adventureTitle = "冒险礼包";
    public const string VideoRowId = "video";
    public const string AdventureRowId = "adventure";
    public List<Section> sections = new List<Section>();

    [Serializable]
    public sealed class Section
    {
        public string id;
        public string title;
    }

    public List<Offer> offers = new List<Offer>();
    [SerializeField] private ArtworkPreset[] artworkPresets = Array.Empty<ArtworkPreset>();

    public enum Artwork
    {
        [InspectorName("出征补给")] BundleStarter = 0,
        [InspectorName("工坊金库")] BundleGoldCache = 1,
        [InspectorName("矿洞珍藏")] BundleGemCache = 2,
        [InspectorName("远征补给")] BundleExpedition = 3,
        [InspectorName("暗黑自选礼包")] DarkChoice = 4,
        [InspectorName("武器自选礼包")] WeaponChoice = 5,
        [InspectorName("普通自选礼包")] StandardChoice = 6,
        [InspectorName("金条多多")] GoldBars = 7,
        [InspectorName("钻石多多")] Diamonds = 8
    }

    public enum Payment
    {
        [InspectorName("钻石购买")] Diamond,
        [InspectorName("金币购买")] Gold,
        [InspectorName("观看视频")] Video
    }

    public enum UnlockCondition
    {
        [InspectorName("无限制")] None = 0,
        [InspectorName("累计看完激励视频")] RewardedVideos = 1,
        [InspectorName("打到指定关卡")] StageReached = 2
    }

    [Serializable]
    private struct ArtworkPreset
    {
        public Artwork artwork;
        public Sprite sprite;
    }

    public Sprite ResolveArtwork(Artwork artwork, Sprite customImage)
    {
        if (customImage != null) return customImage;
        foreach (var preset in artworkPresets)
            if (preset.artwork == artwork)
                return preset.sprite;
        return null;
    }

    [Serializable]
    public sealed class Offer
    {
        public bool visible = true;
        public string title = "新礼包";
        [TextArea(2, 4)] public string description;
        public Artwork artwork;
        public Sprite image;
        public string rowId;
        public string RowId => string.IsNullOrEmpty(rowId) ? AdventureRowId : rowId;
        public Payment payment;
        [Min(0)] public int diamondPrice;
        [Min(0)] public int goldPrice;
        public string videoAdUnitId;
        public List<string> productIds = new List<string>();
        public List<int> weaponIndices = new List<int>();
        [Min(0)] public int goldBars = 100;
        [Min(0)] public int diamonds;
        public UnlockCondition unlockCondition;
        [Min(1)] public int requiredVideoCount = 1;
        public int requiredChapterId;
        public int requiredStageId;
        public int requiredStageNumber;

        public bool HasValidUnlockCondition => unlockCondition switch
        {
            UnlockCondition.None => true,
            UnlockCondition.RewardedVideos => requiredVideoCount > 0,
            UnlockCondition.StageReached => requiredChapterId > 0 && requiredStageNumber > 0 &&
                StageProgression.IsPlayableStage(requiredStageId) && !StageProgression.IsLocalTestStage(requiredStageId),
            _ => false
        };

        public bool HasItems => (productIds?.Count ?? 0) + (weaponIndices?.Count ?? 0) > 0;
        public int Price => payment == Payment.Gold ? goldPrice : payment == Payment.Diamond ? diamondPrice : 0;
        public string PriceText => payment == Payment.Video ? (string.IsNullOrWhiteSpace(videoAdUnitId) ? "视频暂未开放" : "看视频领取") : Price == 0 ? "仅展示" :
            $"{Price:N0} {(payment == Payment.Gold ? "金币" : "钻石")}";

        public bool HasValidItems()
        {
            if (productIds != null)
                for (int i = 0; i < productIds.Count; i++)
                    if (!ShopProductCatalog.TryGetProduct(productIds[i], out var product) ||
                        (product.kind != ShopProductKind.Spell && product.kind != ShopProductKind.Troop) ||
                        productIds.IndexOf(productIds[i]) != i) return false;
            if (weaponIndices != null)
                for (int i = 0; i < weaponIndices.Count; i++)
                    if (!EngineerWeaponEquipment.IsUniversal(weaponIndices[i]) || weaponIndices.IndexOf(weaponIndices[i]) != i) return false;
            return true;
        }

        public bool IsValid => !string.IsNullOrWhiteSpace(title) && Enum.IsDefined(typeof(Payment), payment) &&
            Price >= 0 &&
            goldBars >= 0 && diamonds >= 0 && (goldBars > 0 || diamonds > 0 || HasItems) && HasValidItems() && HasValidUnlockCondition;
        public bool CanPurchase => IsValid && (payment == Payment.Video ? !string.IsNullOrWhiteSpace(videoAdUnitId) : Price > 0);

        public static string ProductName(ShopProductDefinition product)
        {
            if (product.kind == ShopProductKind.Troop && !string.IsNullOrWhiteSpace(product.recruitName)) return product.recruitName;
            if (product.kind == ShopProductKind.Spell && ResourceManager.Instance != null &&
                ResourceManager.Instance.TryGetSpell(product.contentId, out var spell) && !string.IsNullOrEmpty(spell.DisplayName))
                return spell.DisplayName;
            return product.contentId;
        }

        public string GetUnlockHint(UserGlobalInfo info)
        {
            if (!HasValidUnlockCondition) return "解锁条件未配置";
            switch (unlockCondition)
            {
                case UnlockCondition.RewardedVideos:
                    int watched = info != null ? info.RewardedVideoCompletedCount : 0;
                    return watched >= requiredVideoCount ? null : $"看视频 {watched}/{requiredVideoCount}";
                case UnlockCondition.StageReached:
                    bool chapterOpen = requiredChapterId != StageProgression.CatChapter || StageProgression.IsCatCampaignOpen(info);
                    return info != null && chapterOpen && StageProgression.IsNormalUnlocked(info, requiredStageId)
                        ? null : $"打到第{requiredChapterId}章第{requiredStageNumber}关";
                default:
                    return null;
            }
        }

        public string RewardText
        {
            get
            {
                string gold = goldBars > 0 ? $"金条 ×{goldBars:N0}" : string.Empty;
                string gem = diamonds > 0 ? $"钻石 ×{diamonds:N0}" : string.Empty;
                var parts = new List<string>();
                if (gold.Length > 0) parts.Add(gold);
                if (gem.Length > 0) parts.Add(gem);
                if (productIds != null)
                    foreach (var id in productIds)
                        if (ShopProductCatalog.TryGetProduct(id, out var product)) parts.Add(ProductName(product));
                if (weaponIndices != null)
                    foreach (int index in weaponIndices)
                        if (EngineerWeaponEquipment.IsUniversal(index)) parts.Add(EngineerWeaponEquipment.Names[index]);
                return string.Join(" · ", parts);
            }
        }
    }
}
