using System;
using System.Collections.Generic;
using UnityEngine;

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
using TTSDK;
using TTSDK.UNBridgeLib.LitJson;
#endif

/// <summary>
/// 抖音小游戏首页侧边栏复访能力。
///
/// 自动在首个场景加载前创建，确保尽早初始化并注册 OnShow：
/// 1. CheckScene 结果决定是否展示“侧边栏复访”入口；
/// 2. UI 的用户点击回调调用 NavigateToSidebarFromUserClick；
/// 3. 最新 OnShow 参数为 homepage + sidebar_card 时，IsReturnedFromSidebar 为 true。
///
/// 本组件只判断复访状态，不负责弹窗、礼包或任何奖励发放。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-32000)]
public sealed class DouyinSidebarRevisit : MonoBehaviour
{
    private const string BootstrapObjectName = "DouyinSidebarRevisit";

    public static DouyinSidebarRevisit Instance { get; private set; }

    /// <summary>TTSDK 是否已初始化完成，可供其他抖音能力安全调用。</summary>
    public bool IsSdkInitialized => _sdkInitialized;

    /// <summary>当前宿主是否支持首页侧边栏入口。</summary>
    public bool IsSidebarSupported { get; private set; }

    /// <summary>
    /// 最新启动/回前台参数是否确认来自首页侧边栏。
    /// 业务层仅应在此值为 true 时展示“领取奖励”。
    /// </summary>
    public bool IsReturnedFromSidebar => ReturnDay == DailyRecruitment.Today;
    internal int ReturnDay { get; private set; }

    /// <summary>最近一次启动参数的场景值，仅用于日志和排查。</summary>
    public string LatestScene { get; private set; } = string.Empty;

    public event Action<bool> SidebarSupportChanged;
    public event Action<bool> SidebarReturnStateChanged;
    /// <summary>仅响应由用户发起的跳转失败，启动时的能力检测失败不打扰玩家。</summary>
    public event Action<int, string> SidebarRequestFailed;

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
    private TTAppLifeCycle _appLifeCycle;
#endif

    private bool _sdkInitialized;
    private bool _isNavigating;
    private int _navigationId;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateBeforeFirstScene()
    {
        if (Instance != null)
            return;

        GameObject gameObject = new GameObject(BootstrapObjectName);
        DontDestroyOnLoad(gameObject);
        gameObject.AddComponent<DouyinSidebarRevisit>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
        // 对应指南的“游戏启动时同步监听”。初始化成功后立即注册 OnShow。
        try { TT.InitSDK(HandleSdkInitialized); }
        catch (Exception e) { Debug.LogWarning($"[DouyinSidebarRevisit] 初始化失败：{e.Message}", this); }
#endif
    }

    private void OnDestroy()
    {
        _isNavigating = false;
#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
        if (_appLifeCycle != null)
            _appLifeCycle.OnShow -= HandleAppShow;
#endif

        if (Instance == this)
            Instance = null;
    }

    /// <summary>
    /// 绑定到“去首页侧边栏”按钮的 OnClick。
    /// 必须从用户点击触发，不要在自动流程、计时器或 Awake 中调用。
    /// </summary>
    public void NavigateToSidebarFromUserClick()
    {
        if (!_sdkInitialized || !IsSidebarSupported)
        {
            NotifyFailed(-1, "当前环境暂不支持侧边栏。");
            return;
        }

        if (_isNavigating)
            return;

        _isNavigating = true;

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
        int id = ++_navigationId;
        try
        {
            TT.NavigateToScene(new JsonData { ["scene"] = "sidebar" },
                () => EndNavigation(id),
                () => { },
                (code, message) => EndNavigation(id, code, message));
            if (_isNavigating) StartCoroutine(WatchNavigation(id));
        }
        catch (Exception e) { EndNavigation(id, -1, e.Message); }
#else
        _isNavigating = false;
        Debug.LogWarning(
            "[DouyinSidebarRevisit] Unity Editor 不调用 TTSDK；请使用真机完整链路测试。",
            this);
#endif
    }

