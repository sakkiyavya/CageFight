using System.Threading;
using System.Threading.Tasks;
using TTSDK;

/// <summary>小游戏的设备本地存档。读写由 SaveLoadSystem 在主线程发起。</summary>
internal sealed class DouyinLocalSaveStorage : ISaveStorage
{
    private readonly ISaveStorage legacy;

    internal DouyinLocalSaveStorage(ISaveStorage legacy) => this.legacy = legacy;

#if UNITY_WEBGL && !UNITY_EDITOR
    internal static bool IsMiniGame { get; } = TT.GetSystemInfo() != null;
#else
    internal static bool IsMiniGame => false;
#endif

    private static string Key(string fileName) => "CageFight.Save." + fileName;
    private static string Backup(string key) => TTFileSystemManager.USER_DATA_PATH + "/" + key + ".json";

    public Task<SaveReadResult> ReadAsync(string fileName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string key = Key(fileName);
        string json = TTStorage.GetStringSync(key, "");
        if (string.IsNullOrWhiteSpace(json))
        {
            var files = TT.GetFileSystemManager();
            string path = Backup(key);
            if (files.AccessSync(path))
            {
                json = files.ReadFileSync(path, "utf8");
                UnityEngine.Debug.LogWarning("[SaveLoad] 主存档不可用，尝试校验本地备份。");
            }
            else if (!TTStorage.HasKeySync(key))
            {
                // 旧档只读。由业务层校验内容，下一次正常保存时再迁移。
                return legacy.ReadAsync(fileName, cancellationToken);
            }
        }
        return Task.FromResult(string.IsNullOrWhiteSpace(json)
            ? new SaveReadResult(SaveLoadResult.Failed(SaveLoadStatus.InvalidData, "小游戏本地存档为空。"))
            : new SaveReadResult(SaveLoadResult.Succeeded(), json));
    }

    public Task<SaveLoadResult> WriteAsync(string fileName, string json, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string key = Key(fileName);
        TTStorage.SetStringSync(key, json);
        // SDK 写入接口没有返回值，必须验证内容，防止容量不足时误报成功。
        if (TTStorage.GetStringSync(key, "") != json)
            return Task.FromResult(SaveLoadResult.Failed(SaveLoadStatus.IoError, "小游戏本地存档写入校验失败。"));
        // 只镜像读回一致的快照。备份失败不改变已提交的主存档结果。
        try
        {
            var files = TT.GetFileSystemManager();
            string path = Backup(key);
            if (!string.IsNullOrEmpty(files.WriteFileSync(path, json, "utf8")) ||
                files.ReadFileSync(path, "utf8") != json)
                UnityEngine.Debug.LogWarning("[SaveLoad] 本地备份校验失败。");
        }
        catch (System.Exception)
        {
            UnityEngine.Debug.LogWarning("[SaveLoad] 本地备份暂不可用。");
        }
        return Task.FromResult(SaveLoadResult.Succeeded());
    }
}
