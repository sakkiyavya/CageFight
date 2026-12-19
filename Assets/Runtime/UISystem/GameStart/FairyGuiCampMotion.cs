using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>MenuPage owns navigation. Animate the fitted board and its children as one unit.</summary>
internal sealed class FairyGuiCampMotion
{
    readonly GComponent root, help;
    readonly GObject weaponButton;
    readonly Vector2 weaponPoint, weaponPivot;
    readonly StageSelectClickEffect taps;
    readonly GLoader paper;
    readonly GGraph edge = new GGraph { touchable = false };
    readonly GGraph[] strokes = new GGraph[3], tips = new GGraph[3];
    internal readonly GGraph Shade = new GGraph { name = "CampShade", touchable = false };
    internal readonly FairyGuiCampRewards Rewards;
    internal readonly FairyGuiLoadoutMotion Loadout = new FairyGuiLoadoutMotion();
    internal readonly FairyGuiWorkshopMotion Workshop = new FairyGuiWorkshopMotion();
    GComponent board;
    GObject title;
    Vector2 origin, scale;
    float titleY, started, exit, exitFrom;
    bool closing, settled;

    internal FairyGuiCampMotion(GComponent root)
    {
        this.root = root;
        // The editor keeps this navigation button on MenuMain, beside EngineerPage.
        weaponButton = root.GetChild("OpenEngineerWeapons");
        if (weaponButton != null && root.GetChild("EngineerPage") is GComponent engineer)
        {
            weaponPivot = weaponButton.pivotAsAnchor ? Vector2.zero : Vector2.Scale(weaponButton.size, weaponButton.pivot);
            weaponPoint = weaponButton.xy + weaponPivot - engineer.xy;
        }
        Shade.DrawRect(root.width, root.height, 0, Color.clear, new Color(.025f, .014f, .01f, .66f));
        Shade.visible = false;
        foreach (var child in root.GetChildren())
        {
            if (!(child is GComponent page) || !Owns(page)) continue;
            // Use the stationary menu backdrop while a fitted board moves.
            var scrim = FairyGuiLoadoutMotion.Scrim(page) ?? FairyGuiWorkshopMotion.Scrim(page);
            if (scrim != null) scrim.visible = false;
            page.SetPivot(.5f, .5f, false);
            page.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
            page.onRemovedFromStage.Add(() => { if (board == page) Restore(); });
        }
        // MenuMain also has editor-preview copies. Only the controls inside the moving boards
        // should receive events; otherwise a second close button stays at the resting position.
        foreach (string name in new[] { "CloseSettings", "ReturnSettings", "OpenHelpButton",
            "CloseDailyLogin", "CloseSidebar", "CloseMine", "ReturnHelpAction0" })
            if (root.GetChild(name) is GObject copy) copy.visible = false;

        var settings = root.GetChild("SettingsPage").asCom;
        BindSwitch(settings.GetChild("MusicToggle").asButton);
        BindSwitch(settings.GetChild("SoundToggle").asButton);
        var sidebar = root.GetChild("SidebarPage").asCom;
        // The illustrated footer already carries the sidebar instruction.
        sidebar.GetChild("Text__TMP__4").visible = false;
        PrepareSidebar(sidebar);
        help = root.GetChild("HelpPage").asCom;
        paper = help.GetChild("Visual0").asLoader;
        edge.DrawRect(12, paper.height - 48, 2, new Color(.34f,.17f,.05f), new Color(.89f,.72f,.45f));
        help.AddChildAt(edge, 1);
        for (int i = 0; i < 3; i++)
        {
            var line = strokes[i] = new GGraph { touchable = false };
            line.DrawPolygon(150, 8, new[] { new Vector2(0, 4), new Vector2(150, 0),
                new Vector2(134, 5), new Vector2(9, 8) }, new Color(.53f, .2f, .08f));
            line.SetXY(paper.x + 122 + 282 * i, paper.y + 184);
            help.AddChild(line);
            tips[i] = StageSelectClickEffect.Spark(help, 28, new Color(1, .87f, .38f));
        }
        Rewards = new FairyGuiCampRewards(root);
        var pages = root.GetController("MenuPage");
        taps = new StageSelectClickEffect(root, () => pages.selectedIndex == 0 || board != null);
    }

