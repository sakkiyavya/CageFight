using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

public sealed partial class FairyGuiShopBridge
{
    private readonly Dictionary<Sprite, NTexture> _giftTextures = new Dictionary<Sprite, NTexture>();
    private readonly List<(ShopGiftPackCatalog.Offer Offer, GComponent Card, GButton Button, GTextField Condition)> _giftActions =
        new List<(ShopGiftPackCatalog.Offer, GComponent, GButton, GTextField)>();
    private GComponent _giftPage;

    private void BindGiftPacks()
    {
        var catalog = ShopGiftPackCatalog.Load();
        var categoryTabs = _shopShell.GetController("CategoryTabs");
        var home = _shopShell.GetChild("HomeTabBar")?.asCom;
        var homeTabs = home?.GetController("HomeTabs");
        var page = home?.GetChild("BundlePage")?.asCom;
        if (categoryTabs == null || homeTabs == null || page == null) return;

        _giftPage = page;
        var bundleTab = home.GetChild("bundleTab")?.asButton;
        if (bundleTab != null && catalog && !string.IsNullOrWhiteSpace(catalog.tabTitle))
            bundleTab.title = catalog.tabTitle;
        bool IsGiftTabSelected() => categoryTabs.selectedIndex == 0 && homeTabs.selectedIndex == 0;
        void OnGiftTabChanged()
        {
            if (IsGiftTabSelected()) RefreshGiftPacks();
            else ShopSecondaryDialogs.CloseOwnedBy(page);
        }

        if (catalog) LayoutGiftRows(catalog, page, IsGiftTabSelected);
        else BindVideoSupplies(page, () => _shopVisible && IsGiftTabSelected());
        categoryTabs.onChanged.Add(OnGiftTabChanged);
        homeTabs.onChanged.Add(OnGiftTabChanged);
    }

    private void BindVideoSupplies(GComponent page, System.Func<bool> isVisible)
    {
        var row = page.GetChild("VideoRow")?.asCom;
        if (row == null) return;

        var menu = Resources.Load<FairyGuiMenuData>("FairyGUI/MenuData");
        void Bind(string cardName, string amountName, bool diamond, int amount, string legacyPlacement)
        {
            var card = row.GetChild(cardName)?.asCom;
            var quantity = card?.GetChild(amountName)?.asTextField;
            var action = card?.GetChild("Action")?.asButton;
            if (quantity == null || action == null) return;
            quantity.text = "×" + amount;
            action.onClick.Add(() =>
            {
                var placements = RewardedAdSettings.Current;
                string placement = RewardedAdSettings.Resolve(diamond ? placements?.shopDiamondAdUnitId : placements?.shopGoldAdUnitId,
                    legacyPlacement);
                ShopSecondaryDialogs.ConfirmCurrencyVideo(this, placement, diamond, amount, page, isVisible);
            });
        }
        Bind("BundleGoldVideo", "GoldAmount", false, ShopGiftPackCatalog.GoldVideoSupplyAmount, menu?.goldAdUnitId);
        Bind("BundleDiamondVideo", "DiamondAmount", true, ShopGiftPackCatalog.DiamondVideoSupplyAmount, menu?.diamondAdUnitId);
    }

