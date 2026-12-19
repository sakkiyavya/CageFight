using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>猫族解锁预览和解锁后实际获得的初始阵容。</summary>
internal static class FairyGuiCatUnlock
{
    internal static void DrawStarters(GComponent panel, IReadOnlyList<ShopProductDefinition> starters,
        Action<GImage, ShopProductDefinition> bindPortrait, FairyGuiRewardReveal motion)
    {
        panel.SetSize(484, 376);
        var background = panel.GetChild("Background");
        background.SetXY(0, -42);
        background.SetSize(484, 426);
        panel.GetChild("ItemName").visible = false;
        panel.GetChild("Cancel").visible = false;
        LayoutText(panel.GetChild("Title").asTextField, 152, 61, 180, 40, 22, 0x3b2011);
        motion.FromUnlock = true;

        const int columns = 4, spacing = 77, size = 60;
        for (int i = 0; i < starters.Count; i++)
        {
            int row = i / columns;
            int count = Mathf.Min(columns, starters.Count - row * columns);
            float center = panel.width / 2 + (i % columns - (count - 1) * .5f) * spacing;
            float y = 107 + row * 90;
            var focus = new Vector2(center, y + size / 2);
            float delay = .21f + .085f * i;
            bool hero = starters[i].catStar == 7;
            if (hero)
            {
                var halo = FairyGuiRewardReveal.Glow(panel, focus, 116, new Color(1, .68f, .07f));
                motion.Animate(.42f, p => halo.alpha = p, delay: delay);
            }
            var portrait = new GImage { name = "StarterPortrait" + i, touchable = false };
            portrait.SetSize(size, size);
            portrait.SetXY(center - size / 2, y);
            panel.AddChild(portrait);
            bindPortrait(portrait, starters[i]);
            var name = Label(panel, "StarterName" + i, starters[i].recruitName, center - 37, y + size + 1,
                74, 20, 13, 0x3b2011);
            motion.Pop(delay, focus, 33, portrait, name);
            if (hero)
            {
                var glint = StageSelectClickEffect.Spark(panel, 26, new Color(1, .93f, .55f));
                motion.Animate(.61f, p =>
                {
                    glint.SetXY(focus.x - 32 + 64 * p, focus.y - 7 - 12 * p);
                    glint.rotation = 90 * p;
                    glint.alpha = Mathf.Max(0, Mathf.Sin(p * Mathf.PI));
                }, glint.Dispose, delay + .32f);
            }
        }

        Label(panel, "StarterHint", "其余兵种可在招募和宝箱中获得。", 72, 280, 340, 24, 12, 0x754025);
        var confirm = panel.GetChild("Confirm").asCom;
        confirm.SetXY((panel.width - confirm.width) / 2, 303);
        var artwork = confirm.GetChild("Artwork");
        artwork.SetXY(0, -5);
        artwork.SetSize(160, 54);
    }

    internal static void Draw(GComponent panel, UserGlobalInfo info, Action<GImage, string> bindPortrait, NTexture seal,
        FairyGuiRewardReveal motion, int goldReward, Action<Action<bool>> showVideo)
    {
        panel.SetSize(560, 410);
        var background = panel.GetChild("Background");
        background.SetXY(0, -51);
        background.SetSize(560, 469);
        panel.GetChild("ItemName").visible = false;
        LayoutText(panel.GetChild("Title").asTextField, 160, 56, 240, 48, 29, 0x422007);

        int count = Mathf.Clamp(info.RewardedVideoCompletedCount, 0, UserGlobalInfo.CatRaceVideoGoal);
        var segments = DrawProgress(panel, count, goldReward);
        DrawRewards(panel, bindPortrait, motion);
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
        BindWatch(panel, info, motion, showVideo, count, segments, goldReward);
    }

