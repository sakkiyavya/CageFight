using System;
using FairyGUI;

/// <summary>Plays the selected handbook figure's authored, single-pass FairyGUI transition.</summary>
internal sealed class BookTroopMotion
{
    GLoader target;
    Transition attack;
    string originalUrl;
    NTexture originalTexture;
    bool originalResize;

    internal bool Owns(GLoader loader) => target != null && target == loader;

    internal bool ShowIdle(GLoader loader, string prefabKey)
    {
        string url = UIPackage.GetItemURL("MenuPanels", "Figure_" + prefabKey);
        if (string.IsNullOrEmpty(url)) return false;
        if (!Owns(loader) || target.url != url)
        {
            Clear();
            target = loader;
            originalUrl = loader.url;
            originalTexture = loader.texture;
            originalResize = loader.useResize;
            // Scale the entire clipped frame, keeping its authored viewport fixed.
            loader.useResize = false;
            loader.url = url;
            attack = loader.component?.GetTransition("Attack");
            if (attack == null)
            {
                Clear();
                return false;
            }
        }
        return true;
    }

    internal bool Play(GLoader loader, string prefabKey, Action<float> playProps)
    {
        if (!ShowIdle(loader, prefabKey)) return false;
        attack.Stop(false, false);
        attack.Play(1, 0, null);
        playProps?.Invoke(attack.GetLabelTime("Release"));
        return true;
    }

    internal void Clear()
    {
        if (target != null && !target.isDisposed)
        {
            attack?.Stop(false, false);
            target.useResize = originalResize;
            if (string.IsNullOrEmpty(originalUrl)) target.texture = originalTexture;
            else target.url = originalUrl;
        }
        target = null;
        attack = null;
        originalUrl = null;
        originalTexture = null;
    }
}