    /// <summary>
    /// 奖励发放完成后由业务层调用，清除当前回流标记。
    /// 不会清除平台启动参数，也不会调用任何 TTSDK API。
    /// </summary>
    public void ConsumeSidebarReturn()
    {
        SetReturnedFromSidebar(false);
    }

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
    private void HandleSdkInitialized(int errorCode, ContainerEnv containerEnvironment)
    {
        if (Instance != this || _sdkInitialized) return;
        if (errorCode != 0 || containerEnvironment == null)
        {
            Debug.LogWarning($"[DouyinSidebarRevisit] TTSDK 初始化失败 ({errorCode})。", this);
            return;
        }

        _sdkInitialized = true;
        try
        {
            _appLifeCycle = TT.GetAppLifeCycle();
            if (_appLifeCycle == null) throw new InvalidOperationException("无法监听 OnShow。");
            _appLifeCycle.OnShow += HandleAppShow;
            TT.CheckScene(TTSideBar.SceneEnum.SideBar, SetSidebarSupport, () => { },
                (code, message) =>
                {
                    SetSidebarSupport(false);
                    Debug.LogWarning($"[DouyinSidebarRevisit] 能力检测失败 ({code})：{message}", this);
                });
        }
        catch (Exception e)
        {
            SetSidebarSupport(false);
            Debug.LogWarning($"[DouyinSidebarRevisit] 无法启用侧边栏：{e.Message}", this);
        }

        // 冷启动可能不会再补发 OnShow，因此用 ContainerEnv 保存第一次启动参数。
        try
        {
            LaunchOption launchOption = containerEnvironment.GetLaunchOptionsSync();
            UpdateReturnState(
                launchOption != null ? launchOption.Scene : string.Empty,
                containerEnvironment.GetLaunchFrom(),
                containerEnvironment.GetLocation());
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                $"[DouyinSidebarRevisit] 读取冷启动参数失败：{exception.Message}",
                this);
        }
    }

    private void HandleAppShow(Dictionary<string, object> launchOptions)
    {
        // 不同 SDK/宿主使用 launch_from 或 launchFrom；两种都兼容。
        UpdateReturnState(
            GetString(launchOptions, "scene"),
            GetString(launchOptions, "launch_from", "launchFrom"),
            GetString(launchOptions, "location"));
    }

    private System.Collections.IEnumerator WatchNavigation(int id)
    {
        yield return new WaitForSecondsRealtime(8f);
        EndNavigation(id, -1, "跳转超时");
    }

    private void EndNavigation(int id, int? errorCode = null, string errorMessage = null)
    {
        if (!_isNavigating || _navigationId != id) return;
        _isNavigating = false;
        if (errorCode.HasValue) NotifyFailed(errorCode.Value, errorMessage);
    }
#endif

    private void SetSidebarSupport(bool supported)
    {
        Debug.Log($"[DouyinSidebarRevisit] 侧边栏能力检测：supported={supported}", this);
        if (IsSidebarSupported == supported)
            return;

        IsSidebarSupported = supported;
        SidebarSupportChanged?.Invoke(supported);
    }

    private void UpdateReturnState(string scene, string launchFrom, string location)
    {
        _isNavigating = false;
        LatestScene = scene ?? string.Empty;

        // scene=1036 也可能对应其他入口，因此不能单独据此发奖。
        bool returnedFromSidebar =
            string.Equals(launchFrom, "homepage", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(location, "sidebar_card", StringComparison.OrdinalIgnoreCase);

        Debug.Log(
            $"[DouyinSidebarRevisit] 入口识别：scene={LatestScene}, launchFrom={launchFrom}, location={location}, returnedFromSidebar={returnedFromSidebar}",
            this);
        SetReturnedFromSidebar(returnedFromSidebar);
    }

    private void SetReturnedFromSidebar(bool returnedFromSidebar)
    {
        int day = returnedFromSidebar ? DailyRecruitment.Today : 0;
        if (ReturnDay == day) return;
        ReturnDay = day;
        SidebarReturnStateChanged?.Invoke(returnedFromSidebar);
    }

    private void NotifyFailed(int errorCode, string errorMessage)
    {
        string message = string.IsNullOrWhiteSpace(errorMessage)
            ? "侧边栏请求失败。"
            : errorMessage;

        Debug.LogWarning(
            $"[DouyinSidebarRevisit] 侧边栏请求失败 ({errorCode})：{message}",
            this);
        SidebarRequestFailed?.Invoke(errorCode, message);
    }

    private static string GetString(
        IReadOnlyDictionary<string, object> dictionary,
        params string[] keys)
    {
        if (dictionary == null || keys == null)
            return string.Empty;

        foreach (string key in keys)
        {
            if (dictionary.TryGetValue(key, out object value) && value != null)
                return Convert.ToString(value) ?? string.Empty;
        }

        return string.Empty;
    }
}
