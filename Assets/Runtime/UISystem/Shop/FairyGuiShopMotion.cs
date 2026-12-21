using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Presentation for Shop/CommonShell. CategoryTabs and HomeTabs still own navigation.</summary>
internal sealed class FairyGuiShopMotion : FairyGuiPanelEffects
{
    readonly GComponent shell;
    readonly Controller tabs;
    readonly GObject home, title;
    readonly GObject[] categories = new GObject[4];
    readonly float[] categoryX = new float[4];
    readonly float homeX, titleY;
    readonly GGraph marker;
    readonly Transition recruits, chests;
    internal float CounterOffset { get; private set; }

    internal FairyGuiShopMotion(GComponent view, GComponent shell)
    {
        this.shell = shell;
        tabs = shell.GetController("CategoryTabs");
        home = shell.GetChild("HomeTabBar");
        title = shell.GetChild("TitleSign");
        homeX = home.x;
        titleY = title.y;
        title.SetPivot(.5f, 0);
        for (int i = 0; i < categories.Length; i++)
        {
            categories[i] = shell.GetChild("Category" + (i + 1));
            categoryX[i] = categories[i].x;
        }

        // Generic entrance tracks also write the responsive shell and shelf coordinates.
        view.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
        shell.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
        recruits = Shelf("RecruitPage", "CardEntrance");
        chests = Shelf("ChestPage", "ChestEntrance");
        marker = new GGraph { name = "ShopCategoryPointer", touchable = false };
        marker.DrawPolygon(14, 22, new[] { Vector2.zero, new Vector2(14, 11), new Vector2(0, 22) },
            new Color32(255, 193, 76, 255));
        shell.AddChild(marker);
        tabs.onChanged.Add(() => { if (shell.onStage) Select(false); });
        view.onRemovedFromStage.Add(Reset);
    }

    Transition Shelf(string name, string track)
    {
        var page = shell.GetChild(name)?.asCom;
        var entrance = page?.GetTransition(track);
        if (entrance != null) page.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
        return entrance;
    }

    internal void Enter()
    {
        Reset();
        shell.xy = Vector2.zero;
        shell.alpha = 1;
        Select(true);
        Animate(.62f, p =>
        {
            float remaining = 1 - FairyGuiCampMotion.Spring(p * 1.29f);
            title.y = titleY - 234 * remaining;
            title.rotation = 5 * Sin(PI * p * 3) * (1 - p);
            CounterOffset = 205 * remaining;
        });
    }

    internal void PositionMarker()
    {
        var tab = categories[tabs.selectedIndex];
        marker.SetXY(tab.x + tab.width * tab.scaleX - 3, tab.y + (tab.height * tab.scaleY - marker.height) * .5f);
        marker.alpha = tab.alpha;
    }

    void Select(bool opening)
    {
        if (!opening) GTween.Kill(this, true);
        int index = tabs.selectedIndex;
        for (int i = 0; i < categories.Length; i++)
        {
            var tab = categories[i];
            // The button's gear keeps the old face displayed until its XY tween finishes.
            // Shop input is also available when gameplay time is stopped.
            foreach (var face in tab.asCom.GetChildren())
                GTween.GetTween(face.gearXY)?.SetIgnoreEngineTimeScale(true);
            float start = opening ? categoryX[i] - 140 : tab.x;
            float end = categoryX[i] + (index == i ? 18 : 0);
            Animate(opening ? .34f : .21f, p =>
            {
                tab.x = LerpUnclamped(start, end, FairyGuiCampMotion.Spring(p));
                if (opening) tab.alpha = Clamp01(p * 1.7f);
            }, delay: opening ? .063f * i : 0);
        }
        if (index == 0)
        {
            Animate(.44f, p =>
            {
                home.x = homeX + 305 * Pow(1 - p, 3);
                home.alpha = Clamp01(p * 2);
            }, delay: opening ? .21f : 0);
        }
        // The package's CategoryTabs actions start these timelines on a tab change.
        // On reopen the selected category may be unchanged.
        else if (index == 1) Stock(recruits, "RecruitPage", "RecruitSlot1", "RecruitSlot2", "RecruitSlot3", "RecruitSlot4");
        else if (index == 2) Stock(chests, "ChestPage", "WoodChestOffer", "CrystalChestOffer");
        PositionMarker();
    }

