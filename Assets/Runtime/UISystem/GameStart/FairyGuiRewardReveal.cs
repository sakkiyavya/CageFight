using System;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>One confirmation's effects. The dialog host owns fitting, input blocking and dismissal.</summary>
internal sealed class FairyGuiRewardReveal : FairyGuiPanelEffects, IDisposable
{
    internal GComponent Frame { get; private set; }
    internal Action<Action> Watch;
    internal bool FromUnlock { get; set; }
    internal bool CanCancel { get; set; } = true;
    internal bool Active => !closing && !disposed;
    GComponent panel;
    GGraph shade;
    bool closing, disposed, watching;

    internal GComponent Mount(GComponent content, GGraph backdrop)
    {
        panel = content;
        shade = backdrop;
        // Keep viewport scaling separate so a safe-area change does not reset the spring.
        Frame = new GComponent { name = "RewardFrame", size = panel.size };
        Frame.AddChild(panel);
        panel.SetPivot(.5f, .5f, false);
        Animate(.41f, p =>
        {
            float rest = 1 - FairyGuiCampMotion.Spring(p);
            panel.SetScale(1 - .27f * rest, 1 - .27f * rest);
            panel.y = 54 * rest;
            panel.rotation = 1.9f * rest;
            panel.alpha = 1 - Pow(1 - Clamp01(2 * p), 3);
            shade.alpha = FromUnlock ? 1 : panel.alpha;
        });
        if (FromUnlock)
        {
            var center = Frame.size * .5f;
            var flash = Glow(Frame, center, 370, new Color(1, .74f, .27f));
            Animate(.42f, p => flash.alpha = .78f * (1 - p), flash.Dispose);
            Burst(Frame, center, 216, 0, count: 36);
        }
        return Frame;
    }

    internal void Confirm(Action completed)
    {
        if (!Active || watching) return;
        if (Watch == null) { Dismiss(completed); return; }
        // Invoke the platform ad directly on the user gesture, before any delayed work.
        watching = true;
        Watch(() =>
        {
            if (!Active || !watching) return;
            // Swap directly to the lineup under the gold flash. Fading both shades
            // would briefly show the menu at full brightness between the dialogs.
            completed();
        });
    }

    internal void AllowRetry() => watching = false;

    internal void Dismiss(Action completed)
    {
        if (!Active || !CanCancel) return;
        closing = true;
        GTween.Kill(this);
        panel.touchable = false;
        float scale = panel.scaleX, y = panel.y, angle = panel.rotation, opacity = panel.alpha;
        Animate(.22f, t =>
        {
            float p = SmoothStep(0, 1, t);
            panel.SetScale(scale - .12f * p, scale - .12f * p);
            panel.y = y + 28 * p;
            panel.rotation = angle - 2 * p;
            panel.alpha = shade.alpha = opacity * (1 - p);
        }, completed);
    }

    public void Dispose()
    {
        disposed = true;
        GTween.Kill(this);
        Watch = null;
    }
}
