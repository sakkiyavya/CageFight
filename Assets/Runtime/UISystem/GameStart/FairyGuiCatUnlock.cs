using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>猫族解锁预览和解锁后实际获得的初始阵容。</summary>
internal static class FairyGuiCatUnlock
{
    internal static void DrawStarters(GComponent panel, IReadOnlyList<ShopProductDefinition> starters,
        Action<GImage, ShopProductDefinition> bindPortrait)
    {
        panel.SetSize(484, 376);
        var background = panel.GetChild("Background");
        background.SetXY(0, -42);
        background.SetSize(484, 426);
        panel.GetChild("ItemName").visible = false;
        panel.GetChild("Cancel").visible = false;
        LayoutText(panel.GetChild("Title").asTextField, 152, 61, 180, 40, 22, 0x3b2011);

        const int columns = 4, spacing = 77, size = 60;
        for (int i = 0; i < starters.Count; i++)
        {
            int row = i / columns;
            int count = Mathf.Min(columns, starters.Count - row * columns);
            float center = panel.width / 2 + (i % columns - (count - 1) * .5f) * spacing;
            float y = 107 + row * 90;
            var portrait = new GImage { name = "StarterPortrait" + i, touchable = false };
            portrait.SetSize(size, size);
            portrait.SetXY(center - size / 2, y);
            panel.AddChild(portrait);
            bindPortrait(portrait, starters[i]);
            Label(panel, "StarterName" + i, starters[i].recruitName, center - 37, y + size + 1,
                74, 20, 13, 0x3b2011);
        }

        Label(panel, "StarterHint", "其余兵种可在招募和宝箱中获得。", 72, 280, 340, 24, 12, 0x754025);
        var confirm = panel.GetChild("Confirm").asCom;
        confirm.SetXY((panel.width - confirm.width) / 2, 303);
        var artwork = confirm.GetChild("Artwork");
        artwork.SetXY(0, -5);
        artwork.SetSize(160, 54);
    }

    internal static void Draw(GComponent panel, int completed, Action<GImage, string> bindPortrait, NTexture seal)
    {
        panel.SetSize(560, 410);
        var background = panel.GetChild("Background");
        background.SetXY(0, -51);
        background.SetSize(560, 469);
        panel.GetChild("ItemName").visible = false;
        LayoutText(panel.GetChild("Title").asTextField, 160, 56, 240, 48, 29, 0x422007);

        DrawProgress(panel, Mathf.Clamp(completed, 0, UserGlobalInfo.CatRaceVideoGoal));
        DrawRewards(panel, bindPortrait);
        DrawCampaign(panel, seal);

        panel.GetChild("Cancel").SetXY(111, 317);
        var confirm = panel.GetChild("Confirm").asCom;
        confirm.SetXY(293, 317);
        var caption = confirm.GetChild("VideoAction").asTextField;
        if (!confirm.touchable)
        {
            LayoutText(caption, 0, -2, 160, 44, 18, 0x422007);
            return;
        }
        LayoutText(caption, 10, -2, 160, 44, 21, 0x422007);
        var play = new GGraph { name = "Play", touchable = false };
        play.DrawPolygon(13, 16, new[] { Vector2.zero, new Vector2(13, 8), new Vector2(0, 16) }, Ink(0x562906));
        play.SetXY(27, 12);
        confirm.AddChild(play);
    }

    private static void DrawProgress(GComponent panel, int count)
    {
        const int goal = UserGlobalInfo.CatRaceVideoGoal;
        Label(panel, "ProgressTitle", "累计观看广告", 112, 99, 126, 30, 18, 0x40220e, AlignType.Left);
        Label(panel, "WatchCount", $"{count} / {goal}", 231, 97, 70, 32, 20, 0x9f3f0c);
        Label(panel, "Remaining", $"再看 {goal - count} 次即可出战", 297, 99, 151, 30, 16, 0x7c350e, AlignType.Right);

        var bar = new GComponent { name = "WatchProgress", touchable = false };
        bar.SetSize(334, 22);
        bar.SetXY(113, 129);
        panel.AddChild(bar);
        Block(bar, 0, 2, 334, 20, 0xffedb7, 6);
        Block(bar, 0, 0, 334, 21, 0x603415, 6);
        Block(bar, 1, 1, 332, 19, 0xcd8731, 5);
        Block(bar, 2, 2, 330, 17, 0x351808, 4);
        float step = (bar.width - 8) / goal;
        for (int i = 0; i < goal; i++)
        {
            float x = 5 + i * step;
            Block(bar, x, 4, step - 2, 13, i < count ? 0xb96104 : 0x805336, 2);
            Block(bar, x, 4, step - 2, 11, i < count ? 0xf39c0b : 0x56301d, 2);
            if (i >= count) continue;
            Block(bar, x, 4, step - 2, 6, 0xffc436, 2);
            Block(bar, x + 1, 4, step - 4, 2, 0xffeb94, 1);
        }
        Label(panel, "WatchHint", "完整观看任意广告均可累计（含局内翻倍）", 100, 150, 360, 25, 15, 0x684128);
    }

