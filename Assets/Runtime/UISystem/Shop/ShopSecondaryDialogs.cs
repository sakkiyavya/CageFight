using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(12000)]
internal sealed class ShopSecondaryDialogs : MonoBehaviour
{
    private const string Package = "Shop";
    internal const string Gold = "ui://cgshop01tb9fvoo";
    internal const string Diamond = "ui://cgshop01tb9fvop";
    private static ShopSecondaryDialogs instance;
    private readonly Queue<Action> rewards = new Queue<Action>();
    private Action confirmation, chestReveal;
    private GComponent modal, dialog;
    private Rect dialogSafe;
    private object owner;
    private float pendingUntil;
    private SceneFSM flow;
    private GameState flowState;

    internal static bool IsOpen => instance != null && instance.modal != null;

    private static ShopSecondaryDialogs Get()
    {
        if (instance != null) return instance;
        var host = new GameObject(nameof(ShopSecondaryDialogs));
        DontDestroyOnLoad(host);
        instance = host.AddComponent<ShopSecondaryDialogs>();
        instance.flow = SceneFSM.Instance;
        if (instance.flow != null) instance.flowState = instance.flow.CurrentStateEnum;
        return instance;
    }

    internal static void Confirm(object source, string title, string details, Action apply,
        string currency = null, int cost = 0, bool affordable = true, NTexture item = null, bool purchase = false, bool gift = false,
        string videoAction = null)
    {
        QueueConfirmation(source, ui => ui.OpenConfirm(title, details, apply, currency, cost, affordable, item, purchase, gift, videoAction));
    }

    private static void QueueConfirmation(object source, Action<ShopSecondaryDialogs> open)
    {
        var ui = Get();
        ui.SyncFlow();
        if (ui.modal != null || ui.confirmation != null) return;
        ui.owner = source;
        ui.confirmation = () => open(ui);
        ui.pendingUntil = Time.realtimeSinceStartup + 20f;
        FairyGuiPackageLoader.EnsureReady(Package);
    }

    internal static void StatueDialogue(object source, NTexture portrait, NTexture bubble, string line)
    {
        QueueConfirmation(source, ui =>
        {
            var panel = new GComponent { name = "StatueDialogue" };
            panel.SetSize(580, 206);
            var face = new GImage { texture = portrait, touchable = false };
            face.SetSize(144, 165);
            face.SetXY(0, 12);
            panel.AddChild(face);
            var balloon = new GImage { texture = bubble, touchable = false };
            balloon.SetSize(440, 165);
            balloon.SetXY(140, 0);
            panel.AddChild(balloon);

            void AddLine(string value, Rect rect, int size, Color color, AlignType alignment)
            {
                var label = new GTextField { touchable = false, autoSize = AutoSizeType.Shrink,
                    align = alignment, verticalAlign = VertAlignType.Middle };
                var format = label.textFormat;
                format.font = "Noto Sans SC Medium";
                format.size = size;
                format.color = color;
                label.textFormat = format;
                label.SetXY(rect.x, rect.y);
                label.SetSize(rect.width, rect.height);
                label.text = value;
                panel.AddChild(label);
            }
            AddLine(line, new Rect(185, 14, 370, 133), 24, new Color32(35, 27, 20, 255), AlignType.Left);
            AddLine("轻触任意位置收起", new Rect(0, 176, 580, 30), 18, Color.white, AlignType.Center);
            ui.Show(panel);
            ui.modal.onClick.Add(ui.Close);
        });
    }

    internal static void ConfirmCurrencyVideo(MonoBehaviour source, string legacyPlacement, bool diamond, int amount,
        object dialogOwner = null, Func<bool> isVisible = null)
    {
        object owner = dialogOwner ?? source;
        bool CanShow() => source && (isVisible == null || isVisible());
        var info = UserGlobalInfo.Instance;
        if (!CanShow() || !info) return;
        var persistence = info.GetComponent<UserGlobalInfoPersistence>();
        if (persistence != null && !persistence.IsLoaded) return;
        string placement = RewardedAdSettings.Resolve(legacyPlacement);
        if (string.IsNullOrWhiteSpace(placement) || amount <= 0)
        {
            Confirm(owner, "视频补给暂未开放", "请稍后再来。", null);
            return;
        }

