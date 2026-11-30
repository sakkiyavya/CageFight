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
    readonly List<Entry> details = new List<Entry>();
    readonly List<GObject> scrims = new List<GObject>();
    readonly Entry currency, start;
    readonly float currencyRight, railDesignRight;
    readonly GComponent showcase, actor;
    readonly float showcaseX;
    Rect detailBounds;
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
        if (showcase == null) return;
        showcaseX = showcase.x;
        Capture(details, "EngineerPage", "OpenEngineerWeapons", "ReturnEngineerAction9", "WeaponPage");
        foreach (var item in details)
        {
            var control = item.Control;
            var panel = control.asCom;
            var scrim = panel?.GetChild("Shade") ?? panel?.GetChild("Scrim");
            if (scrim == null)
            {
                IncludeDetail(control.xMin, control.yMin, control.actualWidth, control.actualHeight);
                continue;
            }
            scrims.Add(scrim);
            scrim.touchable = true;
            foreach (var child in panel.GetChildren())
                if (child != scrim)
                    IncludeDetail(panel.xMin + child.xMin, panel.yMin + child.yMin, child.actualWidth, child.actualHeight);
        }
    }

    void IncludeDetail(float x, float y, float width, float height)
    {
        if (detailBounds.width == 0) detailBounds = new Rect(x, y, width, height);
        else detailBounds = Rect.MinMaxRect(Mathf.Min(detailBounds.xMin, x), Mathf.Min(detailBounds.yMin, y),
            Mathf.Max(detailBounds.xMax, x + width), Mathf.Max(detailBounds.yMax, y + height));
    }

    public void FitActorBesideRail()
    {
        if (actor == null) return;
        float hitLeft = actor.rootContainer.hitArea is RectHitTest hit ? hit.rect.xMin : 0f;
        showcase.x = Mathf.Max(showcaseX, railRight + 16f - actor.x - hitLeft);
    }

    public void Fit(Rect viewport)
    {
        Rect pixels = Screen.safeArea;
        float width = Screen.width, height = Screen.height;
        if (width <= 0 || height <= 0) return;
        Rect safe = pixels.width > 0 && pixels.height > 0
            ? Rect.MinMaxRect(pixels.xMin / width, 1f - pixels.yMax / height,
                pixels.xMax / width, 1f - pixels.yMin / height)
            : new Rect(0, 0, 1, 1);
        Rect capsule = default;
#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
        ReadHostGeometry();
        if (hostSafe.width > 0)
        {
            var common = Rect.MinMaxRect(Mathf.Max(safe.xMin, hostSafe.xMin), Mathf.Max(safe.yMin, hostSafe.yMin),
                Mathf.Min(safe.xMax, hostSafe.xMax), Mathf.Min(safe.yMax, hostSafe.yMax));
            if (common.width > 0 && common.height > 0) safe = common;
        }
        capsule = hostCapsule;
#endif
        Rect InViewport(Rect normalized) => new Rect(
            viewport.x + normalized.x * viewport.width, viewport.y + normalized.y * viewport.height,
            normalized.width * viewport.width, normalized.height * viewport.height);
        Apply(InViewport(safe), InViewport(capsule));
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
        FitDetails(safe);
    }

    void FitDetails(Rect safe)
    {
        if (detailBounds.width <= 0 || detailBounds.height <= 0) return;
        // Fit the actual boards and targets, excluding the full-screen modal shade.
        const float padding = 16f;
        float scale = Mathf.Min(1f, (safe.width - padding * 2f) / detailBounds.width,
            (safe.height - padding * 2f) / detailBounds.height);
        if (scale <= 0f) return;
        float left = Mathf.Clamp(detailBounds.center.x * (1f - scale),
            safe.xMin + padding - detailBounds.xMin * scale, safe.xMax - padding - detailBounds.xMax * scale);
        float top = Mathf.Clamp(detailBounds.center.y * (1f - scale),
            safe.yMin + padding - detailBounds.yMin * scale, safe.yMax - padding - detailBounds.yMax * scale);
        foreach (var item in details) item.Place(left, top, scale);
        foreach (var scrim in scrims)
        {
            scrim.SetXY(-scrim.parent.x / scale, -scrim.parent.y / scale);
            scrim.SetSize(DesignWidth / scale, DesignHeight / scale);
        }
    }

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
    Vector2Int queriedScreen;
    Rect queriedSafeArea, hostCapsule, hostSafe;
    float nextQuery;

    public void InvalidateHostGeometry() => queriedScreen = default;

    void ReadHostGeometry()
    {
        if (DouyinSidebarRevisit.Instance?.IsSdkInitialized != true) return;
        var size = new Vector2Int(Screen.width, Screen.height);
        if (queriedScreen == size && queriedSafeArea == Screen.safeArea && Time.unscaledTime < nextQuery) return;
        queriedScreen = size;
        queriedSafeArea = Screen.safeArea;
        nextQuery = Time.unscaledTime + 3f;
        hostSafe = hostCapsule = default;
        try
        {
            var system = TTSDK.TT.GetSystemInfo();
            if (system == null || system.screenWidth <= 0 || system.screenHeight <= 0) return;
            // During rotation, the host can briefly return the previous orientation.
            if ((system.screenWidth > system.screenHeight) != (size.x > size.y)) return;
            float width = system.screenWidth, height = system.screenHeight;
            Rect Normalized(float left, float top, float right, float bottom)
            {
                if (left < 0 || top < 0 || right <= left || bottom <= top || right > width || bottom > height)
                    return default;
                return Rect.MinMaxRect(left / width, top / height, right / width, bottom / height);
            }
            var area = system.safeArea;
            hostSafe = Normalized(area.left, area.top, area.right, area.bottom);
            var layout = TTSDK.TT.GetMenuButtonLayout();
            if (layout == null || !layout.IsObject) return;
            float Number(string key) => (float)layout.OptGetDouble(key, layout.OptGetInt(key, -1));
            hostCapsule = Normalized(Number("left"), Number("top"), Number("right"), Number("bottom"));
            if (hostCapsule.xMin >= .5f) nextQuery = float.PositiveInfinity;
            else hostCapsule = default;
        }
        catch (System.Exception)
        {
            // Older hosts can omit this API. The authored header still reserves its gutter.
        }
    }
#endif
}