    private void LayoutGiftRows(ShopGiftPackCatalog catalog, GComponent page, System.Func<bool> isSelected)
    {
        var adventure = page.GetChild("AdventureRow")?.asCom;
        var video = page.GetChild("VideoRow")?.asCom;
        var tag = page.GetChild("AdventureTag")?.asImage;
        var heading = page.GetChild("AdventureHeading")?.asTextField;
        var template = adventure?.GetChild("BundleStarter");
        if (video == null || template == null || tag == null || heading == null) return;
        video.RemoveChildren(0, -1, true);

        var byRow = new Dictionary<string, List<ShopGiftPackCatalog.Offer>>();
        foreach (var offer in catalog.offers)
        {
            if (offer == null || !offer.visible || !offer.IsValid) continue;
            if (!byRow.TryGetValue(offer.RowId, out var items)) byRow.Add(offer.RowId, items = new List<ShopGiftPackCatalog.Offer>());
            items.Add(offer);
        }

        float spacing = video.y - adventure.y;
        float tagY = tag.y, headingY = heading.y, rowY = adventure.y;
        int line = 0;
        void Fill(GComponent row, string id)
        {
            if (!byRow.TryGetValue(id, out var items)) return;
            foreach (var offer in items)
            {
                var card = UIPackage.CreateObjectFromURL(template.resourceURL).asCom;
                var artSource = adventure.GetChild(offer.artwork.ToString()) ?? template;
                DrawGiftCard(card, offer, artSource, catalog.ResolveArtwork(offer.artwork, offer.image));
                var action = card.GetChild("Action")?.asButton;
                if (action != null)
                {
                    var label = action.GetChild("title")?.asTextField;
                    if (label != null) label.autoSize = AutoSizeType.Shrink;
                    var condition = RecruitLabel(card, 13, 173, 254, 36, 21, true);
                    condition.name = "UnlockCondition";
                    condition.singleLine = true;
                    condition.autoSize = AutoSizeType.Shrink;
                    condition.text = offer.UnlockConditionText(_subscribedUserInfo);
                    _giftActions.Add((offer, card, action, condition));
                    action.onClick.Add(() => ConfirmGiftPack(offer, isSelected));
                }
                card.SetXY(row.numChildren * (card.width + 22), 0);
                row.AddChild(card);
            }
        }

        // Keep the authored row as an artwork source until every card has been built.
        var first = UIPackage.CreateObjectFromURL(adventure.resourceURL).asCom;
        first.RemoveChildren(0, -1, true);
        first.name = "AdventureRow";
        first.SetXY(adventure.x, rowY);
        if (catalog.showAdventure && byRow.ContainsKey(ShopGiftPackCatalog.AdventureRowId))
        {
            heading.text = catalog.adventureTitle;
            Fill(first, ShopGiftPackCatalog.AdventureRowId);
            page.AddChild(first);
            line++;
        }
        else first.Dispose();

        if (catalog.sections != null)
            foreach (var section in catalog.sections)
            {
                if (section == null || string.IsNullOrEmpty(section.id) || !byRow.ContainsKey(section.id)) continue;
                var banner = new GImage { texture = tag.texture, touchable = false };
                banner.SetSize(tag.width, tag.height);
                banner.SetXY(tag.x, tagY + line * spacing);
                page.AddChild(banner);
                var title = new GTextField { textFormat = heading.textFormat, autoSize = AutoSizeType.Shrink,
                    verticalAlign = heading.verticalAlign, align = heading.align, touchable = false, text = section.title };
                title.SetSize(heading.width, heading.height);
                title.SetXY(heading.x, headingY + line * spacing);
                page.AddChild(title);
                var custom = UIPackage.CreateObjectFromURL(adventure.resourceURL).asCom;
                custom.name = section.id;
                custom.RemoveChildren(0, -1, true);
                custom.SetXY(adventure.x, rowY + line * spacing);
                Fill(custom, section.id);
                page.AddChild(custom);
                line++;
            }

        bool hasVideoOffers = byRow.ContainsKey(ShopGiftPackCatalog.VideoRowId);
        foreach (var name in new[] { "VideoTag", "VideoHeading", "VideoRow" })
        {
            var child = page.GetChild(name);
            if (hasVideoOffers) child.y += (line - 1) * spacing;
            else page.RemoveChild(child, true);
        }
        if (hasVideoOffers) Fill(video, ShopGiftPackCatalog.VideoRowId);
        if (!catalog.showAdventure || !byRow.ContainsKey(ShopGiftPackCatalog.AdventureRowId))
        {
            page.RemoveChild(tag, true);
            page.RemoveChild(heading, true);
        }
        page.RemoveChild(adventure, true);
        page.EnsureBoundsCorrect();
    }

