using System;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;
using StageType = UserGlobalInfo.StageType;

/// <summary>Opening callouts live on the BattleHUD timeline, including the authored BattleTimer.</summary>
internal sealed class BattleOpening : IDisposable
{
    const string Path = "FairyGUI/BattleOpening/";
    const string Digits = "BattleInkDigits";
    const float ObjectiveHold = 1.65f, EnemyStart = ObjectiveHold + .72f;
    const float EnemyHold = 1.5f, End = EnemyStart + EnemyHold + .67f;
    static readonly Color Cream = new Color32(255, 235, 194, 255);
    static readonly Color Red = new Color32(239, 61, 25, 255);

    readonly StageGoalTracker goal;
    readonly BitmapFont font;
    readonly GTextField timer, condition, title, level, attack, defense, divider;
    readonly GComponent clock, enemy, caption;
    readonly GImage clockInk, glass, underline, captionInk, enemyInk, enemyEmblem, burst;
    readonly NTexture catEmblem;
    readonly BattleInkTrail trail;
    readonly GGraph dim;
    readonly bool timed;
    readonly string fullAttack, fullDefense, shortAttack, shortDefense;
    readonly float started = Time.time;
    int lastSeconds = -1;
    float age;
    Rect lastArea;
    float lastHeaderRight;
    bool lastCancel, settled;

    internal BattleOpening(GComponent view, GTextField timer, StageGoalTracker goal)
    {
        this.timer = timer;
        this.goal = goal;
        var stage = goal ? goal.ActiveStage : null;
        if (!stage) return; // The standalone HUD preview has no match.
        // The doctor calls out the same objective in the first playable lesson.
        var player = UserGlobalInfo.Instance;
        if (stage.stageId == 1 && MenuLessons.NewPlayer(player) &&
            !GlobalRuleManager.IsMasterMode && !player.Learned(Lesson.SkipFirstBattle | Lesson.FirstSquad))
            age = End;
        timed = goal.HasCountdown;
        string objective = Objective(stage.stageType, timed, goal.HasEnemyBase);
        int bonus = GlobalRuleManager.EnemyLevelBonus;
        int atk = Max(1, stage.enemyAttackMagicLevel + bonus);
        int def = Max(1, stage.enemyDefenseMagicLevel + bonus);
        fullAttack = $"攻神像 {atk}";
        fullDefense = $"防神像 {def}";
        shortAttack = $"攻 {atk}";
        shortDefense = $"防 {def}";

        var art = new NTexture(Resources.Load<Texture2D>(Path + "Ink")) { destroyMethod = DestroyMethod.None };
        font = CreateFont(art);
        FontManager.RegisterFont(font);
        var layer = new GComponent { name = "BattleOpening", touchable = false };
        view.AddChildAt(layer, view.GetChildIndex(timer));
        dim = new GGraph { touchable = false };
        dim.DrawRect(1, 1, 0, Color.clear, new Color32(7, 5, 9, 54));
        layer.AddChild(dim);
        trail = new BattleInkTrail(layer);
        burst = Image(layer, art, new Rect(514, 720, 508, 300));
        var stroke = new Rect(0, 258, 1024, 257);
        clock = Group(layer, "BattleObjectivePlate");
        clockInk = Image(clock, art, stroke);
        glass = Image(clock, art, new Rect(256, 658, 256, 252));
        glass.visible = timed;
        caption = Group(layer, "VictoryCondition");
        captionInk = Image(caption, art, new Rect(0, 518, 1024, 138));
        condition = Label(caption, "BattleObjective", objective, 45, 790, 74);
        underline = Image(caption, art, new Rect(514, 658, 508, 59));
        underline.SetSize(265, 31);
        underline.SetXY((objective.Length - 4) * 22, 27);
        caption.visible = timed;
        timer.SetPivot(.5f, .5f, true);
        timer.singleLine = true;
        timer.autoSize = AutoSizeType.Shrink;
        timer.textFormat = Format(timed ? 143 : 66, timed);
        if (!timed) timer.text = objective;

        enemy = Group(layer, "BattleEnemyLevels");
        enemyInk = Image(enemy, art, stroke);
        var cat = stage.chapterId == StageProgression.CatChapter
            ? Resources.Load<Texture2D>(Path + "CatEmblem") : null;
        if (cat)
        {
            catEmblem = new NTexture(cat) { destroyMethod = DestroyMethod.None };
            enemyEmblem = Attach(enemy, new GImage { texture = catEmblem });
        }
        else
            enemyEmblem = Image(enemy, art, new Rect(0, 658, 256, 252));
        enemyEmblem.name = "EnemyEmblem";
        title = Label(enemy, "EnemyTotalLevel", "敌方总等级", 66, 356, 98);
        title.SetXY(-59, -30);
        level = Label(enemy, "Level", $"Lv.{LevelScale.WithBonus(stage.EnemyTotalLevel, bonus)}", 99, 350, 142, true);
        attack = Label(enemy, "AttackIdol", fullAttack, 43, 257, 73);
        defense = Label(enemy, "DefenseIdol", fullDefense, 43, 257, 73);
        divider = Label(enemy, "Divider", "/", 43, 52, 73);
    }

