using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Fits the home controls inside the safe area while the illustrated scene fills the screen.</summary>
internal sealed class FairyGuiHomeLayout
{
    const float DesignWidth = 1920f, DesignHeight = 824f;
    readonly struct Entry
    {
        public readonly GObject Control;
        public readonly Vector2 Position, Scale;
        readonly Vector2 pivotOffset;

        public Entry(GObject control)
        {
            Control = control;
            Position = control.xy;
            Scale = control.scale;
            pivotOffset = control.pivotAsAnchor ? Vector2.zero :
                new Vector2(control.width * control.pivotX, control.height * control.pivotY);
        }

        public void Place(float left, float top, float scale)
        {
            Control.SetScale(Scale.x * scale, Scale.y * scale);
            // GButton scales around its press pivot; keep the resting visible bounds anchored.
            Control.SetXY(left + Position.x * scale + pivotOffset.x * (scale - 1f),
                top + Position.y * scale + pivotOffset.y * (scale - 1f));
        }
    }

    readonly List<Entry> header = new List<Entry>(), rail = new List<Entry>(), utilities = new List<Entry>();
    readonly List<PanelLayout> panels = new List<PanelLayout>();
    readonly Entry currency, start;
    readonly float currencyRight, railDesignRight;
    readonly GComponent showcase, actor;
    readonly Vector2 showcaseOrigin;
    float railRight, showcaseScale, showcaseRestX;
    Rect lastSafe, lastCapsule;
    internal readonly FairyGuiCampMotion Camp;
    float introStart = float.NegativeInfinity;
    bool entering;

    public FairyGuiHomeLayout(GComponent view)
    {
        void Capture(List<Entry> entries, params string[] names)
        {
            foreach (string name in names)
                if (view.GetChild(name) is GObject item) entries.Add(new Entry(item));
        }
        Capture(header, "RaceHeader", "Hand_bookButton", "ShooppingButton", "Grow_upButton",
            "offline_incomeButton", "Daily_loginButton");
        Capture(rail, "HomeLeftRail", "RaceButton", "EngineerButton", "Magic_ChooseButton");
        foreach (var item in rail)
            railDesignRight = Mathf.Max(railDesignRight, item.Position.x + item.Control.width * item.Scale.x);
        Capture(utilities, "SetButton", "chebianlanButton");
        currency = new Entry(view.GetChild("TopBar"));
        start = new Entry(view.GetChild("BeginButton"));
        currencyRight = currency.Position.x + currency.Control.width * currency.Scale.x;
        showcase = view.GetChild("HomeShowcase")?.asCom;
        actor = showcase?.GetChild("Actor")?.asCom;
        showcaseOrigin = showcase?.xy ?? Vector2.zero;

        Camp = new FairyGuiCampMotion(view);
        view.onAddedToStage.Add(() => { introStart = Time.unscaledTime; entering = true; });
        view.GetController("MenuPage").onChanged.Add(() => introStart = float.NegativeInfinity);
        void Panel(params string[] names) => panels.Add(new PanelLayout(view, names));
        Panel("SettingsPage", "CloseSettings", "ReturnSettings", "OpenHelpButton");
        Panel("BookPage");
        Panel("MinePage", "CloseMine");
        Panel("UpgradePage", "MagicUpgradePage", "ReturnMagicUpgradeAction0", "ReturnMagicUpgradeAction4");
        Panel("DailyLoginPage", "CloseDailyLogin");
        Panel("SidebarPage", "CloseSidebar");
        Panel("RacePage");
        Panel("SpellPage");
        Panel("EngineerPage", "OpenEngineerWeapons", "ReturnEngineerAction9");
        Panel("WeaponPage");
        Panel("HelpPage", "ReturnHelpAction0");

        // Keep the original upgrade cards but use the space between them for
        // the amount, label and tap target. Both tabs share the same board.
        var workshop = view.GetChild("UpgradePage")?.asCom;
        foreach (string key in new[] { "Barracks", "DarkBarracks", "Sentry", "Weapon" })
        {
            FairyGuiViewport.MinimumFont(workshop?.GetChild(key + "Title"), 31);
            FairyGuiViewport.PadButton(workshop?.GetChild(key + "UpgradeButton"), 16, 10);
        }
        FairyGuiViewport.PadButton(view.GetChild("DailyLoginPage")?.asCom?.GetChild("ClaimButton"), 14, 9);
        FairyGuiViewport.PadButton(view.GetChild("SidebarPage")?.asCom?.GetChild("OK_3"), 14, 8);
        // The similarly named buttons on MenuMain are editor previews.
        foreach (string page in new[] { "SettingsPage", "DailyLoginPage", "SidebarPage" })
            FairyGuiViewport.PadButton(view.GetChild(page)?.asCom?.GetChild("CloseButton"), 10, 10);

        // Home controls stay visible behind the panels. Catch taps outside the active board.
        var firstPanel = view.GetChild("SettingsPage");
        if (firstPanel != null)
        {
            var blocker = new GComponent { name = "MenuModalInput", opaque = true };
            blocker.AddChild(Camp.Shade);
            blocker.SetSize(DesignWidth, DesignHeight);
            view.AddChildAt(blocker, view.GetChildIndex(firstPanel));
            var pages = view.GetController("MenuPage");
            void SyncInput()
            {
                // Hide() can reset MenuPage after Unity has already torn down the stage.
                if (FairyGuiMotion.IsAlive(blocker))
                    blocker.visible = pages.selectedIndex != 0;
            }
            pages.onChanged.Add(SyncInput);
            SyncInput();
        }
    }

