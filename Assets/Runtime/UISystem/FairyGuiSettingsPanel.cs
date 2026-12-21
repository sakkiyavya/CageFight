using FairyGUI;
using UnityEngine;

/// <summary>Hosts the published settings and help panels above the battle HUD.</summary>
public sealed class FairyGuiSettingsPanel : MonoBehaviour
{
    private GComponent modal;
    private GComponent settings;
    private GComponent help;
    private GComponent confirmation;
    private GComponent page;
    private GTextField recordingClock;
    private float resumeScale;
    private int lastRecordingSecond;

    internal bool IsOpen => modal != null;

    internal bool Open()
    {
        var fsm = SceneFSM.Instance;
        if (IsOpen || !isActiveAndEnabled || !fsm || fsm.IsTransitioning ||
            fsm.CurrentStateEnum != GameState.Gameplay || DialogueManager.IsInputBlocked ||
            !FairyGuiPackageLoader.EnsureReady("MenuPanels"))
            return false;

        settings = UIPackage.CreateObject("MenuPanels", "SettingsPanel")?.asCom;
        help = UIPackage.CreateObject("MenuPanels", "HelpPanel")?.asCom;
        var close = settings?.GetChild("CloseButton");
        var openHelp = settings?.GetChild("HelpButton");
        var exitBattle = settings?.GetChild("ReturnToMenuButton");
        var closeHelp = help?.GetChild("Action0");
        if (close == null || openHelp == null || exitBattle == null || closeHelp == null || !CreateConfirmation())
        {
            Dismiss();
            Debug.LogError("[FairyGuiSettingsPanel] Battle settings or help controls are missing.");
            return false;
        }

        BindAudioToggles(settings);
        if (DouyinBattleRecorder.CanStartRecording)
            AddRecordingButton(openHelp.asButton);
        close.onClick.Add(Back);
        openHelp.onClick.Add(() => FairyGuiMotion.Close(settings, () => Show(help)));
        closeHelp.onClick.Add(Back);
        exitBattle.onClick.Add(() => FairyGuiMotion.Close(settings, () => Show(confirmation)));
        FairyGuiMotion.Install(settings);
        FairyGuiMotion.Install(help);
        FairyGuiMotion.Install(confirmation);

        var root = GRoot.inst;
        modal = new GComponent { name = "BattleSettings", opaque = true, sortingOrder = 10000 };
        modal.SetSize(root.width, root.height);
        modal.AddRelation(root, RelationType.Size);
        root.AddChild(modal);
        settings.GetChild("Title").text = "战斗已暂停";
        lastRecordingSecond = -1;
        RefreshRecordingClock();
        Show(settings);
        FairyGuiCameraVisibility.Refresh();
        FairyGuiBattleBridge.SuspendHintsForSettings();
        resumeScale = Time.timeScale;
        Time.timeScale = 0f;
        return true;
    }

    private bool CreateConfirmation()
    {
        // 复用设置页的底板、按钮和原生动效。原“返回主菜单”的位置改成取消，防止连点误退。
        confirmation = UIPackage.CreateObject("MenuPanels", "SettingsPanel")?.asCom;
        var confirm = confirmation?.GetChild("HelpButton")?.asButton;
        var cancel = confirmation?.GetChild("ReturnToMenuButton")?.asButton;
        var close = confirmation?.GetChild("CloseButton");
        if (confirm == null || cancel == null || close == null) return false;
        confirmation.name = "ExitConfirmation";
        confirmation.GetChild("Title").text = "退出本局？";
        confirmation.GetChild("SoundToggle").visible = confirmation.GetChild("MusicToggle").visible = false;
        void Message(string name, string line)
        {
            var label = confirmation.GetChild(name);
            label.width = confirmation.width - label.x * 2;
            label.text = line;
        }
        Message("SoundLabel", "返回主菜单后");
        Message("MusicLabel", "本局进度不会保留");
        confirm.name = "ConfirmExit";
        confirm.title = "确认退出";
        confirm.onClick.Add(ReturnToMenu);
        cancel.name = "CancelExit";
        cancel.title = "取消";
        cancel.onClick.Add(Back);
        close.onClick.Add(Back);
        return true;
    }

    private void RefreshRecordingClock()
    {
        int seconds = DouyinBattleRecorder.RecordingSeconds;
        if (seconds == lastRecordingSecond) return;
        lastRecordingSecond = seconds;
        if (seconds < 0)
        {
            if (recordingClock != null) recordingClock.visible = false;
            return;
        }

        if (recordingClock == null)
        {
            // 独占标题与音效行之间的空隙，避免较宽的数字被标题框或关闭按钮截掉。
            var title = settings.GetChild("Title").asTextField;
            recordingClock = new GTextField
            {
                name = "RecordingClock", touchable = false, singleLine = true,
                align = AlignType.Center, verticalAlign = VertAlignType.Middle, autoSize = AutoSizeType.Shrink,
                textFormat = new TextFormat { font = title.textFormat.font, size = 34, color = title.color }
            };
            recordingClock.SetSize(title.width, 54);
            recordingClock.SetXY(title.x, title.y + title.height + 5);
            settings.AddChild(recordingClock);
        }
        recordingClock.visible = true;
        recordingClock.text = $"录屏中  {seconds / 60:00}:{seconds % 60:00}";
    }

    private void Back()
    {
        if (page == null || !page.touchable) return;
        if (page == settings) FairyGuiMotion.Close(settings, Dismiss);
        else FairyGuiMotion.Close(page, () => Show(settings));
    }

    private void AddRecordingButton(GButton helpButton)
    {
        if (helpButton == null || !(UIPackage.CreateObjectFromURL(helpButton.resourceURL) is GButton record))
            return;

        // 复用帮助按钮的皮肤和按压动效，只在战斗设置里拆分这一行。
        const float gap = 14;
        float width = (helpButton.width - gap) / 2;
        void FitButton(GButton button)
        {
            // 按压动效使用中心轴，缩窄时保持左边缘不变，避免入场动画结束后两侧偏移。
            button.SetSize(width, button.height, ignorePivot: true);
            button.GetChild("Background").width = width;
            button.GetChild("title").width = width - 40;
        }
        FitButton(helpButton);
        FitButton(record);
        record.name = "StartBattleRecording";
        record.title = "开始录屏";
        record.SetXY(helpButton.x + width + gap, helpButton.y);
        settings.AddChild(record);
        record.onClick.Add(() =>
        {
            if (page != settings || !DouyinBattleRecorder.CanStartRecording) return;
            DouyinBattleRecorder.TryStartRecording();
            FairyGuiMotion.Close(settings, Dismiss);
        });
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
        RefreshRecordingClock();
        if (Input.GetKeyDown(KeyCode.Escape)) Back();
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
        FairyGuiViewport.FitCentered(page, FairyGuiViewport.RootSafe);
    }

    private void ReturnToMenu()
    {
        var fsm = SceneFSM.Instance;
        if (!IsOpen || page != confirmation || !page.touchable ||
            !fsm || fsm.IsTransitioning || fsm.CurrentStateEnum != GameState.Gameplay) return;
        Dismiss();
        fsm.LoadState(GameState.Menu);
    }

    internal void Dismiss()
    {
        if (resumeScale > 0f && Time.timeScale == 0f) Time.timeScale = resumeScale;
        resumeScale = 0f;
        modal?.Dispose();
        if (settings != null && !settings.isDisposed) settings.Dispose();
        if (help != null && !help.isDisposed) help.Dispose();
        if (confirmation != null && !confirmation.isDisposed) confirmation.Dispose();
        recordingClock = null;
        modal = page = settings = help = confirmation = null;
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