    internal static string Objective(StageType type, bool timed, bool hasEnemyBase)
    {
        switch (type)
        {
            case StageType.Boss:
                return hasEnemyBase ? "击败首领或击破敌营" : "击败敌方首领";
            case StageType.Defense when timed:
                return hasEnemyBase ? "坚守至倒计时结束，或击破敌营" : "坚守至倒计时结束";
            case StageType.Attack when timed:
                return "在倒计时结束前击破敌营";
            default:
                // An untimed defensive stage has no survival timeout to win by.
                return "击破敌方大本营";
        }
    }

    // The ink sheet has two rows of 128px cells. Advance differs for punctuation.
    static BitmapFont CreateFont(NTexture atlas)
    {
        var result = new BitmapFont { name = Digits, size = 100, resizable = true,
            mainTexture = atlas, shader = ShaderConfig.imageShader };
        const string chars = "0123456789:Lv.";
        for (int i = 0; i < chars.Length; i++)
        {
            char ch = chars[i];
            int advance = ch == ':' || ch == '.' ? 32 : ch == 'L' ? 66 : ch == 'v' ? 61 : 73;
            var glyph = new BitmapFont.BMGlyph { x = advance * .5f - 63, y = -13,
                width = 126, height = 126, advance = advance, lineHeight = 100 };
            var cell = new NTexture(atlas, new Rect(i % 8 * 128 + 1, i / 8 * 128 + 1, 126, 126), false);
            cell.GetUV(glyph.uv);
            result.AddChar(ch, glyph);
        }
        return result;
    }

    static TextFormat Format(int size, bool digits) => new TextFormat
    {
        font = digits ? Digits : "Noto Sans SC Medium", size = size, align = AlignType.Center,
        color = Cream, outline = digits ? 0 : .045f, outlineColor = Color.black
    };

    static T Attach<T>(GComponent parent, T node) where T : GObject
    {
        node.touchable = false;
        node.SetPivot(.5f, .5f, true);
        parent.AddChild(node);
        return node;
    }

    static GComponent Group(GComponent parent, string name) =>
        Attach(parent, new GComponent { name = name });

    static GImage Image(GComponent parent, NTexture art, Rect rect)
    {
        var image = Attach(parent, new GImage { texture = new NTexture(art, rect, false) });
        image.size = rect.size;
        return image;
    }

    static GTextField Label(GComponent parent, string name, string value, int size, int w, int h, bool digits = false)
    {
        var label = Attach(parent, new GTextField { name = name, autoSize = AutoSizeType.Shrink,
            verticalAlign = VertAlignType.Middle, singleLine = true, textFormat = Format(size, digits) });
        label.SetSize(w, h);
        label.text = value;
        if (digits) label.color = Red;
        return label;
    }

    static void Reveal(GImage brush, float fraction)
    {
        brush.fillMethod = FillMethod.Horizontal;
        brush.fillAmount = Clamp01(fraction);
    }

    internal static void Cue(string name)
    {
        var audio = AudioManager.Instance;
        if (!audio) return;
        var clip = Resources.Load<AudioClip>(Path + name);
        if (clip) audio.PlayEffectClip(clip, 32, audio.MainCamera ? audio.MainCamera.transform : null);
    }

    public void Dispose()
    {
        if (font == null) return;
        FontManager.UnregisterFont(font);
        catEmblem?.Dispose();
        font.mainTexture.Dispose();
    }