    private void RefreshGiftPacks()
    {
        var info = _subscribedUserInfo;
        bool loading = info == null || (_shopUserPersistence != null && !_shopUserPersistence.IsLoaded);
        GComponent row = null;
        float nextX = 0;
        foreach (var (offer, card, button, condition) in _giftActions)
        {
            if (row != card.parent)
            {
                row = card.parent;
                nextX = 0;
            }
            string hint = offer.GetUnlockHint(info);
            card.visible = !offer.hideUntilUnlocked || (!loading && hint == null);
            if (!card.visible) { card.x = 0f; continue; }
            card.x = nextX;
            nextX += card.width + 22;
            if (offer.hideUntilUnlocked && offer.HasItems && card.GetChild("RewardPage0") == null)
                DrawGiftRewardStrip(card, offer);
            bool redeemed = !loading && info.HasClaimedGiftPack(offer);
            bool claimed = !loading && info.OwnsAllGiftRewards(offer);
            condition.text = offer.UnlockConditionText(info);
            button.title = hint != null ? "未解锁" : redeemed ? "已领取" : claimed ? "已拥有" : offer.PriceText;
            button.enabled = hint == null && offer.CanPurchase && !loading && !claimed && !redeemed;
        }
    }

    private void DrawGiftCard(GComponent card, ShopGiftPackCatalog.Offer offer, GObject artSource, Sprite artwork)
    {
        var title = card.GetChild("OfferTitle")?.asTextField;
        if (title != null) title.text = offer.title;
        card.tooltips = offer.description;
        bool itemStrip = offer.ChooseOne || offer.HasItems;
        bool mixed = offer.goldBars > 0 && offer.diamonds > 0;
        SetGiftReward(card, "Gold", itemStrip ? 0 : offer.goldBars, mixed ? 64 : 80);
        SetGiftReward(card, "Diamond", itemStrip ? 0 : offer.diamonds, mixed ? 103 : 80);
        if (itemStrip && !offer.hideUntilUnlocked) DrawGiftRewardStrip(card, offer);
        var art = card.GetChild("Centerpiece");
        var texture = ShopSpriteTexture(artwork);
        if (art == null) return;
        art.SetXY(14, 5);
        art.SetSize(252, 166);
        if (texture != null)
        {
            AddGiftArtwork(card, art, texture, card.GetChildIndex(art));
            card.RemoveChild(art, true);
            return;
        }

        if (artSource.name != "BundleStarter")
        {
            var sourceCard = UIPackage.CreateObjectFromURL(artSource.resourceURL)?.asCom;
            var sourceArt = sourceCard?.GetChild("Centerpiece");
            if (sourceArt != null)
            {
                sourceCard.RemoveChild(sourceArt, false);
                sourceArt.SetXY(art.x, art.y);
                sourceArt.SetSize(art.width, art.height);
                card.AddChildAt(sourceArt, card.GetChildIndex(art));
                card.RemoveChild(art, true);
            }
            sourceCard?.Dispose();
        }
    }

