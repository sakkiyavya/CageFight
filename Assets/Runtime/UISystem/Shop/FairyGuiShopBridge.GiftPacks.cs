using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

public sealed partial class FairyGuiShopBridge
{
    private readonly Dictionary<Sprite, NTexture> _giftTextures = new Dictionary<Sprite, NTexture>();
    private readonly List<(ShopGiftPackCatalog.Offer Offer, GButton Button)> _giftActions =
        new List<(ShopGiftPackCatalog.Offer, GButton)>();
    private GComponent _giftPage;

    private void BindGiftPacks()
    {
        var catalog = Resources.Load<ShopGiftPackCatalog>(ShopGiftPackCatalog.ResourcePath);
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

        BindVideoSupplies(page, () => _shopVisible && IsGiftTabSelected());
        if (catalog) LayoutGiftRows(catalog, page, IsGiftTabSelected);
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
            action.onClick.Add(() => ShopSecondaryDialogs.ConfirmCurrencyVideo(this, legacyPlacement,
                diamond, amount, page, isVisible));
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
        var artBounds = template.asCom.GetChild("Centerpiece");
        void SetSupplyArt(string cardName, string prefix, ShopGiftPackCatalog.Artwork preset)
        {
            var card = video.GetChild(cardName)?.asCom;
            var texture = GiftTexture(catalog.ResolveArtwork(preset, null));
            if (card == null || artBounds == null || texture == null) return;
            foreach (string suffix in new[] { "Left", "Right", "Front" })
            {
                var layer = card.GetChild(prefix + suffix);
                if (layer != null) layer.visible = false;
            }
            AddGiftArtwork(card, artBounds, texture, 1);
        }
        SetSupplyArt("BundleGoldVideo", "GoldStack", ShopGiftPackCatalog.Artwork.GoldBars);
        SetSupplyArt("BundleDiamondVideo", "Gem", ShopGiftPackCatalog.Artwork.Diamonds);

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
                var texture = DrawGiftCard(card, offer, artSource, catalog.ResolveArtwork(offer.artwork, offer.image));
                var action = card.GetChild("Action")?.asButton;
                if (action != null)
                {
                    var label = action.GetChild("title")?.asTextField;
                    if (label != null) label.autoSize = AutoSizeType.Shrink;
                    _giftActions.Add((offer, action));
                    action.onClick.Add(() => ConfirmGiftPack(offer, texture, isSelected));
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

        foreach (var name in new[] { "VideoTag", "VideoHeading", "VideoRow" })
            page.GetChild(name).y += (line - 1) * spacing;
        Fill(video, ShopGiftPackCatalog.VideoRowId);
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
        foreach (var (offer, button) in _giftActions)
        {
            string hint = offer.GetUnlockHint(info);
            bool claimed = !loading && info.OwnsAllGiftRewards(offer);
            button.title = hint ?? (claimed ? "已拥有" : offer.PriceText);
            button.enabled = hint == null && offer.CanPurchase && !loading && !claimed;
        }
    }

    private NTexture DrawGiftCard(GComponent card, ShopGiftPackCatalog.Offer offer, GObject artSource, Sprite artwork)
    {
        var title = card.GetChild("OfferTitle")?.asTextField;
        if (title != null) title.text = offer.title;
        card.tooltips = offer.description;
        bool mixed = offer.goldBars > 0 && offer.diamonds > 0;
        SetGiftReward(card, "Gold", offer.goldBars, mixed ? 64 : 80);
        SetGiftReward(card, "Diamond", offer.diamonds, mixed ? 103 : 80);

        if ((offer.ChooseOne || offer.HasItems) && card.GetChild("GoldAmount") is GTextField contents)
        {
            card.GetChild("GoldIcon").visible = false;
            card.GetChild("DiamondIcon").visible = false;
            card.GetChild("DiamondAmount").visible = false;
            contents.SetXY(292, 60);
            contents.SetSize(236, 82);
            contents.visible = true;
            contents.singleLine = false;
            contents.autoSize = AutoSizeType.Shrink;
            contents.text = offer.RewardText;
        }
        var art = card.GetChild("Centerpiece");
        var texture = GiftTexture(artwork);
        if (art == null) return texture;
        if (texture != null)
        {
            AddGiftArtwork(card, art, texture, card.GetChildIndex(art));
            card.RemoveChild(art, true);
            return texture;
        }

        if (artSource.name != "BundleStarter")
        {
            var sourceCard = UIPackage.CreateObjectFromURL(artSource.resourceURL)?.asCom;
            var sourceArt = sourceCard?.GetChild("Centerpiece");
            if (sourceArt != null)
            {
                sourceCard.RemoveChild(sourceArt, false);
                card.AddChildAt(sourceArt, card.GetChildIndex(art));
                card.RemoveChild(art, true);
                art = sourceArt;
            }
            sourceCard?.Dispose();
        }
        return art.asImage?.texture;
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

    private NTexture GiftTexture(Sprite sprite)
    {
        if (sprite == null) return null;
        if (!_giftTextures.TryGetValue(sprite, out var texture))
        {
            texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            _giftTextures.Add(sprite, texture);
        }
        return texture;
    }

    private void ConfirmGiftPack(ShopGiftPackCatalog.Offer offer, NTexture texture, System.Func<bool> isGiftTabSelected,
        ShopGiftPackCatalog.Reward? choice = null)
    {
        var info = UserGlobalInfo.Instance;
        if (!_shopVisible || !isGiftTabSelected() || info == null || !offer.CanPurchase ||
            offer.GetUnlockHint(info) != null) return;
        var persistence = info.GetComponent<UserGlobalInfoPersistence>();
        if (persistence != null && !persistence.IsLoaded) return;
        bool video = offer.payment == ShopGiftPackCatalog.Payment.Video;
        string issue = info.GiftPurchaseIssue(offer, choice);
        if (issue == null && offer.ChooseOne && !choice.HasValue)
        {
            ShopSecondaryDialogs.ChooseGift(_giftPage, offer, info, reward =>
            {
                if (this && info == UserGlobalInfo.Instance) ConfirmGiftPack(offer, texture, isGiftTabSelected, reward);
            });
            return;
        }
        string title = issue ?? (video ? "看完视频领取礼包" : "确认购买礼包");
        string detail = offer.title + "\n" + (choice.HasValue ? "所选奖励：" + choice.Value.Label : offer.RewardText);
        if (!string.IsNullOrWhiteSpace(offer.description)) detail += "\n" + offer.description;
        string currency = video ? null : offer.payment == ShopGiftPackCatalog.Payment.Gold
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
                    ShopSecondaryDialogs.GiftReward(granted, texture);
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
        }, currency, offer.Price, issue == null, gift: true, videoAction: video ? "看广告领取" : null);
    }
}
