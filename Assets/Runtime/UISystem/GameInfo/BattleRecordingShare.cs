using System;
using FairyGUI;

/// <summary>One settlement owns one recording, even if its stop callback arrives after the UI opens.</summary>
internal sealed class BattleRecordingShare : IDisposable
{
    readonly long id;
    Action redraw;

    internal BattleRecordingShare(long recordingId) => id = recordingId;

    internal bool Visible => DouyinBattleRecorder.IsPreparing(id) || DouyinBattleRecorder.IsReady(id)
        || DouyinBattleRecorder.IsTooShort(id);
    internal bool Enabled => DouyinBattleRecorder.CanShare(id);
    internal string Caption => DouyinBattleRecorder.IsPreparing(id) ? "视频生成中…"
        : DouyinBattleRecorder.IsTooShort(id) ? "录屏不足 3 秒，无法分享"
        : DouyinBattleRecorder.IsSharing ? "分享中…" : "分享本局视频";

    internal void Bind(GComponent button, GTextField caption)
    {
        button.name = "ShareBattleRecording";
        button.onClick.Add(Share);
        Watch(() =>
        {
            button.visible = Visible;
            button.touchable = Enabled;
            button.grayed = !button.touchable;
            caption.text = Caption;
        });
    }

    internal void Watch(Action refresh)
    {
        redraw = refresh;
        DouyinBattleRecorder.Changed += redraw;
        redraw();
    }

    internal void Share()
    {
        // Keep the platform call on the player gesture and recheck for races with an ad.
        if (redraw != null && Enabled) DouyinBattleRecorder.Share(id);
    }

    public void Dispose()
    {
        if (redraw == null) return;
        DouyinBattleRecorder.Changed -= redraw;
        redraw = null;
        DouyinBattleRecorder.Release(id);
    }
}
