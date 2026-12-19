// Compile this file with Assets/Runtime/TTSDK/DouyinBattleRecorder.cs and UNITY_WEBGL.
// The recorder and platform are fakes. No game data, network, or real video is involved.
using System;
using System.Collections.Generic;
using System.Reflection;
using TTSDK;
using TTSDK.UNBridgeLib.LitJson;
using UnityEngine;
using Recording = DouyinBattleRecorder;

static class BattleRecorderCheck
{
    internal static MonoBehaviour Host;
    static TTGameRecorder Recorder => TT.Recorder;
    static int checks;

    static void Expect(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        ++checks;
    }

    static void Call(string method, params object[] args) =>
        Host.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Host, args);

    static void Tick(int seconds = 1)
    {
        for (int i = 0; i < seconds; i++)
        {
            Time.realtimeSinceStartupAsDouble++;
            Call("Update");
        }
    }

    static long Begin()
    {
        Recording.BeginBattle();
        Tick();
        return Recording.CurrentId;
    }

    static long Result(int milliseconds)
    {
        long id = Begin();
        Recorder.Started();
        Recording.EndBattle(true);
        Expect(Recording.IsPreparing(id) && !Recording.CanShare(id), "encoding");
        Recorder.Duration = milliseconds;
        Recorder.Completed("ttfile://temp/" + id);
        return id;
    }

    static void Main()
    {
        int changes = 0;
        Recording.Changed += () => changes++;
        long first = Begin();
        Expect(!Recording.IsRecording && Recorder.Starts == 0, "wait for SDK");
        DouyinSidebarRevisit.Instance.IsSdkInitialized = true;
        Tick();
        Recorder.Started();
        Expect(Recording.IsRecording && !Recorder.Audio && Recorder.Limit == 300, "start parameters");
        Tick(300);
        Recorder.Duration = 300000;
        Recorder.TimedOut("ttfile://temp/first");
        Expect(!Recording.IsRecording && !Recording.CanShare(first), "timeout while still playing");
        Recording.EndBattle(true);
        Expect(Recorder.Stops == 0 && Recording.CanShare(first) && TT.Shares == 0, "no duplicate stop or automatic share");

        DouyinRewardedVideoAd.IsBusy = true;
        int previous = changes;
        Tick();
        Expect(changes > previous && !Recording.Share(first), "ad exclusion");
        DouyinRewardedVideoAd.IsBusy = false;
        Tick();
        Expect(Recording.Share(first) && !Recording.Share(first) && TT.Shares == 1, "one click");
        Expect(TT.Channel == "video" && TT.Path == "ttfile://temp/first", "same video");
        TT.Lifecycle.Hide();
        Call("OnApplicationPause", true);
        Tick(40);
        Expect(Recording.IsSharing && Recording.IsReady(first), "publisher keeps result");
        TT.Lifecycle.Show();
        Call("OnApplicationPause", false);
        var staleCancel = TT.Cancel;
        TT.Cancel();
        Expect(Recording.Share(first), "cancel then retry");
        staleCancel();
        Expect(Recording.IsSharing, "late cancellation");
        TT.Failure("unavailable");
        Expect(TT.Toasts == 1 && Recording.Share(first), "error then retry");
        TT.Success(null);
        Expect(!Recording.IsSharing && Recording.Share(first), "success unlocks");
        Tick(31);
        Expect(Recording.CanShare(first), "lost share callback");
        Recording.Share(first);
        var staleSuccess = TT.Success;
        Recording.Release(first);
        Expect(!Recording.IsSharing && !Recording.IsReady(first), "close result");

        long shortId = Result(2999);
        Expect(Recording.IsTooShort(shortId) && !Recording.Share(shortId), "short clip");
        long valid = Result(3000);
        Recording.Release(first);
        Expect(Recording.Share(valid), "three second boundary");
        staleSuccess(null);
        Expect(Recording.IsSharing, "late share from old battle");
        TT.Cancel();
        TT.Exists = false;
        int shares = TT.Shares;
        Expect(!Recording.Share(valid) && TT.Shares == shares && !Recording.IsSharing, "expired file");
        TT.Exists = true;

        Begin();
        Recording.EndBattle(false);
        Recorder.Started();
        var staleStop = Recorder.Completed;
        int starts = Recorder.Starts;
        long retry = Begin();
        Expect(Recorder.Starts == starts, "wait for old stop");
        staleStop("old");
        Tick();
        Recorder.Started();
        staleStop("stale");
        Expect(Recording.IsRecording && Recording.CurrentId == retry, "ignore stale callback");
        int stops = Recorder.Stops;
        TT.Lifecycle.Hide();
        Call("OnApplicationPause", true);
        Expect(Recorder.Stops == stops + 1 && Recording.CurrentId == 0, "background stops once");
        Recorder.Completed("background");
        TT.Lifecycle.Show();
        Call("OnApplicationPause", false);
        Tick();
        Expect(!Recording.IsRecording, "foreground does not start another clip");

        Begin();
        Recorder.Started();
        Recording.DiscardCurrent();
        Recorder.Completed("discarded");
        Expect(Recording.CurrentId == 0, "HUD opt out");
        Begin();
        Recorder.Failed(10208, "denied");
        Expect(Recording.CurrentId == 0, "permission denied");
        CanIUse.GetGameRecorder = false;
        Expect(Begin() == 0, "unsupported");
        CanIUse.GetGameRecorder = true;
        Begin();
        Recorder.Started();
        Recording.EndBattle(true);
        Recorder.Duration = 10000;
        Recorder.Completed(" ");
        Expect(Recording.CurrentId == 0, "blank path");
        long missing = Begin();
        Recorder.Started();
        Tick(5);
        Recording.EndBattle(true);
        Tick(11);
        Expect(!Recording.IsPreparing(missing) && !Recording.IsReady(missing), "lost stop callback");
        long late = Begin();
        Recording.EndBattle(true);
        Recorder.Started();
        Recorder.Failed(1, "too short");
        Expect(Recording.IsTooShort(late), "finish before started");
        Console.WriteLine("Battle recorder checks passed: " + checks);
    }
}

