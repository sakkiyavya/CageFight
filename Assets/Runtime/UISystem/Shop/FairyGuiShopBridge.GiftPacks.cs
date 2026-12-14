using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

public sealed partial class FairyGuiShopBridge
{
    private readonly Dictionary<Sprite, NTexture> _giftTextures = new Dictionary<Sprite, NTexture>();
    private readonly List<(ShopGiftPackCatalog.Offer Offer, GComponent Card, GButton Button, GTextField Condition)> _giftActions =
        new List<(ShopGiftPackCatalog.Offer, GComponent, GButton, GTextField)>();
    private GComponent _giftPage;
    private int _giftDay;
    private readonly List<(GComponent Row, GObject Tag, GObject Heading)> _giftSections =
        new List<(GComponent, GObject, GObject)>();
    private float _giftTagY, _giftHeadingY, _giftRowY, _giftSectionSpacing;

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
        var videoTag = page.GetChild("VideoTag");
        var videoHeading = page.GetChild("VideoHeading")?.asTextField;
        bool usedAdventure = false, usedVideo = false;
        foreach (var section in catalog.OrderedSections())
        {
            if (!section.Shown || !byRow.ContainsKey(section.Id)) continue;
            GComponent row;
            GObject banner;
            GTextField title;
            if (section.Id == ShopGiftPackCatalog.VideoRowId)
            {
                if (videoTag == null || videoHeading == null) continue;
                usedVideo = true;
                row = video;
                banner = videoTag;
                title = videoHeading;
            }
            else
            {
                row = UIPackage.CreateObjectFromURL(adventure.resourceURL).asCom;
                row.RemoveChildren(0, -1, true);
                row.x = adventure.x;
                if (section.Id == ShopGiftPackCatalog.AdventureRowId)
                {
                    usedAdventure = true;
                    row.name = "AdventureRow";
                    banner = tag;
                    title = heading;
                }
                else
                {
                    row.name = section.Id;
                    banner = new GImage { texture = tag.texture, touchable = false, x = tag.x };
                    banner.SetSize(tag.width, tag.height);
                    page.AddChild(banner);
                    title = new GTextField { textFormat = heading.textFormat, verticalAlign = heading.verticalAlign,
                        align = heading.align, touchable = false, x = heading.x };
                    title.SetSize(heading.width, heading.height);
                    page.AddChild(title);
                }
                page.AddChild(row);
            }
            title.autoSize = AutoSizeType.Shrink;
            title.text = section.Title;
            banner.y = tagY + line * spacing;
            title.y = headingY + line * spacing;
            row.y = rowY + line * spacing;
            Fill(row, section.Id);
            _giftSections.Add((row, banner, title));
            line++;
        }
        if (!usedVideo)
        {
            if (videoTag != null) page.RemoveChild(videoTag, true);
            if (videoHeading != null) page.RemoveChild(videoHeading, true);
            page.RemoveChild(video, true);
        }
        if (!usedAdventure)
        {
            page.RemoveChild(tag, true);
            page.RemoveChild(heading, true);
        }
        page.RemoveChild(adventure, true);
        page.EnsureBoundsCorrect();
    }

    private void RefreshGiftPacks()
    {
        _giftDay = DailyRecruitment.Today;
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
            bool redeemed = !loading && info.HasClaimedGiftPack(offer);
            bool claimed = !loading && info.OwnsAllGiftRewards(offer);
            card.visible = !redeemed && !claimed && (!offer.hideUntilUnlocked || (!loading && hint == null));
            if (!card.visible) { card.x = 0f; continue; }
            card.x = nextX;
            nextX += card.width + 22;
            if (offer.hideUntilUnlocked && offer.HasItems && card.GetChild("RewardPage0") == null)
                DrawGiftRewardStrip(card, offer);
            condition.text = offer.UnlockConditionText(info);
            if (offer.IsVideoSeries && hint == null && !loading)
            {
                int claimedToday = info.DailyGiftCount(offer, _giftDay);
                bool exhausted = claimedToday >= offer.dailyClaimLimit;
                condition.text = $"今日已领 {claimedToday}/{offer.dailyClaimLimit}";
                button.title = exhausted ? "今日已领完" : offer.PriceText;
                button.enabled = !exhausted && offer.CanPurchase;
                continue;
            }
            if (hint != null && offer.unlockCondition == ShopGiftPackCatalog.UnlockCondition.RewardedVideos)
                button.title = $"未解锁 {info?.RewardedVideoCompletedCount ?? 0}/{offer.requiredVideoCount}";
            else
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
            bool currency = reward.UsesCurrencyIcon;
            float cellWidth = height;
            // The minecart's two icons share one caption so both limits fit on the card.
            if (reward.Bonus == ShopGiftPackCatalog.MineBonus.GoldCapacity)
                cellWidth = 31;
            else if (currency)
            {
                var amount = RecruitLabel(cell, 33, 0, 1, height, offer.GrantsSuperMinecart ? 23 : 26, true);
                amount.autoSize = AutoSizeType.Both;
                amount.singleLine = true;
                amount.text = offer.GrantsSuperMinecart ? $"上限各+{ShopGiftPackCatalog.SuperMinecartCapacityBonus}" :
                    reward.IsMineBonus ? reward.IconLabel :
                    "×" + reward.Amount;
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
            hint.text = offer.HasHeroChoices ? "英雄三选一" : "任选一项";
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
        if (reward.UsesCurrencyIcon)
        {
            icon.url = reward.BrassKeys > 0 ? "ui://cgshop01chkey" :
                reward.CrystalKeys > 0 ? "ui://cgshop01chmkey" :
                reward.UsesGoldIcon ? ShopSecondaryDialogs.Gold : ShopSecondaryDialogs.Diamond;
            return;
        }
        if (reward.WeaponIndex >= 0)
        {
            if (_extraWeaponIcons.TryGetValue(reward.WeaponIndex, out var weapon)) icon.texture = weapon;
            else icon.url = "ui://cgshop01engweapon" + reward.WeaponIndex;
            return;
        }
        if (reward.Hero)
        {
            var portrait = BookProgress.FindHeroEntry(reward.Hero.Id)?.ResolveHeroAvatar();
            if (!portrait && reward.Hero.HeroRule) portrait = reward.Hero.HeroRule.Icon;
            if (portrait)
            {
                icon.texture = ShopSpriteTexture(portrait);
                return;
            }
        }
        var resources = ResourceManager.Instance;
        if (!resources) return;
        if (reward.Product?.kind == ShopProductKind.Engineer &&
            resources.TryGetEngineer(reward.Product.contentId, out var engineer))
        {
            BindEngineerArt(icon, engineer, FairyGuiEngineerRoster.Presentation(engineer).ArtIndex, true);
            return;
        }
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

    private void DrawVideoGiftPreview(GComponent panel, ShopGiftPackCatalog.Offer offer,
        ShopGiftPackCatalog.Reward? choice, string description)
    {
        var rewards = new List<ShopGiftPackCatalog.Reward>(offer.ClaimRewards(choice));
        if (rewards.Count == 0 || UIPackage.GetItemURL(PackageName, "RewardItem") == null) return;

        const int perPage = 3;
        int pages = (rewards.Count + perPage - 1) / perPage;
        var heading = panel.GetChild("ItemName").asTextField;
        float headingWidth = pages > 1 ? 156 : 300;
        heading.SetXY((panel.width - headingWidth) * .5f, 91);
        heading.SetSize(headingWidth, 30);
        heading.singleLine = true;
        heading.color = new Color32(93, 47, 18, 255);
        heading.text = offer.title + (choice.HasValue ? " · 所选奖励" : "");

        bool hasNote = !string.IsNullOrWhiteSpace(description);
        if (hasNote)
        {
            var note = new GTextField { name = "GiftDescription", touchable = false, align = AlignType.Center,
                verticalAlign = VertAlignType.Middle, autoSize = AutoSizeType.Shrink };
            var format = note.textFormat;
            format.font = heading.textFormat.font;
            format.size = 15;
            format.color = heading.color;
            note.textFormat = format;
            note.SetXY(76, 209);
            note.SetSize(328, 49);
            note.text = description;
            panel.AddChild(note);
        }

        // Keep the same gold frames and icons as the reward popup shown after the ad.
        for (int i = 0; i < rewards.Count; i++)
        {
            var reward = rewards[i];
            var cell = UIPackage.CreateObject(PackageName, "RewardItem").asCom;
            int slot = i % perPage;
            int count = Mathf.Min(perPage, rewards.Count - i + slot);
            float scale = hasNote ? .76f : 1f;
            cell.name = "GiftPreview" + i;
            cell.touchable = false;
            cell.visible = i < perPage;
            cell.SetScale(scale, scale);
            cell.SetXY((panel.width - cell.actualWidth) / 2 + (slot - (count - 1) * .5f) * 104, hasNote ? 121 : 131);
            var inset = new GGraph { touchable = false };
            inset.DrawRoundRect(69, 69, new Color32(40, 29, 26, 255), new[] { 9f, 9f, 9f, 9f });
            inset.SetXY(7.5f, 4);
            cell.AddChildAt(inset, 0);
            var icon = cell.GetChild("Icon").asLoader;
            float size = reward.UsesCurrencyIcon ? 51 : 65;
            icon.SetSize(size, size);
            icon.SetXY((cell.width - size) * .5f, (77 - size) * .5f);
            BindGiftRewardIcon(icon, reward);
            var label = cell.GetChild("Label").asTextField;
            label.singleLine = true;
            label.autoSize = AutoSizeType.Shrink;
            label.color = new Color32(55, 26, 7, 255);
            float labelWidth = count == 1 ? 174 : 94;
            label.SetXY((cell.width - labelWidth) * .5f, 84);
            label.SetSize(labelWidth, 28);
            label.text = reward.IconLabel;
            float ribbonWidth = count == 1 ? Mathf.Max(108, label.textWidth + 18) : 108;
            var ribbon = cell.GetChild("LabelBackground");
            ribbon.SetXY((cell.width - ribbonWidth) * .5f, 71);
            ribbon.SetSize(ribbonWidth, 56);
            panel.AddChild(cell);
        }
        if (pages == 1) return;
        var pager = new GComponent { name = "GiftPages", opaque = true };
        pager.SetXY(320, 89);
        pager.SetSize(72, 34);
        panel.AddChild(pager);
        var pageLabel = new GTextField { touchable = false, align = AlignType.Center, verticalAlign = VertAlignType.Middle,
            autoSize = AutoSizeType.Shrink, singleLine = true };
        var pagerFormat = pageLabel.textFormat;
        pagerFormat.font = heading.textFormat.font;
        pagerFormat.color = heading.color;
        pagerFormat.size = 15;
        pageLabel.textFormat = pagerFormat;
        pageLabel.size = pager.size;
        pager.AddChild(pageLabel);
        int page = 0;
        pageLabel.text = $"翻页 1/{pages}";
        pager.onClick.Add(() =>
        {
            page = (page + 1) % pages;
            for (int i = 0; i < rewards.Count; i++)
                panel.GetChild("GiftPreview" + i).visible = i / perPage == page;
            pageLabel.text = $"翻页 {page + 1}/{pages}";
        });
    }

    private void ConfirmGiftPack(ShopGiftPackCatalog.Offer offer, System.Func<bool> isGiftTabSelected,
        ShopGiftPackCatalog.Reward? choice = null)
    {
        var info = UserGlobalInfo.Instance;
        if (!_shopVisible || !isGiftTabSelected() || info == null || !offer.CanPurchase ||
            offer.GetUnlockHint(info) != null) return;
        var persistence = info.GetComponent<UserGlobalInfoPersistence>();
        if (persistence != null && !persistence.IsLoaded) return;
        bool video = offer.VideosNeeded > 0;
        bool free = offer.payment == ShopGiftPackCatalog.Payment.Free;
        string issue = info.GiftPurchaseIssue(offer, choice);
        var choices = offer.ChoicesFor(info);
        if (issue == null && choices != null && !choice.HasValue)
        {
            ShopSecondaryDialogs.ChooseGift(_giftPage, choices, info, BindGiftRewardIcon, reward =>
            {
                if (this && info == UserGlobalInfo.Instance) ConfirmGiftPack(offer, isGiftTabSelected, reward);
            }, choices == offer ? null : "已拥有大卫-戴，选择替代奖励");
            return;
        }
        string description = offer.description;
        if (choice.HasValue && choice.Value.Hero)
        {
            var hero = choice.Value.Hero;
            description = (hero.HeroRule ? hero.HeroRule.Description : hero.HeroDescription) +
                (string.IsNullOrWhiteSpace(description) ? "" : "\n" + description);
        }
        string detail = offer.title + "\n" + (choice.HasValue
            ? "所选奖励：" + string.Join(" · ", System.Linq.Enumerable.Select(offer.ClaimRewards(choice), r => r.Label))
            : offer.RewardText);
        if (!string.IsNullOrWhiteSpace(description)) detail += "\n" + description;
        string currency = video || free ? null : offer.payment == ShopGiftPackCatalog.Payment.Gold
            ? ShopSecondaryDialogs.Gold : ShopSecondaryDialogs.Diamond;
        // 本轮进度只由这组确认框持有。取消、切走或中断后，下次从第 1 条开始。
        int day = DailyRecruitment.Today;
        int needed = offer.VideosNeeded;
        bool Active() => this && _shopVisible && isGiftTabSelected() && info && info == UserGlobalInfo.Instance;
        bool Expired()
        {
            if (!offer.IsVideoSeries || day == DailyRecruitment.Today) return false;
            if (Active()) ShopSecondaryDialogs.Confirm(_giftPage, "今日次数已刷新", "请重新开始本轮观看。", null);
            return true;
        }
        Prompt(0);

        void Prompt(int watched)
        {
            string title = issue ?? (free ? "确认领取礼包" : video ? "看完视频领取礼包" : "确认购买礼包");
            string action = free ? "免费领取" : video ? "看广告领取" : null;
            string note = description;
            if (offer.IsVideoSeries && issue == null)
            {
                title = $"本轮已看 {watched}/{needed}";
                action = $"观看第 {watched + 1} 条";
                note = $"连看 {needed} 条领一次，今日已领 {info.DailyGiftCount(offer, day)}/{offer.dailyClaimLimit}。中断需重看。"
                    + (string.IsNullOrWhiteSpace(description) ? "" : "\n" + description);
            }
            bool started = false;
            bool handled = false;
            ShopSecondaryDialogs.Confirm(_giftPage, title, detail, () =>
            {
                if (started || !Active() || Expired()) return;
                started = true;
                var purchaseIssue = info.GiftPurchaseIssue(offer, choice);
                if (purchaseIssue != null)
                {
                    ShopSecondaryDialogs.Confirm(_giftPage, "本次未领取礼包", purchaseIssue, null);
                    return;
                }
                if (video) DouyinRewardedVideoAd.ShowWithResult(offer.VideoPlacement, Grant);
                else Grant(true);
            }, currency, offer.Price, issue == null, gift: true, videoAction: action,
                giftPreview: video ? panel => DrawVideoGiftPreview(panel, offer, choice, note) : null);

            void Grant(bool completed)
            {
                if (handled) return;
                handled = true;
                if (info == null || info != UserGlobalInfo.Instance || Expired()) return;
                if (!completed)
                {
                    if (Active()) ShopSecondaryDialogs.Confirm(_giftPage, "本次未领取礼包",
                        offer.IsVideoSeries ? "本轮观看已中断，请从第 1 条重新开始。今日领取次数未扣除。" : "请稍后重试并完整观看视频。", null);
                    return;
                }
                int total = video ? watched + 1 : 0;
                if (total < needed)
                {
                    if (Active()) Prompt(total);
                    return;
                }
                var granted = new List<ShopGiftPackCatalog.Reward>();
                if (info.TryPurchaseGiftPack(offer, total, granted, choice, day))
                    ShopSecondaryDialogs.GiftReward(granted, BindGiftRewardIcon);
                else if (Active())
                    ShopSecondaryDialogs.Confirm(_giftPage, "本次未领取礼包", info.GiftPurchaseIssue(offer, choice) ?? "请重新选择奖励。", null);
            }
        }
    }
}
