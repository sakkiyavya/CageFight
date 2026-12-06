using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>战斗 HUD 中阻挡场景输入的三级大本营英雄选择。</summary>
internal sealed class BattleHeroSelection : IDisposable
{
    private const int CardsPerPage = 2;
    private static readonly Color Gold = new Color(.95f, .78f, .45f);
    private static readonly Color Cream = new Color(1f, .96f, .86f);
    private readonly MainBaseHeroSummoning mainBase;
    private readonly Func<Sprite, NTexture> texture;
    private readonly List<TroopDefinition> choices = new List<TroopDefinition>();
    private readonly GComponent overlay = new GComponent { name = "BattleHeroSelection", opaque = true, sortingOrder = 10001 };
    private readonly GGraph shade = new GGraph { touchable = false };
    private readonly GComponent panel = new GComponent { name = "HeroChoices", opaque = true };
    private readonly GComponent cards = new GComponent { name = "Cards" };
    private readonly GTextField status;
    private readonly GComponent previous;
    private readonly GComponent next;
    private int page;
    private GComponent arrival;
    private GTweener arrivalMotion;
    internal bool ShowingArrival => arrivalMotion != null;

    internal bool IsOpen => MainBaseHeroSummoning.ActiveSelection == mainBase && mainBase;

    internal BattleHeroSelection(MainBaseHeroSummoning mainBase, Func<Sprite, NTexture> texture)
    {
        this.mainBase = mainBase;
        this.texture = texture;

        foreach (var hero in mainBase.AvailableHeroes)
            if (MainBaseHeroSummoning.IsConfiguredHero(hero) && !choices.Contains(hero)) choices.Add(hero);

        overlay.AddChild(shade);
        overlay.AddChild(panel);
        panel.SetSize(840, 462);
        AddRect(panel, 0, 0, 840, 462, new Color(.12f, .095f, .075f), Gold);
        Label(panel, "选择一位英雄", 24, 23, 792, 54, 37, Gold);
        panel.AddChild(cards);
        status = Label(panel, "", 170, 397, 500, 44, 22, Cream);
        previous = NavButton("上一页", 32, -1);
        next = NavButton("下一页", 685, 1);
        RenderPage();

        GRoot.inst.AddChild(overlay);
    }

    internal void Fit(Rect viewport)
    {
        Vector2 size = GRoot.inst.size;
        overlay.SetSize(size.x, size.y);
        if (shade.width != size.x || shade.height != size.y)
            shade.DrawRect(size.x, size.y, 0, Color.clear, new Color(0f, 0f, 0f, .7f));
        if (ShowingArrival) FairyGuiViewport.FitCentered(arrival, viewport, 1f);
        else FairyGuiViewport.FitCentered(panel, viewport, 1f);
    }

    private GComponent NavButton(string text, float x, int offset)
    {
        var button = new GComponent { opaque = true, visible = choices.Count > CardsPerPage };
        button.SetXY(x, 400);
        button.SetSize(123, 40);
        panel.AddChild(button);
        AddRect(button, 0, 0, 123, 40, new Color(.24f, .18f, .11f), Gold);
        Label(button, text, 0, 0, 123, 40, 20, Cream);
        button.onClick.Add(() =>
        {
            if (page + offset < 0 || (page + offset) * CardsPerPage >= choices.Count) return;
            page += offset;
            status.text = "";
            RenderPage();
        });
        return button;
    }

    private void RenderPage()
    {
        cards.RemoveChildren(0, -1, true);
        int first = page * CardsPerPage;
        int count = Mathf.Min(CardsPerPage, choices.Count - first);
        for (int index = 0; index < count; index++)
        {
            var hero = choices[first + index];
            float x = count == 1 ? 233 : 32 + index * 402;
            AddChoice(hero, x);
        }
        previous.grayed = page == 0;
        next.grayed = (page + 1) * CardsPerPage >= choices.Count;
    }