    bool Owns(GComponent page) => page.parent == root && (page.name == "SettingsPage" ||
        page.name == "HelpPage" || page.name == "MinePage" || page.name == "DailyLoginPage" || page.name == "SidebarPage" ||
        FairyGuiLoadoutMotion.Scrim(page) != null || FairyGuiWorkshopMotion.Scrim(page) != null);

    internal static float Spring(float t)
    {
        float u = Clamp01(t) - 1;
        return 1 + u * u * (2.55f * u + 1.55f);
    }

    static void PrepareSidebar(GComponent sidebar)
    {
        foreach (string name in new[] { "Text__TMP__1", "Text__TMP___1__2" })
        {
            var amount = sidebar.GetChild(name).asTextField;
            var format = amount.textFormat;
            format.color = new Color(1, .92f, .73f);
            amount.textFormat = format;
            amount.y -= 6;
        }
        // 原贴图自带固定文案。沿用它的设计位置与热区，按复访状态绘制动作。
        if (!(sidebar.GetChild("OK_3") is GImage art)) return;
        var button = new GButton { name = art.name, opaque = true, size = art.size, xy = art.xy };
        sidebar.AddChildAt(button, sidebar.GetChildIndex(art));
        art.Dispose();
        void Plate(int inset, int bottom, Color color)
        {
            var plate = new GGraph { touchable = false };
            plate.DrawRoundRect(button.width - 2 * inset, button.height - bottom - inset,
                color, new float[] { 16, 16, 16, 16 });
            plate.SetXY(inset, inset);
            button.AddChild(plate);
        }
        Plate(0, 0, new Color32(99, 49, 15, 255));
        Plate(3, 7, new Color32(254, 218, 122, 255));
        Plate(6, 10, new Color32(246, 174, 57, 255));
        var label = new GTextField { name = "SidebarAction", touchable = false, singleLine = true,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle, autoSize = AutoSizeType.Shrink };
        var style = label.textFormat;
        style.font = "Noto Sans SC Medium";
        style.color = new Color32(80, 39, 12, 255);
        style.size = 25;
        label.textFormat = style;
        label.SetXY(8, 0);
        label.SetSize(button.width - 16, button.height - 4);
        label.text = "去首页侧边栏";
        button.AddChild(label);
        button.SetPivot(.5f, .5f, false);
        button.onTouchBegin.Add(context => { context.CaptureTouch(); button.SetScale(.93f, .93f); });
        button.onTouchEnd.Add(() => button.SetScale(1, 1));
        button.onRemovedFromStage.Add(() => button.SetScale(1, 1));
    }

    static void BindSwitch(GButton button)
    {
        var track = new GGraph { touchable = false, visible = false };
        var knob = new GGraph { touchable = false, visible = false };
        track.DrawRoundRect(140, 58, Color.white, new float[] { 29, 29, 29, 29 });
        track.SetXY(5, 5);
        knob.SetSize(64, 64);
        ((Shape)knob.displayObject).DrawEllipse(5, new Color(1,.88f,.7f), new Color(.14f,.06f,0),
            new Color(1,.88f,.7f), 0, 360);
        knob.SetPivot(.5f, .5f, true);
        button.AddChild(track);
        button.AddChild(knob);
        void Stop()
        {
            GTween.Kill(knob);
            track.visible = knob.visible = false;
        }
        button.onRemovedFromStage.Add(Stop);
        button.onClick.Add(() =>
        {
            float from = knob.visible ? knob.x : button.selected ? 35 : 115;
            Stop();
            track.visible = knob.visible = true;
            track.color = button.selected ? new Color(.45f,.5f,.2f) : new Color(.54f,.25f,.15f);
            knob.SetXY(from, 34);
            GTween.To(from, button.selected ? 115 : 35, .23f).SetTarget(knob)
                .SetEase(EaseType.BackOut).SetIgnoreEngineTimeScale(true)
                .OnUpdate(t => knob.x = t.value.x).OnComplete(() => track.visible = knob.visible = false);
        });
    }

    internal bool Enter(GComponent page, bool sharedFrame)
    {
        if (!Owns(page)) return false;
        Restore();
        board = page;
        title = board.GetChild("Title") ?? board.GetChild("MineTitle");
        titleY = title?.y ?? 0;
        started = Time.unscaledTime;
        // Section changes keep the workshop frame in its settled pose.
        if (sharedFrame) started -= .5f;
        Workshop.Enter(page, sharedFrame);
        Loadout.Enter(page);
        settled = closing = false;
        Shade.visible = true;
        LayoutChanged();
        return true;
    }

