using System.Globalization;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Visual receipts only. The menu presenter commits the actual reward before Play.</summary>
internal sealed class FairyGuiCampRewards
{
    readonly GComponent menu, login, sidebar;
    readonly GComponent layer = new GComponent { name = "CampReceipt", touchable = false, visible = false };
    readonly Flight gold, diamond;
    GComponent source, stamp;
    float started;
    bool returning;
    internal bool Playing => source != null;

    internal FairyGuiCampRewards(GComponent menu)
    {
        this.menu = menu;
        login = menu.GetChild("DailyLoginPage").asCom;
        sidebar = menu.GetChild("SidebarPage").asCom;
        menu.AddChild(layer);
        var bar = menu.GetChild("TopBar").asCom;
        gold = new Flight(bar, false);
        diamond = new Flight(bar, true);
        menu.GetController("MenuPage").onChanged.Add(() =>
        {
            if (Playing && menu.GetController("MenuPage").selectedIndex != 0) Reset();
        });
    }

    internal void SetLoginAmounts(int bars, int gems)
    {
        void Amount(string name, float x, int value)
        {
            var field = login.GetChild(name).asTextField;
            field.SetXY(x, 486);
            field.SetSize(110, 40);
            field.autoSize = AutoSizeType.Shrink;
            var format = field.textFormat;
            format.size = 28;
            format.color = new Color(.14f, .07f, .04f);
            format.align = AlignType.Center;
            field.textFormat = format;
            field.text = "×" + value;
        }
        Amount("Text__TMP___1__2", 870, bars);
        Amount("Text__TMP__1", 1092, gems);
    }

    internal static void SetClaimed(GComponent page, GObject button, bool claimed)
    {
        button.visible = !claimed;
        var receipt = page.GetChild("TodayClaimed");
        if (claimed && receipt == null)
        {
            receipt = CreateStamp(page);
            receipt.SetScale(.82f, .82f);
            receipt.SetXY(button.x + button.width / 2, button.y + button.height / 2);
        }
        if (receipt != null) receipt.visible = claimed;
    }

    static GComponent CreateStamp(GComponent parent)
    {
        var seal = new GComponent { name = "TodayClaimed", touchable = false, rotation = -5 };
        seal.SetSize(226, 86);
        seal.SetPivot(.5f, .5f, true);
        var ink = new Color(.70f, .11f, .065f);
        var border = new GGraph { touchable = false };
        border.DrawRect(226, 86, 6, ink, new Color(1, .94f, .79f, .93f));
        seal.AddChild(border);
        var label = new GTextField { autoSize = AutoSizeType.None, verticalAlign = VertAlignType.Middle, touchable = false };
        label.SetSize(226, 86);
        var format = label.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = 53;
        format.align = AlignType.Center;
        format.color = ink;
        label.textFormat = format;
        label.text = "已领取";
        seal.AddChild(label);
        parent.AddChild(seal);
        return seal;
    }

    internal bool Play(GComponent page, int bars, int gems)
    {
        if (Playing || !page.onStage || (bars <= 0 && gems <= 0) ||
            (bars > 0 && !gold.Ready) || (gems > 0 && !diamond.Ready)) return false;
        source = page;
        started = Time.unscaledTime;
        returning = false;
        stamp = page.GetChild("TodayClaimed")?.asCom;
        Vector2 StartPoint(bool blue)
        {
            var local = page == login ? new Vector2(blue ? 1095 : 855, 452) :
                page == sidebar ? new Vector2(blue ? 1035 : 875, 385) :
                page.GetChild(blue ? "DiamondResourceRow" : "GoldResourceRow").xy + new Vector2(58, 43);
            return menu.GlobalToLocal(page.LocalToGlobal(local));
        }
        layer.visible = true;
        gold.Start(layer, bars, StartPoint(false), 0);
        diamond.Start(layer, gems, StartPoint(true), bars > 0 ? .11f : 0);
        Tick();
        return true;
    }

    internal void AnimateStorage(bool blue, float fill, double capacity, ref float whole, ref float progress)
    {
        float remaining = 0;
        if (Playing && source != login && source != sidebar)
        {
            var flight = blue ? diamond : gold;
            remaining = flight.Amount * Pow(1 - Clamp01((Time.unscaledTime - started - flight.Delay) / .57f), 3);
        }
        whole = Round((whole + remaining) * fill);
        progress = Clamp01((progress + remaining / Max(1, (float)capacity)) * fill);
    }

