using System;
using System.Collections.Generic;
#if UNITY_EDITOR
using System.Linq;
#endif
using FairyGUI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>
/// 从 Addressables 远程资源加载已发布的 FairyGUI 包（bytes + atlas 纹理），
/// 避免把体积巨大的 atlas 打进首包。资源在 Addressables 组 "Remote FairyGUI" 中，
/// 每个包打一个标签 <c>fgui_包名</c>。
/// </summary>
public static class FairyGuiPackageLoader
{
    private sealed class PackageState
    {
        public int MotionUsers;
        public Action<bool> Finished;
        public bool Ready;
        public bool Failed;
        public float RetryAt;
        public bool OwnsPackage;
        public AsyncOperationHandle<IList<UnityEngine.Object>> Handle;
        public Action<AsyncOperationHandle<IList<UnityEngine.Object>>> Completion;
        public readonly Dictionary<string, Texture2D> Textures =
            new Dictionary<string, Texture2D>(StringComparer.Ordinal);
    }

    // Only short-lived handbook motion packages use this lease. The shared UI packages
    // keep their existing lifetime. Identical requests share one Addressables operation.
    internal sealed class MotionLease : IDisposable
    {
        readonly string package;
        PackageState state;
        Action<bool> callback;

        internal MotionLease(string prefabKey)
        {
            package = "BookMotion" + prefabKey.Replace(" ", "").Replace("-", "");
            if (!States.TryGetValue(package, out state))
            {
                if (IsReady(package))
                    States.Add(package, new PackageState { Ready = true });
                else
                    BeginLoad(package);
                state = States[package];
            }
            state.MotionUsers++;
        }

        internal void WhenReady(Action<bool> onReady)
        {
            if (callback != null) state.Finished -= callback;
            callback = null;
            if (state.Ready || state.Failed)
                onReady(state.Ready);
            else
            {
                callback = onReady;
                state.Finished += callback;
            }
        }

        public void Dispose()
        {
            var old = state;
            if (old == null) return;
            state = null;
            if (callback != null) old.Finished -= callback;
            callback = null;
            if (--old.MotionUsers != 0 || !States.TryGetValue(package, out var current) || current != old)
                return;
            States.Remove(package);
            if (old.OwnsPackage && IsReady(package))
                UIPackage.RemovePackage(package);
            ReleaseState(old);
        }
    }

    private sealed class ResourceResolver
    {
        private readonly PackageState _state;
#if UNITY_EDITOR
        private readonly string _package;
        private readonly byte[] _description;
        private bool? _localDescriptionMatches;
#endif

        public ResourceResolver(PackageState state, string package, byte[] description)
        {
            _state = state;
#if UNITY_EDITOR
            _package = package;
            _description = description;
#endif
        }