        string currency = diamond ? "钻石" : "金条";
        Confirm(owner, "观看视频领取" + currency, $"完整观看一次可领取 {amount:N0} {currency}。", () =>
        {
            if (!CanShow() || info != UserGlobalInfo.Instance) return;
            DouyinRewardedVideoAd.ShowWithResult(placement, completed =>
            {
                if (completed) GrantCurrency(info, diamond ? 0 : amount, diamond ? amount : 0);
                else if (CanShow() && info == UserGlobalInfo.Instance) Confirm(owner, "本次未领取", "请稍后重试并完整观看视频。", null);
            });
        }, videoAction: "看广告领取");
    }

    internal static void CurrencyReward(int gold, int diamond)
    {
        var items = new List<RewardItem>(2);
        if (gold > 0) items.Add(new RewardItem(gold.ToString("N0"), Gold, null));
        if (diamond > 0) items.Add(new RewardItem(diamond.ToString("N0"), Diamond, null));
        if (items.Count > 0) Enqueue(items.ToArray());
    }

    internal static void GiftReward(List<ShopGiftPackCatalog.Reward> granted, Action<GLoader, ShopGiftPackCatalog.Reward> bindIcon)
    {
        var items = new List<RewardItem>();
        foreach (var reward in granted)
        {
            if (reward.Gold > 0) items.Add(new RewardItem(reward.Gold.ToString("N0"), Gold, null));
            else if (reward.Diamonds > 0) items.Add(new RewardItem(reward.Diamonds.ToString("N0"), Diamond, null));
            else items.Add(new RewardItem(reward.Label, null, null, icon => bindIcon(icon, reward)));
        }
        for (int i = 0; i < items.Count; i += 3)
            Enqueue(items.GetRange(i, Math.Min(3, items.Count - i)).ToArray());
    }

    internal static void ChooseCrystalChestOpen(object source, int keys, int adsRemaining,
        bool adConfigured, Action openWithKey, Action openWithAd)
    {
        QueueConfirmation(source, ui =>
        {
            var panel = Create("PurchaseConfirmPanel");
            if (panel == null) { ui.Close(); return; }
            panel.name = "CrystalChestOpenPanel";
            panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
            for (int i = 0; i < panel.numChildren; i++)
            {
                var child = panel.GetChildAt(i);
                child.visible = child.name == "Background";
            }

            var ink = new Color32(43, 29, 21, 255);
            var accent = new Color32(83, 36, 83, 255);
            MilestoneLabel(panel, "ChestTitle", "开启水晶宝箱", 85, 32, 310, 42, 25, ink, AlignType.Center, true);
            MilestoneLabel(panel, "ChestKeyCount", $"水晶钥匙：{keys} 把", 85, 89, 310, 27, 18, ink, AlignType.Center);
            MilestoneLabel(panel, "ChestAdCount", $"今日广告免费开箱：剩余 {adsRemaining} 次", 85, 120, 310, 27,
                17, accent, AlignType.Center, true);
            MilestoneLabel(panel, "ChestRule", "完整观看才计次，不消耗钥匙，奖池相同。", 85, 154, 310, 24,
                14, ink, AlignType.Center);

            bool submitted = false;
            void Button(string id, string label, float x, Action action)
            {
                var button = MilestoneButton(panel, id, label, x, 207, 147, 56, () =>
                {
                    if (submitted || action == null) return;
                    submitted = true;
                    ui.Close();
                    action();
                }, out _, 16);
                button.touchable = action != null;
                button.alpha = action != null ? 1f : .53f;
            }

            Button("ChestUseKey", keys > 0 ? "用 1 把钥匙" : "钥匙不足", 86, keys > 0 ? openWithKey : null);
            Button("ChestWatchAd", !adConfigured ? "广告暂未开放" : adsRemaining <= 0 ? "今日次数已用完" : "看广告免费开",
                247, adConfigured && adsRemaining > 0 ? openWithAd : null);
            MilestoneButton(panel, "ChestCancel", "返回", 184, 278, 112, 40, ui.Close, out _);
            ui.Show(panel);
        });
    }

