using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// UserGlobalInfo 的唯一存档适配器。只经 SaveLoadManager 读写 JSON，
/// 并在首次读取完成前阻止选装系统使用或覆盖存档数据。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UserGlobalInfo))]
[DefaultExecutionOrder(-990)]
public sealed class UserGlobalInfoPersistence : MonoBehaviour
{
    [SerializeField] private string saveFileName = "user_global_info";
    [SerializeField, Min(0f)] private float saveDelay = 0.5f;

    private UserGlobalInfo userGlobalInfo;
    private Coroutine delayedSave;
    private bool writing;
    private bool readFailed;
    private bool isActive;
    private bool isLoading;
    private bool loadStarted;
    private bool savePending;
    private bool saveUrgent;

    /// <summary>首次读档完成后为 true；未找到存档也视为已完成。</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>首次读档完成后触发一次。</summary>
    public event Action Loaded;

    private void Awake()
    {
        userGlobalInfo = GetComponent<UserGlobalInfo>();
    }

    private void OnEnable()
    {
        isActive = true;
        userGlobalInfo.Changed += HandleChanged;
        if (!loadStarted)
        {
            loadStarted = true;
            StartCoroutine(LoadRoutine());
        }
    }

    private void OnDisable()
    {
        isActive = false;
        if (userGlobalInfo) userGlobalInfo.Changed -= HandleChanged;
        if (delayedSave != null) StopCoroutine(delayedSave);
        delayedSave = null;
    }

    /// <summary>立即请求保存当前全局数据，供退出或显式提交入口调用。</summary>
    public void SaveNow()
    {
        if (LocalContentPreview.Active || readFailed || !IsLoaded || !isActive || SaveLoadManager.Instance == null) return;
        if (writing) { savePending = true; saveUrgent = true; return; }
        if (delayedSave != null) StopCoroutine(delayedSave);
        delayedSave = null;
        // 小游戏本地写入可在同帧完成，不能用 StartCoroutine 的返回值判断是否仍在写。
        StartCoroutine(SaveRoutine());
    }

    private IEnumerator LoadRoutine()
    {
        isLoading = true;
        while (isActive && SaveLoadManager.Instance == null) yield return null;
        if (!isActive) yield break;

        Task<SaveReadResult> task = SaveLoadManager.Instance.LoadAsync(saveFileName);
        while (!task.IsCompleted) yield return null;
        if (!isActive) yield break;

        bool newProfile = false;
        readFailed = true;
        if (task.IsFaulted || task.IsCanceled)
        {
            Debug.LogError("[UserGlobalInfoPersistence] 读取全局存档时发生异常。", this);
        }
        else
        {
            SaveReadResult result = task.Result;
            newProfile = result.Status == SaveLoadStatus.NotFound;
            if (result.IsSuccess)
            {
                readFailed = !userGlobalInfo.TryDeserializeFromJson(result.Json, out string error);
                if (readFailed)
                    Debug.LogError($"[UserGlobalInfoPersistence] 全局存档无效：{error}", this);
            }
            else if (newProfile) readFailed = false;
            else
            {
                Debug.LogError(
                    $"[UserGlobalInfoPersistence] 读取全局存档失败：{result.Message}",
                    this);
            }
        }

        isLoading = false;
        IsLoaded = true;
        if (newProfile) userGlobalInfo.GrantNewProfileBrassKey();
        Loaded?.Invoke();
        if (savePending && !readFailed) StartSaveDelayed();
    }

    private void HandleChanged()
    {
        if (LocalContentPreview.Active || readFailed) return;
        if (!IsLoaded || isLoading)
        {
            savePending = true;
            return;
        }

        StartSaveDelayed();
    }

    private void StartSaveDelayed()
    {
        if (!isActive || readFailed || delayedSave != null) return;
        if (writing) { savePending = true; return; }
        if (saveDelay <= 0f) SaveNow();
        else delayedSave = StartCoroutine(WaitForSave());
    }

    private IEnumerator WaitForSave()
    {
        yield return new WaitForSecondsRealtime(saveDelay);
        delayedSave = null;
        SaveNow();
    }

    internal void FlushPending()
    {
        if (delayedSave != null || savePending) SaveNow();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) FlushPending();
    }

    private IEnumerator SaveRoutine()
    {
        writing = true;
        savePending = false;
        Task<SaveLoadResult> task = SaveLoadManager.Instance.SaveAsync(
            saveFileName,
            userGlobalInfo.SerializeToJson());
        while (!task.IsCompleted) yield return null;
        writing = false;

        if (task.IsFaulted || task.IsCanceled || !task.Result.IsSuccess)
        {
            string error = task.IsFaulted || task.IsCanceled ? "发生异常或取消" : task.Result.Message;
            Debug.LogError($"[UserGlobalInfoPersistence] 保存全局存档失败：{error}", this);
        }
        if (saveUrgent)
        {
            saveUrgent = false;
            savePending = false;
            SaveNow();
        }
        else if (savePending) StartSaveDelayed();
    }
}
