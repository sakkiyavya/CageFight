using System;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;
using Entry = GlobalRuleIndicator.DisplayEntry;

/// <summary>墨刷、标题和角色独立运动，所有坐标基于 1536 × 748 的战斗画面。</summary>
internal sealed class BattleRuleBanner : IDisposable
{
    const string Path = "FairyGUI/BattleOpening/";
    static readonly Color Cream = new Color32(255, 237, 192, 255);
    readonly GComponent overlay = new GComponent { name = "BattleRuleIntro", sortingOrder = 10002 };
    readonly GComponent board, copy, face;
    readonly GGraph dim;
    readonly GImage ink, title, underline, portrait, prop;
    readonly GImage[] coins, echoes;
    readonly GTextField number, prompt, slow, fast;
    readonly NTexture strokes, titles;
    readonly BattleRuleMotion behind, front;
    readonly GlobalRuleIndicator source;
    readonly bool hero, negative;
    readonly string id;
    float age, exit = -1;

    public BattleRuleBanner(Entry entry, BattleRulePresentation.Card card, NTexture picture,
        NTexture accessory, NTexture coin, GlobalRuleIndicator source)
    {
        id = entry.id;
        this.source = source;
        hero = entry.isHero;
        negative = entry.category == GlobalRuleCategory.Negative;
        overlay.touchable = overlay.opaque = !hero;
        if (!hero) overlay.onClick.Add(Continue);
        dim = new GGraph { touchable = false };
        dim.DrawRect(1, 1, 0, Color.clear, new Color32(8, 5, 12, 117));
        overlay.AddChild(dim);
        board = Group(overlay, "RuleCanvas");
        board.SetSize(1536, 748);
        strokes = new NTexture(Resources.Load<Texture2D>(Path + "Ink")) { destroyMethod = DestroyMethod.None };
        titles = new NTexture(Resources.Load<Texture2D>(Path + "RuleTitles")) { destroyMethod = DestroyMethod.None };
        ink = Image(board, new NTexture(strokes, new Rect(0, 258, 1024, 257), false), 792, 343, 990, 318);
        ink.rotation = -1.8f;
        ink.fillMethod = FillMethod.Horizontal;

        string category;
        Color accent;
        switch (entry.category)
        {
            case GlobalRuleCategory.Hero: category = "英雄规则"; accent = new Color32(197,146,255,255); break;
            case GlobalRuleCategory.Negative: category = "负面规则"; accent = new Color32(255,117,94,255); break;
            case GlobalRuleCategory.Friendly: category = "友好规则"; accent = new Color32(113,234,197,255); break;
            default: category = "中立规则"; accent = new Color32(255,189,65,255); break;
        }
        behind = new BattleRuleMotion(board, entry, accent, false);
        if (id == "allRunSpeed" || id == "mixedTroopSize" || id == "nianGaoSpellEcho")
            echoes = new[] { Figure(board, picture), Figure(board, picture) };

        face = Group(board, "RulePortrait");
        portrait = Figure(face, picture);
        if (accessory != null)
        {
            float k = (id == "blackMarket" ? 94 : 146) / (float)Max(accessory.width, accessory.height);
            prop = Image(face, accessory, 73, 64, k * accessory.width, k * accessory.height);
        }
        if (id == "enemyStartingIncome" || id == "strengthen1" || id == "spaceMouseIncome")
        {
            coins = new GImage[6];
            for (int i = 0; i < coins.Length; i++) coins[i] = Image(board, coin, 0, 0, 34, 31);
        }
        if (id == "trainingShuffle")
        {
            slow = Label(board, "-25%", 411, 445, 113, 44, 30, new Color32(145,221,255,255));
            fast = Label(board, "+25%", 586, 445, 113, 44, 30, new Color32(255,147,92,255));
        }
        copy = Group(board, "RuleText");
        Label(copy, category, 737, 222, 168, 46, 27, new Color32(29,17,11,255)).rotation = -1.4f;
        var region = new Rect(card.tile % 2 * 512, card.tile / 2 * 96, 512, 96);
        title = Image(copy, new NTexture(titles, region, false), 912, 279, 512, 96);
        title.fillMethod = FillMethod.Horizontal;
        int bar = card.tile == 16 ? 454 : Min(475, 33 + (card.tile == 5 ? 450 :
            card.tile == 8 || card.tile == 9 || card.tile == 14 ? 432 :
            card.tile == 17 || card.tile == 18 ? 144 : 288));
        underline = Image(copy, new NTexture(strokes, new Rect(514, 658, 508, 59), false), 647 + bar * .5f, 322, bar, 23);
        underline.fillMethod = FillMethod.Horizontal;
        Label(copy, card.caption, 825, 358, 342, 60, 34, Cream).align = AlignType.Left;
        number = Label(copy, card.value, 1079, 355, 176, 78, 58, accent);
        number.name = "RuleValue";
        number.rotation = -3;
        Label(copy, card.note, 912, 410, 512, 49, 26, Cream).align = AlignType.Left;
        prompt = Label(board, hero ? "英雄规则已生效" : "点击继续", 768, 522, 258, 55, 25, Cream);
        prompt.name = "AdvanceRule";
        front = new BattleRuleMotion(board, entry, accent, true);
        GRoot.inst.AddChild(overlay);
    }

