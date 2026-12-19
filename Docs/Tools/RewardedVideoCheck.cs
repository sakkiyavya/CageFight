using System;
using System.Reflection;
using UnityEngine;
using TTSDK;

// Standalone harness. Compile with the real DouyinRewardedVideoAd.cs and UNITY_WEBGL.
// Intentionally outside Assets. No network, player account or live advertising SDK.
namespace UnityEngine
{
    public sealed class DisallowMultipleComponent : Attribute
    {
    }
    public class Object
    {
        public static implicit operator bool(Object x)
        {
            return x != null;
        }
    }
    public class MonoBehaviour : Object
    {
        public GameObject gameObject;
        protected static void Destroy(GameObject g)
        {
        }
        protected static void DontDestroyOnLoad(GameObject g)
        {
        }
    }
    public class GameObject
    {
        public GameObject(string n)
        {
        }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var obj = new T { gameObject = this };
            RewardedVideoCheck.host = obj;
            RewardedVideoCheck.Invoke("Awake");
            return obj;
        }
    }
    public static class Debug
    {
        public static void LogWarning(string s, object obj = null)
        {
        }
    }
    public static class Time
    {
        public static float unscaledDeltaTime = 1f;
    }
    public static class Mathf
    {
        public static float Min(float a, float b)
        {
            return Math.Min(a, b);
        }
    }
}
namespace TTSDK
{
    public delegate void AdErrorDelegate(int n, string message);
    public delegate void RewardedAdClosedDelegate(bool completed, int count);
    public class CreateRewardedVideoAdParam
    {
        public string AdUnitId; public bool Multiton, ProgressTip;
    }
    public class TTRewardedVideoAd
    {
        public AdErrorDelegate OnError;
        public RewardedAdClosedDelegate OnClose;
        public int released;
        public void Show()
        {
            if (TT.failShow)
                throw new Exception("show fixture");
        }
        public void Destroy()
        {
            released++;
            if (TT.failDestroy)
                throw new Exception("destroy fixture");
        }
    }
    public static class TT
    {
        public static bool failShow, failDestroy;
        public static TTRewardedVideoAd ad;
        public static TTRewardedVideoAd CreateRewardedVideoAd(CreateRewardedVideoAdParam param)
        {
            return ad = new TTRewardedVideoAd();
        }
    }
}
public static class DouyinBattleRecorder
{
    public static bool IsSharing;
}
public class DouyinSidebarRevisit
{
    public static DouyinSidebarRevisit Instance = new DouyinSidebarRevisit();
    public bool IsSdkInitialized = true;
}
public class UserGlobalInfoPersistence : UnityEngine.Object
{
    public bool IsLoaded = true;
    public int flushes;
    public void FlushPending()
    {
        flushes++;
    }
}
public class UserGlobalInfo : UnityEngine.Object
{
    public static UserGlobalInfo Instance = new UserGlobalInfo();
    public UserGlobalInfoPersistence persistence = new UserGlobalInfoPersistence();
    public T GetComponent<T>() where T : class
    {
        return persistence as T;
    }
    public int count;
    public void RecordRewardedVideoCompletion()
    {
        count++;
    }
}
public static class RewardedAdSettings
{
    public static string Resolve(string id)
    {
        return id;
    }
}
public static class RewardedVideoCheck
{
    public static MonoBehaviour host;
    public static void Invoke(string name, params object[] p)
    {
        host.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(host, p);
    }
    static int rewards, rejected;
    static void Request()
    {
        DouyinRewardedVideoAd.ShowWithResult("fixture", ok => { if (ok) rewards++; else rejected++; });
    }
    static void Check(bool condition, string msg)
    {
        if (!condition)
            throw new Exception(msg);
        Console.WriteLine("PASS " + msg);
    }
    public static void Main()
    {
        var owner = UserGlobalInfo.Instance;
        DouyinBattleRecorder.IsSharing = true;
        DouyinRewardedVideoAd.ShowWithResult("fixture", ok => Check(!ok, "blocked while sharing"));
        Check(!DouyinRewardedVideoAd.IsBusy && TT.ad == null, "no ad started while sharing");
        DouyinBattleRecorder.IsSharing = false;
        DouyinRewardedVideoAd.ShowWithResult("", ok => Check(!ok, "blank placement"));
        DouyinSidebarRevisit.Instance.IsSdkInitialized = false;
        Request();
        Check(rejected == 1 && TT.ad == null, "SDK not ready");
        DouyinSidebarRevisit.Instance.IsSdkInitialized = true;
        owner.persistence.IsLoaded = false;
        Request();
        Check(rejected == 2 && TT.ad == null, "data not loaded");
        owner.persistence.IsLoaded = true;
        Request();
        var ad = TT.ad;
        Request();
        Check(ad == TT.ad && rejected == 3, "parallel click rejected");
        var ended = ad.OnClose;
        var error = ad.OnError;
        ended(false, 0);
        ended(true, 1);
        Check(rejected == 4 && rewards == 0 && owner.count == 0 && ad.released == 1 && ad.OnClose == null && ad.OnError == null, "early exit and duplicate callback");
        Request();
        error(5, "old");
        ended(true, 1);
        Check(rejected == 4 && TT.ad.released == 0 && rewards == 0, "stale callbacks ignored during next request");
        TT.ad.OnError(9, "error");
        Check(rejected == 5 && owner.count == 0, "SDK error");
        TT.failShow = true;
        Request();
        TT.failShow = false;
        Check(rejected == 6 && TT.ad.released == 1, "show throws");
        Request();
        var complete = TT.ad.OnClose;
        complete(true, 1);
        complete(true, 1);
        Check(owner.count == 1 && owner.persistence.flushes == 1 && rewards == 1 && TT.ad.released == 1, "completed once and flushed once");
        Request();
        UserGlobalInfo.Instance = new UserGlobalInfo();
        TT.ad.OnClose(true, 1);
        Check(owner.count == 1 && UserGlobalInfo.Instance.count == 0 && rejected == 7, "profile change cannot transfer reward");
        UserGlobalInfo.Instance = owner;
        Request();
        var timed = TT.ad.OnClose;
        Invoke("OnApplicationPause", true);
        for (int i = 0; i < 400; i++)
            Invoke("Update");
        Check(rejected == 7 && TT.ad.released == 0, "background pause excluded");
        Invoke("OnApplicationPause", false);
        for (int i = 0; i < 301; i++)
            Invoke("Update");
        Check(rejected == 8 && rewards == 1 && TT.ad.released == 1, "missing callback times out without grant");
        Request();
        timed(true, 1);
        TT.failDestroy = true;
        TT.ad.OnClose(true, 1);
        TT.failDestroy = false;
        Check(owner.count == 2 && rewards == 2 && owner.persistence.flushes == 2, "new request after timeout, destroy throws");
        Request();
        var last = TT.ad.OnClose;
        Invoke("OnDestroy");
        last(true, 1);
        Check(rejected == 9 && owner.count == 2 && TT.ad.released == 1, "host destruction invalidates request");
    }
}
