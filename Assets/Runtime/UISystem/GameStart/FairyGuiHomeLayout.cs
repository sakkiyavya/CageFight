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
    readonly float showcaseX;
    float railRight;
    Rect lastSafe, lastCapsule;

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
        showcaseX = showcase?.x ?? 0;

        void Panel(params string[] names) => panels.Add(new PanelLayout(view, names));
        Panel("SettingsPage", "CloseSettings", "ReturnSettings", "OpenHelpButton");
        Panel("BookPage", "CloseBook");
        Panel("MinePage", "CloseMine");
        Panel("UpgradePage", "MagicUpgradePage", "ReturnMagicUpgradeAction0", "ReturnMagicUpgradeAction4");
        Panel("DailyLoginPage", "CloseDailyLogin");
        Panel("SidebarPage", "CloseSidebar");
        Panel("RacePage");
        Panel("SpellPage");
        Panel("EngineerPage", "OpenEngineerWeapons", "ReturnEngineerAction9", "WeaponPage");
        Panel("HelpPage", "ReturnHelpAction0");

        // Home controls stay visible behind the panels. Catch taps outside the active board.
        var firstPanel = view.GetChild("SettingsPage");
        if (firstPanel != null)
        {
            var blocker = new GComponent { name = "MenuModalInput", opaque = true };
            blocker.SetSize(DesignWidth, DesignHeight);
            view.AddChildAt(blocker, view.GetChildIndex(firstPanel));
            var pages = view.GetController("MenuPage");
            void SyncInput() => blocker.visible = pages.selectedIndex != 0;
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
        Rect bounds;

        internal PanelLayout(GComponent menu, string[] names)
        {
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
            float scale = Mathf.Min(1f, Mathf.Min((safe.width - 2 * padding) / bounds.width,
                (safe.height - 2 * padding) / bounds.height));
            if (scale <= 0) return;
            float left = Mathf.Clamp(bounds.center.x * (1 - scale),
                safe.xMin + padding - bounds.xMin * scale, safe.xMax - padding - bounds.xMax * scale);
            float top = Mathf.Clamp(bounds.center.y * (1 - scale),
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
        if (actor == null) return;
        float hitLeft = actor.rootContainer.hitArea is RectHitTest hit ? hit.rect.xMin : 0f;
        showcase.x = Mathf.Max(showcaseX, railRight + 16f - actor.x - hitLeft);
    }

    public void Fit(Rect viewport)
    {
        Rect safe = FairyGuiViewport.Safe(viewport, out var capsule);
        if (safe.width > 0 && safe.height > 0) Apply(safe, capsule);
    }

    // Both bounds are in the authored menu's local space, with a top-left origin.
    internal void Apply(Rect safe, Rect capsule)
    {
        if (safe == lastSafe && capsule == lastCapsule) return;
        lastSafe = safe;
        lastCapsule = capsule;
        float scale = Mathf.Min(safe.width / DesignWidth, safe.height / DesignHeight);
        float extraX = safe.width - DesignWidth * scale, extraY = safe.height - DesignHeight * scale;

        // Preserve the authored right-hand reservation even before the host returns its capsule.
        float right = safe.xMax - (DesignWidth - currencyRight) * scale;
        if (capsule.width > 0 && capsule.height > 0)
            right = Mathf.Min(right, capsule.xMin - 16f * scale);
        float headerScale = Mathf.Min(scale, (right - safe.xMin) / currencyRight);
        foreach (var item in header) item.Place(safe.x, safe.y, headerScale);
        currency.Place(right - currencyRight * headerScale, safe.y, headerScale);
        foreach (var item in rail) item.Place(safe.x, safe.y + extraY * .5f, scale);
        railRight = safe.x + railDesignRight * scale;
        foreach (var item in utilities) item.Place(safe.x, safe.y + extraY, scale);
        start.Place(safe.x + extraX, safe.y + extraY, scale);
        Rect panelSafe = FairyGuiViewport.AvoidCapsule(safe, capsule);
        foreach (var panel in panels) panel.Fit(panelSafe);
    }
}
