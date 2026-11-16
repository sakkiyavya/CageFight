using FairyGUI;
using UnityEngine;

/// <summary>Hand-painted home header with independent currency, reward targets and avatar slot.</summary>
internal static class FairyGuiMenuTopBar
{
    public const float Width = 900;
    public const float Height = 156;
    const string BaseResource = "FairyGUI/TopBar/HandPaintedBase";

    sealed class Header : GComponent
    {
        public NTexture ownedTexture;
        public override void Dispose()
        {
            base.Dispose();
            ownedTexture?.Dispose();
            ownedTexture = null;
        }
    }

    public static GComponent Install(GComponent root)
    {
        // Replace older published headers as well as the legacy combined resource plate.
        foreach (string name in new[] { "TopBar", "Coin_5", "GoldBarCount", "DiamondCount",
            "Get_Coin_8", "Get_Diamond_10", "Advertisement_9", "Advertisement_11" })
        {
            var old = root.GetChild(name);
            if (old != null) root.RemoveChild(old, true);
        }

        var texture = Resources.Load<Texture2D>(BaseResource);
        if (texture == null)
            throw new System.InvalidOperationException("Missing hand-painted header: " + BaseResource);
        var bar = new Header { name = "TopBar", touchable = true };
        bar.SetXY(40, 8);
        bar.SetSize(Width, Height);
        bar.ownedTexture = new NTexture(texture) { destroyMethod = DestroyMethod.None };
        Image(bar, "HandPaintedBase", bar.ownedTexture, 0, 0, Width, Height);

        InkPanel(bar, "AvatarFrame", 24, 18, 118, 120, "#ce9567", 1);
        InkPanel(bar, "AvatarSlot", 29, 23, 108, 110, "#594434", 2);
        var avatar = new GLoader { name = "Avatar", touchable = false,
            fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        avatar.SetXY(33, 27);
        avatar.SetSize(100, 102);
        bar.AddChild(avatar);
        var head = new GGraph { name = "AvatarPlaceholderHead", touchable = false };
        head.SetXY(68, 43);
        head.DrawEllipse(32, 32, Colour("#ad8c63"));
        bar.AddChild(head);
        var shoulders = new GGraph { name = "AvatarPlaceholderShoulders", touchable = false };
        shoulders.SetXY(49, 81);
        shoulders.DrawEllipse(68, 49, Colour("#ad8c63"));
        bar.AddChild(shoulders);
        Currency(bar, 178, false);
        Currency(bar, 524, true);
        root.AddChildAt(bar, 2);
        return bar;
    }

    static void Currency(GComponent bar, float x, bool diamond)
    {
        string kind = diamond ? "Diamond" : "Gold";
        InkPanel(bar, kind + "Counter", x + 34, 72, 288, 54, "#3f2c22", diamond ? 4 : 3);
        var texture = UIPackage.GetItemAssetByURL(diamond ? "ui://cgshop01tb9fvop" : "ui://cgshop01tb9fvoo") as NTexture;
        if (texture == null)
            throw new System.InvalidOperationException("Missing existing Shop currency icon: " + kind);
        Image(bar, kind + "Icon", texture, x, 55, diamond ? 66 : 56, 80, true);
        Label(bar, diamond ? "DiamondCount" : "GoldBarCount", x + 73, 75, 166, 46, "0", 32, "#fff1d1");

        var button = new GComponent { name = diamond ? "Get_Diamond_10" : "Get_Coin_8", opaque = true };
        button.SetXY(x + 246, 77);
        button.SetSize(64, 44);
        InkPanel(button, "VideoButton", 0, 0, 64, 44, "#c79c72", diamond ? 6 : 5);
        var play = new GGraph { name = "VideoPlay", touchable = false };
        play.SetXY(25, 12);
        play.DrawPolygon(18, 21, new[] { new Vector2(0, 0), new Vector2(18, 10), new Vector2(0, 21) }, Colour("#30251c"));
        button.AddChild(play);
        bar.AddChild(button);
    }

    static void Image(GComponent parent, string name, NTexture texture, float x, float y,
        float w, float h, bool proportional = false)
    {
        var image = new GLoader { name = name, texture = texture, touchable = false,
            fill = proportional ? FillType.Scale : FillType.ScaleFree,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        image.SetXY(x, y);
        image.SetSize(w, h);
        parent.AddChild(image);
    }

    // Deliberate uneven contour: a single ink stroke and flat fill, without a bevel or shadow.
    static void InkPanel(GComponent parent, string name, float x, float y, float w, float h, string colour, int seed)
    {
        var graph = new GGraph { name = name, touchable = false };
        graph.SetXY(x, y);
        float s = seed % 3;
        graph.DrawPolygon(w, h, new[] {
            new Vector2(9, 2), new Vector2(w * .29f, 1 + s), new Vector2(w * .64f, 2),
            new Vector2(w - 10, 1), new Vector2(w - 2, 9), new Vector2(w - 1, h * .56f),
            new Vector2(w - 3, h - 9), new Vector2(w - 10, h - 2), new Vector2(w * .61f, h - 1 - s),
            new Vector2(w * .26f, h - 2), new Vector2(9, h - 1), new Vector2(2, h - 9),
            new Vector2(1 + s, h * .47f), new Vector2(2, 10)
        }, Colour(colour), 2, Colour("#21170f"));
        parent.AddChild(graph);
    }

    static Color Colour(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color colour);
        return colour;
    }

    static void Label(GComponent parent, string name, float x, float y, float w, float h,
        string text, int size, string colour)
    {
        var label = new GTextField { name = name, touchable = false, autoSize = AutoSizeType.Shrink };
        label.SetXY(x, y);
        label.SetSize(w, h);
        var format = label.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = size;
        format.color = Colour(colour);
        format.align = AlignType.Center;
        label.textFormat = format;
        label.verticalAlign = VertAlignType.Middle;
        label.text = text;
        parent.AddChild(label);
    }
}