    static T Add<T>(GComponent parent, T node, float x, float y, float w, float h) where T : GObject
    {
        node.touchable = false;
        node.SetPivot(.5f, .5f, true);
        node.SetSize(w, h);
        node.SetXY(x, y);
        parent.AddChild(node);
        return node;
    }

    static GComponent Group(GComponent parent, string name) =>
        Add(parent, new GComponent { name = name }, 0, 0, 0, 0);

    static GImage Image(GComponent parent, NTexture image, float x, float y, float w, float h) =>
        Add(parent, new GImage { texture = image }, x, y, w, h);

    static GImage Figure(GComponent parent, NTexture image)
    {
        float k = 280f / Max(image.width, image.height);
        return Image(parent, image, 0, 0, image.width * k, image.height * k);
    }

    static GTextField Label(GComponent parent, string text, float x, float y, float w, float h, int size, Color color)
    {
        var label = new GTextField { singleLine = true, autoSize = AutoSizeType.Shrink, verticalAlign = VertAlignType.Middle };
        label.textFormat = new TextFormat { font = "Noto Sans SC Medium", size = size, color = color,
            align = AlignType.Center, outline = color.r > .3f ? .04f : 0, outlineColor = Color.black };
        label.text = text;
        return Add(parent, label, x, y, w, h);
    }

    void Continue()
    {
        if (exit >= 0 || age < .3f) return;
        if (age < 1.4f) { age = 1.45f; return; }
        exit = 0;
        UIClickFeedback.PlaySound(source, ClickCue.Tab);
    }

    static float Phase(float t, float from, float to) => SmoothStep(0, 1, InverseLerp(from, to, t));
    static float Pop(float x)
    {
        float v = Clamp01(x) - 1;
        return 1 + v * v * (2.4f * v + 1.4f);
    }