    static float Ease(float t) => SmoothStep(0, 1, t);
    static float Sweep(float t) => 1 - Pow(1 - Clamp01(t), 3);
    static float Pop(float t)
    {
        float z = Clamp01(t) - 1;
        return 1 + z * z * (2.6f * z + 1.6f);
    }

    internal bool Settled => settled || font == null;

    internal void Update(Rect area, float scale, Vector2 home, float headerRight, bool blocked, bool cancelVisible, float delta)
    {
        if (scale <= 0) return;
        if (font == null || timed)
        {
            int seconds = Max(0, CeilToInt(goal && goal.HasCountdown ? goal.RemainingSeconds : Time.time - started));
            if (seconds != lastSeconds)
            {
                lastSeconds = seconds;
                timer.text = $"{seconds / 60:00}:{seconds % 60:00}";
            }
        }
        if (font == null || (settled && area == lastArea && headerRight == lastHeaderRight && cancelVisible == lastCancel)) return;
        lastArea = area;
        lastHeaderRight = headerRight;
        lastCancel = cancelVisible;
        if (!blocked && age < End)
        {
            float previous = age;
            age = Min(End, age + Min(delta, .1f));
            if (previous == 0 && age > 0) Cue("Objective");
            if (previous < ObjectiveHold + .1f && age >= ObjectiveHold + .1f) Cue("Lift");
            if (previous < EnemyStart && age >= EnemyStart) Cue("Enemy");
            if (previous < EnemyStart + EnemyHold + .1f && age >= EnemyStart + EnemyHold + .1f) Cue("Dock");
        }
        settled = age >= End;
        bool showing = !blocked && !settled;
        clock.visible = timer.visible = !blocked || age >= EnemyStart;
        caption.visible = showing && timed && age < EnemyStart;
        enemy.visible = age >= EnemyStart && (!blocked || settled);
        dim.visible = showing;
        if (showing)
        {
            dim.SetSize(timer.parent.width, timer.parent.height);
            dim.alpha = Ease(age / .16f) * (1 - Ease((age - End + .52f) / .52f));
        }
        burst.visible = false;
        trail.Hide();

        // Reserve space for the coin plate on the left and the aiming cancel target on the right.
        home.y = Max(home.y, area.yMin + 70 * scale);
        float room = (headerRight - home.x) / scale;
        const float clockEdge = 186f, badgeWidth = 990f;
        float enemyScale = Min(.61f, (room - clockEdge - 14) / badgeWidth);
        float badgeRight = clockEdge + badgeWidth * enemyScale;
        Vector2 slot = home + Vector2.right * ((clockEdge + badgeRight) * .5f * scale);
        if (enemyScale <= 0 || (cancelVisible && (area.xMax - home.x) / scale - badgeRight < 326)) enemy.visible = false;
        if (clock.visible)
        {
            // LayoutViewport reapplies authored sizes after a safe-area change.
            timer.SetSize(timed ? 560 : 755, 185);
            int fontSize = timed ? 143 : 66;
            if (timer.textFormat.size != fontSize) timer.textFormat = Format(fontSize, timed);
            var start = new Vector2(area.center.x, area.yMin + area.height * (timed ? .35f : .42f));
            float move = age - ObjectiveHold;
            float p = Fly(clock, start, home, move, scale, .414f, false);
            ShowObjective(move, p);
            if (age < EnemyStart) Impact(start, home, age, move, scale, false);
        }
        if (enemy.visible)
        {
            float t = age - EnemyStart, move = t - EnemyHold;
            var start = new Vector2(area.center.x, area.yMin + area.height * .42f);
            float p = Fly(enemy, start, slot, move, scale, enemyScale, true);
            ShowEnemy(t, p);
            if (!settled) Impact(start, slot, t, move, scale, true);
        }
    }

    float Fly(GComponent group, Vector2 start, Vector2 home, float time, float scale, float final, bool isEnemy)
    {
        float p = BattleInkTrail.Progress(time);
        float bend = Sin(PI * p);
        float pull = Ease(time / .105f) * (1 - p);
        float rebound = Clamp01((time - .505f) / .165f);
        float bounce = Sin(PI * rebound) * (1 - rebound);
        float size = (Lerp(1, final, p) + pull * .064f - .073f * bend + .034f * bounce) * scale;
        group.xy = BattleInkTrail.Point(start, home, scale, isEnemy, p, pull, bounce);
        group.SetScale(size, size);
        group.rotation = (isEnemy ? -2 : -1.4f) + (isEnemy ? -19 : 12) * bend + (isEnemy ? 5 : -6) * pull + 2 * bounce;
        if (!settled && time > .145f && time < .67f) trail.Show(start, home, scale, isEnemy, time);
        return p;
    }