    internal void Tick()
    {
        if (!Playing) return;
        float t = Time.unscaledTime - started;
        if (stamp != null)
        {
            float size = 1.57f - .75f * FairyGuiCampMotion.Spring((t - .06f) / .24f);
            stamp.SetScale(size, size);
            stamp.alpha = Clamp01((t - .06f) / .1f);
        }
        var user = UserGlobalInfo.Instance;
        if (user == null) { Reset(); return; }
        gold.Draw(layer, t, user.GoldBarCount);
        diamond.Draw(layer, t, user.DiamondCount);
        if (!returning && t >= (source == login || source == sidebar ? .5f : 1.08f))
        {
            returning = true;
            if (source.onStage) FairyGuiMotion.NavigateMenu(menu, 0);
        }
        if (t >= 1.35f) Reset();
    }

    internal void Reset()
    {
        if (!Playing) return;
        source = null;
        if (!FairyGuiMotion.IsAlive(menu)) return;
        if (stamp != null)
        {
            stamp.SetScale(.82f, .82f);
            stamp.alpha = 1;
            stamp = null;
        }
        layer.visible = false;
        var user = UserGlobalInfo.Instance;
        gold.Finish(user?.GoldBarCount);
        diamond.Finish(user?.DiamondCount);
    }

    sealed class Flight
    {
        readonly GLoader target;
        readonly GTextField count;
        readonly bool blue;
        readonly GComponent[] icons = new GComponent[8];
        Vector2 start;
        int particles;
        GImage glow;
        internal int Amount { get; private set; }
        internal float Delay { get; private set; }
        internal bool Ready => target?.texture != null && count != null;

        internal Flight(GComponent bar, bool blue)
        {
            this.blue = blue;
            target = bar.GetChild(blue ? "DiamondIcon" : "GoldIcon").asLoader;
            target?.SetPivot(.5f, .5f, false);
            count = bar.GetChild(blue ? "DiamondCount" : "GoldBarCount").asTextField;
        }

        GImage Glow(GComponent parent, float size)
        {
            var light = new GImage { texture = ChestEffects.Glow, touchable = false,
                color = blue ? new Color(.4f,.9f,1) : new Color(1,.68f,.1f) };
            light.SetSize(size, size);
            light.SetPivot(.5f, .5f, true);
            parent.AddChild(light);
            return light;
        }

        internal void Start(GComponent layer, int amount, Vector2 from, float delay)
        {
            Amount = Max(0, amount);
            start = from;
            Delay = delay;
            particles = Min(Amount, icons.Length);
            if (particles == 0) return;
            if (glow == null) glow = Glow(layer, 155);
            for (int i = 0; i < particles; i++)
            {
                if (icons[i] != null) continue;
                var node = icons[i] = new GComponent { touchable = false };
                layer.AddChild(node);
                Glow(node, 94);
                var sprite = new GLoader { touchable = false, fill = FillType.Scale,
                    align = AlignType.Center, verticalAlign = VertAlignType.Middle, texture = target.texture };
                sprite.SetSize(52, 56);
                sprite.SetXY(-26, -28);
                node.AddChild(sprite);
                StageSelectClickEffect.Spark(node, 19, Color.white).SetXY(-19, 12);
            }
        }

        internal void Draw(GComponent layer, float elapsed, int balance)
        {
            if (particles == 0) return;
            float t = elapsed - Delay;
            Vector2 end = layer.GlobalToLocal(target.LocalToGlobal(target.size * .5f));
            float pulse = Sin(PI * Clamp01((t - .59f) / .49f));
            glow.xy = end;
            glow.alpha = Max(0, pulse);
            target.SetScale(1 + .24f * pulse, 1 + .24f * pulse);
            for (int i = 0; i < particles; i++)
            {
                float p = Clamp01((t - i * .048f) / .66f);
                var node = icons[i];
                node.visible = p > 0 && p < 1;
                if (!node.visible) continue;
                float arc = 4 * p * (1 - p);
                float size = (.62f + .45f * arc) * Clamp01(p * 8);
                node.SetScale(size, size);
                node.xy = Vector2.Lerp(start, end, p * p) +
                    new Vector2(90 * Sin(i * 2.4f), -140 - 12 * i) * arc;
                node.rotation = 38 * Sin(i * 3.8f + p * 6) * arc;
            }
            int pending = RoundToInt(Amount * Pow(1 - Clamp01((t - .63f) / .42f), 2));
            count.text = Max(0, balance - pending).ToString("N0", CultureInfo.InvariantCulture);
        }

        internal void Finish(int? balance)
        {
            if (particles == 0) return;
            target.SetScale(1, 1);
            if (balance.HasValue) count.text = balance.Value.ToString("N0", CultureInfo.InvariantCulture);
            glow.alpha = 0;
            for (int i = 0; i < particles; i++) icons[i].visible = false;
            particles = 0;
        }
    }
}
