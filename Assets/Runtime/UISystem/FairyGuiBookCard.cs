using System;
using FairyGUI;
using UnityEngine;

/// <summary>One data contract shared by the live menu and the book authoring preview.</summary>
public static class FairyGuiBookCard
{
    static readonly string[] Fields={"Text__TMP_22","Text__TMP_8","Text__TMP_10","Text__TMP_12","Text__TMP_14","Text__TMP_16","Text__TMP_18","Text__TMP_6"};
    static readonly string[] AttributeIcons = { "Repel7", "Quiantity9", "Scope11", "time13", "weight15", "coin17" };
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NTexture, NTexture> chickenSeals = new();
    public static void Bind(GComponent card,BookEntry entry,FairyGuiMenuData data,Func<Sprite,NTexture> texture,Sprite role)
        => BindRuntime(card, entry, data, texture, role, null);

    internal static void BindRuntime(GComponent card, BookEntry entry, FairyGuiMenuData data,
        Func<Sprite, NTexture> texture, Sprite role, Func<string, Sprite, Sprite> resolve)
    {
        // 名牌只有一行，长首领名缩放到可用宽度，避免后半截换行被裁掉。
        if (card.GetChild(Fields[0]) is GTextField title)
        {
            title.singleLine = true;
            title.autoSize = AutoSizeType.Shrink;
        }
        AlignAttributes(card);
        string[] values={entry.displayName,entry.repelText,entry.quantityText,entry.scopeText,entry.timeText,entry.weightText,entry.coinText,entry.UnitDescription};
        for(int i=0;i<Fields.Length;i++)if(card.GetChild(Fields[i]) is GTextField text)text.text=values[i]??"";
        card.GetChild("LiveRole").asLoader.texture = texture(role);
        Sprite star = entry.star > 0 && entry.star <= data.bookStarIcons.Length ? data.bookStarIcons[entry.star-1] : null;
        BindStars(card, card.GetChild("LiveStar").asLoader, entry.star, texture(star));
        Sprite race = null;
        foreach (var item in data.bookRaceIcons)
        {
            if (item.id != entry.raceId) continue;
            race = string.IsNullOrEmpty(item.spriteKey) ? item.sprite : ResolveRaceIcon(item.spriteKey, resolve);
            break;
        }
        var raceIcon = texture(race);
        // The faction picker uses a tall portrait with a nameplate. The small card seal
        // shows the portrait alone, using the same texture (no separate artwork to go stale).
        if (entry.raceId == "chicken" && raceIcon != null)
            raceIcon = chickenSeals.GetValue(raceIcon, source =>
                new NTexture(source, new Rect(0, 0, source.width, Mathf.Floor(source.height * .845f)), false));
        card.GetChild("LiveRace").asLoader.texture = raceIcon;
    }

    // Keep older MenuPanels packages on the same two-column grid as DetailCard0.xml.
    static void AlignAttributes(GComponent card)
    {
        for (int i = 0; i < AttributeIcons.Length; i++)
        {
            float column = (i % 2) * 78;
            float centerY = 79 + (i / 2) * 34;
            var icon = card.GetChild(AttributeIcons[i]);
            if (icon != null)
                icon.SetXY(269 + column - icon.width * .5f, centerY - icon.height * .5f);

            if (card.GetChild(Fields[i + 1]) is not GTextField value) continue;
            value.singleLine = true;
            value.autoSize = AutoSizeType.Shrink;
            value.align = AlignType.Center;
            value.verticalAlign = VertAlignType.Middle;
            value.SetSize(41, 30);
            value.SetXY(287 + column, centerY - 15);
        }
    }