    internal static void ChestOdds(object source, string title, ShopChestRewards odds)
    {
        QueueConfirmation(source, ui =>
        {
            var panel = Create("PurchaseConfirmPanel");
            if (panel == null) { ui.Close(); return; }
            panel.name = "ChestOddsPanel";
            panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
            panel.GetTransition("UiExit")?.Stop();
            for (int i = 0; i < panel.numChildren; i++)
            {
                var child = panel.GetChildAt(i);
                child.visible = child.name == "Background";
            }

            // The parchment's painted inner rails are at x≈80/400, not at the
            // bounds of the 480-wide confirmation component.
            var ink = new Color32(40, 28, 21, 255);
            var accent = new Color32(77, 31, 22, 255);
            OddsLabel(panel, "OddsTitle", title, 99, 33, 282, 34, 24, ink, AlignType.Center, true);

            const float left = 85f, top = 90f, width = 310f, rowHeight = 27f, cellWidth = width / 2;
            var grid = new GComponent { name = "OddsGrid", touchable = false };
            grid.SetXY(left, top);
            grid.SetSize(width, 4 * rowHeight);
            panel.AddChild(grid);
            for (int row = 0; row < 4; row++)
            {
                float y = row * rowHeight;
                var stripe = new GGraph { touchable = false };
                stripe.DrawRect(width, rowHeight, 0, Color.clear,
                    row % 2 == 0 ? new Color32(105, 66, 36, 24) : new Color32(255, 251, 236, 86));
                stripe.SetXY(0, y);
                grid.AddChild(stripe);
                for (int col = 0; col < 2; col++)
                {
                    int i = row * 2 + col;
                    var kind = (ShopChestRewards.Kind)i;
                    float x = col * cellWidth;
                    OddsLabel(grid, "Category" + i, odds.CategoryLabel(kind), x + 4, y, 95, rowHeight, 16, ink, AlignType.Left);
                    OddsLabel(grid, "Chance" + i, $"{odds.Weight(kind)}%", x + 99, y, 52, rowHeight, 17, accent, AlignType.Right, true);
                }
            }
            var divider = new GGraph { touchable = false };
            divider.DrawRect(1, 4 * rowHeight, 0, Color.clear, new Color32(112, 73, 42, 110));
            divider.SetXY(cellWidth, 0);
            grid.AddChild(divider);

            OddsLabel(panel, "OddsRaceRule", "未解锁种族的兵种：掉率 0%",
                88, 207, 304, 27, 16, accent, AlignType.Center, true);
            OddsLabel(panel, "OddsNoteA", "同类合资格奖励等概率；永久奖励不重复。",
                88, 235, 304, 22, 14, ink, AlignType.Center);
            OddsLabel(panel, "OddsNoteB", "某类无可抽奖励，其概率转入金条。",
                88, 256, 304, 22, 14, ink, AlignType.Center);

            var button = new GComponent { name = "OddsClose", opaque = true };
            button.SetSize(112, 32);
            button.SetXY(184, 284);
            var plate = new GGraph { touchable = false };
            plate.DrawRect(112, 32, 1, new Color32(133, 92, 53, 255), new Color32(61, 38, 26, 255));
            button.AddChild(plate);
            OddsLabel(button, "Label", "关闭", 0, 0, 112, 32, 17, Color.white, AlignType.Center);
            button.onClick.Add(ui.Close);
            panel.AddChild(button);
            ui.Show(panel);
        });
    }

    private static GTextField OddsLabel(GComponent parent, string name, string text, float x, float y, float w, float h,
        int size, Color color, AlignType align, bool bold = false)
    {
        var field = new GTextField { name = name, align = align, touchable = false,
            singleLine = true, autoSize = AutoSizeType.None, verticalAlign = VertAlignType.Middle };
        var format = field.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = size;
        format.color = color;
        format.bold = bold;
        field.textFormat = format;
        field.SetSize(w, h);
        field.SetXY(x, y);
        parent.AddChild(field);
        field.text = text;
        return field;
    }
    internal static GTextField MilestoneLabel(GComponent parent, string name, string text, float x, float y,
        float w, float h, int size, Color color, AlignType align, bool bold = false) =>
        OddsLabel(parent, name, text, x, y, w, h, size, color, align, bold);

    internal static GComponent MilestoneButton(GComponent parent, string name, string title, float x, float y,
        float width, float height, Action click, out GTextField caption, int fontSize = 16)
    {
        var button = new GComponent { name = name, opaque = true };
        button.SetXY(x, y);
        button.SetSize(width, height);
        var plate = new GGraph { touchable = false };
        plate.DrawRect(width, height, 1, new Color32(169, 116, 54, 255), new Color32(63, 40, 26, 255));
        button.AddChild(plate);
        caption = MilestoneLabel(button, "Label", title, 0, 0, width, height,
            fontSize, Color.white, AlignType.Center, true);
        button.onClick.Add(() => click());
        parent.AddChild(button);
        return button;
    }