    internal bool Tick(Rect area, GObject slot, float dt)
    {
        float last = age;
        age += dt;
        if (last < .25f && age >= .25f) BattleOpening.Cue("Lift");
        if (last < .55f && age >= .55f) BattleOpening.Cue(negative ? "Enemy" : "Objective");
        if (last < 1.06f && age >= 1.06f) BattleOpening.Cue("Dock");
        if (hero && exit < 0 && age >= 3.25f) exit = 0;
        if (exit >= 0)
        {
            if (exit < .1f && exit + dt >= .1f) BattleOpening.Cue("Lift");
            if (exit < .75f && exit + dt >= .75f) BattleOpening.Cue("Dock");
            exit += dt;
        }

        overlay.size = dim.size = GRoot.inst.size;
        float scale = Min(area.width / 1488, area.height / 720);
        board.xy = area.center;
        board.SetScale(scale, scale);
        Vector2 destination = (slot.LocalToRoot(slot.size * .5f, GRoot.inst) - area.center) / scale + board.size * .5f;
        float flight = Phase(exit, .14f, .815f);
        float fade = 1 - Phase(exit, .02f, .36f);
        dim.alpha = (hero ? .56f : 1) * Phase(age, .08f, .48f) * (1 - Phase(exit, .09f, .82f));
        ink.fillAmount = 1 - Pow(1 - InverseLerp(.28f, .76f, age), 3);
        ink.x = 792 - 109 * (1 - fade);
        ink.alpha = fade;
        copy.y = -32 * (1 - fade);
        copy.alpha = Phase(age, .53f, .83f) * fade;
        title.fillAmount = Phase(age, .64f, 1.02f);
        underline.fillAmount = Phase(age, .84f, 1.18f);
        number.alpha = Phase(age, 1, 1.21f);
        float punch = 1 + .43f * (1 - Pop((age - 1.03f) / .36f));
        number.SetScale(punch, punch);
        prompt.alpha = Phase(age, 1.39f, 1.65f) * (1 - Phase(exit, .01f, .18f)) * (.91f + .09f * Cos(age * 4));
        float enter = 1 - Pow(1 - InverseLerp(.44f, .94f, age), 3);
        float pop = Pop((age - .44f) / .5f);
        float bump = Phase(exit, 0, .15f) * (1 - Phase(exit, .15f, .4f));
        float zoom = (.69f + .31f * pop + .07f * bump) * Lerp(1, slot.width / (280 * scale), flight);
        face.xy = BattleRuleMotion.Flight(destination, flight) + new Vector2(-73, 23) * (1 - enter);
        face.SetScale(zoom, zoom);
        face.rotation = -11 * (1 - pop) - 9 * Sin(PI * flight);
        face.alpha = enter;
        float pulse = id == "enemyHpBoost" ? Max(0, Cos(age * 7)) * .038f : id == "mixedTroopSize" ? Sin(age * 4) * .086f : 0;
        portrait.SetScale(1 + pulse * fade, 1 + pulse * fade);
        if (prop != null)
        {
            float turn = id == "arenaBell" ? 18 * Sin((age - .61f) * 7.76f) * fade : 0;
            prop.rotation = turn;
            prop.x = 73 - turn;
            float s = Lerp(.83f * Pop((age - .68f) / .35f), 1, flight);
            prop.SetScale(s, s);
        }
        UpdateExtras(enter * fade);
        behind.Update(age, exit, destination);
        front.Update(age, exit, destination);
        return exit >= 1.08f;
    }

    void UpdateExtras(float alpha)
    {
        if (slow != null)
        {
            slow.alpha = alpha * (.79f + .21f * Cos(age * 5.2f));
            fast.alpha = alpha * (.79f - .21f * Cos(age * 5.2f));
        }
        if (echoes != null)
            for (int i = 0; i < echoes.Length; i++)
            {
                float u = Repeat((age - .61f - (i + 1) * (id == "nianGaoSpellEcho" ? .5f : .16f)) / 1.85f, 1);
                var echo = echoes[i];
                float s = id == "mixedTroopSize" ? .77f + .42f * u : .94f - .16f * u;
                echo.SetScale(s, s);
                echo.SetXY(500 + ((id == "allRunSpeed" || i == 0) ? -1 : 1) * (22 + 43 * u), 339 - u * 21);
                echo.alpha = alpha * .37f * (1 - u);
            }
        if (coins == null) return;
        for (int i = 0; i < coins.Length; i++)
        {
            float u = Repeat((age - .61f - .325f * i) / 1.95f, 1);
            float x = Cos(u * 2 * PI), y = Sin(u * 2 * PI);
            var coin = coins[i];
            if (id == "spaceMouseIncome") coin.SetXY(500 + 153 * x, 339 + 83 * y - 57 * x);
            else if (id == "enemyStartingIncome") coin.SetXY(Lerp(i % 2 == 1 ? 654 : 315, 418, u), Lerp(227, 395, u) - 68 * Sin(PI * u));
            else coin.SetXY(545 + (i % 2 == 1 ? 1 : -1) * u * (108 + 7 * i), 389 - (142 + i * 8) * Sin(PI * u) + 35 * u);
            coin.SetScale(.28f + .72f * Abs(Cos(u * 4 * PI)), 1);
            coin.alpha = alpha * Clamp01(3 * Sin(u * PI));
        }
    }

    public void Dispose()
    {
        overlay.Dispose();
        strokes.Dispose();
        titles.Dispose();
    }
}