    // Some authored close and navigation buttons are siblings of the board they control.
    // Fit them with the board, including pages sharing the same workshop illustration.
    sealed class PanelLayout
    {
        readonly List<Entry> entries = new List<Entry>();
        readonly List<(GObject node, Vector2 origin)> shades = new List<(GObject, Vector2)>();
        readonly float maxScale;
        Rect bounds;

        internal PanelLayout(GComponent menu, string[] names)
        {
            // These smaller boards share a full-screen 1920x824 canvas with
            // their close buttons. Measure and place the visible group together.
            switch (names[0])
            {
                case "DailyLoginPage":
                case "SidebarPage": maxScale = 1.38f; break;
                case "UpgradePage": maxScale = 1.26f; break;
                case "SettingsPage": maxScale = 1.12f; break;
                default: maxScale = 1f; break;
            }
            foreach (string name in names)
            {
                var node = menu.GetChild(name);
                if (node == null) continue;
                entries.Add(new Entry(node));
                Measure(node, Vector2.zero);
            }
        }

        void Measure(GObject node, Vector2 origin)
        {
            var topLeft = origin + new Vector2(node.xMin, node.yMin);
            if (node is GGraph && node.width >= DesignWidth && node.height >= DesignHeight)
            {
                shades.Add((node, origin));
                node.touchable = true;
                return;
            }
            if (node is GComponent panel && panel.width == DesignWidth && panel.height == DesignHeight)
            {
                foreach (var child in panel.GetChildren()) Measure(child, topLeft);
                return;
            }
            Rect item = new Rect(topLeft, new Vector2(node.actualWidth, node.actualHeight));
            if (item.width <= 0 || item.height <= 0) return;
            bounds = bounds.width == 0 ? item : Rect.MinMaxRect(
                Mathf.Min(bounds.xMin, item.xMin), Mathf.Min(bounds.yMin, item.yMin),
                Mathf.Max(bounds.xMax, item.xMax), Mathf.Max(bounds.yMax, item.yMax));
        }

        internal void Fit(Rect safe)
        {
            if (bounds.width <= 0 || bounds.height <= 0) return;
            const float padding = 16f;
            float scale = Mathf.Min(maxScale, Mathf.Min((safe.width - 2 * padding) / bounds.width,
                (safe.height - 2 * padding) / bounds.height));
            if (scale <= 0) return;
            Vector2 center = maxScale > 1f ? safe.center : bounds.center;
            float left = Mathf.Clamp(center.x - bounds.center.x * scale,
                safe.xMin + padding - bounds.xMin * scale, safe.xMax - padding - bounds.xMax * scale);
            float top = Mathf.Clamp(center.y - bounds.center.y * scale,
                safe.yMin + padding - bounds.yMin * scale, safe.yMax - padding - bounds.yMax * scale);
            foreach (var item in entries) item.Place(left, top, scale);
            foreach (var shade in shades)
            {
                shade.node.SetXY(-left / scale - shade.origin.x, -top / scale - shade.origin.y);
                shade.node.SetSize(DesignWidth / scale, DesignHeight / scale);
            }
        }
    }

