using FairyGUI;
using UnityEngine;

/// <summary>Hosts the published settings and help panels above the battle HUD.</summary>
public sealed class FairyGuiSettingsPanel : MonoBehaviour
{
    private GComponent modal;
    private GComponent settings;
    private GComponent help;
    private GComponent page;

    internal bool IsOpen => modal != null;

    internal bool Open()
    {
        if (IsOpen || !FairyGuiPackageLoader.EnsureReady("MenuPanels"))
            return false;

        settings = UIPackage.CreateObject("MenuPanels", "SettingsPanel")?.asCom;
        help = UIPackage.CreateObject("MenuPanels", "HelpPanel")?.asCom;
        var close = settings?.GetChild("CloseButton");
        var openHelp = settings?.GetChild("HelpButton");
        var exitBattle = settings?.GetChild("ReturnToMenuButton");
        var closeHelp = help?.GetChild("Action0");
        if (close == null || openHelp == null || exitBattle == null || closeHelp == null)
        {
            Dismiss();
            Debug.LogError("[FairyGuiSettingsPanel] Battle settings or help controls are missing.");
            return false;
        }

        BindAudioToggles(settings);
        close.onClick.Add(() => FairyGuiMotion.Close(settings, Dismiss));
        openHelp.onClick.Add(() => FairyGuiMotion.Close(settings, () => Show(help)));
        closeHelp.onClick.Add(() => FairyGuiMotion.Close(help, () => Show(settings)));
        exitBattle.onClick.Add(ReturnToMenu);
        FairyGuiMotion.Install(settings);
        FairyGuiMotion.Install(help);

        var root = GRoot.inst;
        modal = new GComponent { name = "BattleSettings", opaque = true, sortingOrder = 10000 };
        modal.SetSize(root.width, root.height);
        modal.AddRelation(root, RelationType.Size);
        root.AddChild(modal);
        Show(settings);
        FairyGuiCameraVisibility.Refresh();
        return true;
    }

    private void LateUpdate()
    {
        if (!IsOpen) return;
        var fsm = SceneFSM.Instance;
        if (!fsm || fsm.CurrentStateEnum != GameState.Gameplay)
        {
            Dismiss();
            return;
        }

        Fit();
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (page == help)
                FairyGuiMotion.Close(help, () => Show(settings));
            else
                FairyGuiMotion.Close(settings, Dismiss);
        }
    }

    private void Show(GComponent next)
    {
        if (!IsOpen || next == null) return;
        page?.RemoveFromParent();
        page = next;
        modal.AddChild(next);
        Fit();
    }

    private void Fit()
    {
        if (page == null) return;
        float scale = Mathf.Min(modal.width / page.width, modal.height / page.height);
        page.SetScale(scale, scale);
        page.SetXY((modal.width - page.width * scale) * .5f, (modal.height - page.height * scale) * .5f);
    }

    private void ReturnToMenu()
    {
        var fsm = SceneFSM.Instance;
        if (!fsm || fsm.IsTransitioning || fsm.CurrentStateEnum != GameState.Gameplay) return;
        Dismiss();
        fsm.LoadState(GameState.Menu);
    }

    internal void Dismiss()
    {
        modal?.Dispose();
        if (settings != null && !settings.isDisposed) settings.Dispose();
        if (help != null && !help.isDisposed) help.Dispose();
        modal = page = settings = help = null;
    }

    private void OnDisable() => Dismiss();
    internal static void BindAudioToggles(GComponent panel)
    {
        BindAudioToggle(panel?.GetChild("SoundToggle")?.asButton, music: false);
        BindAudioToggle(panel?.GetChild("MusicToggle")?.asButton, music: true);
    }

    private static void BindAudioToggle(GButton toggle, bool music)
    {
        if (toggle == null) return;
        void Refresh() => toggle.selected = AudioManager.GetChannelEnabled(music);
        Refresh();
        toggle.onAddedToStage.Add(Refresh);
        toggle.onClick.Add(() => AudioManager.SetChannelEnabled(music, toggle.selected));
    }
}