    void Stock(Transition transition, string pageName, params string[] names)
    {
        if (transition == null) return;
        var page = shell.GetChild(pageName).asCom;
        foreach (var name in names)
            if (page.GetChild(name) is GObject card) card.alpha = 0;
        if (!transition.playing) transition.Play();
    }

    internal void Restock()
    {
        if (!shell.onStage || tabs.selectedIndex != 1) return;
        recruits?.Stop(true, false);
        Select(false);
    }

    internal bool Recruited(GLoader icon, GTextField diamonds, int before, int after)
    {
        if (icon == null || !icon.onStage || icon.texture == null || tabs.selectedIndex != 1) return false;
        GTween.Kill(this, true);
        var end = icon.TransformPoint(icon.size * .5f, shell);
        var start = shell.GlobalToLocal(GRoot.inst.LocalToGlobal(GRoot.inst.size * .5f)) - new Vector2(0, 72);
        var token = new GLoader { name = "RecruitArrival", texture = icon.texture, touchable = false,
            fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        token.size = icon.size;
        token.SetPivot(.5f, .5f, true);
        shell.AddChild(token);
        Animate(.5f, p =>
        {
            token.xy = Vector2.Lerp(start, end, p) + Vector2.down * (102 * Sin(PI * p));
            token.rotation = -10 * Sin(PI * p);
            if (diamonds != null && tabs.selectedIndex == 1 && UserGlobalInfo.Instance &&
                UserGlobalInfo.Instance.DiamondCount == after)
                diamonds.text = (after + RoundToInt((before - after) * (1 - p) * (1 - p))).ToString();
        }, token.Dispose);

        var stamp = new GComponent { name = "RecruitStamp", touchable = false, rotation = -13 };
        stamp.SetSize(153, 56);
        stamp.SetPivot(.5f, .5f, true);
        stamp.xy = end + new Vector2(0, 64);
        var frame = new GGraph { touchable = false };
        frame.DrawRect(153, 56, 3, new Color32(242, 151, 83, 255), new Color32(134, 34, 20, 247));
        stamp.AddChild(frame);
        var text = new GTextField { touchable = false, autoSize = AutoSizeType.Shrink,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        text.size = stamp.size;
        var format = text.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = 33;
        format.color = new Color32(255, 233, 184, 255);
        text.textFormat = format;
        text.text = "已招募";
        stamp.AddChild(text);
        shell.AddChild(stamp);
        Animate(1.1f, p =>
        {
            float k = 1.7f - .7f * FairyGuiCampMotion.Spring(p * 4);
            stamp.SetScale(k, k);
            stamp.alpha = Clamp01(p * 10) * Clamp01((1 - p) * 5);
        }, stamp.Dispose, .41f);
        return true;
    }

    internal void Reset()
    {
        bool live = FairyGuiMotion.IsAlive(shell);
        GTween.Kill(this, live);
        if (!live) return;
        recruits?.Stop(true, false);
        chests?.Stop(true, false);
        CounterOffset = 0;
    }

    // Fit the outer frame using the existing safe-area code. Animate only its child.
    internal sealed class Dialog : FairyGuiPanelEffects
    {
        internal readonly GComponent Frame = new GComponent { name = "ShopDialogFrame" };

        internal Dialog(GComponent panel, GGraph shade)
        {
            panel.GetTransition("UiEnter")?.SetAutoPlay(false, 1, 0);
            Frame.size = panel.size;
            Frame.AddChild(panel);
            panel.SetPivot(.5f, .5f);
            Animate(.36f, p =>
            {
                float k = 1 - FairyGuiCampMotion.Spring(p);
                panel.SetScale(1 - .23f * k, 1 - .23f * k);
                panel.y = 75 * k;
                panel.alpha = shade.alpha = Clamp01(p * 2.6f);
            });
            if (panel.GetChild("ItemIcon") is GLoader icon && icon.visible)
                Pop(.085f, icon.xy + icon.size * .5f, 4, icon);
        }

        internal void Cancel() => GTween.Kill(this, false);
    }
}