    static Sprite ResolveRaceIcon(string key, Func<string, Sprite, Sprite> resolve)
    {
        if (resolve != null) return resolve(key, null);
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            var registry = UnityEditor.AssetDatabase.LoadAssetAtPath<SpriteRegistry>("Assets/RemoteResource/SpriteRegistry.asset");
            return registry ? registry.GetAsset(key) : null;
        }
#endif
        return ResourceManager.Instance ? ResourceManager.Instance.GetSprite(key) : null;
    }

    static void BindStars(GComponent card, GLoader anchor, int starLevel, NTexture icon)
    {
        const string rowName = "UnitStarRow";
        const int maxStars = 3;
        if (card.GetChild(rowName) is not GComponent row)
        {
            row = new GComponent { name = rowName, touchable = false };
            card.AddChildAt(row, card.GetChildIndex(anchor) + 1);
            for (int i = 0; i < maxStars; i++)
                row.AddChild(new GLoader { fill = FillType.Scale, align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle, touchable = false });
        }

        // Levels 1–3 use yellow, 4–6 use blue, and 7 uses one red star.
        anchor.texture = null;
        anchor.visible = false;
        int count = icon == null || starLevel < 1 || starLevel > 7 ? 0 : (starLevel - 1) % maxStars + 1;
        row.visible = count > 0;
        if (count == 0) return;

        float maxWidth = card.width * .40f;
        const float spacingFactor = .10f;
        float size = Mathf.Min(anchor.height, anchor.width,
            maxWidth / (count + (count - 1) * spacingFactor));
        float spacing = size * spacingFactor;
        float width = count * size + (count - 1) * spacing;
        row.SetSize(width, size);
        row.SetXY(anchor.x + (anchor.width - width) * .5f, anchor.y + (anchor.height - size) * .5f);
        for (int i = 0; i < maxStars; i++)
        {
            var star = row.GetChildAt(i).asLoader;
            star.visible = i < count;
            if (!star.visible) continue;
            if (star.texture != icon) star.texture = icon;
            star.SetSize(size, size);
            star.SetXY(i * (size + spacing), 0);
        }
    }

    // A clipped parchment viewport keeps long entries at the same readable font size.
    internal sealed class DescriptionViewport : GComponent
    {
        readonly GTextField authored, body;
        readonly GGraph rail, thumb;
        float offset, maxOffset, dragStart, dragY;
        int touch = -1;
        internal DescriptionViewport(GComponent card)
        {
            name = "UnitDescriptionViewport";
            opaque = true;
            var parchment = card.GetChild("Explain5");
            authored = card.GetChild("Text__TMP_6").asTextField;
            authored.visible = false;
            SetSize(parchment.width - 16, parchment.height - 14);
            SetXY(parchment.x + 8, parchment.y + 7);
            SetupOverflow(OverflowType.Hidden);
            card.AddChildAt(this, card.GetChildIndex(authored) + 1);

            body = new GTextField
            {
                name = "ReadingText", touchable = false,
                textFormat = authored.textFormat, autoSize = AutoSizeType.Height,
                singleLine = false, verticalAlign = VertAlignType.Top
            };
            body.SetSize(width, 1);
            AddChild(body);
            rail = new GGraph { name = "ScrollTrack", touchable = false, visible = false };
            rail.DrawRect(2, height - 4, 0, Color.clear, new Color(.42f,.26f,.12f,.23f));
            rail.SetXY(width - 2, 2);
            AddChild(rail);
            thumb = new GGraph { name = "ScrollThumb", touchable = false, visible = false };
            AddChild(thumb);

            onTouchBegin.Add(Begin);
            onTouchMove.Add(Move);
            onTouchEnd.Add(End);
            displayObject.onMouseWheel.Add(Wheel);
            onClick.Add(context => { if (maxOffset > 0) context.StopPropagation(); });
            onRemovedFromStage.Add(() => touch = -1);
        }

        internal void Bind(bool reset)
        {
            if (!reset && authored.text == body.text) return;
            touch = -1;
            body.width = width;
            body.text = authored.text;
            maxOffset = Mathf.Max(0, body.textHeight - height);
            if (maxOffset > 0)
            {
                body.width = width - 7;
                maxOffset = Mathf.Max(0, body.textHeight - height);
                thumb.DrawRect(3, Mathf.Max(12, (height - 4) * height / body.textHeight), 0,
                    Color.clear, new Color(.39f,.21f,.09f,.8f));
            }
            rail.visible = thumb.visible = maxOffset > 0;
            SetOffset(0);
        }

        void SetOffset(float value)
        {
            offset = Mathf.Clamp(value, 0, maxOffset);
            body.y = -offset;
            thumb.SetXY(width - 3, maxOffset > 0 ? 2 + (height - 4 - thumb.height) * offset / maxOffset : 2);
        }

        void Begin(EventContext context)
        {
            if (maxOffset <= 0) return;
            context.StopPropagation();
            if (touch >= 0) return;
            touch = context.inputEvent.touchId;
            dragY = GlobalToLocal(context.inputEvent.position).y;
            dragStart = offset;
            context.CaptureTouch();
        }

        void Move(EventContext context)
        {
            if (touch != context.inputEvent.touchId) return;
            context.StopPropagation();
            SetOffset(dragStart + dragY - GlobalToLocal(context.inputEvent.position).y);
        }

        void End(EventContext context)
        {
            if (touch != context.inputEvent.touchId) return;
            touch = -1;
            context.StopPropagation();
        }

        void Wheel(EventContext context)
        {
            if (maxOffset <= 0) return;
            context.StopPropagation();
            SetOffset(offset + Mathf.Sign(context.inputEvent.mouseWheelDelta) * 26);
        }
    }

}
