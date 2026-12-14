using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>战斗 HUD 中阻挡场景输入的三级大本营英雄选择。</summary>
internal sealed class BattleHeroSelection : IDisposable
{
    private const int CardsPerPage = 2;
    private static readonly Color Gold = new Color32(255, 205, 110, 255);
    private static readonly Color Cream = new Color(1f, .96f, .86f);
    private readonly MainBaseHeroSummoning mainBase;
    private readonly Func<Sprite, NTexture> texture;
    private readonly List<TroopDefinition> choices = new List<TroopDefinition>();
    private readonly GComponent overlay = new GComponent { name = "BattleHeroSelection", opaque = true, sortingOrder = 10001 };
    private readonly GGraph shade = new GGraph { touchable = false };
    private readonly GComponent panel = new GComponent { name = "HeroChoices", opaque = true };
    private readonly GComponent cards = new GComponent { name = "Cards" };
    private readonly GComponent heading = new GComponent { name = "HeroHeading", touchable = false };
    private readonly NTexture ink, brush, action;
    private readonly GTextField status;
    private readonly GComponent previous;
    private readonly GComponent next;
    private int page;
    private bool choosing;
    internal bool IsOpen => MainBaseHeroSummoning.ActiveSelection == mainBase && mainBase;

    internal BattleHeroSelection(MainBaseHeroSummoning mainBase, Func<Sprite, NTexture> texture)
    {
        this.mainBase = mainBase;
        this.texture = texture;

        foreach (var hero in mainBase.AvailableHeroes)
            if (MainBaseHeroSummoning.IsConfiguredHero(hero) && !choices.Contains(hero)) choices.Add(hero);

        overlay.AddChild(shade);
        overlay.AddChild(panel);
        panel.SetSize(1040, 760);
        ink = Art("BattleOpening/Ink");
        action = Art("Victory/DoubleOffer");
        panel.AddChild(heading);
        heading.SetSize(852, 157);
        heading.SetPivot(.5f, .5f, true);
        heading.SetXY(520, 99);
        if (ink != null)
        {
            brush = new NTexture(ink, new Rect(0, 258, 1024, 257), false);
            heading.AddChild(new GImage { texture = brush, size = heading.size, touchable = false });
        }
        Label(heading, "选择一位英雄", 36, 39, 780, 78, 46, Cream);
        panel.AddChild(cards);
        cards.size = panel.size;
        status = Label(panel, "", 245, 662, 550, 56, 26, Cream);
        previous = NavButton("上一页", 65, -1);
        next = NavButton("下一页", 813, 1);
        RenderPage(true);
        GRoot.inst.AddChild(overlay);
    }

    private static NTexture Art(string path)
    {
        var asset = Resources.Load<Texture2D>("FairyGUI/" + path);
        return asset ? new NTexture(asset) { destroyMethod = DestroyMethod.None } : null;
    }

    internal void Fit(Rect viewport)
    {
        Vector2 size = GRoot.inst.size;
        overlay.SetSize(size.x, size.y);
        if (shade.width != size.x || shade.height != size.y)
            shade.DrawRect(size.x, size.y, 0, Color.clear, new Color(.02f, .01f, .04f, .67f));
        FairyGuiViewport.FitCentered(panel, viewport, 1f);
    }

    private GComponent NavButton(string text, float x, int offset)
    {
        var button = new GComponent { opaque = true, visible = choices.Count > CardsPerPage };
        button.SetXY(x, 660);
        button.SetSize(162, 60);
        panel.AddChild(button);
        Rounded(button, 0, 0, 162, 60, 9, new Color32(68, 42, 24, 255));
        Label(button, text, 0, 0, 162, 60, 25, Gold);
        button.onClick.Add(() =>
        {
            if (choosing || page + offset < 0 || (page + offset) * CardsPerPage >= choices.Count) return;
            page += offset;
            RenderPage();
        });
        return button;
    }

    private void RenderPage(bool opening = false)
    {
        GTween.Kill(this);
        shade.alpha = panel.alpha = heading.alpha = 1;
        heading.scale = Vector2.one;
        if (opening)
        {
            shade.alpha = heading.alpha = 0;
            Tween(.2f, p => shade.alpha = p);
            Tween(.36f, p =>
            {
                heading.alpha = Mathf.Clamp01(p * 2);
                heading.scale = Vector2.one * (.8f + .2f * FairyGuiCampMotion.Spring(p));
            }, .04f);
        }
        cards.RemoveChildren(0, -1, true);
        int first = page * CardsPerPage;
        int count = Mathf.Min(CardsPerPage, choices.Count - first);
        for (int index = 0; index < count; index++)
        {
            var hero = choices[first + index];
            float x = count == 1 ? 520 : 273 + index * 494;
            AddChoice(hero, x, index, opening);
        }
        previous.touchable = page > 0;
        next.touchable = first + count < choices.Count;
        previous.alpha = previous.touchable ? 1 : .45f;
        next.alpha = next.touchable ? 1 : .45f;
        status.text = choices.Count > CardsPerPage ? $"{page + 1} / {(choices.Count + CardsPerPage - 1) / CardsPerPage}" : "";
    }

