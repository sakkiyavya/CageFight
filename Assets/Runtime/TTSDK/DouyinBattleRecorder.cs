#if !UNITY_EDITOR && !DOUYIN_DISABLE_BATTLE_RECORDING && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
#define DOUYIN_PLAYER
#endif

using System;
using UnityEngine;
#if DOUYIN_PLAYER
using TTSDK;
using TTSDK.UNBridgeLib.LitJson;
#endif

/// <summary>每局最多录制一次。结算页只持有本局编号，视频由 TTSDK 管理。</summary>
public sealed class DouyinBattleRecorder : MonoBehaviour
{
#if DOUYIN_PLAYER
    const int MaxSeconds = 300;
    const int MinimumMs = 3000;
    const float CallbackTimeout = 10f;

    enum Phase { Starting, Recording, Stopping, Ready, TooShort }

    sealed class Clip
    {
        internal long Id;
        internal Phase Phase;
        internal bool Ended;
        internal double StartedAt;
        internal int ElapsedMs;
        // 设置只暂停战斗，平台录制的时长按真实时间计算，停止后不计入编码等待。
        internal int LiveMs => (int)((Time.realtimeSinceStartupAsDouble - StartedAt) * 1000);
        internal float Remaining = CallbackTimeout;
        internal string Path;
    }

    static DouyinBattleRecorder instance;
    static long serial;
    // TTSDK 的录屏器全局唯一。旧局 Stop 回调前不能启动新局，否则可能分享上一局。
    Clip current, capturing;
    TTGameRecorder recorder;
    TTAppLifeCycle lifecycle;
    bool paused, hidden, adBusy, canStart;
    long shareRequest;
    float shareTimeout;

    public static event Action Changed;
    public static long CurrentId => instance ? instance.current?.Id ?? 0 : 0;
    internal static bool CanStartRecording => instance && instance.canStart;
    public static bool IsRecording => instance && instance.current?.Phase == Phase.Recording;
    internal static int RecordingSeconds => IsRecording ? Math.Min(MaxSeconds, instance.current.LiveMs / 1000) : -1;
    public static bool IsSharing => instance && instance.shareRequest != 0;

    static bool HasResult(long id, Phase phase) =>
        id != 0 && id == CurrentId && instance.current.Ended && instance.current.Phase == phase;

    public static bool IsReady(long id) => HasResult(id, Phase.Ready);
    public static bool IsPreparing(long id) => HasResult(id, Phase.Starting) || HasResult(id, Phase.Stopping);
    public static bool IsTooShort(long id) => HasResult(id, Phase.TooShort);
    public static bool CanShare(long id) =>
        IsReady(id) && !IsSharing && !instance.paused && !instance.hidden && !DouyinRewardedVideoAd.IsBusy;

    internal static void BeginBattle()
    {
        DiscardCurrent();
        if (LocalContentPreview.Active) return;
        if (!instance)
        {
            var host = new GameObject(nameof(DouyinBattleRecorder));
            DontDestroyOnLoad(host);
            instance = host.AddComponent<DouyinBattleRecorder>();
        }
        instance.canStart = true;
    }

    // 只从战斗设置的点击回调进入。不排队，避免切回前台或 SDK 就绪后突然开始录制。
    internal static bool TryStartRecording()
    {
        if (!CanStartRecording) return false;
        if (instance.paused || instance.hidden || instance.capturing != null ||
            DouyinRewardedVideoAd.IsBusy || DouyinSidebarRevisit.Instance?.IsSdkInitialized != true)
        {
            ShowMessage("录屏暂未就绪，请稍后重试");
            return false;
        }

        instance.canStart = false;
        var clip = new Clip { Id = ++serial };
        instance.current = clip;
        instance.StartCapture(clip);
        return instance.current == clip;
    }

    internal static void EndBattle(bool settled)
    {
        if (!instance) return;
        instance.canStart = false;
        if (instance.current == null) return;
        var clip = instance.current;
        if (!settled)
        {
            DiscardCurrent();
            return;
        }
        clip.Ended = true;
        if (clip.Phase == Phase.Recording) instance.StopCapture(clip);
        else Notify();
    }

    public static void Release(long id)
    {
        if (id != 0 && id == CurrentId) DiscardCurrent();
    }

