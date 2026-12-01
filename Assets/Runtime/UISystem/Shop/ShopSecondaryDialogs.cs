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
        string currency = null, int cost = 0, bool affordable = true, NTexture item = null, bool purchase = false, bool gift = false)
    {
        var ui = Get();
        ui.SyncFlow();
        if (ui.modal != null || ui.confirmation != null) return;
        ui.owner = source;
        ui.confirmation = () => ui.OpenConfirm(title, details, apply, currency, cost, affordable, item, purchase, gift);
        ui.pendingUntil = Time.realtimeSinceStartup + 20f;
        FairyGuiPackageLoader.EnsureReady(Package);
    }

    internal static void CurrencyReward(int gold, int diamond)
    {
        var items = new List<RewardItem>(2);
        if (gold > 0) items.Add(new RewardItem(gold.ToString("N0"), Gold, null));
        if (diamond > 0) items.Add(new RewardItem(diamond.ToString("N0"), Diamond, null));
        if (items.Count > 0) Enqueue(items.ToArray());
    }

    internal static void GiftReward(ShopGiftPackCatalog.Offer offer, List<string> granted, NTexture art)
    {
        var items = new List<RewardItem>();
        if (offer.goldBars > 0) items.Add(new RewardItem(offer.goldBars.ToString("N0"), Gold, null));
        if (offer.diamonds > 0) items.Add(new RewardItem(offer.diamonds.ToString("N0"), Diamond, null));
        foreach (var name in granted) items.Add(new RewardItem(name, null, art));
        for (int i = 0; i < items.Count; i += 3)
            Enqueue(items.GetRange(i, Math.Min(3, items.Count - i)).ToArray());
    }

    internal static void ItemReward(string label, NTexture texture) =>
        Enqueue(new[] { new RewardItem(label, null, texture) });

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
        internal RewardItem(string label, string url, NTexture texture)
        { Label = label; Url = url; Texture = texture; }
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
        int cost, bool affordable, NTexture item, bool purchase, bool gift)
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
        if (!purchase && confirm.asCom?.GetChild("Artwork") is GImage artwork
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
                if (item.Url != null) icon.url = item.Url;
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

    private void Close()
    {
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
