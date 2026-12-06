using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

public sealed partial class FairyGuiShopBridge
{
    private readonly GComponent[] recruitCards = new GComponent[DailyRecruitment.Slots];
    private readonly GLoader[] recruitIcons = new GLoader[DailyRecruitment.Slots];
    private readonly GTextField[] recruitNames = new GTextField[DailyRecruitment.Slots];
    private readonly GLoader[] recruitDiamondIcons = new GLoader[DailyRecruitment.Slots];
    private readonly GTextField[] recruitPrices = new GTextField[DailyRecruitment.Slots];
    private readonly GTextField[] recruitActions = new GTextField[DailyRecruitment.Slots];
    private readonly GObject[] recruitButtons = new GObject[DailyRecruitment.Slots];
    private readonly Dictionary<Sprite, NTexture> recruitTextures = new Dictionary<Sprite, NTexture>();
    private readonly HashSet<string> loadingRecruitIcons = new HashSet<string>();
    private Controller recruitTabs;
    private GTextField recruitStatus, recruitRefreshText;
    private GObject recruitRefresh;
    private bool recruitAdInProgress;
    private string recruitNotice;
    private DailyRecruitmentState displayedRecruitBatch;
    private UserGlobalInfo displayedRecruitUser;

    private void BindRecruitment()
    {
        recruitTabs = _shopShell.GetController("CategoryTabs");
        var page = _shopShell.GetChild("RecruitPage")?.asCom;
        if (recruitTabs == null || page == null) return;
        for (int i = 0; i < recruitCards.Length; i++)
        {
            int index = i;
            var card = page.GetChild("RecruitSlot" + (i + 1))?.asCom;
            if (card == null) continue;
            recruitCards[i] = card;
            recruitNames[i] = RecruitLabel(card, 8, 14, 209, 42, 23, true);
            var icon = new GLoader { fill = FillType.Scale, align = AlignType.Center,
                verticalAlign = VertAlignType.Middle, touchable = false };
            icon.SetXY(32, 55);
            icon.SetSize(161, 140);
            card.AddChild(icon);
            recruitIcons[i] = icon;
            var diamond = new GLoader
            {
                url = ShopSecondaryDialogs.Diamond, fill = FillType.Scale, align = AlignType.Center,
                verticalAlign = VertAlignType.Middle, touchable = false
            };
            diamond.SetSize(28, 28);
            card.AddChild(diamond);
            recruitDiamondIcons[i] = diamond;
            var price = RecruitLabel(card, 0, 0, 160, 30, 23, true);
            price.singleLine = true;
            price.autoSize = AutoSizeType.Both;
            recruitPrices[i] = price;
            var button = card.GetChild("BuyButton")?.asCom;
            if (button == null) continue;
            recruitButtons[i] = button;
            recruitActions[i] = RecruitLabel(button, 0, 0, 191, 75, 26, true);
            button.onClick.Add(() => ConfirmRecruitment(index));
        }

        recruitRefresh = page.GetChild("RefreshButton");
        if (recruitRefresh?.asCom is GComponent refresh)
        {
            recruitRefreshText = RecruitLabel(refresh, 0, refresh.height - 8, refresh.width, 30, 18, true);
            refresh.onClick.Add(ConfirmRefresh);
        }
        recruitStatus = RecruitLabel(page, 910, 669, 640, 42, 22, true);

        recruitTabs.onChanged.Add(() => { CloseRecruitDialog(); RefreshRecruitment(); });
    }