        public object Load(string name, string extension, Type type, out DestroyMethod destroyMethod)
        {
            destroyMethod = DestroyMethod.None;
            if (name != null && _state.Textures.TryGetValue(name, out Texture2D texture))
                return texture;
#if UNITY_EDITOR
            // A publish can add atlas pages after Addressables built its editor locator.
            // Only combine local atlases with the exact descriptor they were published with.
            if (name != null && name.StartsWith(_package + "_atlas", StringComparison.Ordinal) &&
                string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase))
            {
                if (!_localDescriptionMatches.HasValue)
                {
                    var localDescription = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/FairyGUI/" + _package + "_fui.bytes");
                    _localDescriptionMatches = localDescription != null &&
                        _description.SequenceEqual(localDescription.bytes);
                }

                if (_localDescriptionMatches.Value)
                {
                    var localTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(
                        "Assets/FairyGUI/" + name + extension);
                    if (localTexture != null)
                    {
                        _state.Textures[name] = localTexture;
                        return localTexture;
                    }
                }
            }
#endif
            Debug.LogError("[FairyGuiPackageLoader] 包内缺少资源：" + name + extension);
            return null;
        }
    }

    private static readonly Dictionary<string, PackageState> States =
        new Dictionary<string, PackageState>(StringComparer.Ordinal);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach (var pair in States)
        {
            if (pair.Value.OwnsPackage && UIPackage.GetByName(pair.Key) != null)
                UIPackage.RemovePackage(pair.Key);
            ReleaseState(pair.Value);
        }
        States.Clear();
    }

    private static void ReleaseState(PackageState state)
    {
        if (state.Handle.IsValid())
        {
            if (state.Completion != null) state.Handle.Completed -= state.Completion;
            Addressables.Release(state.Handle);
        }
        state.Handle = default;
        state.Completion = null;
        state.Textures.Clear();
    }

    /// <summary>包是否已加入 UIPackage 并可直接创建对象。</summary>
    public static bool IsReady(string package) => UIPackage.GetByName(package) != null;

    /// <summary>
    /// 确保包可用。尚未加载时会在后台发起 Addressables 请求并返回 false，
    /// 调用方应下一帧重试（现有的 bridge 都有重试循环）。
    /// </summary>
    public static bool EnsureReady(string package)
    {
        if (UIPackage.GetByName(package) != null) return true;

        if (!States.TryGetValue(package, out PackageState state))
        {
            BeginLoad(package);
            return false;
        }
        if (state.Ready)
        {
            // The package was removed outside this loader; its cached atlas is no longer usable.
            ReleaseState(state);
            States.Remove(package);
            BeginLoad(package);
            return false;
        }
        if (state.Failed && Time.unscaledTime >= state.RetryAt)
        {
            States.Remove(package);
            BeginLoad(package);
        }
        return false;
    }

    /// <summary>立刻发起加载（重复调用无副作用）。</summary>
    public static void BeginLoad(string package)
    {
        if (States.ContainsKey(package)) return;
        var state = new PackageState();
        States[package] = state;
        Debug.Log("[FairyGuiPackageLoader] 请求远程包 " + package);

        AsyncOperationHandle<IList<UnityEngine.Object>> handle =
            Addressables.LoadAssetsAsync<UnityEngine.Object>("fgui_" + package, null, true);
        state.Handle = handle;
        state.Completion = operation => Complete(package, state, operation);
        handle.Completed += state.Completion;
    }

    private static void Complete(string package, PackageState state,
        AsyncOperationHandle<IList<UnityEngine.Object>> handle)
    {
        if (!States.TryGetValue(package, out var current) || current != state) return;
        if (state.Completion != null) handle.Completed -= state.Completion;
        state.Completion = null;
        if (handle.Status != AsyncOperationStatus.Succeeded)
        {
            Fail(package, state, handle.OperationException != null
                ? handle.OperationException.Message
                : "Addressables 返回失败（标签 fgui_" + package + " 是否已配置？）");
            return;
        }

        try
        {
            byte[] description = null;
            foreach (UnityEngine.Object asset in handle.Result)
            {
                if (asset is TextAsset text && text.name.EndsWith("_fui", StringComparison.Ordinal))
                    description = text.bytes;
                else if (asset is Texture2D texture)
                    state.Textures[texture.name] = texture;
            }
            if (description == null) throw new InvalidOperationException("未找到 " + package + "_fui.bytes");
            if (UIPackage.GetByName(package) == null)
            {
                var resolver = new ResourceResolver(state, package, description);
                UIPackage.AddPackage(description, package, resolver.Load);
                state.OwnsPackage = true;
            }
            state.Ready = true;
            Debug.Log("[FairyGuiPackageLoader] " + package + " 就绪（纹理 " + state.Textures.Count + " 张）");
        }
        catch (Exception error)
        {
            Fail(package, state, error.Message);
            return;
        }
        NotifyMotionUsers(state, true);
    }

    private static void NotifyMotionUsers(PackageState state, bool ready)
    {
        var finished = state.Finished;
        state.Finished = null;
        finished?.Invoke(ready);
    }

    private static void Fail(string package, PackageState state, string error)
    {
        state.Failed = true;
        state.RetryAt = Time.unscaledTime + 5f;
        ReleaseState(state);
        Debug.LogError("[FairyGuiPackageLoader] " + package + " 加载失败：" + error);
        NotifyMotionUsers(state, false);
    }
}