    private void AddChoice(TroopDefinition hero, float x, int index, bool opening)
    {
        var card = new GComponent { name = hero.Id, opaque = true };
        cards.AddChild(card);
        card.SetSize(448, 424);
        card.SetPivot(.5f, .5f, true);
        card.SetXY(x, 390);
        bool offField = hero.HeroRule;
        bool trial = MainBaseHeroSummoning.IsTrialHero(hero);
        string effect = offField ? BattleRulePresentation.HeroChoiceSummary(hero.HeroRule) : hero.HeroDescription;
        bool detailed = effect != null && effect.Length > 32;
        Rounded(card, 0, 0, 448, 424, 14, new Color32(38, 24, 17, 255));
        Rounded(card, 4, 4, 440, 416, 12, index == 0 ? new Color32(191, 142, 73, 255) : new Color32(150, 92, 49, 255));
        Rounded(card, 9, 9, 430, 406, 9, new Color32(34, 24, 21, 255));
        float portraitSize = detailed ? 106 : 155;
        var glow = FairyGuiPanelEffects.Glow(card, new Vector2(224, 31 + portraitSize * .5f), portraitSize * 2.15f,
            index == 0 ? new Color32(111, 201, 246, 255) : new Color32(198, 126, 234, 255));
        glow.alpha = .19f;

        Sprite portrait = BookProgress.FindHeroEntry(hero.Id)?.ResolveHeroAvatar();
        if (!portrait && ResourceManager.Instance && !string.IsNullOrEmpty(hero.IconKey))
            portrait = ResourceManager.Instance.GetSprite(hero.IconKey);
        if (!portrait && offField) portrait = hero.HeroRule.Icon;
        if (portrait)
        {
            var icon = new GLoader { name = "HeroBookAvatar", texture = texture(portrait), fill = FillType.Scale,
                align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false };
            icon.SetXY(224 - portraitSize * .5f, 30);
            icon.SetSize(portraitSize, portraitSize);
            card.AddChild(icon);
        }

        Label(card, hero.DisplayName, 20, portraitSize + 35, 408, 48, 34, Cream);
        string role = offField ? "不在场英雄 · 整局规则" : trial ? "本关试用 · 立即出战" : "实体英雄 · 立即出战";
        Label(card, role, 20, portraitSize + 85, 408, 36, 23, Gold);
        if (!string.IsNullOrEmpty(effect))
            Label(card, effect, 22, portraitSize + 123, 404, 205 - portraitSize, 24, Cream, true);

        if (action != null)
            card.AddChild(new GImage { texture = action, xy = new Vector2(51, 330), size = new Vector2(330, 96), touchable = false });
        else Rounded(card, 72, 351, 304, 58, 10, Gold);
        Label(card, offField ? "选择并生效" : trial ? "试用并召唤" : "选择并召唤",
            77, 352, 294, 56, 30, new Color32(58, 27, 6, 255));
        card.onClick.Add(() => Choose(hero, card));
        card.touchable = false;
        card.alpha = 0;
        Tween(opening ? .39f : .28f, p =>
        {
            float scale = FairyGuiCampMotion.Spring(p);
            card.alpha = Mathf.Clamp01(p * 2);
            card.scale = Vector2.one * scale;
            card.y = 390 + 72 * (1 - scale);
            card.rotation = 3.4f * (1 - scale);
            card.touchable = p >= .5f;
        }, (opening ? .13f : 0) + index * .1f);
    }

    private GTweener Tween(float duration, Action<float> update, float delay = 0) =>
        GTween.To(0, 1, duration).SetTarget(this).SetIgnoreEngineTimeScale(true).SetDelay(delay)
            .SetEase(EaseType.Linear).OnUpdate(t => update(t.value.x));

    private void Choose(TroopDefinition hero, GComponent picked)
    {
        if (choosing || !IsOpen) return;
        choosing = true;
        GTween.Kill(this);
        panel.touchable = false;
        var other = cards.numChildren == 2 ? cards.GetChildAt(1 - cards.GetChildIndex(picked)) : null;
        float otherAlpha = other?.alpha ?? 0;
        Tween(.24f, p =>
        {
            float fade = p * p;
            picked.scale = Vector2.one * (1 + .055f * Mathf.Sin(p * Mathf.PI));
            if (other != null) other.alpha = otherAlpha * (1 - Mathf.Clamp01(2 * p));
            panel.alpha = shade.alpha = 1 - fade;
        }).OnComplete(() =>
        {
            if (!IsOpen) return;
            if (!hero.HeroRule) UIClickFeedback.PlaySound(mainBase, ClickCue.Train);
            if (mainBase.TrySummon(hero, out string failure)) return;
            choosing = false;
            panel.touchable = true;
            RenderPage();
            status.text = failure;
        });
    }

    private static void Rounded(GComponent parent, float x, float y, float width, float height, float radius, Color fill)
    {
        var graph = new GGraph { touchable = false };
        graph.DrawRoundRect(width, height, fill, new[] { radius, radius, radius, radius });
        graph.SetXY(x, y);
        parent.AddChild(graph);
    }

    private static GTextField Label(GComponent parent, string text, float x, float y, float width, float height,
        int size, Color color, bool wrap = false)
    {
        var label = new GTextField
        {
            textFormat = new TextFormat { font = "Noto Sans SC Medium", size = size, color = color },
            align = AlignType.Center, verticalAlign = VertAlignType.Middle,
            autoSize = AutoSizeType.Shrink, touchable = false, singleLine = !wrap
        };
        label.SetXY(x, y);
        label.SetSize(width, height);
        label.text = text;
        parent.AddChild(label);
        return label;
    }

    public void Dispose()
    {
        GTween.Kill(this);
        if (IsOpen) MainBaseHeroSummoning.CancelSelection();
        overlay.Dispose();
        brush?.Dispose();
        ink?.Dispose();
        action?.Dispose();
    }
}