    private void DrawGiftRewardStrip(GComponent card, ShopGiftPackCatalog.Offer offer)
    {
        const float width = 236, height = 52, gap = 6;
        var pages = new List<GComponent>();
        GComponent page = null;
        float x = 0;
        foreach (var reward in offer.Rewards())
        {
            var cell = new GComponent { name = "Reward", tooltips = reward.Label };
            bool currency = reward.Gold > 0 || reward.Diamonds > 0;
            float cellWidth = height;
            if (currency)
            {
                var amount = RecruitLabel(cell, 33, 0, 1, height, 26, true);
                amount.autoSize = AutoSizeType.Both;
                amount.singleLine = true;
                amount.text = "×" + Mathf.Max(reward.Gold, reward.Diamonds);
                cellWidth = 36 + amount.textWidth;
                amount.y = (height - amount.textHeight) * .5f;
            }
            else
            {
                var frame = new GLoader { url = "ui://cgshop01spicon", fill = FillType.Scale,
                    align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false };
                // The shop frame has transparent padding outside its gold rim.
                frame.SetSize(64, 64);
                frame.SetXY((height - frame.width) * .5f, (height - frame.height) * .5f);
                cell.AddChild(frame);
            }
            var icon = new GLoader { name = "Icon", fill = FillType.Scale, align = AlignType.Center,
                verticalAlign = VertAlignType.Middle, touchable = false };
            float size = currency ? 31 : 40;
            icon.SetSize(size, size);
            icon.SetXY(currency ? 0 : (height - size) * .5f, (height - size) * .5f);
            cell.AddChild(icon);
            BindGiftRewardIcon(icon, reward);
            cell.SetSize(cellWidth, height);
            if (page == null || x + cellWidth > width)
            {
                page = new GComponent { name = "RewardPage" + pages.Count };
                page.SetSize(width, height);
                page.visible = pages.Count == 0;
                pages.Add(page);
                card.AddChild(page);
                x = 0;
            }
            cell.x = x;
            page.AddChild(cell);
            x += cellWidth + gap;
        }
        bool header = offer.ChooseOne || pages.Count > 1;
        foreach (var group in pages) group.SetXY(292, header ? 88 : 75);
        if (offer.ChooseOne)
        {
            var hint = RecruitLabel(card, 292, 58, 132, 28, 20, true);
            hint.align = AlignType.Left;
            hint.text = "任选一项";
        }
        if (pages.Count < 2) return;
        var pager = new GComponent { name = "RewardPager", opaque = true };
        pager.SetXY(426, 53);
        pager.SetSize(100, 35);
        card.AddChild(pager);
        var label = RecruitLabel(pager, 0, 0, 100, 35, 19, true);
        int current = 0;
        void UpdatePageLabel() => label.text = $"{current + 1}/{pages.Count}  ›";
        UpdatePageLabel();
        pager.onClick.Add(() =>
        {
            pages[current].visible = false;
            current = (current + 1) % pages.Count;
            pages[current].visible = true;
            UpdatePageLabel();
        });
    }

    private void BindGiftRewardIcon(GLoader icon, ShopGiftPackCatalog.Reward reward)
    {
        if (!this) return;
        if (reward.Gold > 0 || reward.Diamonds > 0)
        {
            icon.url = reward.Gold > 0 ? ShopSecondaryDialogs.Gold : ShopSecondaryDialogs.Diamond;
            return;
        }
        if (reward.WeaponIndex >= 0)
        {
            if (_extraWeaponIcons.TryGetValue(reward.WeaponIndex, out var weapon)) icon.texture = weapon;
            else icon.url = "ui://cgshop01engweapon" + reward.WeaponIndex;
            return;
        }
        if (reward.Hero && reward.Hero.HeroRule)
        {
            icon.texture = ShopSpriteTexture(reward.Hero.HeroRule.Icon);
            return;
        }
        var resources = ResourceManager.Instance;
        if (!resources) return;
        string key = reward.Hero ? reward.Hero.IconKey : reward.Product?.recruitIcon;
        if (reward.Product != null && reward.Product.kind == ShopProductKind.Spell &&
            resources.TryGetSpell(reward.Product.contentId, out var spell))
            key = spell.IconKey;
        if (string.IsNullOrEmpty(key)) return;
        icon.texture = ShopSpriteTexture(resources.GetSprite(key));
        StartCoroutine(LoadGiftPortrait(resources, key, icon));
    }

    private System.Collections.IEnumerator LoadGiftPortrait(ResourceManager resources, string key, GLoader icon)
    {
        yield return resources.LoadPresentationSprite(key);
        if (resources && !icon.isDisposed) icon.texture = ShopSpriteTexture(resources.GetSprite(key));
    }

    private static void AddGiftArtwork(GComponent card, GObject bounds, NTexture texture, int index)
    {
        var image = new GLoader { name = "GiftArtwork", touchable = false, fill = FillType.Scale, align = AlignType.Center,
            verticalAlign = VertAlignType.Middle, texture = texture };
        image.SetXY(bounds.x, bounds.y);
        image.SetSize(bounds.width, bounds.height);
        card.AddChildAt(image, index);
    }

