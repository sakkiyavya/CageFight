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
    public const string DefaultVideoTitle = "视频补给";
    public bool showVideo = true;
    public string videoTitle = DefaultVideoTitle;
    public string VideoTitle => ResolveVideoTitle(videoTitle);

    public static string ResolveVideoTitle(string title) =>
        string.IsNullOrWhiteSpace(title) ? DefaultVideoTitle : title.Trim();

    public const int GoldVideoSupplyAmount = 100;
    public const int DiamondVideoSupplyAmount = 5;
    public const string AdventureRowId = "adventure";
    public const string GoldenPickaxeClaimId = "mine_golden_pickaxe";
    public const int GoldenPickaxeDiamondBonus = 5;
    public const string SuperMinecartClaimId = "mine_super_minecart";
    public const int SuperMinecartCapacityBonus = 100;
    public List<Section> sections = new List<Section>();
    [HideInInspector] public List<string> sectionOrder = new List<string>();
    private static ShopGiftPackCatalog loadedCatalog;

    // 未排序的旧配置沿用冒险、自定义、视频的顺序。只按稳定 ID 排序，保留隐藏和空栏目。
    public List<(string Id, string Title, bool Shown, int CustomIndex)> OrderedSections()
    {
        var rows = new List<(string Id, string Title, bool Shown, int CustomIndex)>
        {
            (AdventureRowId, adventureTitle, showAdventure, -1)
        };
        for (int i = 0; i < (sections?.Count ?? 0); i++)
        {
            var section = sections[i];
            if (section != null && !string.IsNullOrEmpty(section.id))
                rows.Add((section.id, section.title, true, i));
        }
        rows.Add((VideoRowId, VideoTitle, showVideo, -1));
        if (sectionOrder == null) return rows;
        int next = 0;
        foreach (string id in sectionOrder)
        {
            int index = rows.FindIndex(next, row => row.Id == id);
            if (index < 0) continue; // 已删除或重复的 ID 不占位置。
            var row = rows[index];
            rows.RemoveAt(index);
            rows.Insert(next++, row);
        }
        return rows;
    }

    internal static ShopGiftPackCatalog Load()
    {
        if (!loadedCatalog) loadedCatalog = Resources.Load<ShopGiftPackCatalog>(ResourcePath);
        return loadedCatalog;
    }

    // 商品定义仍供礼包、图鉴和兵营读取。固定赠品从上架起就保留给原礼包，与玩家是否已达门槛无关。
    public static Offer GiftSource(ShopProductKind kind, string contentId)
    {
        if (kind != ShopProductKind.Troop && kind != ShopProductKind.Engineer) return null;
        return FindGift((kind == ShopProductKind.Troop ? "troop/" : "engineer/") + contentId, -1);
    }

    // 上架礼包里的武器不单卖，包括可重复领取和多选一。与玩家是否已领取无关。
    public static Offer WeaponGiftSource(int index)
    {
        if (index < 0) return null;
        var catalog = Load();
        if (!catalog || catalog.offers == null) return null;
        foreach (var offer in catalog.offers)
            if (offer != null && offer.visible && offer.weaponIndices?.Contains(index) == true)
                return offer;
        return null;
    }

    // 礼包之间的互斥及旧存档补发只看原来的固定赠品。
    internal static Offer FixedWeaponGiftSource(int index) => index < 0 ? null : FindGift(null, index);

    private static Offer FindGift(string productId, int weaponIndex)
    {
        var catalog = Load();
        if (!catalog || catalog.offers == null) return null;
        foreach (var offer in catalog.offers)
        {
            if (offer == null || !offer.visible || !offer.HasOneTimeClaim) continue;
            // 单项自选（如神奇发条）也是固定赠品。多选一时不能封掉其他未选商品。
            if (offer.ChooseOne && ((offer.productIds?.Count ?? 0) + (offer.weaponIndices?.Count ?? 0) > 1 ||
                offer.goldBars > 0 || offer.diamonds > 0 || offer.HasKeys || offer.HasHeroChoices)) continue;
            if (productId != null ? offer.productIds?.Contains(productId) == true
                : offer.weaponIndices?.Contains(weaponIndex) == true) return offer;
        }
        return null;
    }

    // 顶栏只跟随可重复领取的单币种补给，避免把同一行的限领礼包当成常规奖励。
    internal static int VideoSupplyAmount(bool diamond)
    {
        var catalog = Load();
        if (catalog && catalog.offers != null)
        {
            foreach (var offer in catalog.offers)
            {
                if (offer == null || !offer.visible || offer.RowId != VideoRowId ||
                    offer.payment != Payment.Video || offer.unlockCondition != UnlockCondition.None ||
                    offer.HasOneTimeClaim || offer.HasItems || !offer.IsValid) continue;
                if (diamond && offer.goldBars == 0) return offer.diamonds;
                if (!diamond && offer.diamonds == 0) return offer.goldBars;
            }
        }
        return diamond ? DiamondVideoSupplyAmount : GoldVideoSupplyAmount;
    }

    internal static IEnumerable<TroopDefinition> RecruitedHeroes(UserGlobalInfo info, string raceId)
    {
        if (!info) yield break;
        var catalog = Load();
        if (!catalog || catalog.offers == null) yield break;
        foreach (var offer in catalog.offers)
        {
            if (offer == null || !offer.HasHeroChoices || offer.GetUnlockHint(info) != null) continue;
            // 未指定额外种族的礼包只写入拥有记录，由各族大本营自己的英雄名单决定能否出战。
            if (string.IsNullOrEmpty(offer.heroRaceId) ||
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
    [NonSerialized] private Sprite brassKeyArtwork, crystalKeyArtwork;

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
        [InspectorName("猫卫军需")] CatGuardCache = 11,
        [InspectorName("黄铜钥匙")] BrassKey = 12,
        [InspectorName("水晶钥匙")] CrystalKey = 13
    }

    public enum Payment
    {
        [InspectorName("钻石购买")] Diamond,
        [InspectorName("金币购买")] Gold,
        [InspectorName("观看视频")] Video,
        [InspectorName("免费领取")] Free,
        // 旧礼包资源的序号 4 保持不变，按单条完整观看结算，沿用原来的每日限额。
        [InspectorName("每日限次视频")] DailyVideo = 4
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
        // 直接复用胜利界面的两张独立钥匙图，旧礼包配置也能使用。
        if (artwork == Artwork.BrassKey)
        {
            if (!brassKeyArtwork) brassKeyArtwork = Resources.Load<Sprite>("FairyGUI/Victory/BrassKey");
            return brassKeyArtwork;
        }
        if (artwork == Artwork.CrystalKey)
        {
            if (!crystalKeyArtwork) crystalKeyArtwork = Resources.Load<Sprite>("FairyGUI/Victory/CrystalKey");
            return crystalKeyArtwork;
        }
        return null;
    }

    public enum MineBonus { None, DiamondRate, GoldCapacity, DiamondCapacity }

    public readonly struct Reward
    {
        public readonly int Gold, Diamonds, BrassKeys, CrystalKeys;
        public readonly ShopProductDefinition Product;
        public readonly int WeaponIndex;
        public readonly TroopDefinition Hero;
        public readonly MineBonus Bonus;
        public bool IsMineBonus => Bonus != MineBonus.None;
        public bool UsesGoldIcon => Gold > 0 || Bonus == MineBonus.GoldCapacity;
        public int Amount => Gold + Diamonds + BrassKeys + CrystalKeys;
        public bool UsesCurrencyIcon => Amount > 0 || IsMineBonus;

        private Reward(int gold, int diamonds, ShopProductDefinition product, int weaponIndex, TroopDefinition hero = null,
            MineBonus bonus = MineBonus.None, int brassKeys = 0, int crystalKeys = 0)
        {
            Gold = gold; Diamonds = diamonds; BrassKeys = brassKeys; CrystalKeys = crystalKeys;
            Product = product; WeaponIndex = weaponIndex; Hero = hero; Bonus = bonus;
        }

        internal static Reward GoldBars(int amount) => new Reward(amount, 0, null, -1);
        internal static Reward Gems(int amount) => new Reward(0, amount, null, -1);
        internal static Reward Brass(int amount) => new Reward(0, 0, null, -1, brassKeys: amount);
        internal static Reward Crystal(int amount) => new Reward(0, 0, null, -1, crystalKeys: amount);
        internal static Reward Item(ShopProductDefinition product) => new Reward(0, 0, product, -1);
        internal static Reward Weapon(int index) => new Reward(0, 0, null, index);
        internal static Reward HeroChoice(TroopDefinition hero) => new Reward(0, 0, null, -1, hero);

        internal static Reward MineUpgrade(MineBonus bonus) => new Reward(0, 0, null, -1, bonus: bonus);

        public string IconLabel => IsMineBonus ? MineBonusText : Label;
        private string MineBonusText => Bonus switch
        {
            MineBonus.DiamondRate => $"+{GoldenPickaxeDiamondBonus}/小时",
            MineBonus.GoldCapacity or MineBonus.DiamondCapacity => $"上限+{SuperMinecartCapacityBonus}",
            _ => string.Empty
        };

        public string Label => IsMineBonus ? (UsesGoldIcon ? "矿洞金条" : "矿洞钻石") + MineBonusText :
            Gold > 0 ? $"金条 ×{Gold:N0}" : Diamonds > 0 ? $"钻石 ×{Diamonds:N0}" :
            BrassKeys > 0 ? $"黄铜钥匙 ×{BrassKeys:N0}" : CrystalKeys > 0 ? $"水晶钥匙 ×{CrystalKeys:N0}" :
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
        // 仅用于兼容旧版序列化数据，不能用于计算领取条件。
        [HideInInspector] public int videosPerClaim = 1;
        [Min(1)] public int dailyClaimLimit = 3;
        [HideInInspector] public string dailyClaimId;
        public List<string> productIds = new List<string>();
        public List<int> weaponIndices = new List<int>();
        public List<TroopDefinition> heroChoices = new List<TroopDefinition>();
        public string heroRaceId;
        public string oneTimeClaimId;
        public bool hideUntilUnlocked;
        [Min(0)] public int goldBars = 100;
        [Min(0)] public int diamonds;
        [Min(0)] public int brassKeys;
        [Min(0)] public int crystalKeys;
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
        public const int HeroChoiceCount = 3;
        public static bool IsRewardHero(TroopDefinition hero) =>
            hero && hero.HeroOnly && !hero.StageEnemyOnly && !string.IsNullOrWhiteSpace(hero.Id) &&
            (hero.HeroRule || !string.IsNullOrWhiteSpace(hero.PrefabKey));
        public bool ChooseOne => HasHeroChoices || artwork == Artwork.DarkChoice || artwork == Artwork.WeaponChoice || artwork == Artwork.StandardChoice;
        // 旧存档可能在限领改动前买到或抽到大卫-戴。只替换这一个兵种，原礼包的货币照发。
        internal Offer ChoicesFor(UserGlobalInfo user)
        {
            if (ChooseOne) return this;
            if (oneTimeClaimId != "adventure_dark_bundle" || !user || !user.IsTroopOwned("huge_monster") ||
                productIds?.Contains("troop/huge_monster") != true ||
                !ShopProductCatalog.TryGetProduct("troop/huge_monster", out var original)) return null;

            var choices = new Offer { goldBars = 0, artwork = Artwork.DarkChoice, payment = payment };
            foreach (var id in new[] { "troop/jierui", "troop/invincible", "troop/skunk" })
                if (ShopProductCatalog.TryGetProduct(id, out var product) &&
                    product.recruitDiamondPrice == original.recruitDiamondPrice && DailyRecruitment.Eligible(user, product))
                    choices.productIds.Add(id);
            if (choices.productIds.Count == 0) choices.brassKeys = 1;
            return choices;
        }

        internal IEnumerable<Reward> ClaimRewards(Reward? choice)
        {
            if (ChooseOne && choice.HasValue)
            {
                yield return choice.Value;
                yield break;
            }
            foreach (var reward in Rewards())
                yield return choice.HasValue && reward.Product?.productId == "troop/huge_monster"
                    ? choice.Value : reward;
        }

        internal bool IsOtherGift(Reward reward)
        {
            var source = reward.Product != null ? GiftSource(reward.Product.kind, reward.Product.contentId)
                : reward.Hero ? GiftSource(ShopProductKind.Troop, reward.Hero.Id)
                : FixedWeaponGiftSource(reward.WeaponIndex);
            return source != null && source != this;
        }
        public bool GrantsGoldenPickaxe => oneTimeClaimId == GoldenPickaxeClaimId;
        public bool GrantsSuperMinecart => oneTimeClaimId == SuperMinecartClaimId;
        public bool IsMineUpgrade => GrantsGoldenPickaxe || GrantsSuperMinecart;
        public bool HasKeys => brassKeys > 0 || crystalKeys > 0;
        public bool HasItems => HasKeys || IsMineUpgrade || HasHeroChoices || (productIds?.Count ?? 0) + (weaponIndices?.Count ?? 0) > 0;
        public bool HasRewards => goldBars > 0 || diamonds > 0 || HasItems;
        public bool IsDailyVideo => payment == Payment.DailyVideo;
        public int VideosNeeded => payment == Payment.Video || IsDailyVideo ? 1 : 0;
        // 冒险和累计广告礼包按存档限领，支付方式不能覆盖此规则。
        public bool RequiresOneTimeClaim => HasHeroChoices || RowId == AdventureRowId ||
            unlockCondition == UnlockCondition.RewardedVideos || payment == Payment.Free;
        public bool HasOneTimeClaim => (!IsDailyVideo || RequiresOneTimeClaim) && !string.IsNullOrWhiteSpace(oneTimeClaimId);
        public int Price => payment == Payment.Gold ? goldPrice : payment == Payment.Diamond ? diamondPrice : 0;
        // The mine upgrade can reuse the existing home reward placement if no dedicated one is assigned.
        public string VideoPlacement => RewardedAdSettings.Resolve(videoAdUnitId,
            IsMineUpgrade ? RewardedAdSettings.Current?.homeGoldAdUnitId : null);
        public string PriceText => payment == Payment.Free ? "免费领取" :
            VideosNeeded > 0 ? (string.IsNullOrWhiteSpace(VideoPlacement) ? "视频暂未开放" : IsMineUpgrade || IsDailyVideo ? "看 1 次广告" : "看视频领取") : Price == 0 ? "仅展示" :
            $"{Price:N0} {(payment == Payment.Gold ? "金条" : "钻石")}";

        public bool HasValidItems()
        {
            if (brassKeys < 0 || crystalKeys < 0 || (HasKeys && (IsMineUpgrade || HasHeroChoices))) return false;
            if (IsMineUpgrade && (payment != Payment.Video || ChooseOne || goldBars != 0 || diamonds != 0 ||
                (weaponIndices?.Count ?? 0) != 0 || (productIds?.Count ?? 0) != 0)) return false;
            if (HasHeroChoices)
            {
                if (heroChoices.Count != HeroChoiceCount ||
                    goldBars != 0 || diamonds != 0 || (productIds?.Count ?? 0) != 0 || (weaponIndices?.Count ?? 0) != 0)
                    return false;
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var hero in heroChoices)
                    if (!IsRewardHero(hero) || !ids.Add(hero.Id)) return false;
            }
            if (productIds != null)
                for (int i = 0; i < productIds.Count; i++)
                    if (!ShopProductCatalog.TryGetProduct(productIds[i], out var product) ||
                        (product.kind != ShopProductKind.Spell && product.kind != ShopProductKind.Troop &&
                            product.kind != ShopProductKind.Engineer) ||
                        productIds.IndexOf(productIds[i]) != i) return false;
            if (weaponIndices != null)
                for (int i = 0; i < weaponIndices.Count; i++)
                    if (!EngineerWeaponEquipment.IsUniversal(weaponIndices[i]) || weaponIndices.IndexOf(weaponIndices[i]) != i) return false;
            return true;
        }

        public bool IsValid => !string.IsNullOrWhiteSpace(title) && Enum.IsDefined(typeof(Payment), payment) &&
            Price >= 0 && (!IsDailyVideo || dailyClaimLimit > 0) &&
            goldBars >= 0 && diamonds >= 0 && HasRewards && HasValidItems() && HasValidUnlockCondition;
        public bool CanPurchase => IsValid && (!RequiresOneTimeClaim || HasOneTimeClaim) && (payment switch
        {
            Payment.Free => true,
            Payment.DailyVideo => !string.IsNullOrWhiteSpace(dailyClaimId) && !string.IsNullOrWhiteSpace(VideoPlacement),
            Payment.Video => !string.IsNullOrWhiteSpace(VideoPlacement),
            _ => Price > 0
        });

        public static string EngineerName(EngineerDefinition engineer) => FairyGuiEngineerRoster.Presentation(engineer).Name;

        public static string ProductName(ShopProductDefinition product)
        {
            if (product.kind == ShopProductKind.Engineer && ResourceManager.Instance != null &&
                ResourceManager.Instance.TryGetEngineer(product.contentId, out var engineer))
                return EngineerName(engineer);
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
                return $"累计观看{requiredVideoCount}次广告解锁" + (VideosNeeded > 0 ? "，另看1次领取" : "");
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
            if (GrantsGoldenPickaxe) yield return Reward.MineUpgrade(MineBonus.DiamondRate);
            if (GrantsSuperMinecart)
            {
                yield return Reward.MineUpgrade(MineBonus.GoldCapacity);
                yield return Reward.MineUpgrade(MineBonus.DiamondCapacity);
            }
            if (goldBars > 0) yield return Reward.GoldBars(goldBars);
            if (diamonds > 0) yield return Reward.Gems(diamonds);
            if (brassKeys > 0) yield return Reward.Brass(brassKeys);
            if (crystalKeys > 0) yield return Reward.Crystal(crystalKeys);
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

        public string RewardText => GetRewardText(null);

        public string GetRewardText(IReadOnlyDictionary<string, string> productNames)
        {
            var parts = new List<string>();
            foreach (var reward in Rewards())
                parts.Add(reward.Product != null && productNames != null &&
                    productNames.TryGetValue(reward.Product.productId, out var name) && !string.IsNullOrWhiteSpace(name)
                        ? name : reward.Label);
            return (ChooseOne ? "任选一项\n" : "") + string.Join(" · ", parts);
        }
    }
}
