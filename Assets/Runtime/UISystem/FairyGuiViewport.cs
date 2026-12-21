using FairyGUI;
using UnityEngine;

/// <summary>Maps Unity and host safe areas into a top-left-origin UI viewport.</summary>
internal static class FairyGuiViewport
{
    // Expand only the input surface into the gap between controls. The button's
    // own pressed/selected art and pivot remain in its authored coordinates.
    private sealed class PaddedHit : IHitTest
    {
        readonly float x, y;
        public PaddedHit(float x, float y) { this.x = x; this.y = y; }
        public bool HitTest(Rect rect, Vector2 point) =>
            point.x >= -x && point.x < rect.width + x && point.y >= -y && point.y < rect.height + y;
    }

    internal static void PadButton(GObject button, float x, float y)
    {
        if (button is GComponent component && component.rootContainer.hitArea == null)
            component.rootContainer.hitArea = new PaddedHit(x, y);
    }

    internal static void MinimumFont(GObject label, int size)
    {
        if (!(label is GTextField text) || text.textFormat.size >= size) return;
        var format = text.textFormat;
        format.size = size;
        text.textFormat = format;
    }

    internal static Rect RootSafe => Controls(new Rect(Vector2.zero, GRoot.inst.size));

    internal static Rect Controls(Rect viewport)
    {
        Rect safe = Safe(viewport, out var capsule);
        return AvoidCapsule(safe, capsule);
    }

    // Full-screen headers can wrap around the host controls. Keep the side and
    // gesture insets, and only reclaim a top inset belonging to the capsule row.
    internal static Rect HeaderSafe(Rect safe, ref Rect capsule)
    {
        var size = GRoot.inst.size;
        if (size.x <= size.y || capsule.width <= 0 || capsule.height <= 0 ||
            capsule.xMin < size.x * .5f || capsule.yMax > size.y * .25f)
            return safe;

        // Some hosts return just the two-button capsule, omitting the round button beside it.
        if (capsule.width < 3f * capsule.height)
            capsule.xMin -= 1.25f * capsule.height;
        if (safe.yMin >= capsule.yMin && safe.yMin <= capsule.yMax)
            safe.yMin = Mathf.Min(safe.yMin, topCutout * size.y);
        return safe;
    }

    static float topCutout = 0f;

    // The host capsule occupies the upper right. Use the strip that preserves the larger board.
    internal static Rect AvoidCapsule(Rect safe, Rect capsule)
    {
        if (capsule.width <= 0 || capsule.height <= 0 || !safe.Overlaps(capsule)) return safe;
        float gap = 8f * Mathf.Min(safe.width / 1920f, safe.height / 824f);
        Rect below = Rect.MinMaxRect(safe.xMin, capsule.yMax + gap, safe.xMax, safe.yMax);
        Rect left = Rect.MinMaxRect(safe.xMin, safe.yMin, capsule.xMin - gap, safe.yMax);
        float Fit(Rect r) => Mathf.Min(r.width / 1920f, r.height / 824f);
        Rect best = Fit(below) >= Fit(left) ? below : left;
        return best.width > 0 && best.height > 0 ? best : safe;
    }

    internal static Rect ScreenSafe
    {
        get
        {
            var safe = Controls(new Rect(0, 0, Screen.width, Screen.height));
            safe.y = Screen.height - safe.yMax;
            return safe;
        }
    }

    internal static void FitCentered(GObject panel, Rect safe, float maximumScale = float.PositiveInfinity)
    {
        if (safe.width <= 0 || safe.height <= 0 || panel.width <= 0 || panel.height <= 0) return;
        float scale = Mathf.Min(maximumScale, Mathf.Min(safe.width / panel.width, safe.height / panel.height));
        panel.SetScale(scale, scale);
        panel.SetXY(safe.center.x - panel.width * scale * .5f, safe.center.y - panel.height * scale * .5f);
    }

    // Measure in the canvas parent's units so CanvasScaler and the mirrored FairyGUI art agree.
    internal static void FitCanvasPanel(RectTransform panel, Canvas canvas, bool allowUpscale)
    {
        if (!panel || !canvas || !(panel.parent is RectTransform parent)) return;
        Rect safe = ScreenSafe;
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safe.min, camera, out var min) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safe.max, camera, out var max)) return;
        Vector2 size = panel.rect.size;
        if (size.x <= 0 || size.y <= 0 || max.x <= min.x || max.y <= min.y) return;
        float scale = Mathf.Min((max.x - min.x) / size.x, (max.y - min.y) / size.y);
        Vector3 fitted = Vector3.one * (allowUpscale ? scale : Mathf.Min(1f, scale));
        if (panel.localScale != fitted) panel.localScale = fitted;
        Vector2 center = (min + max) * .5f;
        Vector3 position = new Vector3(center.x, center.y, panel.localPosition.z);
        if (panel.localPosition != position) panel.localPosition = position;
    }

    internal static Rect Safe(Rect viewport, out Rect capsule)
    {
        Rect pixels = Screen.safeArea;
        float width = Screen.width, height = Screen.height;
        if (width <= 0 || height <= 0)
        {
            capsule = default;
            return viewport;
        }
        pixels = Rect.MinMaxRect(Mathf.Clamp(pixels.xMin, 0, width), Mathf.Clamp(pixels.yMin, 0, height),
            Mathf.Clamp(pixels.xMax, 0, width), Mathf.Clamp(pixels.yMax, 0, height));
        Rect safe = pixels.width > 0 && pixels.height > 0
            ? Rect.MinMaxRect(pixels.xMin / width, 1f - pixels.yMax / height,
                pixels.xMax / width, 1f - pixels.yMin / height)
            : new Rect(0, 0, 1, 1);
        capsule = default;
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
        capsule = InViewport(capsule);
        return InViewport(safe);
    }

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
    static Vector2Int queriedScreen;
    static Rect queriedSafeArea, hostCapsule, hostSafe;
    static float nextQuery;

    internal static void InvalidateHostGeometry() => queriedScreen = default;

    static void ReadHostGeometry()
    {
        if (DouyinSidebarRevisit.Instance?.IsSdkInitialized != true) return;
        var size = new Vector2Int(Screen.width, Screen.height);
        if (queriedScreen == size && queriedSafeArea == Screen.safeArea && Time.unscaledTime < nextQuery) return;
        queriedScreen = size;
        queriedSafeArea = Screen.safeArea;
        nextQuery = Time.unscaledTime + 3f;
        hostSafe = hostCapsule = default;
        topCutout = 0;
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
            if (hostCapsule.xMin < .5f)
            {
                hostCapsule = default;
                return;
            }
            foreach (var cutout in Screen.cutouts ?? System.Array.Empty<Rect>())
            {
                if (cutout.yMax >= size.y - 1 && cutout.xMax > queriedSafeArea.xMin && cutout.xMin < queriedSafeArea.xMax)
                    topCutout = Mathf.Max(topCutout, 1f - cutout.yMin / size.y);
            }
            nextQuery = float.PositiveInfinity;
        }
        catch (System.Exception)
        {
            // Older hosts can omit this API. The authored header still reserves its gutter.
        }
    }
#endif
}
