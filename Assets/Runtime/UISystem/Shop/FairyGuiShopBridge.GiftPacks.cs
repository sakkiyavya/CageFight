using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

public sealed partial class FairyGuiShopBridge
{
    private readonly Dictionary<Sprite, NTexture> _giftTextures = new Dictionary<Sprite, NTexture>();
    private readonly List<(ShopGiftPackCatalog.Offer Offer, GComponent Card, GButton Button, GTextField Condition)> _giftActions =
        new List<(ShopGiftPackCatalog.Offer, GComponent, GButton, GTextField)>();
    private GComponent _giftPage;
    private readonly List<(GComponent Row, GObject Tag, GObject Heading)> _giftSections =
        new List<(GComponent, GObject, GObject)>();
    private readonly List<(GObject View, float Y)> _giftTail = new List<(GObject, float)>();
    private float _giftTagY, _giftHeadingY, _giftRowY, _giftSectionSpacing;

    private const int VeteranVideoGoal = 20;
    private const int HeroVideoGoal = 50;
    private GTextField _videoMilestoneProgress, _videoMilestoneAction;

    private static ShopGiftPackCatalog.Offer VideoMilestoneOffer(UserGlobalInfo info, int goal)
    {
        if (goal != VeteranVideoGoal && goal != HeroVideoGoal) return null;
        bool hero = goal == HeroVideoGoal;
        var offer = new ShopGiftPackCatalog.Offer
        {
            title = hero ? "累计 50 次 · 英雄自选" : "累计 20 次 · 高星兵种自选",
            artwork = ShopGiftPackCatalog.Artwork.StandardChoice,
            payment = ShopGiftPackCatalog.Payment.Free,
            unlockCondition = ShopGiftPackCatalog.UnlockCondition.RewardedVideos,
            requiredVideoCount = goal,
            oneTimeClaimId = hero ? "ad_milestone_50_hero" : "ad_milestone_20_troop",
            goldBars = 0,
            diamonds = 0
        };
        if (info == null) return offer;
        foreach (var troop in ShopProductCatalog.GetProducts(ShopProductKind.Troop))
        {
            if (!troop.chestEligible || (troop.chestRaceId != "mouse_race_1" && troop.chestRaceId != "Cat") ||
                !info.CanSelectRace(troop.chestRaceId) || info.IsTroopOwned(troop.contentId)) continue;
            if (hero ? (troop.catStar != 7 || troop.chestRaceId != "Cat") :
                (troop.chestStar < 5 || troop.chestStar > 6)) continue;
            if (troop.recruitAfterStage > 0 && !info.IsStageCleared(troop.recruitAfterStage, false) &&
                !info.IsStageCleared(troop.recruitAfterStage, true)) continue;
            offer.productIds.Add(troop.productId);
        }
        return offer;
    }

    private GGraph _videoMilestoneFill;
    private GLoader _videoMilestoneGold;
    private GGraph _videoMilestoneBadge;
    private readonly GGraph[] _videoMilestonePips = new GGraph[3];
    private const float VideoTrackWidth = 298f;

    private static GGraph MilestonePlate(GComponent host, string name, float x, float y, float w, float h,
        Color fill, Color edge, bool round = false)
    {
        var result = new GGraph { name = name, touchable = false };
        if (round) result.DrawEllipse(w, h, fill);
        else result.DrawRect(w, h, edge.a > 0f ? 1 : 0, edge, fill);
        result.SetXY(x, y);
        host.AddChild(result);
        return result;
    }