    public static void DiscardCurrent()
    {
        if (!instance) return;
        instance.canStart = false;
        if (instance.current == null) return;
        var clip = instance.current;
        instance.current = null;
        instance.shareRequest = 0;
        clip.Path = null;
        if (clip.Phase == Phase.Recording) instance.StopCapture(clip);
        Notify();
    }

    void Update()
    {
        if (paused || hidden) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 1f);
        if (adBusy != DouyinRewardedVideoAd.IsBusy)
        {
            adBusy = DouyinRewardedVideoAd.IsBusy;
            Notify();
        }
        if (IsSharing && (shareTimeout -= dt) <= 0) FinishShare(shareRequest, failed: true);
        var active = capturing;
        if (active != null && (active.Remaining -= dt) <= 0)
        {
            if (active.Phase == Phase.Stopping) Fail(active);
            else
            {
                if (active.Phase == Phase.Starting && active == current) DiscardCurrent();
                StopCapture(active);
            }
        }
    }

    void StartCapture(Clip clip)
    {
        try
        {
            if (!CanIUse.GetGameRecorder || !CanIUse.TTGameRecorder.Start ||
                !CanIUse.TTGameRecorder.Stop || !CanIUse.ShareAppMessage)
            {
                ShowMessage("当前设备不支持录屏");
                DiscardCurrent();
                return;
            }
            recorder = TT.GetGameRecorder();
            if (recorder == null || (CanIUse.TTGameRecorder.GetEnabled && !recorder.GetEnabled()))
            {
                ShowMessage("当前无法录屏，请检查录屏权限");
                DiscardCurrent();
                return;
            }
            if (lifecycle == null && (lifecycle = TT.GetAppLifeCycle()) != null)
            {
                lifecycle.OnHide += OnHide;
                lifecycle.OnShow += OnShow;
            }

            capturing = clip;
            clip.Phase = Phase.Starting;
            clip.Remaining = CallbackTimeout;
            // 不申请麦克风或强制唤起授权。录屏权限关闭时由错误回调结束本局录制。
            if (!recorder.Start(false, MaxSeconds, () => Started(clip),
                    (code, _) => Fail(clip, code), path => Complete(clip, path)))
                Fail(clip);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[DouyinBattleRecorder] 无法启动录屏：{ex.Message}");
            if (capturing == clip) Fail(clip);
            else if (current == clip)
            {
                ShowMessage("当前无法录屏");
                DiscardCurrent();
            }
        }
    }

    void Started(Clip clip)
    {
        if (capturing != clip || clip.Phase != Phase.Starting) return;
        clip.StartedAt = Time.realtimeSinceStartupAsDouble;
        clip.Phase = Phase.Recording;
        clip.Remaining = MaxSeconds + 1;
        if (clip != current || clip.Ended) StopCapture(clip);
        else Notify();
    }

    void StopCapture(Clip clip)
    {
        if (capturing != clip || clip.Phase == Phase.Stopping) return;
        if (clip.Phase == Phase.Recording)
            clip.ElapsedMs = clip.LiveMs;
        clip.Phase = Phase.Stopping;
        clip.Remaining = CallbackTimeout;
        Notify();
        try
        {
            if (!recorder.Stop(path => Complete(clip, path), (code, _) => Fail(clip, code)))
                Fail(clip);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[DouyinBattleRecorder] 停止录屏失败：{ex.Message}");
            Fail(clip);
        }
    }

    void Complete(Clip clip, string path)
    {
        if (capturing != clip) return;
        if (current != clip) { capturing = null; return; }
        // 自然达到平台时限也会返回视频，结算时无需再次 Stop。
        int ms = clip.Phase == Phase.Recording ? clip.LiveMs : clip.ElapsedMs;
        try
        {
            int duration = recorder.GetRecordDuration();
            if (duration > 0) ms = duration;
        }
        catch (Exception) { /* 部分宿主仅返回视频路径，按前台录制时间判断。 */ }
        capturing = null;
        if (ms < MinimumMs) clip.Phase = Phase.TooShort;
        else if (string.IsNullOrWhiteSpace(path)) current = null;
        else
        {
            clip.Path = path;
            clip.Phase = Phase.Ready;
        }
        Notify();
    }

    void Fail(Clip clip, int code = 0)
    {
        if (capturing != clip) return;
        capturing = null;
        if (current != clip) return;
        bool shortClip = clip.Phase == Phase.Stopping && clip.ElapsedMs < MinimumMs;
        if (clip.Phase != Phase.Starting)
        {
            try { shortClip |= recorder.GetVideoRecordState() == TTGameRecorder.VideoRecordState.RECORD_VIDEO_TOO_SHORT; }
            catch (Exception) { /* 宿主不可用时保留本地时长判断。 */ }
        }
        if (shortClip) clip.Phase = Phase.TooShort;
        else
        {
            current = null;
            if (clip.Phase == Phase.Starting && !clip.Ended) ShowMessage("当前无法录屏");
            Debug.LogWarning($"[DouyinBattleRecorder] 本局录屏不可用（{code}）。");
        }
        Notify();
    }

    /// <summary>仅供本局结算页用户点击。取消或失败后可再次分享，始终与广告互斥。</summary>
    public static bool Share(long id)
    {
        if (!CanShare(id)) return false;
        var host = instance;
        long token = ++serial;
        host.shareRequest = token;
        host.shareTimeout = 30f;
        try
        {
            string path = host.current.Path;
            // 无效的临时路径可能让宿主回退到相机，分享前需再次验证文件。
            if (string.IsNullOrWhiteSpace(path) || TT.GetFileSystemManager()?.AccessSync(path) != true)
            {
                Release(id);
                ShowMessage("本局录屏已失效");
                return false;
            }
            Notify();
            if (host.shareRequest != token) return false;
            var message = new JsonData
            {
                ["channel"] = "video",
                ["extra"] = new JsonData { ["videoPath"] = path }
            };
            TT.ShareAppMessage(message, _ => host.FinishShare(token),
                _ => host.FinishShare(token, failed: true), () => host.FinishShare(token));
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[DouyinBattleRecorder] 分享未能调起：{ex.Message}");
        }
        host.FinishShare(token, failed: true);
        return false;
    }

    static void ShowMessage(string title)
    {
        try { TT.ShowToast(new TTShowToastParam { title = title, icon = "none", duration = 2000 }); }
        catch (Exception ex) { Debug.LogWarning($"[DouyinBattleRecorder] {title}：{ex.Message}"); }
    }

    void FinishShare(long token, bool failed = false)
    {
        if (shareRequest != token) return;
        shareRequest = 0;
        if (failed && current?.Phase == Phase.Ready) ShowMessage("分享失败，请重试");
        Notify();
    }

    void OnApplicationPause(bool value)
    {
        paused = value;
        if (value) InterruptBattle();
        Notify();
    }

    void OnHide()
    {
        hidden = true;
        InterruptBattle();
        Notify();
    }

    void OnShow(System.Collections.Generic.Dictionary<string, object> _)
    {
        hidden = false;
        Notify();
    }

    void InterruptBattle()
    {
        // C# 录屏器无暂停接口。退后台时放弃未完成的片段，分享和广告导致的切换保留结算。
        if (current != null && !current.Ended && current.Phase != Phase.Ready) DiscardCurrent();
    }

    void OnDestroy()
    {
        if (instance != this) return;
        DiscardCurrent();
        if (lifecycle != null)
        {
            lifecycle.OnHide -= OnHide;
            lifecycle.OnShow -= OnShow;
        }
        instance = null;
        Changed = null;
    }

    static void Notify()
    {
        try { Changed?.Invoke(); }
        catch (Exception ex) { Debug.LogException(ex); }
    }
#else
    public static event Action Changed { add { } remove { } }
    public static long CurrentId => 0;
    internal static bool CanStartRecording => false;
    internal static bool TryStartRecording() => false;
    public static bool IsRecording => false;
    internal static int RecordingSeconds => -1;
    public static bool IsSharing => false;
    public static bool IsReady(long id) => false;
    public static bool IsPreparing(long id) => false;
    public static bool IsTooShort(long id) => false;
    public static bool CanShare(long id) => false;
    public static bool Share(long id) => false;
    public static void Release(long id) { }
    public static void DiscardCurrent() { }
    internal static void BeginBattle() { }
    internal static void EndBattle(bool settled) { }
#endif
}
