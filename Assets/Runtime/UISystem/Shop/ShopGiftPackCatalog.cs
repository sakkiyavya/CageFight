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
    public const int GoldVideoSupplyAmount = 100;
    public const int DiamondVideoSupplyAmount = 5;
    public const string AdventureRowId = "adventure";
    public const string GoldenPickaxeClaimId = "mine_golden_pickaxe";
    public const int GoldenPickaxeDiamondBonus = 5;
    public List<Section> sections = new List<Section>();
    private static ShopGiftPackCatalog loadedCatalog;

    internal static ShopGiftPackCatalog Load()
    {
        if (!loadedCatalog) loadedCatalog = Resources.Load<ShopGiftPackCatalog>(ResourcePath);
        return loadedCatalog;
    }

    internal static IEnumerable<TroopDefinition> RecruitedHeroes(UserGlobalInfo info, string raceId)
    {
        if (!info) yield break;
        var catalog = Load();
        if (!catalog || catalog.offers == null) yield break;
        foreach (var offer in catalog.offers)
        {
            if (offer == null || !offer.HasHeroChoices || offer.GetUnlockHint(info) != null) continue;
            if (!string.IsNullOrEmpty(offer.heroRaceId) &&
                !string.Equals(offer.heroRaceId, raceId, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var hero in offer.heroChoices)
                if (hero && info.IsTroopOwned(hero.Id)) yield return hero;
        }
    }

    [Serializable]
    public sealed class Section
    {
        public string id;
        public string title;
    }

    public List<Offer> offers = new List<Offer>
    {
        new Offer { title = "金条补给", artwork = Artwork.GoldBars, rowId = VideoRowId,
            payment = Payment.Video, goldBars = GoldVideoSupplyAmount },
        new Offer { title = "钻石补给", artwork = Artwork.Diamonds, rowId = VideoRowId,
            payment = Payment.Video, goldBars = 0, diamonds = DiamondVideoSupplyAmount }
    };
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
        [InspectorName("钻石多多")] Diamonds = 8,
        [InspectorName("鼠匠工具箱")] MouseToolbox = 9,
        [InspectorName("矿灯补给")] MinerLantern = 10,
        [InspectorName("猫卫军需")] CatGuardCache = 11
    }

    public enum Payment
    {
        [InspectorName("钻石购买")] Diamond,
        [InspectorName("金币购买")] Gold,
        [InspectorName("观看视频")] Video,
        [InspectorName("免费领取")] Free
    }

    public enum UnlockCondition
    {
        [InspectorName("无限制")] None = 0,
        [InspectorName("累计看完激励视频")] RewardedVideos = 1,
        [InspectorName("打到指定关卡")] StageReached = 2,
        [InspectorName("通关指定关卡")] StageCleared = 3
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

    public readonly struct Reward
    {
        public readonly int Gold, Diamonds;
        public readonly ShopProductDefinition Product;
        public readonly int WeaponIndex;
        public readonly TroopDefinition Hero;
        public readonly bool GoldenPickaxe;

        private Reward(int gold, int diamonds, ShopProductDefinition product, int weaponIndex, TroopDefinition hero = null, bool goldenPickaxe = false)
        { Gold = gold; Diamonds = diamonds; Product = product; WeaponIndex = weaponIndex; Hero = hero; GoldenPickaxe = goldenPickaxe; }

        internal static Reward GoldBars(int amount) => new Reward(amount, 0, null, -1);
        internal static Reward Gems(int amount) => new Reward(0, amount, null, -1);
        internal static Reward Item(ShopProductDefinition product) => new Reward(0, 0, product, -1);
        internal static Reward Weapon(int index) => new Reward(0, 0, null, index);
        internal static Reward HeroChoice(TroopDefinition hero) => new Reward(0, 0, null, -1, hero);

        internal static Reward MineUpgrade() => new Reward(0, 0, null, -1, goldenPickaxe: true);

        public string Label => GoldenPickaxe ? $"矿洞钻石 +{GoldenPickaxeDiamondBonus}/小时" : Gold > 0 ? $"金条 ×{Gold:N0}" : Diamonds > 0 ? $"钻石 ×{Diamonds:N0}" :
            Hero ? Hero.DisplayName : Product != null ? Offer.ProductName(Product) : EngineerWeaponEquipment.Names[WeaponIndex];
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
        public List<TroopDefinition> heroChoices = new List<TroopDefinition>();
        public string heroRaceId;
        public string oneTimeClaimId;
        public bool hideUntilUnlocked;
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
            UnlockCondition.StageReached or UnlockCondition.StageCleared => requiredChapterId > 0 && requiredStageNumber > 0 &&
                StageProgression.IsPlayableStage(requiredStageId) && !StageProgression.IsLocalTestStage(requiredStageId),
            _ => false
        };

        public bool HasHeroChoices => heroChoices?.Count > 0;
        public bool ChooseOne => HasHeroChoices || artwork == Artwork.DarkChoice || artwork == Artwork.WeaponChoice || artwork == Artwork.StandardChoice;
        public bool GrantsGoldenPickaxe => oneTimeClaimId == GoldenPickaxeClaimId;
        public bool HasItems => GrantsGoldenPickaxe || HasHeroChoices || (productIds?.Count ?? 0) + (weaponIndices?.Count ?? 0) > 0;
        public bool HasOneTimeClaim => !string.IsNullOrWhiteSpace(oneTimeClaimId);
        public int Price => payment == Payment.Gold ? goldPrice : payment == Payment.Diamond ? diamondPrice : 0;
        // The mine upgrade can reuse the existing home reward placement if no dedicated one is assigned.
        public string VideoPlacement => RewardedAdSettings.Resolve(videoAdUnitId,
            GrantsGoldenPickaxe ? RewardedAdSettings.Current?.homeGoldAdUnitId : null);
        public string PriceText => payment == Payment.Free ? "免费领取" :
            payment == Payment.Video ? (string.IsNullOrWhiteSpace(VideoPlacement) ? "视频暂未开放" : GrantsGoldenPickaxe ? "看 1 次广告" : "看视频领取") : Price == 0 ? "仅展示" :
            $"{Price:N0} {(payment == Payment.Gold ? "金条" : "钻石")}";

        public bool HasValidItems()
        {
            if (GrantsGoldenPickaxe && (ChooseOne || goldBars != 0 || diamonds != 0 ||
                (weaponIndices?.Count ?? 0) != 0 || (productIds?.Count ?? 0) != 0)) return false;
            if (HasHeroChoices)
            {
                if (heroChoices.Count != 3 || unlockCondition != UnlockCondition.StageCleared || !HasOneTimeClaim ||
                    goldBars != 0 || diamonds != 0 || (productIds?.Count ?? 0) != 0 || (weaponIndices?.Count ?? 0) != 0)
                    return false;
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var hero in heroChoices)
                    if (!hero || !hero.HeroOnly || hero.StageEnemyOnly || string.IsNullOrWhiteSpace(hero.Id) ||
                        (!hero.HeroRule && string.IsNullOrWhiteSpace(hero.PrefabKey)) || !ids.Add(hero.Id)) return false;
            }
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
        public bool CanPurchase => IsValid && (payment switch
        {
            Payment.Free => HasOneTimeClaim,
            Payment.Video => !string.IsNullOrWhiteSpace(VideoPlacement),
            _ => Price > 0
        });

        public static string ProductName(ShopProductDefinition product)
        {
            if (product.kind == ShopProductKind.Troop && !string.IsNullOrWhiteSpace(product.recruitName)) return product.recruitName;
            if (product.kind == ShopProductKind.Spell && ResourceManager.Instance != null &&
                ResourceManager.Instance.TryGetSpell(product.contentId, out var spell) && !string.IsNullOrEmpty(spell.DisplayName))
                return spell.DisplayName;
            return product.contentId;
        }

        public string UnlockConditionText(UserGlobalInfo info)
        {
            if (!HasValidUnlockCondition) return "解锁条件未配置";
            if (unlockCondition == UnlockCondition.StageReached) return $"达到第{requiredChapterId}章第{requiredStageNumber}关解锁";
            if (unlockCondition == UnlockCondition.StageCleared) return $"通关第{requiredChapterId}章第{requiredStageNumber}关解锁";
            if (unlockCondition == UnlockCondition.RewardedVideos)
            {
                int watched = Mathf.Min(info != null ? info.RewardedVideoCompletedCount : 0, requiredVideoCount);
                return $"观看视频 {watched}/{requiredVideoCount} 次解锁";
            }
            return "无需解锁";
        }

        public string GetUnlockHint(UserGlobalInfo info)
        {
            if (!HasValidUnlockCondition) return "解锁条件未配置";
            switch (unlockCondition)
            {
                case UnlockCondition.RewardedVideos:
                    int watched = info != null ? info.RewardedVideoCompletedCount : 0;
                    return watched >= requiredVideoCount ? null : UnlockConditionText(info);
                case UnlockCondition.StageReached:
                    bool chapterOpen = requiredChapterId != StageProgression.CatChapter || StageProgression.IsCatCampaignOpen(info);
                    return info != null && chapterOpen && StageProgression.IsNormalUnlocked(info, requiredStageId)
                        ? null : UnlockConditionText(info);
                case UnlockCondition.StageCleared:
                    return info && info.IsStageCleared(requiredStageId, false) ? null : UnlockConditionText(info);
                default:
                    return null;
            }
        }

        public IEnumerable<Reward> Rewards()
        {
            if (GrantsGoldenPickaxe) yield return Reward.MineUpgrade();
            if (goldBars > 0) yield return Reward.GoldBars(goldBars);
            if (diamonds > 0) yield return Reward.Gems(diamonds);
            if (productIds != null)
                foreach (var id in productIds)
                    if (ShopProductCatalog.TryGetProduct(id, out var product)) yield return Reward.Item(product);
            if (weaponIndices != null)
                foreach (int index in weaponIndices)
                    if (EngineerWeaponEquipment.IsUniversal(index)) yield return Reward.Weapon(index);
            if (heroChoices != null)
                foreach (var hero in heroChoices)
                    if (hero) yield return Reward.HeroChoice(hero);
        }

        public string RewardText
        {
            get
            {
                var parts = new List<string>();
                foreach (var reward in Rewards()) parts.Add(reward.Label);
                return (ChooseOne ? "任选一项\n" : "") + string.Join(" · ", parts);
            }
        }
    }
}