    private static GLoader MilestoneArt(GComponent host, string name, string asset, float x, float y, float w, float h,
        FillType fill, int index = -1)
    {
        var art = new GLoader { name = name, url = "ui://cgshop01" + asset, fill = fill, touchable = false,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        art.SetXY(x, y);
        art.SetSize(w, h);
        if (index < 0) host.AddChild(art);
        else host.AddChildAt(art, index);
        return art;
    }


    private void LayoutVideoMilestoneEntry(GComponent page, float y, System.Func<bool> isSelected)
    {
        var row = new GComponent { name = "VideoMilestoneEntry" };
        row.SetXY(8, y);
        row.SetSize(1340, 93);
        var brass = new Color32(207, 155, 82, 255);
        var cream = new Color32(255, 230, 172, 255);
        MilestonePlate(row, "Border", 0, 0, row.width, row.height, new Color32(66, 39, 23, 255), brass);
        MilestonePlate(row, "Inset", 4, 4, row.width-8, row.height-8, new Color32(49, 28, 21, 255), new Color32(115, 73, 42, 255));
        MilestonePlate(row, "TopTrim", 128, 8, 897, 1, new Color32(143, 99, 54, 255), Color.clear);
        MilestonePlate(row, "BottomTrim", 128, 84, 897, 1, new Color32(112, 73, 41, 255), Color.clear);
        MilestonePlate(row, "MedallionRim", 22, 9, 78, 76, brass, Color.clear, true);
        MilestonePlate(row, "Medallion", 25, 12, 72, 70, new Color32(62, 34, 22, 255), Color.clear, true);
        MilestoneArt(row, "RewardCrest", "giftart2", 33, 19, 56, 56, FillType.Scale);
        foreach (float x in new[] { 9f, 1323f })
            foreach (float screwY in new[] { 11f, 77f })
                MilestonePlate(row, "BrassRivet", x, screwY, 7, 7, brass, Color.clear, true);

        ShopSecondaryDialogs.MilestoneLabel(row, "Title", "累计观看奖励", 124, 8, 355, 44, 30, cream, AlignType.Left, true);
        _videoMilestoneProgress = ShopSecondaryDialogs.MilestoneLabel(row, "Progress", "", 124, 50,
            528, 33, 22, Color.white, AlignType.Left);
        const float trackX = 685f;
        MilestonePlate(row, "Track", trackX, 47, VideoTrackWidth, 6, new Color32(86, 57, 40, 255), new Color32(131, 88, 47, 255));
        _videoMilestoneFill = MilestonePlate(row, "TrackFill", trackX + 1, 48, VideoTrackWidth-2, 4,
            new Color32(250, 193, 88, 255), Color.clear);
        int[] goals = { UserGlobalInfo.CatRaceVideoGoal, VeteranVideoGoal, HeroVideoGoal };
        for (int i = 0; i < goals.Length; i++)
        {
            float cx = trackX + VideoTrackWidth * goals[i] / HeroVideoGoal;
            _videoMilestonePips[i] = MilestonePlate(row, "Marker" + goals[i], cx-5, 45, 10, 10,
                brass, Color.clear, true);
            ShopSecondaryDialogs.MilestoneLabel(row, "Goal"+goals[i], goals[i].ToString(), cx-22, 16, 44, 27, 18,
                cream, AlignType.Center);
        }
        ShopSecondaryDialogs.MilestoneLabel(row, "TrackCaption", "观看里程碑", 762, 56, 160, 26, 16, cream, AlignType.Center);
        var button = ShopSecondaryDialogs.MilestoneButton(row, "View", "查看奖励", 1050, 18, 260, 57,
            () =>
            {
                var info = _subscribedUserInfo;
                if (!_shopVisible || !isSelected() || !info ||
                    (_shopUserPersistence != null && !_shopUserPersistence.IsLoaded)) return;
                ShopSecondaryDialogs.VideoMilestones(page, info,
                    VideoMilestoneOffer(info, VeteranVideoGoal), VideoMilestoneOffer(info, HeroVideoGoal),
                    offer => ConfirmGiftPack(offer, isSelected));
            }, out _videoMilestoneAction, 25);
        MilestoneArt(button, "WoodAction", "htabnorm", 0, 0, 260, 57, FillType.ScaleFree, 1);
        _videoMilestoneGold = MilestoneArt(button, "GoldAction", "spbuyart", 0, 0, 260, 57, FillType.ScaleFree, 2);
        _videoMilestoneBadge = MilestonePlate(button, "ReadyBadge", 231, 23, 10, 10, new Color32(130, 50, 23, 255), Color.clear, true);
        page.AddChild(row);
        RefreshVideoMilestoneEntry(_subscribedUserInfo);
    }

    private void RefreshVideoMilestoneEntry(UserGlobalInfo info)
    {
        if (_videoMilestoneProgress == null || _videoMilestoneProgress.isDisposed) return;
        if (!info || (_shopUserPersistence != null && !_shopUserPersistence.IsLoaded))
        {
            _videoMilestoneProgress.text = "正在读取观看记录";
            _videoMilestoneAction.text = "查看奖励";
            PaintVideoMilestoneEntry(0, false);
            return;
        }
        int watched = info.RewardedVideoCompletedCount;
        int claimable = 0;
        foreach (int goal in new[] { VeteranVideoGoal, HeroVideoGoal })
            if (watched >= goal && info.GiftPurchaseIssue(VideoMilestoneOffer(info, goal)) == null) claimable++;
        int next = watched < UserGlobalInfo.CatRaceVideoGoal ? UserGlobalInfo.CatRaceVideoGoal :
            watched < VeteranVideoGoal ? VeteranVideoGoal : HeroVideoGoal;
        _videoMilestoneProgress.text = watched >= HeroVideoGoal ? $"已完整观看 {watched} 次 · 全部达成" :
            $"已完整观看 {watched} 次 · 距下一档还差 {next - watched} 次";
        _videoMilestoneAction.text = claimable > 0 ? $"有 {claimable} 档可领" : "查看奖励";
        PaintVideoMilestoneEntry(watched, claimable > 0);
    }


    private void PaintVideoMilestoneEntry(int watched, bool ready)
    {
        _videoMilestoneFill.width = (VideoTrackWidth - 2f) * Mathf.Clamp01((float)watched / HeroVideoGoal);
        _videoMilestoneFill.visible = watched > 0;
        for (int i = 0; i < _videoMilestonePips.Length; i++)
        {
            int goal = i == 0 ? UserGlobalInfo.CatRaceVideoGoal : i == 1 ? VeteranVideoGoal : HeroVideoGoal;
            _videoMilestonePips[i].color = watched >= goal ? new Color32(255, 217, 129, 255) : new Color32(154, 111, 66, 255);
        }
        _videoMilestoneGold.visible = ready;
        _videoMilestoneBadge.visible = ready;
        var format = _videoMilestoneAction.textFormat;
        format.color = ready ? new Color32(68, 34, 10, 255) : new Color32(255, 231, 179, 255);
        _videoMilestoneAction.textFormat = format;
    }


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
        else
        {
            float y = page.GetChild("VideoTag")?.y ?? 325f;
            foreach (var name in new[] { "VideoTag", "VideoHeading", "VideoRow" })
                if (page.GetChild(name) is GObject child) child.y += 109f;
            LayoutVideoMilestoneEntry(page, y, IsGiftTabSelected);
            BindVideoSupplies(page, () => _shopVisible && IsGiftTabSelected());
        }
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
        _giftTagY = tagY;
        _giftHeadingY = headingY;
        _giftRowY = rowY;
        _giftSectionSpacing = spacing;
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
            _giftSections.Add((first, tag, heading));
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
                _giftSections.Add((custom, banner, title));
                line++;
            }