    private void RefreshRecruitment()
    {
        if (recruitStatus == null || recruitTabs.selectedIndex != 1) return;
        var user = UserGlobalInfo.Instance;
        var batch = DailyRecruitment.Get(user);
        if (batch != displayedRecruitBatch)
            recruitNotice = null;
        displayedRecruitUser = user;
        displayedRecruitBatch = batch;
        for (int i = 0; i < recruitCards.Length; i++)
        {
            if (recruitCards[i] == null) continue;
            string id = batch != null && i < batch.offers.Count ? batch.offers[i] : null;
            recruitCards[i].visible = !string.IsNullOrEmpty(id);
            if (string.IsNullOrEmpty(id))
            {
                recruitIcons[i].texture = null;
                continue;
            }
            bool found = ShopProductCatalog.TryGetProduct(id, out var product);
            bool owned = found && user.IsTroopOwned(product.contentId);
            bool eligible = found && DailyRecruitment.Eligible(user, product);
            recruitNames[i].text = found ? product.recruitName : "已下架";
            recruitIcons[i].texture = found ? TroopRewardTexture(product) : null;
            SetRecruitPrice(i, eligible ? product.recruitDiamondPrice : 0);
            if (recruitButtons[i] == null) continue;
            recruitButtons[i].touchable = eligible && !recruitAdInProgress;
            recruitActions[i].text = owned ? "已获得" : eligible ? "招募" : "不可招募";
        }

        int left = batch == null ? 0 : Mathf.Clamp(DailyRecruitment.DailyLimit - batch.refreshes, 0, DailyRecruitment.DailyLimit);
        recruitStatus.text = !string.IsNullOrEmpty(recruitNotice) ? recruitNotice
            : batch != null && batch.offers.Count == 0 ? "暂无可招募兵种" : "";
        if (recruitRefresh != null)
        {
            bool configured = !string.IsNullOrWhiteSpace(ShopProductCatalog.RecruitRefreshAdUnitId);
            bool enabled = configured && !recruitAdInProgress && DailyRecruitment.CanRefresh(user, batch);
            recruitRefresh.touchable = enabled;
            recruitRefresh.alpha = enabled ? 1f : .65f;
            if (recruitRefreshText != null)
                recruitRefreshText.text = !configured ? "视频暂未开放" : recruitAdInProgress ? "广告加载中…" :
                    enabled ? $"看视频 · {left} 次" : left == 0 ? "今日次数已用完" : "暂不可刷新";
        }
    }

    private void SetRecruitPrice(int index, int amount)
    {
        var icon = recruitDiamondIcons[index];
        var number = recruitPrices[index];
        icon.visible = number.visible = amount > 0;
        if (amount <= 0) return;

        number.text = amount.ToString();
        const float gap = 6f;
        const float centerY = 241f;
        float x = (recruitCards[index].width - icon.width - gap - number.width) * .5f;
        icon.SetXY(x, centerY - icon.height * .5f);
        number.SetXY(x + icon.width + gap, centerY - number.height * .5f);
    }

    private void ConfirmRecruitment(int index)
    {
        var user = UserGlobalInfo.Instance;
        var batch = displayedRecruitBatch;
        if (user != displayedRecruitUser || batch != DailyRecruitment.Get(user))
        {
            RefreshRecruitment();
            return;
        }
        if (recruitAdInProgress || batch == null || index >= batch.offers.Count
            || !ShopProductCatalog.TryGetProduct(batch.offers[index], out var product)
            || !DailyRecruitment.Eligible(user, product)) return;
        bool afford = user.DiamondCount >= product.recruitDiamondPrice;
        ShopSecondaryDialogs.Confirm(this, afford ? "确认招募" : "钻石不足", product.recruitName, () =>
        {
            bool acquired = _shopVisible && DailyRecruitment.Buy(user, batch, product);
            recruitNotice = acquired ? null : "招募失败，请检查名单与余额";
            RefreshCurrencyText();
            RefreshRecruitment();
            if (acquired) ShopSecondaryDialogs.ItemReward(product.recruitName, TroopRewardTexture(product));
        }, ShopSecondaryDialogs.Diamond, product.recruitDiamondPrice, afford, TroopRewardTexture(product), purchase: true);
    }

    private void ConfirmRefresh()
    {
        var user = UserGlobalInfo.Instance;
        var batch = displayedRecruitBatch;
        if (user != displayedRecruitUser || batch != DailyRecruitment.Get(user)
            || !DailyRecruitment.CanRefresh(user, batch)) { RefreshRecruitment(); return; }
        ShopSecondaryDialogs.Confirm(this, "看视频换一批", "完整观看后更换招募名单。", () => StartRecruitRefresh(user, batch), videoAction: "看广告刷新");
    }

    private void StartRecruitRefresh(UserGlobalInfo user, DailyRecruitmentState batch)
    {
        if (recruitAdInProgress || user != UserGlobalInfo.Instance) return;
        if (batch != DailyRecruitment.Get(user)) { RefreshRecruitment(); return; }
        var next = DailyRecruitment.Prepare(user, batch);
        if (next == null) { RefreshRecruitment(); return; }
        recruitAdInProgress = true;
        recruitNotice = null;
        RefreshRecruitment();
        DouyinRewardedVideoAd.ShowWithResult(ShopProductCatalog.RecruitRefreshAdUnitId, completed =>
        {
            recruitAdInProgress = false;
            bool changed = completed && DailyRecruitment.Finish(user, batch, next);
            if (changed) displayedRecruitBatch = next;
            recruitNotice = changed ? null : "本次未刷新，次数未扣除";
            if (_shopVisible) RefreshRecruitment();
        });
    }