    void ShowObjective(float move, float p)
    {
        float show = Pop((age - .06f) / .215f);
        clockInk.SetSize(Lerp(timed ? 885 : 1024, 795, p), timed ? 238 : 190);
        Reveal(clockInk, Sweep(age / .3f));
        if (timed)
        {
            float size = 201 * Pop(age / .205f);
            glass.SetSize(size, size);
            glass.SetXY(-244, 0);
            glass.rotation = -11 + 108 * (1 - Ease(age / .275f)) + 3 * Sin(Min(age, EnemyStart) * 4);
        }
        timer.xy = clock.xy + (Vector2)(Quaternion.Euler(0, 0, clock.rotation) *
            new Vector3(timed ? 94 * clock.scaleX : 0, 0));
        timer.rotation = clock.rotation - (timed ? 2 : 0);
        timer.alpha = Ease((age - .06f) / .115f);
        timer.SetScale(show * clock.scaleX, show * clock.scaleY);
        if (!caption.visible) return;
        float fade = 1 - Ease((move + .08f) / .14f);
        float wipe = Sweep((age - .2f) / .36f);
        caption.SetScale(clock.scaleX, clock.scaleY);
        caption.SetXY(lastArea.center.x, lastArea.yMin + lastArea.height * .35f +
            (135 + 10 * (1 - fade) + 16 * (1 - wipe)) * clock.scaleX);
        caption.rotation = -.8f;
        caption.alpha = fade;
        Reveal(captionInk, wipe);
        condition.alpha = Ease((age - .25f) / .14f);
        Reveal(underline, Sweep((age - .41f) / .24f));
    }

    void ShowEnemy(float t, float p)
    {
        float intro = Pop(t / .218f), pin = Ease((p - .48f) / .52f);
        enemy.rotation += 8 * (1 - Ease(t / .18f));
        enemyInk.SetSize(Lerp(1112, 990, pin), Lerp(300, 145, pin));
        Reveal(enemyInk, Sweep(t / .31f));
        float icon = intro * Lerp(241, 164, Ease(p / .65f));
        enemyEmblem.SetSize(icon, icon);
        enemyEmblem.SetXY(Lerp(-344, -336, pin), 0);
        enemyEmblem.rotation = -9 + 8 * pin + 17 * (1 - intro);
        title.alpha = Ease((t - .09f) / .13f) * (1 - Ease((p - .02f) / .21f));
        level.SetXY(Lerp(279, -131, Ease((p - .06f) / .56f)), Lerp(-24, 0, pin));
        float z = Pop((t - .18f) / .202f) * Lerp(1, .69f, p);
        level.SetScale(z, z);
        level.rotation = -3;
        float x = Lerp(4, 182, Ease((p - .30f) / .47f));
        float y = Lerp(73, 0, pin);
        float gap = Lerp(141, 100, pin);
        attack.SetXY(x - gap, y);
        defense.SetXY(x + gap, y);
        divider.SetXY(x, y);
        attack.alpha = defense.alpha = divider.alpha = Ease((t - .24f) / .14f);
        attack.text = p < .5f ? fullAttack : shortAttack;
        defense.text = p < .5f ? fullDefense : shortDefense;
        // Leave room for three-digit levels in the compact row.
        attack.width = defense.width = p < .5f ? 247 : 168;
    }

    void Impact(Vector2 start, Vector2 home, float t, float move, float scale, bool isEnemy)
    {
        bool landing = move >= .49f;
        float phase = landing ? (move - .45f) / .22f : (t - .05f) / .32f;
        if (phase <= 0 || phase >= 1) return;
        burst.visible = true;
        burst.xy = landing ? home : start;
        float size = scale * (landing ? .82f : 1.86f) * (isEnemy ? 1.23f : 1) * (.7f + .52f * Sweep(phase));
        burst.SetScale(size, size);
        burst.alpha = Sin(PI * phase);
    }
}