    internal static void VideoMilestones(object source, UserGlobalInfo info, ShopGiftPackCatalog.Offer veterans,
        ShopGiftPackCatalog.Offer heroes, Action<ShopGiftPackCatalog.Offer> claim)
    {
        QueueConfirmation(source, ui =>
        {
            var panel = Create("PurchaseConfirmPanel");
            if (panel == null || !info) { panel?.Dispose(); ui.Close(); return; }
            panel.name = "VideoMilestonePanel";
            panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
            for (int i = 0; i < panel.numChildren; i++)
            {
                var child = panel.GetChildAt(i);
                child.visible = child.name == "Background";
            }
            var ink = new Color32(43, 29, 21, 255);
            var accent = new Color32(101, 42, 22, 255);
            MilestoneLabel(panel, "MilestoneTitle", "累计观看奖励", 90, 28, 300, 37, 25, ink, AlignType.Center, true);
            MilestoneLabel(panel, "MilestoneProgress", $"已完整观看 {info.RewardedVideoCompletedCount} 次", 95, 66, 290, 30,
                16, ink, AlignType.Center);

            void Row(string id, int goal, float y, string title, string detail, ShopGiftPackCatalog.Offer offer)
            {
                var row = new GComponent { name = id };
                row.SetXY(86, y);
                row.SetSize(308, 51);
                panel.AddChild(row);
                var plate = new GGraph { touchable = false };
                plate.DrawRect(308, 51, 1, new Color32(135, 83, 46, 135),
                    offer == null ? new Color32(163, 95, 34, 48) : new Color32(255, 246, 222, 111));
                row.AddChild(plate);
                MilestoneLabel(row, "Title", $"{goal} 次 · {title}", 8, 2, 210, 26, 17, accent, AlignType.Left, true);
                MilestoneLabel(row, "Detail", detail, 8, 26, 211, 22, 13, ink, AlignType.Left);
                if (offer == null)
                {
                    MilestoneLabel(row, "State", info.CatRaceUnlocked ? "已解锁" : "自动发放", 218, 8, 82, 33, 14, ink, AlignType.Center, true);
                    return;
                }
                bool ready = info.RewardedVideoCompletedCount >= goal;
                string state = info.HasClaimedGiftPack(offer) ? "已领取" :
                    !ready ? "未达成" : offer.productIds.Count == 0 ? "无可选项" : null;
                if (state != null)
                {
                    MilestoneLabel(row, "State", state, 218, 8, 82, 33, 14, ink, AlignType.Center);
                    return;
                }
                MilestoneButton(row, "Claim", "去选择", 218, 8, 82, 33, () =>
                {
                    if (!info || info != UserGlobalInfo.Instance || info.GiftPurchaseIssue(offer) != null) return;
                    ui.Close();
                    claim(offer);
                }, out _);
            }

            Row("Milestone10", UserGlobalInfo.CatRaceVideoGoal, 102, "解锁猫族", "随机获得 6 名兵种＋1 名英雄", null);
            Row("Milestone20", veterans.requiredVideoCount, 158, "高星兵种自选", "选 1 名未拥有的 5～6 星兵种", veterans);
            Row("Milestone50", heroes.requiredVideoCount, 214, "猫族英雄自选", "选 1 名未拥有的猫族英雄", heroes);
            MilestoneButton(panel, "MilestoneClose", "关闭", 184, 281, 112, 34, ui.Close, out _);
            ui.Show(panel);
        });
    }

    internal static void PlayChestOpening(object source, bool crystal, Action reveal, bool preview = false)
    {
        var ui = Get();
        ui.SyncFlow();
        // A real draw already committed through the existing service; do not lose its
        // result if another modal happened to take focus between confirmation and reveal.
        if (ui.modal != null || ui.confirmation != null)
        {
            reveal?.Invoke();
            return;
        }
        ui.owner = source;
        ui.chestReveal = reveal;
        var opening = new ShopChestOpeningAnimation(crystal, preview, ui.Close);
        ui.Show(opening.Panel);
        opening.Play();
    }


    internal static void ItemReward(string label, NTexture texture, Action<GLoader> bindIcon = null) =>
        Enqueue(new[] { new RewardItem(label, null, texture, bindIcon) });

