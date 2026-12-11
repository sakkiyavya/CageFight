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

        Sprite portrait = BookProgress.FindHeroEntry(hero.Id)?.ResolveHeroAvatar();
        if (!portrait && ResourceManager.Instance) portrait = ResourceManager.Instance.GetSprite(hero.IconKey);
        if (portrait)
        {
            var icon = new GLoader { name = "HeroBookAvatar", texture = texture(portrait), fill = FillType.Scale,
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
            else if (offField) ShowArrival(hero, portrait);
        });
    }

    private void ShowArrival(TroopDefinition hero, Sprite portrait)
    {
        overlay.touchable = false;
        shade.visible = panel.visible = false;
        arrival = new GComponent { name = "HeroRuleArrival", touchable = false };
        arrival.SetSize(536, 270);
        overlay.AddChild(arrival);
        var accent = hero.Id switch
        {
            "space_mouse" => new Color(.44f, .84f, 1f),
            "w73_angel_formula" => new Color(.83f, .69f, 1f),
            "gulu" => new Color(1f, .55f, .38f),
            _ => new Color(.69f, .96f, .78f)
        };

        GGraph outerRing = ArrivalRing(172, accent);
        GGraph innerRing = ArrivalRing(130, accent);
        var figure = new GLoader
        {
            texture = texture(hero.HeroRule.Icon), fill = FillType.Scale,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false
        };
        figure.SetSize(142, 142);
        figure.SetPivot(.5f, .5f, true);
        arrival.AddChild(figure);

        var sparks = new GGraph[6];
        for (int i = 0; i < sparks.Length; i++)
        {
            var spark = AddRect(arrival, 0, 0, i % 2 == 0 ? 7 : 4, i % 2 == 0 ? 7 : 4, accent, Color.clear);
            spark.SetPivot(.5f, .5f, true);
            spark.rotation = 45;
            sparks[i] = spark;
        }

        var ribbon = new GComponent { touchable = false };
        arrival.AddChild(ribbon);
        AddRect(ribbon, 28, 151, 480, 108, new Color(.11f, .082f, .075f, .95f), Gold);
        var portraitIcon = new GLoader
        {
            name = "HeroRuleBookAvatar", texture = portrait ? texture(portrait) : null, fill = FillType.Scale,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false
        };
        portraitIcon.SetXY(43, 177);
        portraitIcon.SetSize(56, 56);
        ribbon.AddChild(portraitIcon);
        AddRect(ribbon, 111, 192, 377, 1, new Color(accent.r, accent.g, accent.b, .55f), Color.clear);
        Label(ribbon, hero.DisplayName, 111, 153, 232, 38, 29, Cream).align = AlignType.Left;
        Label(ribbon, "英雄规则已生效", 346, 156, 142, 34, 18, accent).align = AlignType.Right;
        Label(ribbon, hero.HeroRule.Description, 111, 196, 377, 53, 21, Cream, true).align = AlignType.Left;

        const float duration = 3.25f;
        arrival.alpha = 0;
        arrivalMotion = GTween.To(0f, duration, duration).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t =>
            {
                float age = t.value.x;
                float unfold = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / .46f));
                float reveal = Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - .20f) / .36f));
                arrival.alpha = Mathf.Min(unfold, Mathf.Clamp01((duration - age) / .36f));
                float shift = hero.Id == "space_mouse" ? -43 : 34;
                float size = Mathf.Lerp(hero.Id == "gulu" ? .49f : .76f, 1, unfold);
                figure.SetXY(268, 79 + shift * (1 - unfold));
                figure.SetScale(size, size);
                ribbon.y = 22 * (1 - reveal);
                ribbon.alpha = reveal;
                outerRing.SetScale(.72f + unfold * .42f, .72f + unfold * .42f);
                outerRing.alpha = .56f * Mathf.Clamp01((1.6f - age) / 1.2f);
                innerRing.SetScale(.61f + unfold * .57f, .61f + unfold * .57f);
                innerRing.alpha = .70f * Mathf.Clamp01((1.15f - age) / .78f);
                for (int i = 0; i < sparks.Length; i++)
                {
                    float angle = i * (Mathf.PI / 3) + age * .42f;
                    float radius = 55 + 75 * Mathf.Clamp01(age / 1.4f);
                    sparks[i].SetXY(268 + Mathf.Cos(angle) * radius, 79 + Mathf.Sin(angle) * radius * .60f);
                    sparks[i].alpha = .85f * Mathf.Clamp01((1.64f - age) / 1.12f);
                }
            }).OnComplete(() => arrivalMotion = null);
    }

    private GGraph ArrivalRing(float size, Color color)
    {
        var ring = new GGraph { touchable = false };
        ring.SetSize(size, size);
        ring.SetPivot(.5f, .5f, true);
        ring.SetXY(268, 79);
        ((Shape)ring.displayObject).DrawEllipse(2f, Color.clear, color, Color.clear, 0, 360);
        arrival.AddChild(ring);
        return ring;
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