public sealed class DouyinSidebarRevisit
{
    public static readonly DouyinSidebarRevisit Instance = new DouyinSidebarRevisit();
    public bool IsSdkInitialized;
}
public static class LocalContentPreview { public static bool Active => false; }
public static class DouyinRewardedVideoAd { public static bool IsBusy; }

namespace UnityEngine
{
    public class MonoBehaviour
    {
        public static implicit operator bool(MonoBehaviour value) => value != null;
        protected static void DontDestroyOnLoad(GameObject obj) { }
    }
    public class GameObject
    {
        public GameObject(string name) { }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var host = new T();
            BattleRecorderCheck.Host = host;
            return host;
        }
    }
    public static class Time
    {
        public static double realtimeSinceStartupAsDouble;
        public static float unscaledDeltaTime => 1;
    }
    public static class Mathf { public static float Min(float a, float b) => Math.Min(a, b); }
    public static class Debug
    {
        public static void LogWarning(string message) { }
        public static void LogException(Exception ex) => throw ex;
    }
}

namespace TTSDK.UNBridgeLib.LitJson
{
    public class JsonData : Dictionary<string, JsonData>
    {
        string value;
        public static implicit operator JsonData(string value) => new JsonData { value = value };
        public override string ToString() => value;
    }
}
namespace TTSDK
{
    public static class CanIUse
    {
        public static bool GetGameRecorder = true, ShareAppMessage = true;
        public static class TTGameRecorder { public static bool GetEnabled = true, Start = true, Stop = true; }
    }
    public class TTAppLifeCycle
    {
        public event Action OnHide;
        public event Action<Dictionary<string, object>> OnShow;
        public void Hide() => OnHide();
        public void Show() => OnShow(null);
    }
    public class TTGameRecorder
    {
        public enum VideoRecordState { RECORD_VIDEO_TOO_SHORT, Other }
        public int Starts, Stops, Limit, Duration;
        public bool Audio;
        public Action Started;
        public Action<int, string> Failed;
        public Action<string> Completed, TimedOut;
        public bool GetEnabled() => true;
        public bool Start(bool audio, int limit, Action start, Action<int, string> error, Action<string> timeout)
        {
            Starts++;
            Audio = audio;
            Limit = limit;
            Started = start;
            Failed = error;
            TimedOut = timeout;
            return true;
        }
        public bool Stop(Action<string> complete, Action<int, string> error)
        {
            Stops++;
            Completed = complete;
            Failed = error;
            return true;
        }
        public int GetRecordDuration() => Duration;
        public VideoRecordState GetVideoRecordState() => VideoRecordState.Other;
    }
    public class TTShowToastParam { public string title, icon; public int duration; }
    public class TTFileSystemManager { public bool AccessSync(string path) => TT.Exists; }
    public static class TT
    {
        public static readonly TTGameRecorder Recorder = new TTGameRecorder();
        public static readonly TTAppLifeCycle Lifecycle = new TTAppLifeCycle();
        public static TTGameRecorder GetGameRecorder() => Recorder;
        public static TTAppLifeCycle GetAppLifeCycle() => Lifecycle;
        public static TTFileSystemManager GetFileSystemManager() => new TTFileSystemManager();
        public static bool Exists = true;
        public static int Shares, Toasts;
        public static string Channel, Path;
        public static Action<Dictionary<string, object>> Success;
        public static Action<string> Failure;
        public static Action Cancel;
        public static void ShowToast(TTShowToastParam message) => Toasts++;
        public static void ShareAppMessage(JsonData data, Action<Dictionary<string, object>> success,
            Action<string> failed, Action cancel)
        {
            Shares++;
            Channel = data["channel"].ToString();
            Path = data["extra"]["videoPath"].ToString();
            Success = success;
            Failure = failed;
            Cancel = cancel;
        }
    }
}
