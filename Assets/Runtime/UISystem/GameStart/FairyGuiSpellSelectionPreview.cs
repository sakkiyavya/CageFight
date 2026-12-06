using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

internal sealed class FairyGuiSpellSelectionPreview
{
    readonly BookSpellExhibit exhibit;
    readonly Func<Sprite, NTexture> texture;
    readonly HashSet<string> requestedArt = new HashSet<string>();

    internal static FairyGuiSpellSelectionPreview Create(GComponent page, Func<Sprite, NTexture> texture)
    {
        var stage = UIPackage.CreateObject("MenuPanels", "SpellSpecimenStage")?.asCom;
        return stage == null ? null : new FairyGuiSpellSelectionPreview(page, stage, texture);
    }

    FairyGuiSpellSelectionPreview(GComponent page, GComponent stage, Func<Sprite, NTexture> texture)
    {
        this.texture = texture;
        exhibit = new BookSpellExhibit(stage);

        var icon = page.GetChild("SpellPreview").asLoader;
        icon.visible = false;
        var title = page.GetChild("SpellName").asTextField;
        var cooldown = page.GetChild("SpellCooldown").asTextField;
        var description = page.GetChild("DescriptionScroll").asCom;
        float left = icon.x;
        float width = description.width;

        title.SetXY(left, 146);
        title.SetSize(width, 50);
        cooldown.SetXY(left, 199);
        cooldown.SetSize(width, 36);

        const float stageHeight = 235;
        const float topMargin = 68; // Blank space above the artwork on the full book spread.
        var viewport = new GComponent { name = "SpellBookPreview" };
        viewport.SetXY(left, 236);
        viewport.SetSize(width, stageHeight);
        viewport.rootContainer.clipRect = new Rect(0, 0, width, stageHeight);
        float scale = Mathf.Min(width / stage.width, stageHeight / (stage.height - topMargin));
        stage.SetXY((width - stage.width * scale) * .5f, -topMargin * scale);
        stage.SetScale(scale, scale);
        viewport.AddChild(stage);
        page.AddChildAt(viewport, page.GetChildIndex(icon));

        var divider = page.GetChild("DividerH");
        if (divider != null) divider.y = 476;
        description.y = 488;
        description.height = 148;
        var overview = description.GetChild("Description").asTextField;
        var format = overview.textFormat;
        format.size = 25;
        format.lineSpacing = 5;
        overview.textFormat = format;
        page.GetChild("ConfirmSpell").y = 642;
    }

    internal void Show(string spellId, BookEntry entry, Sprite icon, ResourceManager resources)
    {
        string exhibitId = entry?.id ?? (spellId == null ? null : "spell." + spellId);
        var art = BookSpellExhibit.PublishedArt(exhibitId);
        if (art == null)
        {
            Sprite role = entry?.RoleEditorFallback;
            string key = entry?.roleSpriteKey;
            if (!string.IsNullOrEmpty(key))
            {
                Sprite registered = resources.GetSprite(key);
                if (registered) role = registered;
                else if (requestedArt.Add(key)) resources.LoadExtraResourceAsync<Sprite>(key);
            }
            art = texture(role ? role : icon);
        }
        exhibit.Show(exhibitId, art);
    }

    internal void Replay() => exhibit.Replay();
}