    internal void LayoutChanged()
    {
        if (board == null) return;
        origin = board.xy;
        scale = board.scale;
        if (closing) ExitPose(exit);
        else EnterPose(Time.unscaledTime - started);
    }

    internal void Tick()
    {
        taps.Tick();
        if (board != null && !closing && !settled) EnterPose(Time.unscaledTime - started);
        if (!closing) Loadout.Tick();
        Rewards.Tick();
    }

    void EnterPose(float time)
    {
        Shade.alpha = Clamp01(time / .17f);
        float remaining = Loadout.HasScroll ? 0 : 1 - Spring(time / .41f);
        board.scale = scale * (1 - .27f * remaining);
        board.y = origin.y + 108 * scale.y * remaining;
        board.rotation = -1.9f * remaining;
        board.alpha = Clamp01(time / .16f);
        FollowEngineer();
        if (title != null)
        {
            title.y = titleY + 42 * (1 - Spring((time - .09f) / .36f));
            title.alpha = Clamp01((time - .09f) / .17f);
        }
        if (board == help) Unroll(time);
        settled = time >= (board == help ? 1.42f : .46f);
    }

    void FollowEngineer()
    {
        if (board.name != "EngineerPage" || weaponButton == null || weaponButton.isDisposed) return;
        weaponButton.xy = board.TransformPoint(weaponPoint, root) - weaponPivot;
        weaponButton.scale = board.scale;
        weaponButton.rotation = board.rotation;
        weaponButton.alpha = board.alpha;
        weaponButton.touchable = board.touchable;
    }

    void Unroll(float time)
    {
        float reveal = 1 - Pow(1 - Clamp01(time / .6f), 2);
        paper.fillMethod = reveal < 1 ? FillMethod.Horizontal : FillMethod.None;
        paper.fillAmount = reveal;
        edge.visible = reveal < 1;
        edge.SetXY(paper.x + paper.width * reveal - 6, paper.y + 24);
        help.GetChild("Visual1").alpha = Clamp01((time - .43f) / .14f);
        for (int i = 0; i < strokes.Length; i++)
        {
            float p = Clamp01((time - .48f - .31f * i) / .31f);
            var line = strokes[i];
            line.scaleX = 1 - (1 - p) * (1 - p);
            tips[i].SetXY(line.x + line.actualWidth, line.y + 3);
            tips[i].alpha = Max(0, Sin(PI * p));
        }
    }

    internal bool BeginExit(GComponent page)
    {
        if (page != board) return false;
        closing = true;
        exit = 0;
        if (Loadout.HasScroll) Loadout.RollBack(0);
        exitFrom = 1 - Spring((Time.unscaledTime - started) / .41f);
        return true;
    }

    internal void ExitPose(float p)
    {
        if (board == null) return;
        exit = p;
        if (Loadout.HasScroll) { Loadout.RollBack(p); Shade.alpha = board.alpha; return; }
        float from = exitFrom * (1 - p);
        board.scale = scale * (1 - .27f * from - .16f * p);
        board.y = origin.y + (108 * from + 72 * p) * scale.y;
        board.rotation = -1.9f * from + 1.5f * p;
        FollowEngineer();
        Shade.alpha = board.alpha;
    }

    internal float MineFill(bool diamond) => board?.name != "MinePage" ? 1 :
        1 - Pow(1 - Clamp01((Time.unscaledTime - started - (diamond ? .33f : .24f)) / .53f), 3);

    void Restore()
    {
        Loadout.Reset();
        Workshop.Reset();
        // Unity can tear down the stage transforms before the presenter on application exit.
        if (FairyGuiMotion.IsAlive(board))
        {
            board.xy = origin;
            board.scale = scale;
            board.rotation = 0;
            board.alpha = 1;
            FollowEngineer();
            if (title != null) { title.y = titleY; title.alpha = 1; }
        }
        board = null;
        if (FairyGuiMotion.IsAlive(Shade)) Shade.visible = false;
    }

    internal void Reset()
    {
        Restore();
        if (FairyGuiMotion.IsAlive(root)) taps.Clear();
        Rewards.Reset();
    }
}
