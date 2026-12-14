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
    private Action confirmation;
    private ShopChestOpeningAnimation chestOpening;
    private FairyGuiRewardReveal reveal;
    private FairyGuiShopMotion.Dialog shopDialog;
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
        string videoAction = null, Action<GComponent> giftPreview = null)
    {
        QueueConfirmation(source, ui => ui.OpenConfirm(title, details, apply, currency, cost, affordable, item, purchase, gift, videoAction, giftPreview));
    }

    internal static void Reveal(object source, string title, Action<GComponent, FairyGuiRewardReveal> draw,
        Action apply = null, string videoAction = null, bool available = true)
    {
        QueueConfirmation(source, ui =>
        {
            var motion = ui.reveal = new FairyGuiRewardReveal();
            ui.OpenConfirm(title, "", apply, null, 0, available, null, false, true,
                videoAction, panel => draw(panel, motion));
        });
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
            else items.Add(new RewardItem(reward.IconLabel, null, null, icon => bindIcon(icon, reward)));
        }
        for (int i = 0; i < items.Count; i += 3)
            Enqueue(items.GetRange(i, Math.Min(3, items.Count - i)).ToArray());
    }

    internal static void ConfirmChestOpen(object source, bool crystal, int keys, Action openWithKey)
    {
        QueueConfirmation(source, ui =>
        {
            var panel = Create("PurchaseConfirmPanel");
            if (panel == null) { ui.Close(); return; }
            panel.name = crystal ? "CrystalChestOpenPanel" : "WoodChestOpenPanel";
            panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
            foreach (string name in new[] { "ItemFrame", "Quantity", "PriceBackground", "CurrencyIcon", "Price" })
                SetVisible(panel, name, false);

            bool hasKey = keys > 0;
            string chest = crystal ? "水晶宝箱" : "木箱";
            string key = crystal ? "水晶钥匙" : "黄铜钥匙";
            SetText(panel, "Title", hasKey ? $"确认开启{chest}" : "钥匙不足");
            var icon = panel.GetChild("ItemIcon").asLoader;
            icon.url = crystal ? "ui://cgshop01chmkey" : "ui://cgshop01chkey";
            icon.SetXY(205, 92);
            icon.SetSize(70, 62);
            // The key components crop a shared chest sheet. Keep the teeth inside the viewport.
            if (icon.component?.GetChild(crystal ? "MagicKey" : "Key") is GImage artwork)
                artwork.SetXY(crystal ? -425 : -432, crystal ? -99 : 0);

            var prompt = panel.GetChild("ItemName").asTextField;
            prompt.SetXY(78, 154);
            prompt.SetSize(324, 35);
            prompt.singleLine = true;
            prompt.autoSize = AutoSizeType.Shrink;
            prompt.text = hasKey ? $"是否消耗 1 把{key}？" : $"开启{chest}需要 1 把{key}。";
            DialogLabel(panel, "ChestKeyCount", $"当前拥有 {keys} 把", 75, 190, 330, 28, 17,
                new Color32(106, 64, 35, 255), AlignType.Center);

            var cancel = panel.GetChild("Cancel");
            var confirm = panel.GetChild("Confirm");
            cancel.visible = hasKey;
            if (!hasKey) confirm.x = (panel.width - confirm.width) * .5f;
            cancel.onClick.Add(ui.Close);
            SetConfirmArtwork(confirm, false, null);
            bool submitted = false;
            confirm.onClick.Add(() =>
            {
                if (submitted || ui.dialog != panel) return;
                submitted = true;
                ui.Close();
                if (hasKey) openWithKey();
            });
            ui.Show(panel, shopEntry: true);
        });
    }

    internal static void RecruitOdds(object source)
    {
        QueueConfirmation(source, ui =>
        {
            var panel = new GComponent { name = "RecruitOddsPanel", opaque = true };
            panel.SetSize(556, 364);
            var cream = new Color32(255, 232, 186, 255);
            var gold = new Color32(255, 208, 92, 255);

            // Turn the existing recruitment card sideways so its brass corners frame the rules.
            var frame = new GImage { texture = UIPackage.GetItemAssetByURL("ui://cgshop01rccard") as NTexture,
                touchable = false, rotation = 90 };
            frame.SetSize(424, 608);
            frame.SetXY(574, -17);
            panel.AddChild(frame);
            var title = new GImage { texture = UIPackage.GetItemAssetByURL("ui://cgshop01cmnav") as NTexture,
                touchable = false };
            title.SetSize(252, 94);
            title.SetXY(154, -18);
            panel.AddChild(title);
            DialogLabel(panel, "Title", "招募概率", 148, 4, 260, 52, 28, cream, AlignType.Center);
            DialogLabel(panel, "Slots", $"每次最多上架 {DailyRecruitment.Slots} 个不同兵种",
                35, 62, 486, 36, 20, cream, AlignType.Center);

            string[] groups = { "今日未出现的兵种", "今日已出现、当前未上架的兵种", "当前已上架的兵种" };
            for (int i = 0; i < groups.Length; i++)
            {
                int y = 103 + i * 41;
                AddOddsStrip(panel, y, 34, new Color32(140, 91, 42, 255));
                var medal = new GGraph { touchable = false };
                medal.DrawEllipse(28, 28, new Color32(176, 113, 38, 255));
                medal.SetXY(65, y + 3);
                panel.AddChild(medal);
                var center = new GGraph { touchable = false };
                center.DrawEllipse(24, 24, new Color32(78, 40, 12, 255));
                center.SetXY(67, y + 5);
                panel.AddChild(center);
                DialogLabel(panel, "Order" + i, (i + 1).ToString(), 62, y, 34, 34, 18, gold, AlignType.Center);
                DialogLabel(panel, "Group" + i, groups[i], 114, y, 388, 34, 18, cream, AlignType.Left);
            }

            DialogLabel(panel, "Priority", "按顺序补足空位，同组内等概率抽取",
                38, 222, 480, 34, 16, cream, AlignType.Center);
            AddOddsStrip(panel, 259, 42, gold);
            DialogLabel(panel, "Formula", "单个兵种上架概率 = 本组上架数 ÷ 本组候选数",
                50, 259, 456, 42, 20, gold, AlignType.Center);
            var example = DialogLabel(panel, "Example", "", 39, 305, 478, 34, 16, cream, AlignType.Center);
            example.UBBEnabled = true;
            example.text = "示例：从同组 20 个兵种中抽取 4 个，每个上架概率为 [color=#ffd05c]20%[/color]";

            var close = Create("CloseButton");
            close.name = "Close";
            close.SetScale(.55f, .55f);
            close.SetXY(441, -9);
            close.onClick.Add(ui.Close);
            panel.AddChild(close);
            ui.Show(panel);
        });
    }

    private static void AddOddsStrip(GComponent panel, int y, int height, Color border)
    {
        const int width = 462;
        var corners = new[] { new Vector2(6, 0), new Vector2(width - 6, 0), new Vector2(width, 6),
            new Vector2(width, height - 6), new Vector2(width - 6, height), new Vector2(6, height),
            new Vector2(0, height - 6), new Vector2(0, 6) };
        var strip = new GGraph { touchable = false };
        strip.DrawPolygon(width, height, corners, new Color32(18, 12, 7, 165), 1, border);
        strip.SetXY(47, y);
        panel.AddChild(strip);
    }

    internal static void ChestOdds(object source, ShopChestRewards odds)
    {
        QueueConfirmation(source, ui =>
        {
            var panel = Create("ChestOddsPanel");
            var chest = panel?.GetController("Chest");
            var grid = panel?.GetChild("Grid")?.asCom;
            var close = panel?.GetChild("Close");
            if (chest == null || grid == null || close == null || panel.GetController("View") == null)
            {
                panel?.Dispose();
                ui.Close();
                Debug.LogError("[Shop] Shop 包缺少宝箱预览组件，请重新发布。");
                return;
            }

            chest.selectedIndex = odds.IsCrystal ? 1 : 0;
            foreach (ShopChestRewards.Kind kind in Enum.GetValues(typeof(ShopChestRewards.Kind)))
            {
                SetText(grid, kind + "Label", odds.CategoryLabel(kind));
                SetText(grid, kind + "Chance", $"{odds.Weight(kind)}%");
            }
            close.onClick.Add(ui.Close);
            ui.Show(panel, shopEntry: true);
        });
    }

    private static GTextField DialogLabel(GComponent parent, string name, string text, float x, float y, float w, float h,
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

    internal static void PlayChestOpening(FairyGuiShopBridge source, bool crystal, ShopChestRewards.Prize? prize)
    {
        var ui = Get();
        ui.SyncFlow();
        // A real draw already committed through the existing service; do not lose its
        // result if another modal happened to take focus between confirmation and reveal.
        if (ui.modal != null || ui.confirmation != null)
        {
            if (prize.HasValue) source.ShowChestPrize(prize.Value);
            return;
        }
        ui.owner = source;
        ui.chestOpening = new ShopChestOpeningAnimation(source, crystal, prize, ui.transform, ui.Close);
        ui.Show(ui.chestOpening.Panel);
        ui.chestOpening.Play();
    }


    internal static void ItemReward(string label, NTexture texture, Action<GLoader> bindIcon = null) =>
        Enqueue(new[] { new RewardItem(label, null, texture, bindIcon) });

    internal static void GrantCurrency(UserGlobalInfo info, long gold, long diamond, bool showRewardPopup = true)
    {
        if (info == null || info != UserGlobalInfo.Instance) return;
        var credited = info.CreditCurrency(gold, diamond);
        if (showRewardPopup) CurrencyReward(credited.gold, credited.diamond);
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
        Close();
        rewards.Clear();
        if (instance == this) instance = null;
    }

    private void SceneChanged(Scene from, Scene to) { Close(); rewards.Clear(); }

    private void SyncFlow()
    {
        var current = SceneFSM.Instance;
        if (current != flow || (current != null && current.CurrentStateEnum != flowState))
        {
            Close();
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
            chestOpening?.RefreshResult();
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (chestOpening != null) chestOpening.Advance();
                else if (reveal != null) reveal.Dismiss(Close);
                else Close();
            }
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
        int cost, bool affordable, NTexture item, bool purchase, bool gift, string videoAction, Action<GComponent> giftPreview)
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
        SetConfirmArtwork(confirm, purchase, videoAction);
        if (purchase || (currency != null && cost > 0))
            UIClickFeedback.SetCue(confirm, ClickCue.Buy);
        confirm.touchable = affordable;
        if (!affordable) confirm.alpha = .5f;
        void Complete() { Close(); if (affordable) apply?.Invoke(); }
        if (reveal is FairyGuiRewardReveal motion)
        {
            cancel.onClick.Add(() => motion.Dismiss(Close));
            confirm.onClick.Add(() => { if (affordable) motion.Confirm(Complete); });
        }
        else
        {
            cancel.onClick.Add(Close);
            confirm.onClick.Add(Complete);
        }
        // Custom previews can position the video caption together with its button before fitting.
        if (gift) giftPreview?.Invoke(panel);
        Show(panel, shopEntry: owner is FairyGuiShopBridge && !gift);
    }

    private static void SetConfirmArtwork(GObject confirm, bool purchase, string videoAction)
    {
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
        if (offer.HasHeroChoices && info && offer.HasValidItems())
        {
            Show(HeroChoicePanel(offer, info, bindIcon, select), true);
            return;
        }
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

    private GComponent HeroChoicePanel(ShopGiftPackCatalog.Offer offer, UserGlobalInfo info,
        Action<GLoader, ShopGiftPackCatalog.Reward> bindIcon, Action<ShopGiftPackCatalog.Reward> select)
    {
        var panel = new GComponent { name = "HeroChoices", size = new Vector2(864, 498) };
        var sign = UIPackage.CreateObject(Package, "TitleSign").asCom;
        sign.SetScale(.61f, .61f);
        sign.SetXY(241, -17);
        var heading = sign.GetChild("ShopTitle").asTextField;
        heading.autoSize = AutoSizeType.Shrink;
        heading.text = "英雄三选一";
        panel.AddChild(sign);
        var cancel = UIPackage.CreateObject(Package, "CloseButton");
        cancel.name = "Cancel";
        cancel.SetScale(.53f, .53f);
        cancel.SetXY(786, 8);
        cancel.onClick.Add(Close);
        panel.AddChild(cancel);

        var cream = new Color32(255, 236, 196, 255);
        var gold = new Color32(247, 186, 91, 255);
        int index = 0;
        bool picking = false;
        foreach (var reward in offer.Rewards())
        {
            var hero = reward.Hero;
            var card = new GComponent { name = "Choice" + index, opaque = true };
            card.SetXY(4 + index++ * 288, 104);
            card.SetSize(280, 384);
            panel.AddChild(card);
            var frame = new GImage { texture = UIPackage.GetItemAssetByURL("ui://cgshop01rccard") as NTexture, touchable = false };
            frame.SetXY(-38, -19);
            frame.SetSize(356, 431);
            card.AddChild(frame);
            var tint = hero.HeroRule ? new Color32(174, 113, 255, 255) : new Color32(80, 208, 255, 255);
            FairyGuiPanelEffects.Glow(card, new Vector2(140, 99), 253, tint).alpha = .32f;
            var icon = new GLoader { name = "HeroIcon", align = AlignType.Center, verticalAlign = VertAlignType.Middle,
                fill = FillType.Scale, touchable = false };
            icon.SetXY(66, 24);
            icon.SetSize(148, 148);
            card.AddChild(icon);
            bindIcon(icon, reward);
            DialogLabel(card, "HeroName", hero.DisplayName, 18, 172, 244, 39, 26, cream, AlignType.Center, true)
                .autoSize = AutoSizeType.Shrink;
            DialogLabel(card, "Role", hero.HeroRule ? "整局增益" : "出战英雄", 26, 214, 228, 27, 17, gold, AlignType.Center);
            string effect = hero.HeroRule ? BattleRulePresentation.HeroChoiceSummary(hero.HeroRule) : hero.HeroDescription;
            var summary = DialogLabel(card, "Effect", effect, 26, 244, 228, 60, 18, cream, AlignType.Center);
            summary.singleLine = false;
            summary.autoSize = AutoSizeType.Shrink;
            var button = UIPackage.CreateObjectFromURL("ui://cgshop01bundleaction").asButton;
            button.SetPivot(0, 0);
            button.SetScale(.8f, .8f);
            button.SetXY(35, 313);
            button.touchable = false;
            card.AddChild(button);
            string issue = info.GiftOptionIssue(offer, reward);
            button.title = issue ?? "选择英雄";
            card.enabled = issue == null;
            card.onClick.Add(() =>
            {
                if (picking || !info || info.GiftOptionIssue(offer, reward) != null) return;
                picking = true;
                Close();
                select(reward);
            });
        }
        return panel;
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
            if (row.GetChild("Label") is GTextField label)
            {
                label.singleLine = true;
                label.autoSize = AutoSizeType.Shrink;
            }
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

    private void Show(GComponent panel, bool shopEntry = false)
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
        if (reveal != null) modal.AddChild(reveal.Mount(panel, shade));
        else if (shopEntry)
        {
            shopDialog = new FairyGuiShopMotion.Dialog(panel, shade);
            modal.AddChild(shopDialog.Frame);
        }
        else modal.AddChild(panel);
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
        FairyGuiViewport.FitCentered(reveal?.Frame ?? shopDialog?.Frame ?? dialog, safe, chestOpening != null ? float.PositiveInfinity : desired);
    }

    private void Close()
    {
        shopDialog?.Cancel();
        shopDialog = null;
        reveal?.Dispose();
        reveal = null;
        chestOpening?.Dispose();
        chestOpening = null;
        modal?.Dispose();
        modal = dialog = null;
        confirmation = null;
        owner = null;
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