    public void FitActorBesideRail()
    {
        if (actor == null || showcaseScale <= 0f) return;
        Rect hit = actor.rootContainer.hitArea is RectHitTest actorHit
            ? actorHit.rect : new Rect(0, 0, actor.width, actor.height);
        float actorLeft = actor.x + hit.xMin;
        float right = actor.x + hit.xMax;
        if (showcase.GetChild("EngineerWeaponIdle") is GObject weapon && weapon.visible)
            right = Mathf.Max(right, weapon.xMin + weapon.actualWidth);
        float pad = 16f * showcaseScale;
        float limitLeft = lastSafe.xMin + pad - actorLeft * showcaseScale;
        float limitRight = Mathf.Max(limitLeft, lastSafe.xMax - pad - right * showcaseScale);
        showcase.x = Mathf.Clamp(Mathf.Max(showcaseRestX, railRight + pad - actorLeft * showcaseScale),
            limitLeft, limitRight);
    }

    public void Fit(Rect viewport)
    {
        Rect safe = FairyGuiViewport.Safe(viewport, out var capsule);
        if (safe.width > 0 && safe.height > 0) Apply(safe, capsule);
        Camp.Tick();
    }

    // Both bounds are in the authored menu's local space, with a top-left origin.
    internal void Apply(Rect safe, Rect capsule)
    {
        bool resized = safe != lastSafe || capsule != lastCapsule;
        if (!resized && !entering) return;
        float t = Time.unscaledTime - introStart;
        entering = t < .52f;
        lastSafe = safe;
        lastCapsule = capsule;
        float scale = Mathf.Min(safe.width / DesignWidth, safe.height / DesignHeight);
        float extraX = safe.width - DesignWidth * scale, extraY = safe.height - DesignHeight * scale;

        // Preserve the authored right-hand reservation even before the host returns its capsule.
        float right = safe.xMax - (DesignWidth - currencyRight) * scale;
        float headerTop = safe.yMin;
        if (capsule.width > 0 && capsule.height > 0 && safe.Overlaps(capsule) &&
            capsule.yMin < safe.yMin + 142f * scale)
        {
            float leftOfCapsule = capsule.xMin - 16f * scale;
            if (leftOfCapsule > safe.xMin + currencyRight * scale * .7f)
                right = Mathf.Min(right, leftOfCapsule);
            else
                headerTop = Mathf.Min(safe.yMax - 142f * scale, capsule.yMax + 8f * scale);
        }
        float headerScale = Mathf.Min(scale, (right - safe.xMin) / currencyRight);
        float Slide(float delay) => 1 - FairyGuiCampMotion.Spring((t - delay) / .34f);
        for (int i = 0; i < header.Count; i++)
            header[i].Place(safe.x, headerTop - 155 * headerScale * Slide(i * .022f), headerScale);
        currency.Place(right - currencyRight * headerScale, headerTop - 110 * headerScale * Slide(.12f), headerScale);
        for (int i = 0; i < rail.Count; i++)
            rail[i].Place(safe.x - 350 * scale * Slide(i * .035f), safe.y + extraY * .5f, scale);
        railRight = safe.x + railDesignRight * scale;
        foreach (var item in utilities) item.Place(safe.x, safe.y + extraY + 130 * scale * Slide(.11f), scale);
        start.Place(safe.x + extraX, safe.y + extraY + 190 * scale * Slide(.18f), scale);
        if (!resized) return;
        if (showcase != null)
        {
            // 背景可铺满裁切；工程师立绘和旁边的武器入口作为一组完整缩入安全区。
            showcaseScale = Mathf.Min(1f, scale);
            showcaseRestX = safe.center.x - DesignWidth * showcaseScale * .5f + showcaseOrigin.x * showcaseScale;
            // 角色缩小时仍站在首页地板上，不随竖屏的留空一起浮到半空。
            float foot = actor != null ? actor.y + actor.height : DesignHeight * .83f;
            float footY = Mathf.Clamp(showcaseOrigin.y + foot, safe.yMin + foot * showcaseScale,
                safe.yMax - 96f * showcaseScale);
            showcase.SetScale(showcaseScale, showcaseScale);
            showcase.SetXY(showcaseRestX, footY - foot * showcaseScale);
            FitActorBesideRail();
        }
        Rect panelSafe = FairyGuiViewport.AvoidCapsule(safe, capsule);
        foreach (var panel in panels) panel.Fit(panelSafe);
        Camp.LayoutChanged();
    }
}
