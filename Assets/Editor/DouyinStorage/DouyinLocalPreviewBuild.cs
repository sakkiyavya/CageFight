using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

[InitializeOnLoad]
internal static class DouyinLocalPreviewBuild
{
    private const string Menu = "Tools/抖音小游戏/一键重建并打开本地预览";
    private const string Queued = "CageFight.DouyinLocalPreviewBuild.Queued";
    private const string Report = "Logs/DouyinLocalPreviewBuild.log";
    private const string SdkSettingsPath = "Assets/Editor/StarkBuilderSetting.asset";
    private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool running;

    static DouyinLocalPreviewBuild() => EditorApplication.update += BuildWhenReady;

    [MenuItem(Menu, true)]
    private static bool CanRequestBuild() => Application.platform == RuntimePlatform.WindowsEditor &&
        !running && !SessionState.GetBool(Queued, false) &&
        !EditorApplication.isPlayingOrWillChangePlaymode && !BuildPipeline.isBuildingPlayer;

    [MenuItem(Menu)]
    private static void RequestBuild()
    {
        if (!CanRequestBuild() || !EditorSceneManager.SaveOpenScenes()) return;
        Directory.CreateDirectory("Logs");
        File.WriteAllText(Report, string.Empty);
        AssetDatabase.SaveAssets();
        SessionState.SetBool(Queued, true);
        AssetDatabase.Refresh();
    }