    private void AddChoice(TroopDefinition hero, float x)
    {
        var card = new GComponent { name = hero.Id, opaque = true };
        cards.AddChild(card);
        card.SetXY(x, 96);
        card.SetSize(374, 294);
        bool offField = hero.HeroRule;
        bool trial = MainBaseHeroSummoning.IsTrialHero(hero);
        var accent = offField ? new Color(.78f, .67f, .99f) : Gold;
        AddRect(card, 0, 0, 374, 294, new Color(.19f, .15f, .11f), accent);

        Sprite portrait = offField ? hero.HeroRule.Icon :
            ResourceManager.Instance ? ResourceManager.Instance.GetSprite(hero.IconKey) : null;
        if (portrait)
        {
            var icon = new GLoader { texture = texture(portrait), fill = FillType.Scale,
                align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false };
            icon.SetXY(143, 12);
            icon.SetSize(88, 88);
            card.AddChild(icon);
        }

        Label(card, hero.DisplayName, 12, 105, 350, 42, 30, Cream);
        string role = offField ? "不在场英雄 · 整局规则" : trial ? "本关试用 · 立即出战" : "实体英雄 · 立即出战";
        Label(card, role, 12, 150, 350, 30, 21, accent);
        string effect = offField ? hero.HeroRule.Description : hero.HeroDescription;
        if (!string.IsNullOrEmpty(effect))
            Label(card, effect, 18, 187, 338, 54, 20, Cream, true);

        AddRect(card, 17, 247, 340, 36, new Color(.32f, .23f, .12f), accent);
        Label(card, offField ? "选择并生效" : trial ? "试用并召唤" : "选择并召唤", 17, 247, 340, 36, 20, Cream);
        card.onClick.Add(() =>
        {
            if (!mainBase.TrySummon(hero, out string failure)) status.text = failure;
            else if (offField) ShowArrival(hero);
        });
    }

    private void ShowArrival(TroopDefinition hero)
    {
        overlay.touchable = false;
        shade.visible = panel.visible = false;
        arrival = new GComponent { name = "HeroArrival", touchable = false };
        arrival.SetSize(460, 240);
        overlay.AddChild(arrival);
        var ribbon = new GComponent { touchable = false };
        arrival.AddChild(ribbon);
        AddRect(ribbon, 28, 127, 404, 82, new Color(.14f, .095f, .15f, .94f), Gold);
        var figure = new GLoader { texture = texture(hero.HeroRule.Icon), fill = FillType.Scale,
            align = AlignType.Center, verticalAlign = VertAlignType.Bottom, touchable = false };
        ribbon.AddChild(figure);
        figure.SetXY(145, -12);
        figure.SetSize(170, 145);
        Label(ribbon, hero.DisplayName, 32, 129, 396, 43, 32, Cream);
        Label(ribbon, "英雄规则已生效", 32, 171, 396, 28, 19, Gold);
        arrivalMotion = GTween.To(0f, 1f, 1.45f).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t =>
            {
                float p = t.value.x;
                float rise = Mathf.SmoothStep(0f, 1f, p / .23f);
                ribbon.y = 36f * (1f - rise);
                ribbon.alpha = rise * Mathf.Clamp01((1f - p) / .23f);
            }).OnComplete(() => arrivalMotion = null);
    }

    private static GGraph AddRect(GComponent parent, float x, float y, float width, float height, Color fill, Color border)
    {
        var graph = new GGraph { touchable = false };
        graph.DrawRect(width, height, 1, border, fill);
        graph.SetXY(x, y);
        parent.AddChild(graph);
        return graph;
    }

    private static GTextField Label(GComponent parent, string text, float x, float y, float width, float height,
        int size, Color color, bool wrap = false)
    {
        var label = new GTextField
        {
            align = AlignType.Center, verticalAlign = VertAlignType.Middle,
            autoSize = AutoSizeType.Shrink, touchable = false, singleLine = !wrap
        };
        label.textFormat = new TextFormat { font = "Noto Sans SC Medium", size = size, color = color };
        label.SetXY(x, y);
        label.SetSize(width, height);
        label.text = text;
        parent.AddChild(label);
        return label;
    }

    public void Dispose()
    {
        if (IsOpen) MainBaseHeroSummoning.CancelSelection();
        arrivalMotion?.Kill(false);
        overlay.Dispose();
    }
}
