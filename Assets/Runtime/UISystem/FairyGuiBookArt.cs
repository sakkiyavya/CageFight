using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static class FairyGuiBookArt
{
    const string Label = "book_theatre";
    static readonly string[] Required = { "Bookmark", "BookmarkSelected", "Cover", "Floor", "Nameplate", "Tome" };
    static readonly Dictionary<string, NTexture> textures = new Dictionary<string, NTexture>();
    // The menu presenter lives across battles. Keep one successful handle for both views.
    static AsyncOperationHandle<IList<Texture2D>> retained;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        foreach (var texture in textures.Values) texture.Dispose();
        textures.Clear();
        if (retained.IsValid()) Addressables.Release(retained);
        retained = default;
    }

    static void Cache(IList<Texture2D> assets)
    {
        var sources = new Dictionary<string, Texture2D>();
        foreach (var item in assets)
            if (item) sources.Add(item.name, item);
        foreach (var name in Required)
            if (!sources.ContainsKey(name)) throw new InvalidOperationException("缺少图鉴贴图 " + name);
        foreach (var name in Required)
            textures.Add(name, new NTexture(sources[name]) { destroyMethod = DestroyMethod.None });
    }

    /// <summary>The requesting screen polls this object, so leaving it can never open a late panel.</summary>
    internal sealed class Opening
    {
        AsyncOperationHandle<IList<Texture2D>> request;
        Action open;
        bool inBattle;
        float deadline;
        GComponent overlay;
        GTextField caption;

        internal bool Active => overlay != null || open != null;

        internal void Begin(Action show, bool battle = false)
        {
            if (Active) return;
            open = show;
            inBattle = battle;
            deadline = Time.unscaledTime + 30f;
            Tick();
        }

        bool Ready()
        {
            if (textures.Count == 0)
            {
                if (!request.IsValid()) request = Addressables.LoadAssetsAsync<Texture2D>(Label, null, true);
                if (!request.IsDone) return false;
                if (request.Status != AsyncOperationStatus.Succeeded)
                    throw request.OperationException ?? new InvalidOperationException("未能加载 " + Label);
                Cache(request.Result);
                retained = request;
                request = default;
            }
            if (!inBattle) return true;
            bool panels = FairyGuiPackageLoader.EnsureReady("MenuPanels");
            bool stage = FairyGuiPackageLoader.EnsureReady("StageSelect");
            return panels && stage;
        }

        internal void Tick()
        {
            if (!Active) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
            if (open == null)
            {
                if (Time.unscaledTime >= deadline) Cancel();
                return;
            }
            try
            {
                if (Time.unscaledTime >= deadline) throw new TimeoutException("加载超时");
                if (!Ready())
                {
                    Show("图鉴加载中… 点击取消");
                    return;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[图鉴] " + error.Message);
                Cancel();
                Show("图鉴加载失败，请重新打开");
                deadline = Time.unscaledTime + 2f;
                return;
            }
            var show = open;
            Cancel();
            show();
        }

        void Show(string text)
        {
            var root = GRoot.inst;
            if (overlay == null)
            {
                overlay = new GComponent { name = "BookLoading", opaque = true, sortingOrder = 10000 };
                var plate = new GGraph { touchable = false };
                plate.DrawRect(390, 66, 2, new Color32(110, 60, 24, 255), new Color32(52, 21, 13, 245));
                caption = new GTextField { touchable = false, singleLine = true, autoSize = AutoSizeType.Shrink,
                    align = AlignType.Center, verticalAlign = VertAlignType.Middle };
                caption.SetSize(390, 66);
                var format = caption.textFormat;
                format.font = "Noto Sans SC Medium";
                format.size = 27;
                format.color = new Color32(255, 212, 164, 255);
                caption.textFormat = format;
                caption.text = text;
                overlay.AddChild(plate);
                overlay.AddChild(caption);
                overlay.onClick.Add(Cancel);
                root.AddChild(overlay);
            }
            overlay.size = root.size;
            caption.xy = (root.size - caption.size) * .5f;
            overlay.GetChildAt(0).xy = caption.xy;
        }

        internal void Cancel()
        {
            open = null;
            if (request.IsValid()) Addressables.Release(request);
            request = default;
            overlay?.Dispose();
            overlay = null;
            caption = null;
        }
    }

    internal static NTexture Load(string name)
    {
        return textures.TryGetValue(name, out var texture) ? texture : null;
    }

    internal static void Apply(GObject target, string name)
    {
        var texture = Load(name);
        if (texture == null) return;
        if (target is GLoader loader) loader.texture = texture;
        else if (target is GImage image) image.texture = texture;
    }
}