    private static void DrawRewards(GComponent panel, Action<GImage, string> bindPortrait)
    {
        var frame = panel.GetChild("ItemFrame").asImage.texture;
        Card(1, 154, 216, 55, -10);
        Card(8, 238, 216, 55, 10);
        Card(4, 196, 211, 65, 0);
        Label(panel, "Plus", "+", 262, 188, 54, 49, 33, 0x925621);
        Card(23, 369, 212, 69, 0, true);
        Label(panel, "TroopReward", "随机兵种 ×6", 106, 247, 180, 28, 18);
        Label(panel, "HeroReward", "随机英雄 ×1", 279, 247, 180, 28, 18);

        void Card(int index, float x, float y, float size, float angle, bool hero = false)
        {
            var card = new GComponent { name = "CatCard" + index, touchable = false };
            card.SetSize(size, size);
            card.SetPivot(.5f, .5f, true);
            card.SetXY(x, y);
            card.rotation = angle;
            panel.AddChild(card);
            Block(card, 0, 2, size, size, 0x321308, 7).alpha = .38f;
            Block(card, 1, 1, size - 2, size - 2, hero ? 0x45213b : 0x152637, 6);
            var portrait = new GImage { name = "Portrait", touchable = false };
            portrait.SetSize(size * .89f, size * .89f);
            portrait.SetXY(size * .055f, size * .055f);
            card.AddChild(portrait);
            bindPortrait(portrait, "Cat Troop UI_" + index);
            var border = new GImage { texture = frame, touchable = false };
            border.SetSize(size * 1.31f, size * 1.31f);
            card.AddChild(border);
            border.SetXY(-size * .155f, -size * .155f);
        }
    }

    private static void DrawCampaign(GComponent panel, NTexture seal)
    {
        Block(panel, 106, 280, 348, 27, 0x8c4914, 4).alpha = .115f;
        var compass = new GImage { name = "Compass", texture = seal, touchable = false };
        compass.SetXY(144.5f, 283);
        compass.SetSize(25, 21);
        panel.AddChild(compass);
        Label(panel, "Campaign", "猫族战役", 171, 279, 78, 28, 16, 0x703709);
        Block(panel, 256, 287, 1, 13, 0xa1673e);
        Label(panel, "CampaignCondition", $"通关普通 1-{StageProgression.CatUnlockStage} 开启", 262, 279, 161, 28, 16, 0x533019);
    }

    private static Color32 Ink(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    private static GGraph Block(GComponent parent, float x, float y, float w, float h, int color, float radius = 0)
    {
        var block = new GGraph { touchable = false };
        if (radius > 0) block.DrawRoundRect(w, h, Ink(color), new[] { radius, radius, radius, radius });
        else block.DrawRect(w, h, 0, Color.clear, Ink(color));
        block.SetXY(x, y);
        parent.AddChild(block);
        return block;
    }

    private static void Label(GComponent parent, string name, string text, float x, float y, float w, float h,
        int size, int color = 0x422007, AlignType align = AlignType.Center)
    {
        var label = new GTextField { name = name, text = text };
        LayoutText(label, x, y, w, h, size, color, align);
        parent.AddChild(label);
    }

    private static void LayoutText(GTextField label, float x, float y, float w, float h, int size, int color,
        AlignType align = AlignType.Center)
    {
        label.touchable = false;
        label.autoSize = AutoSizeType.Shrink;
        label.singleLine = true;
        label.align = align;
        label.verticalAlign = VertAlignType.Middle;
        // The dialog scales up to twice its design size. Render text at that resolution.
        var format = label.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = size * 2;
        format.color = Ink(color);
        label.textFormat = format;
        label.SetSize(w * 2, h * 2);
        label.SetScale(.5f, .5f);
        label.SetXY(x, y);
    }
}
