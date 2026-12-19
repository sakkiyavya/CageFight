using System;
using FairyGUI;
using UnityEngine;

/// <summary>Show the completed first battle's payout and the saved spell loadout together.</summary>
internal sealed class FairyGuiFirstClearRewards
{
    readonly long gold, diamonds;
    readonly int brass, crystal;
    readonly long recordingId;

    // The battle scene is unloaded before the menu can display the payout.
    internal FairyGuiFirstClearRewards(GameOverRewards result)
    {
        recordingId = DouyinBattleRecorder.CurrentId;
        if (!result) return;
        gold = result.GoldReward;
        diamonds = result.DiamondReward;
        brass = result.BrassKeyReward;
        crystal = result.CrystalKeyReward;
    }

    internal void Draw(GComponent panel, UserGlobalInfo user, Action<GImage, string> bindSprite, FairyGuiRewardReveal motion)
    {
        int count = 2 + (gold > 0 ? 1 : 0) + (diamonds > 0 ? 1 : 0) + (brass > 0 ? 1 : 0) + (crystal > 0 ? 1 : 0);
        float center = 270 + Mathf.Max(0, count - 4) * 68;
        if (recordingId != 0) center = Mathf.Max(center, 300);
        panel.name = "FirstClearRewards";
        panel.SetSize(center * 2, 356);
        var background = panel.GetChild("Background");
        background.SetXY(0, -45);
        background.SetSize(panel.width, 408);
        panel.GetChild("ItemName").visible = false;
        Layout(panel.GetChild("Title").asTextField, center, 52, 200, 44, 29, 0x522609);

        var frame = panel.GetChild("ItemFrame").asImage.texture;
        int index = 0;
        if (gold > 0) Item("Gold", ShopSecondaryDialogs.Gold, $"金条 +{gold:N0}", "强化兵营");
        if (diamonds > 0) Item("Diamond", ShopSecondaryDialogs.Diamond, $"钻石 +{diamonds:N0}", "招募新兵");
        if (brass > 0) Item("Brass", "ui://cgshop01chkey", $"黄铜钥匙 +{brass}", "开木宝箱");
        if (crystal > 0) Item("Crystal", "ui://cgshop01chmkey", $"水晶钥匙 +{crystal}", "开水晶宝箱");
        Spell(UserGlobalInfo.FirstClearAttackSpellId, "一板砖");
        Spell(UserGlobalInfo.FirstClearSupportSpellId, "治疗之环");

        var confirm = panel.GetChild("Confirm").asCom;
        confirm.SetXY(center + 16, 265);
        Layout(confirm.GetChild("VideoAction").asTextField, 80, -2, 144, 44, 21, 0x462207);
        var close = panel.GetChild("Cancel").asCom;
        close.SetXY(center - 176, 265);
        // The original cancel artwork's button controller resets its tint on hover.
        close.GetChild("Artwork").visible = false;
        var plate = new GImage { touchable = false, texture = confirm.GetChild("Artwork").asImage.texture,
            color = new Color32(126, 96, 73, 255) };
        plate.SetXY(-9, -8);
        plate.SetSize(170, 56);
        close.AddChild(plate);
        Label(close, "Continue", "继续", 80, -2, 144, 44, 21, 0xffedd1);

        if (recordingId != 0)
        {
            // Reserve a separate slot before the reveal so a late recording never moves
            // either of the two navigation targets under the player's finger.
            close.x = center - 264;
            confirm.x = center + 104;
            var share = new GComponent { opaque = true };
            share.SetSize(160, 40);
            share.SetXY(center - 80, 265);
            panel.AddChild(share);
            var sharePlate = new GImage { touchable = false, texture = plate.texture,
                color = new Color32(110, 155, 175, 255) };
            sharePlate.SetXY(-9, -8);
            sharePlate.SetSize(170, 56);
            share.AddChild(sharePlate);
            var caption = Label(share, "Caption", "", 80, -2, 144, 44, 20, 0xffedd1);
            UIClickFeedback.SetCue(share, ClickCue.Menu);
            var recording = new BattleRecordingShare(recordingId);
            recording.Bind(share, caption);
            // Covers both existing buttons, Escape, and an owner/scene closing the modal.
            panel.onRemovedFromStage.Add(recording.Dispose);
        }

        void Item(string key, string url, string name, string purpose)
        {
            var image = new GLoader { fill = FillType.Scale, align = AlignType.Center,
                verticalAlign = VertAlignType.Middle, url = url };
            Card(image, key, name, purpose, 0x77401b, 52);
        }

        void Spell(string id, string fallback)
        {
            bool equipped = user && (id == user.SelectedSpellSlot1Id || id == user.SelectedSpellSlot2Id ||
                                     id == user.SelectedSpellSlot3Id);
            SpellDefinition spell = null;
            if (ResourceManager.Instance) ResourceManager.Instance.TryGetSpell(id, out spell);
            var image = new GImage();
            Card(image, id, spell ? spell.DisplayName : fallback, equipped ? "已装备" : "未装备",
                equipped ? 0x216032 : 0x884311, 60);
            if (spell) bindSprite(image, spell.IconKey);
        }

        void Card(GObject icon, string key, string title, string hint, int color, float size)
        {
            float x = center + (index++ - (count - 1) * .5f) * 90;
            var backing = new GGraph { touchable = false };
            backing.DrawRoundRect(70, 70, new Color32(49, 31, 21, 255), new[] { 10f, 10f, 10f, 10f });
            backing.SetXY(x - 35, 100);
            panel.AddChild(backing);
            icon.name = key + "Icon";
            icon.touchable = false;
            icon.SetSize(size, size);
            icon.SetXY(x - size / 2, 135 - size / 2);
            panel.AddChild(icon);
            var border = new GImage { texture = frame, touchable = false };
            border.SetSize(96, 96);
            border.SetXY(x - 48, 87);
            panel.AddChild(border);
            var name = Label(panel, key + "Name", title, x, 177, 86, 29, 18, 0x391c0c);
            var purpose = Label(panel, key + "Hint", hint, x, 207, 84, 25, 16, color);
            float delay = .30f + (index - 1) * .096f;
            var focus = new Vector2(x, 135);
            motion.Pop(delay, focus, 41, backing, icon, border, name, purpose);
            motion.Burst(panel, focus, 55, delay + .22f, index % 2 == 0);
        }
    }

    private static GTextField Label(GComponent parent, string name, string text, float x, float y,
        int width, int height, int size, int color)
    {
        var field = new GTextField { name = name };
        Layout(field, x, y, width, height, size, color);
        field.text = text;
        parent.AddChild(field);
        return field;
    }

    private static void Layout(GTextField field, float x, float y, int width, int height, int size, int color)
    {
        field.touchable = false;
        field.singleLine = true;
        field.autoSize = AutoSizeType.Shrink;
        field.align = AlignType.Center;
        field.verticalAlign = VertAlignType.Middle;
        var format = field.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = size * 2;
        format.color = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
        field.textFormat = format;
        field.SetSize(width * 2, height * 2);
        field.SetScale(.5f, .5f);
        field.SetXY(x - width * .5f, y);
    }
}
