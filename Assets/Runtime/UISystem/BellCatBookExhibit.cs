using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>三更的纸上震地演示。翻到敌方页只显示静态图，点选时才借用战斗图集。</summary>
internal sealed class BellCatBookExhibit
{
    internal const string Key = "BellCat";
    readonly GLoader idle, actor;
    readonly BellCatInk ink = new();
    readonly InkLayer warning, wave;
    readonly Dictionary<Sprite, NTexture> frames = new Dictionary<Sprite, NTexture>();
    AsyncOperationHandle<GameObject> request;
    BellCatPresentation art;
    GTweener animation;
    Vector2 originalXY, originalSize;
    bool shown, pending;

    internal BellCatBookExhibit(GComponent stage, GLoader idle)
    {
        this.idle = idle;
        warning = new InkLayer(stage, "BellCatWarning", ink.back);
        actor = Layer(stage, "BellCatActor", 297, 457, 418, 418, .98f);
        wave = new InkLayer(stage, "BellCatWave", ink.front);
    }

    // 图鉴舞台使用相同的笔画数据。把地面纵深压入台口，保留双拳的垂直挥动。
    sealed class InkLayer : IMeshFactory
    {
        readonly BellCatBrush brush;
        readonly GGraph graph;
        readonly NGraphics graphics;

        internal InkLayer(GComponent stage, string name, BellCatBrush brush)
        {
            this.brush = brush;
            graph = new GGraph { name = name, touchable = false, visible = false };
            graph.SetSize(stage.width, stage.height);
            stage.AddChild(graph);
            graphics = graph.shape.graphics;
            graphics.texture = NTexture.Empty;
            graphics.meshFactory = this;
        }

        internal void Refresh(bool show)
        {
            graph.visible = show && brush.indices.Count != 0;
            if (graph.visible) graphics.SetMeshDirty();
        }

        public void OnPopulateMesh(VertexBuffer buffer)
        {
            for (int i=0; i<brush.points.Count; i++)
            {
                Vector3 p = brush.points[i];
                float x = 297 - 39 * p.x;
                float y = 450 - (p.y < 0 ? 14 : 40) * p.y;
                buffer.AddVert(new Vector3(x,y), brush.colors[i], Vector2.one*.5f);
            }
            buffer.triangles.AddRange(brush.indices);
        }
    }

    static GLoader Layer(GComponent stage, string name, float x, float y, float width, float height, float pivot)
    {
        var layer = new GLoader { name = name, touchable = false, visible = false, fill = FillType.ScaleFree };
        layer.SetPivot(.5f, pivot, true);
        layer.SetSize(width, height);
        layer.SetXY(x, y);
        stage.AddChild(layer);
        return layer;
    }

    internal void Show(NTexture role)
    {
        if (!shown)
        {
            shown = true;
            originalXY = idle.xy;
            originalSize = idle.size;
            idle.SetSize(380, 348);
            idle.xMin = 107;
            idle.yMin = 116;
        }
        if (idle.texture != role) idle.texture = role;
    }

    internal void Play()
    {
        if (!shown || pending) return;
        ResetPose();
        if (art) { Animate(); return; }
        var resources = ResourceManager.Instance;
        var cached = resources ? resources.GetGameObject(Key) : null;
        if (cached) { Ready(cached); return; }
        pending = true;
#if UNITY_EDITOR
        if (resources)
        {
            resources.LoadExtraResourceAsync<GameObject>(Key, Ready);
            return;
        }
#endif
        request = Addressables.LoadAssetAsync<GameObject>(Key);
        request.Completed += Loaded;
    }

    void Loaded(AsyncOperationHandle<GameObject> handle)
    {
        if (!handle.Equals(request)) return;
        if (handle.Status == AsyncOperationStatus.Succeeded) Ready(handle.Result);
        else
        {
            pending = false;
            ReleaseRequest();
        }
    }

    void Ready(GameObject prefab)
    {
        pending = false;
        if (!shown || idle.isDisposed || !prefab) return;
        art = prefab.GetComponent<BellCatPresentation>();
        if (art) Animate();
    }

    void Animate()
    {
        idle.visible = false;
        actor.visible = true;
        Pose(0);
        animation = GTween.To(0, 2.4f, 1.24f).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t => Pose(t.value.x)).OnComplete(ResetPose);
    }

    void SetFrame(GLoader layer, Sprite sprite)
    {
        if (!frames.TryGetValue(sprite, out var texture))
            frames[sprite] = texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
        if (layer.texture != texture) layer.texture = texture;
    }

    void Pose(float time)
    {
        if (actor.isDisposed || !art) return;
        SetFrame(actor, art.SlamPose(time));
        ink.Begin();
        ink.Slam(time, new Vector2(1.27f,0), 5.23f);
        warning.Refresh(true);
        wave.Refresh(true);
    }

    void ResetPose()
    {
        animation?.Kill(false);
        animation = null;
        if (idle.isDisposed) return;
        idle.visible = true;
        actor.visible = false;
        warning.Refresh(false);
        wave.Refresh(false);
    }

    void ReleaseRequest()
    {
        if (!request.IsValid()) return;
        request.Completed -= Loaded;
        Addressables.Release(request);
        request = default;
    }

    internal void Clear()
    {
        if (!shown) return;
        shown = pending = false;
        ResetPose();
        if (!idle.isDisposed)
        {
            idle.SetSize(originalSize.x, originalSize.y);
            idle.xy = originalXY;
            actor.texture = null;
        }
        foreach (var texture in frames.Values) texture.Dispose();
        frames.Clear();
        art = null;
        ReleaseRequest();
    }
}


