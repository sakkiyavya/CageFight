using System.Globalization;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Only animates the active MenuPanels workshop. UpgradeLevelRules owns every transaction.</summary>
internal sealed class FairyGuiWorkshopMotion : FairyGuiPanelEffects
{
    static readonly Color Gold = new Color(1f, .76f, .19f);
    static readonly Color Red = new Color(1f, .27f, .16f);
    static readonly string[] Buildings = { "Barracks", "DarkBarracks", "Sentry", "Weapon" };
    GComponent page;
    GTextField balance;
    bool magic;
    internal bool Counting { get; private set; }

    internal static GGraph Scrim(GComponent panel) =>
        panel.GetChild("WorkshopFrame")?.asCom?.GetChild("Shade") as GGraph;

    static Vector2 Center(GObject node) => node.xy + node.size * .5f;

    internal void Enter(GComponent panel, bool sharedFrame)
    {
        if (Scrim(panel) == null) return;
        page = panel;
        var frame = page.GetChild("WorkshopFrame").asCom;
        magic = page.GetChild("AttackStatue") != null;
        balance = page.parent.GetChild("TopBar")?.asCom?.GetChild(magic ? "DiamondCount" : "GoldBarCount")?.asTextField;
        if (sharedFrame)
        {
            // The MenuPage controller already swapped the panels. Leave the frame and tab hit areas in place.
            for (int i = 0; i < page.numChildren; i++)
            {
                var node = page.GetChildAt(i);
                if (node == frame) continue;
                float x = node.x, alpha = node.alpha;
                Animate(.31f, p =>
                {
                    node.x = x + (magic ? 67 : -67) * Pow(1 - p, 3);
                    node.alpha = alpha * Clamp01(p * 2);
                });
            }
            Pulse(frame.GetChild(magic ? "MagicTabArt" : "BuildingTabArt"), .12f, 0);
        }
        else if (!magic)
        {
            for (int i = 0; i < Buildings.Length; i++)
            {
                string key = Buildings[i];
                var medal = page.GetChild(key + "Medallion");
                if (medal != null)
                    Pop(.05f + i * .075f, Center(medal), 9, medal, page.GetChild(key + "Icon"), page.GetChild(key + "Level"));
            }
        }
        Shine(Center(frame.GetChild("HeadingPlate")), 355, .23f);
    }

    internal bool HasItem(string key) => page != null && page.onStage &&
        page.GetChild(key + "UpgradeButton") != null;

    void Pulse(GObject node, float amount, float delay)
    {
        if (node == null) return;
        var scale = node.scale;
        node.SetPivot(.5f, .5f);
        Animate(.43f, p =>
        {
            float wave = p == 1 ? 0 : Sin(p * PI * 1.7f) * (1 - p);
            node.scale = scale * (1 + amount * wave);
        }, delay: delay);
    }

    void Shine(Vector2 center, float width, float delay)
    {
        var shine = StageSelectClickEffect.Spark(page, 55, new Color(1, .96f, .71f));
        Animate(.43f, p =>
        {
            shine.xy = center + new Vector2(width * (p - .5f), 15 - p * 30);
            shine.rotation = 112 * p;
            shine.alpha = Max(0, Sin(PI * p));
        }, shine.Dispose, delay);
    }

    internal void Upgraded(string key)
    {
        if (!HasItem(key)) return;
        GTween.Kill(this, true);
        CountPayment();
        var total = page.GetChildByPath("WorkshopFrame.TotalLevel");
        var info = UserGlobalInfo.Instance;
        if (total != null && info && total.text != $"总等级 {info.TotalLevel}") Pulse(total, .26f, .22f);
        var level = page.GetChild(key + "Level");
        var art = page.GetChild(key + (magic ? "Statue" : "Icon"));
        if (level == null || art == null) return;
        Vector2 center = Center(art);
        Pulse(level, .48f, .19f);
        Pulse(art, magic ? .26f : .34f, .13f);
        if (magic)
        {
            Color tint = key == "Attack" ? new Color(1, .36f, .13f) : new Color(.38f, .86f, 1);
            Enchant(center, tint);
            Burst(page, center, 138, .28f, count: 14, color: tint);
            Shine(Center(level), level.width, .31f);
        }
        else
        {
            Pulse(page.GetChild(key + "Medallion"), .17f, .14f);
            DrawRing(center);
            Burst(page, center, 124, .23f, count: 15);
            Shine(center, 139, .34f);
        }
    }

    void CountPayment()
    {
        var info = UserGlobalInfo.Instance;
        if (balance == null || !info || !int.TryParse(balance.text, NumberStyles.Integer | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture, out int before)) return;
        int after = magic ? info.DiamondCount : info.GoldBarCount;
        if (before <= after) return;
        Counting = true;
        Animate(.38f, p =>
        {
            int value = after + (int)((before - (double)after) * (1 - p) * (1 - p));
            balance.text = value.ToString("N0", CultureInfo.InvariantCulture);
        }, () => Counting = false);
    }

