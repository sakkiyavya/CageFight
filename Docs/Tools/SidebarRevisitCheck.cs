// Compile with DouyinSidebarRevisit.cs and UNITY_WEBGL, outside Assets.
// Drive the actual lifecycle and navigation code without a live Douyin account.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TTSDK;

namespace UnityEngine
{
    public class DisallowMultipleComponent : Attribute { }
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int order) { } }
    public enum RuntimeInitializeLoadType { BeforeSceneLoad }
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { }
    }
    public class WaitForSecondsRealtime { public WaitForSecondsRealtime(float time) { } }
    public class GameObject
    {
        public GameObject(string name) { }
        public T AddComponent<T>() where T : new() => new T();
    }
    public class MonoBehaviour
    {
        public static IEnumerator timeout;
        protected GameObject gameObject;
        protected static void DontDestroyOnLoad(GameObject value) { }
        protected static void Destroy(GameObject value) { }
        protected void StartCoroutine(IEnumerator task) { timeout = task; task.MoveNext(); }
    }
    public static class Debug
    {
        public static void Log(string s, object value) { }
        public static void LogWarning(string s, object value) { }
    }
}
namespace TTSDK.UNBridgeLib.LitJson
{
    public class JsonData : Dictionary<string,string> { }
}
namespace TTSDK
{
    public class TTAppLifeCycle { public Action<Dictionary<string,object>> OnShow; }
    public class TTSideBar { public enum SceneEnum { SideBar } }
    public class LaunchOption { public string Scene = "021036"; }
    public class ContainerEnv
    {
        public LaunchOption GetLaunchOptionsSync() => new LaunchOption();
        public string GetLaunchFrom() => "homepage";
        public string GetLocation() => "sidebar_card";
    }
    public static class TT
    {
        public static readonly TTAppLifeCycle lifecycle = new TTAppLifeCycle();
        public static TTAppLifeCycle GetAppLifeCycle() => lifecycle;
        public static Action<int,ContainerEnv> init;
        public static Action<bool> supported;
        public static Action success;
        public static Action<int,string> fail;
        public static bool throws;
        public static int attempts;
        public static void InitSDK(Action<int,ContainerEnv> callback) => init = callback;
        public static void CheckScene(TTSideBar.SceneEnum scene, Action<bool> answer, Action done, Action<int,string> error)
            => supported = answer;
        public static void NavigateToScene(UNBridgeLib.LitJson.JsonData data, Action ok, Action done, Action<int,string> error)
        {
            if (data["scene"] != "sidebar") throw new Exception("wrong scene");
            attempts++;
            if (throws) throw new InvalidOperationException("unavailable");
            success = ok;
            fail = error;
        }
    }
}
static class DailyRecruitment { public static int Today = 100; }

static class SidebarRevisitCheck
{
    static void Check(bool ok, string test)
    {
        if (!ok) throw new Exception(test);
        Console.WriteLine("PASS " + test);
    }

    public static void Main()
    {
        var sidebar = new DouyinSidebarRevisit();
        int updates = 0, errors = 0;
        sidebar.SidebarSupportChanged += _ => updates++;
        sidebar.SidebarRequestFailed += (_, message) => errors++;
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(DouyinSidebarRevisit).GetMethod("Awake", flags).Invoke(sidebar, null);
        Check(!sidebar.IsSidebarSupported && !sidebar.IsSdkInitialized, "initially hidden");
        TT.init(0, new ContainerEnv());
        Check(sidebar.IsSdkInitialized && !sidebar.IsSidebarSupported && sidebar.IsReturnedFromSidebar,
            "cold sidebar launch before support result");
        TT.supported(false);
        sidebar.NavigateToSidebarFromUserClick();
        Check(TT.attempts == 0 && errors == 1, "unsupported host");
        TT.supported(true);
        TT.supported(true);
        Check(sidebar.IsSidebarSupported && updates == 1, "delayed support and duplicate result");
        TT.lifecycle.OnShow(new Dictionary<string,object>{{"scene", "021036"}});
        Check(!sidebar.IsReturnedFromSidebar, "scene alone cannot grant");
        sidebar.NavigateToSidebarFromUserClick();
        sidebar.NavigateToSidebarFromUserClick();
        var stale = TT.fail;
        Check(TT.attempts == 1, "overlapping request ignored");
        TT.fail(1, "offline");
        sidebar.NavigateToSidebarFromUserClick();
        stale(1, "stale");
        TT.success();
        Check(TT.attempts == 2 && errors == 2 && !sidebar.IsReturnedFromSidebar,
            "retry succeeds without award and ignores stale callback");
        foreach (var key in new[]{"launch_from","launchFrom"})
        {
            TT.lifecycle.OnShow(new Dictionary<string,object>{{key,"homepage"},{"location","sidebar_card"}});
            Check(sidebar.IsReturnedFromSidebar, "hot return using " + key);
            sidebar.ConsumeSidebarReturn();
            Check(!sidebar.IsReturnedFromSidebar, "consumed " + key);
        }
        TT.throws = true;
        sidebar.NavigateToSidebarFromUserClick();
        TT.throws = false;
        sidebar.NavigateToSidebarFromUserClick();
        Check(errors == 3 && TT.attempts == 4, "synchronous error unlocks retry");
        UnityEngine.MonoBehaviour.timeout.MoveNext();
        sidebar.NavigateToSidebarFromUserClick();
        Check(errors == 4 && TT.attempts == 5, "missing callback times out");
        TT.lifecycle.OnShow(new Dictionary<string,object>{{"launchFrom","homepage"},{"location","sidebar_card"}});
        TT.fail(1,"late");
        Check(errors == 4 && sidebar.IsReturnedFromSidebar, "return supersedes pending request");
        DailyRecruitment.Today++;
        Check(!sidebar.IsReturnedFromSidebar, "return does not carry over midnight");
        typeof(DouyinSidebarRevisit).GetMethod("OnDestroy", flags).Invoke(sidebar, null);
        Check(TT.lifecycle.OnShow == null && DouyinSidebarRevisit.Instance == null, "clean shutdown");
    }
}
