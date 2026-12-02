using System;
using FairyGUI;
using UnityEngine;

/// <summary>Two editable text panels and a portrait, aligned to the three illustrated book spreads.</summary>
public sealed class FairyGuiReferenceCard : GComponent
{
    private readonly GLoader frame, portrait;
    private readonly GTextField title, upperHeading, lowerHeading, upper, lower;
    private BookCardKind kind;

    public FairyGuiReferenceCard()
    {
        SetSize(848, 688);
        opaque = true;
        frame = Art(0, 0, 848, 688);
        frame.fill = FillType.ScaleFree;
        portrait = Art(76, 151, 359, 405);
        title = Label(120, 581, 312, 45, 25, true);
        upperHeading = Label(524, 129, 221, 40, 23, true);
        lowerHeading = Label(524, 376, 221, 39, 23, true);
        upper = Label(508, 178, 249, 183, 21, false);
        lower = Label(511, 436, 248, 173, 19, false);
    }

    public void Bind(BookEntry entry, Func<Sprite, NTexture> texture, Sprite role)
    {
        if (kind != entry.cardKind)
        {
            kind = entry.cardKind;
            bool buff = kind == BookCardKind.Buff;
            portrait.SetXY(buff ? -9 : 76, buff ? 69 : 151);
            portrait.SetSize(buff ? 529 : 359, buff ? 569 : 405);
            frame.texture = texture(Resources.Load<Sprite>("FairyGUI/BookCards/" + kind));
        }
        portrait.texture = texture(role ? role : entry.statusPreview);
        title.text = entry.displayName;
        upperHeading.text = entry.UpperHeading;
        lowerHeading.text = entry.LowerHeading;
        upper.text = entry.detailText;
        lower.text = entry.explainText;
    }

    private GLoader Art(float x, float y, float w, float h)
    {
        var loader = new GLoader { touchable = false, fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        loader.SetXY(x, y);
        loader.SetSize(w, h);
        AddChild(loader);
        return loader;
    }

    internal static GTextField Text(int size, Color color, AlignType align)
    {
        var field = new GTextField { touchable = false, autoSize = AutoSizeType.Shrink, align = align, verticalAlign = VertAlignType.Middle };
        var format = field.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = size;
        format.color = color;
        field.textFormat = format;
        return field;
    }

    private GTextField Label(float x, float y, float w, float h, int size, bool heading)
    {
        var field = Text(size, heading ? new Color32(255, 240, 205, 255) : new Color32(48, 32, 24, 255), heading ? AlignType.Center : AlignType.Left);
        field.SetXY(x, y);
        field.SetSize(w, h);
        AddChild(field);
        return field;
    }
}