    private static void SetGiftReward(GComponent card, string currency, int amount, float y)
    {
        var label = card.GetChild(currency + "Amount")?.asTextField;
        var icon = card.GetChild(currency + "Icon");
        if (label == null || icon == null) return;
        icon.y += y - label.y;
        label.y = y;
        label.visible = icon.visible = amount > 0;
        label.text = $"×{amount}";
    }

    private NTexture ShopSpriteTexture(Sprite sprite)
    {
        if (sprite == null) return null;
        if (!_giftTextures.TryGetValue(sprite, out var texture))
        {
            texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            _giftTextures.Add(sprite, texture);
        }
        return texture;
    }

    private void ConfirmGiftPack(ShopGiftPackCatalog.Offer offer, System.Func<bool> isGiftTabSelected,
        ShopGiftPackCatalog.Reward? choice = null)
    {
        var info = UserGlobalInfo.Instance;
        if (!_shopVisible || !isGiftTabSelected() || info == null || !offer.CanPurchase ||
            offer.GetUnlockHint(info) != null) return;
        var persistence = info.GetComponent<UserGlobalInfoPersistence>();
        if (persistence != null && !persistence.IsLoaded) return;
        bool video = offer.payment == ShopGiftPackCatalog.Payment.Video;
        bool free = offer.payment == ShopGiftPackCatalog.Payment.Free;
        string issue = info.GiftPurchaseIssue(offer, choice);
        if (issue == null && offer.ChooseOne && !choice.HasValue)
        {
            ShopSecondaryDialogs.ChooseGift(_giftPage, offer, info, BindGiftRewardIcon, reward =>
            {
                if (this && info == UserGlobalInfo.Instance) ConfirmGiftPack(offer, isGiftTabSelected, reward);
            });
            return;
        }
        string title = issue ?? (free ? "确认领取礼包" : video ? "看完视频领取礼包" : "确认购买礼包");
        string detail = offer.title + "\n" + (choice.HasValue ? "所选奖励：" + choice.Value.Label : offer.RewardText);
        if (choice.HasValue && choice.Value.Hero)
        {
            var hero = choice.Value.Hero;
            detail += "\n" + (hero.HeroRule ? hero.HeroRule.Description : hero.HeroDescription);
        }
        if (!string.IsNullOrWhiteSpace(offer.description)) detail += "\n" + offer.description;
        string currency = video || free ? null : offer.payment == ShopGiftPackCatalog.Payment.Gold
            ? ShopSecondaryDialogs.Gold : ShopSecondaryDialogs.Diamond;
        ShopSecondaryDialogs.Confirm(_giftPage, title, detail, () =>
        {
            if (!_shopVisible || !isGiftTabSelected() || info != UserGlobalInfo.Instance) return;
            bool handled = false;
            void Grant(bool completed)
            {
                if (handled) return;
                handled = true;
                if (!completed)
                {
                    if (this && _shopVisible && isGiftTabSelected())
                        ShopSecondaryDialogs.Confirm(_giftPage, "本次未领取礼包", "请稍后重试并完整观看视频。", null);
                    return;
                }
                if (info == null || info != UserGlobalInfo.Instance) return;
                var granted = new List<ShopGiftPackCatalog.Reward>();
                if (info.TryPurchaseGiftPack(offer, video, granted, choice))
                    ShopSecondaryDialogs.GiftReward(granted, BindGiftRewardIcon);
                else if (this && _shopVisible && isGiftTabSelected())
                    ShopSecondaryDialogs.Confirm(_giftPage, "本次未领取礼包", info.GiftPurchaseIssue(offer, choice) ?? "请重新选择奖励。", null);
            }
            var purchaseIssue = info.GiftPurchaseIssue(offer, choice);
            if (purchaseIssue != null)
            {
                ShopSecondaryDialogs.Confirm(_giftPage, "本次未领取礼包", purchaseIssue, null);
                return;
            }
            if (video) DouyinRewardedVideoAd.ShowWithResult(offer.VideoPlacement, Grant);
            else Grant(true);
        }, currency, offer.Price, issue == null, gift: true, videoAction: free ? "免费领取" : video ? "看广告领取" : null);
    }
}