    void DrawRing(Vector2 at)
    {
        var ring = new GImage { name = "WorkshopUpgradeRing", texture = NTexture.Empty, color = Gold, touchable = false };
        ring.SetSize(172, 172);
        ring.SetPivot(.5f, .5f, true);
        ring.xy = at;
        var stroke = new LineMesh { lineWidth = 6, pointDensity = .18f };
        var points = new GPathPoint[25];
        for (int i = 0; i < points.Length; i++)
        {
            float a = i * (PI / 12) - PI * .65f;
            float r = 75 + Sin(a * 5) * 1.4f + Sin(a * 9);
            points[i] = new GPathPoint(new Vector3(86 + r * Cos(a), 86 + r * Sin(a)));
        }
        stroke.path.Create(points);
        ring.displayObject.graphics.meshFactory = stroke;
        page.AddChild(ring);
        // One stroke per successful payment. Completion and page resets both dispose the mesh.
        Animate(.56f, p =>
        {
            stroke.fillEnd = Clamp01(p * 2.24f);
            ring.displayObject.graphics.SetMeshDirty();
            float fade = Clamp01((p - .49f) / .51f);
            ring.alpha = 1 - fade;
            ring.SetScale(1 + .17f * fade, 1 + .17f * fade);
        }, ring.Dispose);
    }

    void Enchant(Vector2 at, Color tint)
    {
        for (int i = 0; i < 4; i++)
        {
            float phase = i * 1.4f;
            var light = Glow(page, at, 98, tint);
            var spark = StageSelectClickEffect.Spark(page, 35, Gold);
            Animate(.63f, p =>
            {
                spark.xy = light.xy = at + new Vector2(Cos(p * 11 + phase) * 107, 103 - p * 216);
                spark.rotation = p * 135;
                spark.alpha = light.alpha = Max(0, Sin(p * PI));
            }, () => { light.Dispose(); spark.Dispose(); }, i * .054f);
        }
    }

    internal void Insufficient(string key)
    {
        if (!HasItem(key)) return;
        GTween.Kill(this, true);
        var button = page.GetChild(key + "UpgradeButton");
        var center = Center(button);
        float origin = button.x;
        var flash = Glow(page, center, 244, Red);
        flash.scaleY = .46f;
        if (balance != null)
        {
            var icon = balance.parent.GetChild(magic ? "DiamondIcon" : "GoldIcon");
            if (icon != null)
            {
                var warning = Glow(page, icon.TransformPoint(icon.size * .5f, page), 145, Red);
                Animate(.63f, p => warning.alpha = .78f * Sin(PI * p), warning.Dispose);
            }
        }
        Color original = balance?.color ?? Color.white;
        Animate(.63f, p =>
        {
            button.x = origin + 20 * Sin(38 * p) * Exp(-5 * p) * (1 - p);
            flash.alpha = .72f * Sin(PI * p);
            if (balance != null) balance.color = Color.Lerp(original, new Color(1, .43f, .32f), Clamp01(2 * Sin(PI * p)));
        }, () => { flash.Dispose(); if (balance != null) balance.color = original; });

        var tip = new GComponent { name = "WorkshopShortage", touchable = false };
        var plate = new GGraph { touchable = false };
        plate.DrawPolygon(214, 54, new[] { new Vector2(0, 4), new Vector2(208, 0), new Vector2(214, 50),
            new Vector2(5, 54) }, new Color32(36, 20, 16, 249));
        tip.AddChild(plate);
        var line = new GGraph { touchable = false };
        line.DrawRect(153, 3, 0, Color.clear, Red);
        line.SetXY(30, 47);
        tip.AddChild(line);
        var label = new GTextField { touchable = false, autoSize = AutoSizeType.Shrink,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        label.SetSize(214, 49);
        var format = label.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = 27;
        format.color = new Color32(255, 236, 195, 255);
        label.textFormat = format;
        label.text = magic ? "钻石不足" : "金条不足";
        tip.AddChild(label);
        tip.SetSize(214, 54);
        tip.SetPivot(.5f, .5f, true);
        page.AddChild(tip);
        Animate(1.28f, p =>
        {
            tip.xy = center - new Vector2(0, 41 + 26 * Clamp01(p * 3));
            float s = FairyGuiCampMotion.Spring(p * 5);
            tip.SetScale(s, s);
            tip.alpha = Clamp01((1 - p) * 4);
        }, tip.Dispose);
    }

    internal void Reset()
    {
        if (page == null) return;
        GTween.Kill(this, FairyGuiMotion.IsAlive(page));
        Counting = false;
        page = null;
        balance = null;
    }
}