    internal static void GrantCurrency(UserGlobalInfo info, long gold, long diamond, bool showRewardPopup = true)
    {
        if (info == null || info != UserGlobalInfo.Instance) return;
        int oldGold = info.GoldBarCount, oldDiamond = info.DiamondCount;
        if (gold > 0) info.SetGoldBarCount((int)Math.Min(int.MaxValue, oldGold + gold));
        if (diamond > 0) info.SetDiamondCount((int)Math.Min(int.MaxValue, oldDiamond + diamond));
        if (showRewardPopup) CurrencyReward(info.GoldBarCount - oldGold, info.DiamondCount - oldDiamond);
    }

    private readonly struct RewardItem
    {
        internal readonly string Label, Url;
        internal readonly NTexture Texture;
        internal readonly Action<GLoader> BindIcon;
        internal RewardItem(string label, string url, NTexture texture, Action<GLoader> bindIcon = null)
        { Label = label; Url = url; Texture = texture; BindIcon = bindIcon; }
    }

    private static void Enqueue(RewardItem[] items)
    {
        var ui = Get();
        ui.SyncFlow();
        ui.rewards.Enqueue(() => ui.OpenRewards(items));
        FairyGuiPackageLoader.EnsureReady(Package);
        if (ui.rewards.Count == 1 && ui.confirmation == null)
            ui.pendingUntil = Time.realtimeSinceStartup + 20f;
    }

    internal static void CloseOwnedBy(object source)
    {
        if (instance != null && ReferenceEquals(instance.owner, source)) instance.Close();
    }