    private NTexture TroopRewardTexture(ShopProductDefinition product)
    {
        if (!string.IsNullOrEmpty(product.recruitIcon)) return RecruitTexture(product.recruitIcon);
        var catalog = FairyGuiMenuServices.Ensure().Data.bookCatalog;
        foreach (var entry in catalog.Entries)
            if (entry.heroTroopId == product.contentId && entry.heroRule) return ShopSpriteTexture(entry.heroRule.Icon);
        return null;
    }

    private void BindCatChest(string name, bool crystal)
    {
        var offer = _shopShell.GetChild("ChestPage")?.asCom?.GetChild(name)?.asCom;
        if (offer == null) return;
        offer.GetChild("OpenChest").onClick.Add(() => ShowCatChest(crystal, false));
        offer.GetChild("RewardPreview").onClick.Add(() => ShowCatChest(crystal, true));
    }

    private void ShowCatChest(bool crystal, bool preview)
    {
        var user = UserGlobalInfo.Instance;
        if (!DailyRecruitment.Ready(user)) return;
        string title = crystal ? "水晶箱" : "木箱";
        string key = crystal ? "水晶钥匙" : "黄铜钥匙";
        var pool = user.CatChestPool();
        if (!user.CatRaceUnlocked || pool.Count == 0)
        {
            ShopSecondaryDialogs.Confirm(this, title, user.CatRaceUnlocked ? "猫族兵种已全部收集。" :
                $"累计完整观看 {UserGlobalInfo.CatRaceVideoGoal} 次激励视频，解锁猫族奖池。", null);
            return;
        }
        int keys = crystal ? user.CrystalKeyCount : user.BrassKeyCount;
        string details = $"从尚未拥有的 {pool.Count} 名猫族兵种中随机获得 1 名。\n奖池包含 1～7 星，每次消耗 1 把{key}，现有 {keys} 把。";
        if (preview || keys == 0)
        {
            ShopSecondaryDialogs.Confirm(this, preview ? title + "奖励" : key + "不足", details, null, gift: true);
            return;
        }
        ShopSecondaryDialogs.Confirm(this, "开启" + title, details, () =>
        {
            if (UserGlobalInfo.Instance != user || !DailyRecruitment.Ready(user)) return;
            var reward = user.OpenCatChest(crystal);
            if (reward != null)
            {
                string label = $"{reward.catStar}星 · {reward.recruitName}";
                if (string.IsNullOrEmpty(reward.recruitIcon))
                    ShopSecondaryDialogs.ItemReward(label, TroopRewardTexture(reward));
                else
                    ShopSecondaryDialogs.ItemReward(label, null, icon =>
                        BindGiftRewardIcon(icon, ShopGiftPackCatalog.Reward.Item(reward)));
            }
            RefreshCurrencyText();
        }, gift: true);
    }

    private NTexture RecruitTexture(string key)
    {
        var resources = ResourceManager.Instance;
        if (resources == null || string.IsNullOrWhiteSpace(key)) return null;
        Sprite sprite = resources.GetSprite(key);
        if (sprite == null)
        {
            if (loadingRecruitIcons.Add(key))
                resources.LoadExtraResourceAsync<Sprite>(key, result =>
                {
                    if (result && this && _shopVisible) RefreshRecruitment();
                });
            return null;
        }
        if (!recruitTextures.TryGetValue(sprite, out var texture))
            recruitTextures.Add(sprite, texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None });
        return texture;
    }

    private void DisposeRecruitmentIcons()
    {
        foreach (var texture in recruitTextures.Values) texture.Dispose();
        recruitTextures.Clear();
    }

    private void CloseRecruitDialog() => ShopSecondaryDialogs.CloseOwnedBy(this);

    private static GTextField RecruitLabel(GComponent parent, float x, float y, float w, float h, int size, bool light)
    {
        var text = new GTextField { autoSize = AutoSizeType.None, align = AlignType.Center,
            verticalAlign = VertAlignType.Middle, touchable = false };
        text.SetXY(x, y);
        text.SetSize(w, h);
        var format = text.textFormat;
        format.font = ShopRuntimeFontName;
        format.size = size;
        format.color = light ? new Color(1f, .88f, .65f) : new Color(.25f, .14f, .07f);
        text.textFormat = format;
        parent.AddChild(text);
        return text;
    }
}
