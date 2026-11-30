using System;
using UnityEngine;

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
using TTSDK;
#endif

/// <summary>
/// 抖音小游戏激励视频广告封装。
///
/// 调用 <see cref="Show(string, Action)"/> 传入广告位 ID 和奖励回调。
/// 只有广告被完整观看并关闭时，才会执行奖励回调；加载失败、展示失败或提前关闭均不会执行。
/// </summary>
[DisallowMultipleComponent]
public sealed class DouyinRewardedVideoAd : MonoBehaviour
{
    private const string BootstrapObjectName = "DouyinRewardedVideoAd";

    private static DouyinRewardedVideoAd _instance;

    private bool _requestInProgress;
    private Action<bool> _onResult;

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
    private TTRewardedVideoAd _rewardedVideoAd;
    private AdLoadDelegate _loadHandler;
    private AdErrorDelegate _errorHandler;
    private RewardedAdClosedDelegate _closeHandler;
    private ulong _requestId;
#endif

    /// <summary>
    /// 展示激励视频广告。
    ///
    /// 此方法应由真实的用户点击触发。只有用户完整观看广告后关闭时，<paramref name="onCompleted"/>
    /// 才会执行；不要在该回调外提前发放奖励。
    /// </summary>
    /// <param name="adUnitId">抖音开发者后台创建的激励视频广告位 ID。</param>
    /// <param name="onCompleted">广告完整观看后的奖励发放逻辑。</param>
    public static void Show(string adUnitId, Action onCompleted)
    {
        if (onCompleted != null)
            ShowWithResult(adUnitId, completed => { if (completed) onCompleted(); });
    }

    public static void ShowWithResult(string adUnitId, Action<bool> onResult)
    {
        if (string.IsNullOrWhiteSpace(adUnitId))
        {
            Debug.LogWarning("[DouyinRewardedVideoAd] 广告位 ID 不能为空，未展示广告。");
            onResult?.Invoke(false);
            return;
        }

        if (onResult == null)
        {
            Debug.LogWarning("[DouyinRewardedVideoAd] 奖励回调不能为空，未展示广告。");
            return;
        }

        GetOrCreateInstance().ShowInternal(adUnitId, onResult);
    }

    private static DouyinRewardedVideoAd GetOrCreateInstance()
    {
        if (_instance != null)
            return _instance;

        GameObject gameObject = new GameObject(BootstrapObjectName);
        DontDestroyOnLoad(gameObject);
        return gameObject.AddComponent<DouyinRewardedVideoAd>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
        _requestInProgress = false;
        _onResult = null;
        ReleaseAd();
#endif

        if (_instance == this)
            _instance = null;
    }

    private void ShowInternal(string adUnitId, Action<bool> onResult)
    {
        if (_requestInProgress)
        {
            Debug.LogWarning("[DouyinRewardedVideoAd] 已有广告请求进行中，忽略本次展示请求。", this);
            onResult(false);
            return;
        }

        // 复用已有的启动脚本，避免多个能力重复调用 TT.InitSDK。
        if (DouyinSidebarRevisit.Instance == null ||
            !DouyinSidebarRevisit.Instance.IsSdkInitialized)
        {
            Debug.LogWarning(
                "[DouyinRewardedVideoAd] TTSDK 尚未初始化完成，未展示广告；请在初始化完成后由用户再次点击。",
                this);
            onResult(false);
            return;
        }

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
        var profile = UserGlobalInfo.Instance;
        var persistence = profile ? profile.GetComponent<UserGlobalInfoPersistence>() : null;
        if (!profile || (persistence && !persistence.IsLoaded))
        {
            Debug.LogWarning("[DouyinRewardedVideoAd] 玩家数据尚未就绪。", this);
            onResult(false);
            return;
        }

        _requestInProgress = true;
        _onResult = onResult;
        ulong requestId = ++_requestId;

        try
        {
            // 激励视频广告全局只允许一个实例；每次展示后都释放并在下次重新创建。
            _rewardedVideoAd = TT.CreateRewardedVideoAd(new CreateRewardedVideoAdParam
            {
                AdUnitId = adUnitId,
                Multiton = false,
                ProgressTip = false,
            });

            _loadHandler = () => { if (_requestId == requestId) HandleAdLoaded(); };
            _errorHandler = (code, message) => { if (_requestId == requestId) HandleAdError(code, message); };
            _closeHandler = (ended, count) => { if (_requestId == requestId) FinishRequest(ended); };
            _rewardedVideoAd.OnLoad += _loadHandler;
            _rewardedVideoAd.OnError += _errorHandler;
            _rewardedVideoAd.OnClose += _closeHandler;
            _rewardedVideoAd.Load();
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[DouyinRewardedVideoAd] 创建广告失败：{exception.Message}", this);
            if (_requestId == requestId) FinishRequest(false);
        }
#else
        Debug.LogWarning(
            "[DouyinRewardedVideoAd] Unity Editor 不调用 TTSDK；请在抖音真机环境测试广告。",
            this);
        onResult(false);
#endif
    }

#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
    private void HandleAdLoaded()
    {
        if (!_requestInProgress || _rewardedVideoAd == null)
            return;

        ulong requestId = _requestId;
        try
        {
            _rewardedVideoAd.Show();
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[DouyinRewardedVideoAd] 展示广告失败：{exception.Message}", this);
            if (_requestId == requestId) FinishRequest(false);
        }
    }

    private void HandleAdError(int errorCode, string errorMessage)
    {
        Debug.LogWarning(
            $"[DouyinRewardedVideoAd] 广告加载失败 ({errorCode})：{errorMessage}",
            this);
        FinishRequest(false);
    }

    private void FinishRequest(bool completed)
    {
        if (!_requestInProgress) return;
        var result = _onResult;
        _requestInProgress = false;
        _onResult = null;
        try { ReleaseAd(); }
        finally
        {
            var profile = UserGlobalInfo.Instance;
            bool grant = completed && profile != null;
            try
            {
                if (grant) profile.RecordRewardedVideoCompletion();
            }
            finally { result?.Invoke(grant); }
        }
    }

    private void ReleaseAd()
    {
        if (_rewardedVideoAd == null)
            return;

        _rewardedVideoAd.OnLoad -= _loadHandler;
        _rewardedVideoAd.OnError -= _errorHandler;
        _rewardedVideoAd.OnClose -= _closeHandler;
        _rewardedVideoAd.Destroy();
        _rewardedVideoAd = null;
    }
#endif
}