    private void OnEnable() => SceneManager.activeSceneChanged += SceneChanged;
    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= SceneChanged;
        Close(false);
        rewards.Clear();
        if (instance == this) instance = null;
    }

    private void SceneChanged(Scene from, Scene to) { Close(false); rewards.Clear(); }

    private void SyncFlow()
    {
        var current = SceneFSM.Instance;
        if (current != flow || (current != null && current.CurrentStateEnum != flowState))
        {
            Close(false);
            rewards.Clear();
            flow = current;
            if (current != null) flowState = current.CurrentStateEnum;
        }
    }

    private void LateUpdate()
    {
        SyncFlow();
        if (modal != null)
        {
            FitDialog();
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
            return;
        }
        if (confirmation == null && rewards.Count == 0) return;
        if (!FairyGuiPackageLoader.EnsureReady(Package))
        {
            if (Time.realtimeSinceStartup >= pendingUntil) { Close(); rewards.Clear(); }
            return;
        }
        if (confirmation != null)
        {
            var open = confirmation;
            confirmation = null;
            open();
        }
        else rewards.Dequeue()();
    }

    private void OpenConfirm(string title, string details, Action apply, string currency,
        int cost, bool affordable, NTexture item, bool purchase, bool gift, string videoAction)
    {
        var panel = Create("PurchaseConfirmPanel");
        if (panel == null) { Close(); return; }
        var confirm = panel.GetChild("Confirm");
        var cancel = panel.GetChild("Cancel");
        if (confirm == null || cancel == null) { panel.Dispose(); Close(); return; }

        SetText(panel, "Title", title);
        SetText(panel, "ItemName", details);
        if (!purchase && panel.GetChild("ItemName") is GTextField detailLabel)
        {
            panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
            detailLabel.SetXY(48, currency == null ? 136 : 151);
            detailLabel.SetSize(384, 52);
            if (details != null && details.Contains("\n"))
            {
                detailLabel.singleLine = false;
                detailLabel.autoSize = AutoSizeType.Shrink;
            }
        }
        if (gift && panel.GetChild("ItemName") is GTextField giftContents)
        {
            giftContents.SetXY(32, 90);
            giftContents.SetSize(416, currency == null ? 166 : 116);
            giftContents.singleLine = false;
            giftContents.autoSize = AutoSizeType.Shrink;
        }
        var icon = panel.GetChild("ItemIcon")?.asLoader;
        if (icon != null) icon.texture = item;
        SetVisible(panel, "ItemIcon", item != null);
        SetVisible(panel, "ItemFrame", item != null);
        SetVisible(panel, "Quantity", purchase);
        SetVisible(panel, "PriceBackground", currency != null);
        SetVisible(panel, "CurrencyIcon", currency != null);
        SetVisible(panel, "Price", currency != null);
        SetText(panel, "Price", cost.ToString("N0"));
        if (currency != null && panel.GetChild("CurrencyIcon") is GImage money)
            money.texture = UIPackage.GetItemAssetByURL(currency) as NTexture;
        if (videoAction != null && confirm.asCom != null)
        {
            var plate = confirm.asCom.GetChild("Artwork")?.asImage;
            if (plate != null)
            {
                plate.texture = UIPackage.GetItemAssetByURL("ui://cgshop01rcbuy") as NTexture;
                plate.SetXY(-9, -8);
                plate.SetSize(170, 56);
            }
            var caption = new GTextField { name = "VideoAction", touchable = false, singleLine = true,
                autoSize = AutoSizeType.Shrink, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
            var format = caption.textFormat;
            format.font = "Noto Sans SC Medium";
            format.size = 22;
            format.bold = false;
            format.color = new Color32(65, 35, 8, 255);
            caption.textFormat = format;
            caption.SetSize(confirm.width, confirm.height);
            caption.text = videoAction;
            confirm.asCom.AddChild(caption);
        }
        else if (!purchase && confirm.asCom?.GetChild("Artwork") is GImage artwork
            && UIPackage.GetItemAssetByURL("ui://cgshop01scokart") is NTexture confirmTexture)
        {
            artwork.texture = confirmTexture;
            // Fit the visible gold plate inside the button, accounting for the artwork's transparent margins.
            artwork.SetSize(182, 71);
            artwork.SetXY(-11, -14);
        }
        cancel.onClick.Add(Close);
        confirm.touchable = affordable;
        if (!affordable) confirm.alpha = .5f;
        confirm.onClick.Add(() => { Close(); if (affordable) apply?.Invoke(); });
        Show(panel);
    }

    internal static void ChooseGift(object source, ShopGiftPackCatalog.Offer offer, UserGlobalInfo info,
        Action<GLoader, ShopGiftPackCatalog.Reward> bindIcon, Action<ShopGiftPackCatalog.Reward> select,
        string title = null)
    {
        QueueConfirmation(source, ui => ui.OpenGiftChoices(offer, info, bindIcon, select, title));
    }

    private void OpenGiftChoices(ShopGiftPackCatalog.Offer offer, UserGlobalInfo info,
        Action<GLoader, ShopGiftPackCatalog.Reward> bindIcon, Action<ShopGiftPackCatalog.Reward> select, string title)
    {
        var panel = Create("PurchaseConfirmPanel");
        if (panel == null || !info) { panel?.Dispose(); Close(); return; }
        panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
        for (int i = 0; i < panel.numChildren; i++)
        {
            var child = panel.GetChildAt(i);
            child.visible = child.name == "Title" || child.name == "Background" || child.name == "Cancel";
        }
        var options = new List<ShopGiftPackCatalog.Reward>(offer.Rewards());
        int page = 0;
        const int perPage = 3;
        int pages = (options.Count + perPage - 1) / perPage;
        GButton AddButton(string name, int x, int y, int width, int height)
        {
            var button = UIPackage.CreateObjectFromURL("ui://cgshop01bundleaction").asButton;
            button.name = name;
            button.SetXY(x, y);
            button.SetSize(width, height);
            var plate = button.GetChild("ButtonArt");
            plate.SetXY(0, -4);
            plate.SetSize(width, height + 8);
            var caption = button.GetChild("title").asTextField;
            caption.SetXY(8, 0);
            caption.SetSize(width - 16, height);
            caption.autoSize = AutoSizeType.Shrink;
            panel.AddChild(button);
            return button;
        }
        var rows = new GButton[perPage];
        for (int i = 0; i < rows.Length; i++)
        {
            int slot = i;
            var row = rows[i] = AddButton("Choice" + i, 74, 93 + i * 54, 332, 48);
            var caption = row.GetChild("title");
            caption.SetXY(62, 0);
            caption.SetSize(row.width - 80, row.height);
            row.onClick.Add(() =>
            {
                var reward = options[page * perPage + slot];
                Close();
                select(reward);
            });
        }
        var cancel = panel.GetChild("Cancel");
        cancel.x = pages > 1 ? 44 : (panel.width - cancel.width) / 2;
        cancel.onClick.Add(Close);
        var prev = AddButton("Previous", 224, 265, 94, 43);
        var next = AddButton("Next", 322, 265, 94, 43);
        prev.title = "上一页";
        next.title = "下一页";
        prev.visible = next.visible = pages > 1;
        void RefreshPage()
        {
            SetText(panel, "Title", title ?? (pages > 1 ? $"任选一项（{page + 1}/{pages}）" : "任选一项奖励"));
            prev.enabled = page > 0;
            next.enabled = page + 1 < pages;
            for (int i = 0; i < rows.Length; i++)
            {
                int index = page * perPage + i;
                var row = rows[i];
                var previousIcon = row.GetChild("RewardIcon");
                if (previousIcon != null) row.RemoveChild(previousIcon, true);
                row.visible = index < options.Count;
                if (!row.visible) continue;
                var reward = options[index];
                var icon = new GLoader { name = "RewardIcon", fill = FillType.Scale, align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle, touchable = false };
                icon.SetXY(24, 4);
                icon.SetSize(40, 40);
                row.AddChild(icon);
                bindIcon(icon, reward);
                string issue = info.GiftOptionIssue(offer, reward);
                row.enabled = issue == null;
                row.title = issue == null ? reward.Label : $"{reward.Label}（{issue}）";
            }
        }
        prev.onClick.Add(() => { page--; RefreshPage(); });
        next.onClick.Add(() => { page++; RefreshPage(); });
        RefreshPage();
        Show(panel);
    }

    private void OpenRewards(RewardItem[] items)
    {
        var panel = Create("RewardPanel");
        if (panel == null) return;
        int count = items.Length;
        for (int slot = 1; slot <= 3; slot++)
        {
            var row = panel.GetChild("Reward" + slot)?.asCom;
            if (row == null) continue;
            int index = count == 1 ? slot - 2 : slot - 1;
            row.visible = index >= 0 && index < count;
            if (!row.visible) continue;
            var item = items[index];
            var icon = row.GetChild("Icon")?.asLoader;
            if (icon != null)
            {
                if (item.BindIcon != null) item.BindIcon(icon);
                else if (item.Url != null) icon.url = item.Url;
                else icon.texture = item.Texture;
            }
            SetText(row, "Label", item.Label);
            if (count == 2)
            {
                // Keep the two slots centered, including during the authored entrance.
                panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
                row.x += 55f;
            }
        }
        var confirm = panel.GetChild("Confirm");
        if (confirm == null) { panel.Dispose(); return; }
        confirm.onClick.Add(Close);
        Show(panel);
    }

    private static GComponent Create(string component)
    {
        FairyGuiShopBridge.RegisterShopFont();
        var panel = UIPackage.CreateObject(Package, component)?.asCom;
        if (panel?.GetChild("Title") is GTextField title)
        {
            var format = title.textFormat;
            format.bold = false;
            title.textFormat = format;
        }
        return panel;
    }

    private void Show(GComponent panel)
    {
        var root = GRoot.inst;
        modal = new GComponent { opaque = true, sortingOrder = 10000 };
        modal.SetSize(root.width, root.height);
        modal.AddRelation(root, RelationType.Size);
        var shade = new GGraph();
        shade.DrawRect(root.width, root.height, 0, Color.clear, new Color(0, 0, 0, .68f));
        modal.AddChild(shade);
        shade.AddRelation(modal, RelationType.Size);
        dialog = panel;
        modal.AddChild(panel);
        dialogSafe = default;
        FitDialog();
        root.AddChild(modal);
    }

    private void FitDialog()
    {
        Rect safe = FairyGuiViewport.RootSafe;
        if (safe == dialogSafe) return;
        dialogSafe = safe;
        float desired = 2f * Mathf.Min(safe.width / 1920f, safe.height / 824f);
        FairyGuiViewport.FitCentered(dialog, safe, desired);
    }

    private void Close() => Close(true);

    private void Close(bool presentChestReward)
    {
        var reveal = chestReveal;
        chestReveal = null;
        modal?.Dispose();
        modal = dialog = null;
        confirmation = null;
        owner = null;
        if (presentChestReward) reveal?.Invoke();
    }

    private static void SetText(GComponent component, string name, string value)
    {
        if (component.GetChild(name) is GTextField text) text.text = value;
    }

    private static void SetVisible(GComponent component, string name, bool visible)
    {
        var child = component.GetChild(name);
        if (child != null) child.visible = visible;
    }
}