    private static GComponent[] DrawProgress(GComponent panel, int count, int goldReward)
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
        var segments = new GComponent[goal];
        for (int i = 0; i < goal; i++)
        {
            float x = 5 + i * step;
            Block(bar, x, 4, step - 2, 13, 0x805336, 2);
            Block(bar, x, 4, step - 2, 11, 0x56301d, 2);
            var fill = segments[i] = new GComponent { touchable = false, name = "Fill" + i };
            fill.SetSize(step - 2, 13);
            fill.SetXY(x, 4);
            fill.scaleX = i < count ? 1 : 0;
            bar.AddChild(fill);
            Block(fill, 0, 0, step - 2, 13, 0xb96104, 2);
            Block(fill, 0, 0, step - 2, 11, 0xf39c0b, 2);
            Block(fill, 0, 0, step - 2, 6, 0xffc436, 2);
            Block(fill, 1, 0, step - 4, 2, 0xffeb94, 1);
        }
        Label(panel, "WatchHint", goldReward > 0
            ? $"在此看完 1 条领 {goldReward:N0} 金条，其他广告也计入进度"
            : "完整观看任意激励视频均可累计", 86, 150, 388, 25, 15, 0x684128);
        return segments;
    }

    private static void BindWatch(GComponent panel, UserGlobalInfo info, FairyGuiRewardReveal motion,
        Action<Action<bool>> showVideo, int count, GComponent[] segments, int goldReward)
    {
        var confirm = panel.GetChild("Confirm").asCom;
        var caption = confirm.GetChild("VideoAction");
        var play = confirm.GetChild("Play");
        var spinner = new GComponent { touchable = false, visible = false, name = "WatchSpinner" };
        spinner.SetXY(36, 20);
        confirm.AddChild(spinner);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4;
            Block(spinner, 7 * Mathf.Cos(a) - 1.5f, 7 * Mathf.Sin(a) - 1.5f, 3, 3, 0x562906, 1.5f)
                .alpha = (i + 1) / 8f;
        }

        var tip = new GComponent { name = "WatchInterrupted", touchable = false, visible = false };
        tip.SetSize(234, 37);
        tip.SetPivot(.5f, .5f, true);
        panel.AddChild(tip);
        Block(tip, 0, 0, 234, 37, 0x531509, 7);
        Block(tip, 2, 2, 230, 31, 0xa6311b, 6);
        Label(tip, "Message", "未完成观看，进度未增加", 4, 0, 226, 34, 17, 0xffefd0);
        int request = 0;
        void Retry()
        {
            motion.AllowRetry();
            play.visible = confirm.touchable = true;
            caption.x = 10;
            caption.text = "观看广告";
        }
        motion.Watch = finish =>
        {
            int current = ++request;
            bool returned = false;
            tip.visible = play.visible = confirm.touchable = false;
            spinner.visible = true;
            caption.text = "加载中…";
            var spin = motion.Animate(.72f, p => spinner.rotation = p * 360).SetRepeat(-1);
            showVideo(completed =>
            {
                if (!motion.Active || returned || request != current) return;
                returned = true;
                spin.Kill(false);
                spinner.visible = false;
                // Only the SDK's completed callback records a view. Read the committed profile.
                int next = Mathf.Clamp(info.RewardedVideoCompletedCount, 0, segments.Length);
                if (!completed || next <= count)
                {
                    Retry();
                    tip.visible = true;
                    motion.Animate(1.24f, p =>
                    {
                        if (request != current) return;
                        tip.SetXY(280, 216 - 12 * p);
                        float k = .78f + .22f * FairyGuiCampMotion.Spring(p * 5);
                        tip.SetScale(k, k);
                        tip.alpha = Mathf.Clamp01((1 - p) * 5);
                    }, () => { if (request == current) tip.visible = false; });
                    return;
                }
                panel.GetChild("WatchHint").text = $"已获得 {goldReward:N0} 金条 · 在此每看完 1 条领 {goldReward:N0} 金条";
                if (next == segments.Length)
                {
                    motion.CanCancel = false;
                    panel.GetChild("Cancel").touchable = false;
                }
                var last = segments[next - 1];
                motion.Burst(panel, last.parent.xy + last.xy + last.size * .5f, 65, .19f);
                motion.Animate(.39f, p =>
                {
                    float filled = (next - count) * (1 - (1 - p) * (1 - p));
                    for (int i = count; i < next; i++)
                        segments[i].scaleX = Mathf.Clamp01(filled - (i - count));
                }, () =>
                {
                    count = next;
                    panel.GetChild("WatchCount").text = $"{count} / {segments.Length}";
                    var remaining = panel.GetChild("Remaining");
                    if (count < segments.Length)
                    {
                        remaining.text = $"再看 {segments.Length - count} 次即可出战";
                        Retry();
                        return;
                    }
                    remaining.text = caption.text = "已解锁";
                    caption.x = 0;
                    var halo = FairyGuiRewardReveal.Glow(panel, new Vector2(280, 205), 370, Ink(0xffbd45));
                    motion.Animate(.35f, p => halo.alpha = .78f * p, finish);
                });
            });
        };
    }

    private static void DrawRewards(GComponent panel, Action<GImage, string> bindPortrait, FairyGuiRewardReveal motion)
    {
        var frame = panel.GetChild("ItemFrame").asImage.texture;
        int order = 0;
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
            motion.Pop(.23f + .053f * order++, card.xy, 9, card);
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

    private static GTextField Label(GComponent parent, string name, string text, float x, float y, float w, float h,
        int size, int color = 0x422007, AlignType align = AlignType.Center)
    {
        var label = new GTextField { name = name, text = text };
        LayoutText(label, x, y, w, h, size, color, align);
        parent.AddChild(label);
        return label;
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