        LayoutVideoMilestoneEntry(page, tagY + line * spacing, isSelected);
        _giftTail.Add((page.GetChild("VideoMilestoneEntry"), tagY));
        bool hasVideoOffers = byRow.ContainsKey(ShopGiftPackCatalog.VideoRowId);
        foreach (var name in new[] { "VideoTag", "VideoHeading", "VideoRow" })
        {
            var child = page.GetChild(name);
            if (hasVideoOffers)
            {
                float baseY = child.y - spacing + 109f;
                child.y = baseY + line * spacing;
                _giftTail.Add((child, baseY));
            }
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
        RefreshVideoMilestoneEntry(info);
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
            bool redeemed = !loading && info.HasClaimedGiftPack(offer);
            bool claimed = !loading && info.OwnsAllGiftRewards(offer);
            card.visible = !redeemed && !claimed && (!offer.hideUntilUnlocked || (!loading && hint == null));
            if (!card.visible) { card.x = 0f; continue; }
            card.x = nextX;
            nextX += card.width + 22;
            if (offer.hideUntilUnlocked && offer.HasItems && card.GetChild("RewardPage0") == null)
                DrawGiftRewardStrip(card, offer);
            condition.text = offer.UnlockConditionText(info);
            button.title = hint != null ? "未解锁" : offer.PriceText;
            button.enabled = hint == null && offer.CanPurchase && !loading;
        }
        float offset = 0f;
        foreach (var section in _giftSections)
        {
            bool any = false;
            for (int i = 0; i < section.Row.numChildren && !any; i++) any = section.Row.GetChildAt(i).visible;
            section.Row.visible = section.Tag.visible = section.Heading.visible = any;
            section.Row.y = _giftRowY + offset;
            section.Tag.y = _giftTagY + offset;
            section.Heading.y = _giftHeadingY + offset;
            if (any) offset += _giftSectionSpacing;
        }
        foreach (var item in _giftTail) item.View.y = item.Y + offset;
        _giftPage?.EnsureBoundsCorrect();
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
            bool currency = reward.Gold > 0 || reward.Diamonds > 0 || reward.GoldenPickaxe;
            float cellWidth = height;
            if (currency)
            {
                var amount = RecruitLabel(cell, 33, 0, 1, height, 26, true);
                amount.autoSize = AutoSizeType.Both;
                amount.singleLine = true;
                amount.text = reward.GoldenPickaxe ? $"+{ShopGiftPackCatalog.GoldenPickaxeDiamondBonus} / 小时" :
                    "×" + Mathf.Max(reward.Gold, reward.Diamonds);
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
        if (reward.Gold > 0 || reward.Diamonds > 0 || reward.GoldenPickaxe)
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
        if (string.IsNullOrEmpty(key) && reward.Product?.catStar == 7)
        {
            if (reward.Product.contentId == "gulu") key = "Cat Troop UI_23";
            else if (reward.Product.contentId == "nian_gao") key = "Cat Troop UI_22";
        }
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

    internal static void ShowStageSevenHeroChoice(object source, UserGlobalInfo info)
    {
        var shop = _instance;
        var catalog = ShopGiftPackCatalog.Load();
        if (!shop || !catalog || !info) return;
        var offer = catalog.offers?.Find(item => item != null && item.oneTimeClaimId == "stage7_hero_choice");
        if (offer == null || !offer.HasHeroChoices || offer.payment != ShopGiftPackCatalog.Payment.Free ||
            info.GiftPurchaseIssue(offer) != null) return;

        var flow = SceneFSM.Instance;
        bool StillSettling() => flow && SceneFSM.Instance == flow && flow.CurrentStateEnum == GameState.GameOver &&
            flow.CurrentStageConfig && flow.CurrentStageConfig.stageId == 7 && UserGlobalInfo.Instance == info;
        ShopSecondaryDialogs.ChooseGift(source, offer, info, shop.BindGiftRewardIcon, choice =>
        {
            if (!StillSettling() || !choice.Hero) return;
            var hero = choice.Hero;
            string detail = (hero.HeroRule ? hero.HeroRule.Description : hero.HeroDescription) +
                "\n每个存档只能选一次，暂不领取也可到商店礼包页再选。";
            ShopSecondaryDialogs.Confirm(source, "选择 " + choice.Label + "？", detail, () =>
            {
                if (!StillSettling()) return;
                var granted = new List<ShopGiftPackCatalog.Reward>(1);
                if (info.TryPurchaseGiftPack(offer, false, granted, choice))
                    ShopSecondaryDialogs.GiftReward(granted, shop.BindGiftRewardIcon);
                else ShopSecondaryDialogs.Confirm(source, "本次未领取",
                    info.GiftPurchaseIssue(offer, choice) ?? "可在商店礼包页重新选择。", null);
            }, gift: true, videoAction: "免费领取");
        }, title: "鼠族英雄三选一");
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