    private static void BuildWhenReady()
    {
        if (!SessionState.GetBool(Queued, false) || running ||
            EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
            EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer) return;

        string package = null;
        try
        {
            if (EditorUtility.scriptCompilationFailed)
                throw new InvalidOperationException("Unity 脚本编译失败，请先修复 Console 里的错误。");

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                Log("切换到 WebGL 构建平台。");
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                    throw new InvalidOperationException("无法切换到 WebGL，请检查 Unity 的 WebGL Build Support。");
                return;
            }

            SessionState.SetBool(Queued, false);
            running = true;
            var source = AssetDatabase.LoadMainAssetAtPath(SdkSettingsPath);
            if (source == null) throw new InvalidOperationException("找不到项目的抖音 SDK 构建设置。");
            var serialized = new SerializedObject(source);
            string output = serialized.FindProperty("OutputDir").stringValue;
            string appId = serialized.FindProperty("_appId").stringValue;
            if (string.IsNullOrWhiteSpace(output) || string.IsNullOrWhiteSpace(appId))
                throw new InvalidOperationException("请在抖音 SDK 设置中填写导出目录和 App ID。");

            string version = "cagefight-preview-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
            string preview = Path.GetFullPath(Path.Combine(output, "CageFight-Preview"));
            // Unity rejects player build destinations under its internal Library folder.
            string staging = Path.GetFullPath(Path.Combine(output, ".cagefight-preview-staging", version));
            Directory.CreateDirectory(staging);
            Export(source, staging, version);
            string zip = Directory.GetFiles(staging, "webgl_package-*.zip").Single();
            VerifyPackage(zip, version);
            Directory.CreateDirectory(preview);
            package = Path.Combine(preview, version + ".zip");
            File.Copy(zip, package);
            WritePreviewConfig(preview, appId, package);
            Log("已导出 " + package);
            try { Directory.Delete(staging, true); }
            catch (IOException error) { Debug.LogWarning("[DouyinPreview] 无法清理临时构建目录：" + error.Message); }
            catch (UnauthorizedAccessException error) { Debug.LogWarning("[DouyinPreview] 无法清理临时构建目录：" + error.Message); }
            Log("正在让抖音开发者工具加载新版。");
            EditorUtility.DisplayProgressBar("抖音小游戏本地预览", "正在等待模拟器加载本次导出的 ZIP", .95f);
            OpenPreview(preview, version);
            Log("开发者工具已加载新版 WebGL ZIP。");
        }
        catch (Exception error)
        {
            var cause = error is TargetInvocationException && error.InnerException != null
                ? error.InnerException : error;
            string message = cause.Message;
            if (package != null && File.Exists(package)) message += "\n本地 ZIP 已保留：" + package;
            Log(message, true);
            File.AppendAllText(Report, cause + Environment.NewLine);
            SessionState.SetBool(Queued, false);
        }
        finally
        {
            running = false;
            EditorUtility.ClearProgressBar();
        }
    }

    private static void Export(UnityEngine.Object source, string staging, string version)
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) throw new InvalidOperationException("缺少 Addressables 设置。");
        int builder = settings.DataBuilders.FindIndex(item => item is BuildScriptDouyinUpload);
        if (builder < 0) throw new InvalidOperationException("找不到项目的抖音 dev 资源构建器。");

        var config = new SerializedObject(settings);
        string savedContentState = config.FindProperty("m_ContentStateBuildPath").stringValue;
        string savedCustomState = config.FindProperty("m_CustomContentStateBuildPath").stringValue;
        var hash = config.FindProperty("m_currentHash");
        var savedHash = hash.hash128Value;
        string savedVersion = settings.OverridePlayerVersion;
        string savedShaderPrefix = settings.ShaderBundleCustomNaming;
        var savedShaderNaming = settings.ShaderBundleNaming;
        var savedBuildOption = settings.BuildAddressablesWithPlayerBuild;
        int savedBuilder = settings.ActivePlayerDataBuilderIndex;
        // The SDK syncs its export path back into the Unity project's developer-tool config.
        string projectConfig = Path.GetFullPath("project.config.json");
        byte[] previousConfig = File.Exists(projectConfig) ? File.ReadAllBytes(projectConfig) : null;
        var sdk = UnityEngine.Object.Instantiate(source);
        try
        {
            settings.OverridePlayerVersion = version;
            settings.ShaderBundleNaming = ShaderBundleNaming.Custom;
            settings.ShaderBundleCustomNaming = version;
            settings.ContentStateBuildPath = staging;
            settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            settings.ActivePlayerDataBuilderIndex = builder;

            Log("构建并校验本次预览所需的 dev Addressables 资源。");
            AddressableAssetSettings.BuildPlayerContent(out var result);
            if (result == null || !string.IsNullOrEmpty(result.Error))
                throw new InvalidOperationException(result?.Error ?? "Addressables 构建没有返回结果。");

            Log("导出 Unity WebGL ZIP。");
            var type = sdk.GetType();
            type.GetField("OutputDir", InstanceMembers).SetValue(sdk, staging);
            // The local emulator supports uncompressed entries in the Unity ZIP.
            type.GetField("needCompress", InstanceMembers).SetValue(sdk, false);
            var orientation = type.GetProperty("orientation", InstanceMembers);
            orientation.SetValue(sdk, Enum.Parse(orientation.PropertyType, "Landscape"));
            var oldFormat = type.GetField("isOldBuildFormat", InstanceMembers);
            oldFormat.SetValue(sdk, false);
            type.Assembly.GetType("TTSDK.Tool.DouyinBuilder")
                .GetMethod("BuildWebGL", StaticMembers, null, new[] { type }, null)
                .Invoke(null, new object[] { sdk });
            string webgl = Path.Combine(staging, "webgl");
            if (!File.Exists(Path.Combine(webgl, "Build", "webgl.wasm")))
                throw new InvalidOperationException("Unity 没有生成 WebGL Player，请查看 Console 中的构建错误。");

            oldFormat.SetValue(sdk, true);
            type.Assembly.GetType("TTSDK.Tool.Builder")
                .GetMethod("PackageWebGLPackage", StaticMembers)
                .Invoke(null, new object[] { sdk, webgl, true });
        }
        finally
        {
            settings.OverridePlayerVersion = savedVersion;
            settings.ShaderBundleNaming = savedShaderNaming;
            settings.ShaderBundleCustomNaming = savedShaderPrefix;
            settings.BuildAddressablesWithPlayerBuild = savedBuildOption;
            settings.ActivePlayerDataBuilderIndex = savedBuilder;
            config.Update();
            config.FindProperty("m_ContentStateBuildPath").stringValue = savedContentState;
            config.FindProperty("m_CustomContentStateBuildPath").stringValue = savedCustomState;
            config.FindProperty("m_currentHash").hash128Value = savedHash;
            config.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            UnityEngine.Object.DestroyImmediate(sdk);
            if (previousConfig != null) File.WriteAllBytes(projectConfig, previousConfig);
            else if (File.Exists(projectConfig)) File.Delete(projectConfig);
        }
    }

    private static void VerifyPackage(string file, string version)
    {
        using var stream = File.OpenRead(file);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        if (new[] { "webgl.wasm", "webgl.data", "webgl.framework.js", "scwebgl.json",
                "StreamingAssets/aa/catalog.json", "StreamingAssets/aa/settings.json" }
            .Any(entry => (zip.GetEntry(entry)?.Length ?? 0) == 0))
            throw new InvalidDataException("生成的 Unity ZIP 缺少 WebGL 或 Addressables 文件。");
        using var settings = new StreamReader(zip.GetEntry("StreamingAssets/aa/settings.json").Open());
        if (!settings.ReadToEnd().Contains("catalog_" + version + ".hash"))
            throw new InvalidDataException("生成的 ZIP 没有引用本次发布的 dev 资源目录。");
        using var manifest = new StreamReader(zip.GetEntry("scwebgl.json").Open());
        var package = JsonUtility.FromJson<WebGlManifest>(manifest.ReadToEnd());
        if (string.IsNullOrEmpty(package?.originalWasmMd5))
            throw new InvalidDataException("生成的 ZIP 缺少 WASM 校验值。");
        using var wasm = zip.GetEntry("webgl.wasm").Open();
        using var md5 = MD5.Create();
        string hash = BitConverter.ToString(md5.ComputeHash(wasm)).Replace("-", "");
        if (!string.Equals(hash, package.originalWasmMd5, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("生成的 ZIP 中 WASM 校验值不匹配。");
    }

    private static void WritePreviewConfig(string root, string appId, string package)
    {
        var project = new PreviewProject { appid = appId };
        project.unity.unityEngineVersion = Application.unityVersion;
        project.unity.build.webgl = package;
        File.WriteAllText(Path.Combine(root, "game.json"), JsonUtility.ToJson(new PreviewGame(), true));
        string config = Path.Combine(root, "project.config.json");
        string pending = config + ".tmp";
        File.WriteAllText(pending, JsonUtility.ToJson(project, true));
        if (File.Exists(config)) File.Replace(pending, config, null);
        else File.Move(pending, config);
    }

    private static void OpenPreview(string root, string version)
    {
        var status = RunIde("check-ide-status", root);
        if (!status.ideOnline)
        {
            RunIde("start-ide", root);
            var startup = Stopwatch.StartNew();
            do
            {
                status = RunIde("check-ide-status", root);
                if (status.ideOnline) break;
                Thread.Sleep(1000);
            } while (startup.Elapsed < TimeSpan.FromSeconds(60));
            if (!status.ideOnline)
                throw new TimeoutException("抖音开发者工具已发起启动，但本地连接尚未就绪。");
        }
        if (status.loginExpired)
            throw new InvalidOperationException("请先在抖音开发者工具登录，再打开本地预览。");

        var current = RunIde("get-project-windows-info", root);
        foreach (var window in MatchingWindows(current, root))
            RunIde("close-project-window --window-id " + window.id, root);
        RunIde("open-project-window --path \"%CAGEFIGHT_PREVIEW_ROOT%\" --type microgame", root);

        string catalog = "catalog_" + version;
        var timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < TimeSpan.FromSeconds(90))
        {
            var windows = RunIde("get-project-windows-info", root);
            foreach (var window in MatchingWindows(windows, root))
            {
                if (!window.project.trusted)
                    throw new InvalidOperationException("请在开发者工具中信任本地预览目录。");
                var console = RunIde("miniapp-get-console-messages --window-id " + window.id,
                    root, allowFailure: true);
                if (console?.result?.Any(item => item.messageText != null &&
                    (item.messageText.Contains(catalog + ".hash") ||
                     item.messageText.Contains(catalog + ".json"))) == true) return;
            }
            Thread.Sleep(1000);
        }
        throw new TimeoutException("已打开抖音开发者工具，但未能确认它加载了新版 ZIP。");
    }

    private static IdeWindow[] MatchingWindows(IdeReply reply, string root) =>
        (reply?.codeWindows ?? Array.Empty<IdeWindow>()).Where(window =>
            string.Equals(window.project?.uri?.fsPath, root, StringComparison.OrdinalIgnoreCase)).ToArray();

    private static IdeReply RunIde(string command, string root, bool allowFailure = false)
    {
        var info = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
            Arguments = "/d /v:off /c douyinide.cmd " + command +
                (command == "start-ide" ? string.Empty : " -c CageFightUnity"),
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };
        info.EnvironmentVariables["CAGEFIGHT_PREVIEW_ROOT"] = root;
        info.EnvironmentVariables.Remove("DOUYIN_TOS_AK");
        info.EnvironmentVariables.Remove("DOUYIN_TOS_SK");
        using var process = new Process { StartInfo = info };
        var output = new ConcurrentQueue<string>();
        var errors = new ConcurrentQueue<string>();
        var outputClosed = new TaskCompletionSource<bool>();
        var errorsClosed = new TaskCompletionSource<bool>();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) outputClosed.TrySetResult(true);
            else output.Enqueue(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) errorsClosed.TrySetResult(true);
            else errors.Enqueue(e.Data);
        };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(75000))
        {
            process.Kill();
            if (allowFailure) return null;
            throw new TimeoutException("抖音开发者工具命令超时：" + command.Split(' ')[0]);
        }
        // A newly launched IDE can inherit the console pipes from its launcher.
        // Consume the reply without requiring those pipes to close with the CLI.
        outputClosed.Task.Wait(1500);
        string response = string.Join("\n", output).Trim();
        var reply = response.StartsWith("{", StringComparison.Ordinal) ? JsonUtility.FromJson<IdeReply>(response) : null;
        if (process.ExitCode == 0)
        {
            if (command == "start-ide") return reply;
            if (reply != null && (reply.ok || command == "check-ide-status")) return reply;
        }
        if (allowFailure) return null;
        errorsClosed.Task.Wait(500);
        string detail = reply?.error ?? string.Join("\n", errors).Trim();
        if (string.IsNullOrWhiteSpace(detail)) detail = response;
        throw new InvalidOperationException("抖音开发者工具：" + detail);
    }

    private static void Log(string message, bool error = false)
    {
        File.AppendAllText(Report, DateTime.Now.ToString("HH:mm:ss ") + message + Environment.NewLine);
        if (error) Debug.LogError("[DouyinPreview] " + message);
        else Debug.Log("[DouyinPreview] " + message);
    }

    [Serializable] private sealed class PreviewProject
    {
        public string appid;
        public string projectname = "CageFight 本地预览";
        public UnityProject unity = new UnityProject();
        public PreviewSettings setting = new PreviewSettings();
    }
    [Serializable] private sealed class UnityProject
    {
        public string publishType = "AndroidWebGLWithIOS";
        public string unityEngineVersion;
        public PreviewBuild build = new PreviewBuild();
    }
    [Serializable] private sealed class PreviewBuild { public string webgl; }
    [Serializable] private sealed class PreviewSettings { public bool urlCheck = true; }
    [Serializable] private sealed class PreviewGame
    {
        public string deviceOrientation = "landscape";
        public string menuButtonStyle = "dark";
        public bool enableIOSHighPerformanceModePlus;
    }
    [Serializable] private sealed class WebGlManifest { public string originalWasmMd5; }
    [Serializable] private sealed class IdeReply
    {
        public bool ok;
        public bool ideOnline;
        public bool loginExpired;
        public string error;
        public IdeWindow[] codeWindows;
        public IdeMessage[] result;
    }
    [Serializable] private sealed class IdeMessage { public string messageText; }
    [Serializable] private sealed class IdeWindow { public int id; public IdeProject project; }
    [Serializable] private sealed class IdeProject { public IdePath uri; public bool trusted; }
    [Serializable] private sealed class IdePath { public string fsPath; }
}
