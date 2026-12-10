using System.Collections;
using FairyGUI;
using UnityEngine;
using Clip = CageEnvoyMothArt.Clip;

/// <summary>Paper figure with the actual battle atlas for the forward moth-wing barrier.</summary>
internal sealed class CageEnvoyBookExhibit
{
    const string EntryId = "Cage Envoy";
    const string BarrierPrefabKey = "Cage Envoy Barrier";

    // Main figure still uses the battle Animator's Barrier clip.
    internal static readonly string[] AttackFrameKeys =
    {
        "Cage Envoy AP_10", "Cage Envoy AP_12", "Cage Envoy AP_13", "Cage Envoy AP_16",
        "Cage Envoy AP_19", "Cage Envoy AP_20", "Cage Envoy AP_22", "Cage Envoy AP_23"
    };
    static readonly int[] FrameOrder = { 0, 1, 2, 3, 4, 5, 5, 6, 7, 6, 5, 4, 3, 1 };
    const float FrameDuration = .087f;
    const float BarrierLaunch = .57f;

    readonly GComponent layer;
    readonly GLoader figure, barrier;
    readonly CagePaperMotion motion;
    NTexture idle;
    NTexture[] attackFrames, guardFrames;
    CageEnvoyMothArt art;
    ResourceManager loadingWith;
    GTweener attack;
    bool waitingToAttack;

    internal static bool Matches(BookEntry entry) => entry != null && entry.id == EntryId;

    internal CageEnvoyBookExhibit(GComponent stage)
    {
        layer = new GComponent { name = "CageEnvoyExhibit", touchable = false, visible = false };
        layer.SetSize(stage.width, stage.height);
        stage.AddChild(layer);
        var hinge = new GLoader { touchable = false };
        figure = new GLoader { name = "CageEnvoyFigure", touchable = false, fill = FillType.Scale,
            align = AlignType.Center, verticalAlign = VertAlignType.Bottom };
        layer.AddChild(hinge);
        layer.AddChild(figure);
        motion = new CagePaperMotion(figure, hinge);

        barrier = new GLoader { name = "CageEnvoyBarrier", touchable = false, fill = FillType.ScaleFree,
            alpha = 0, visible = false };
        barrier.SetPivot(.5f, .5f, true);
        layer.AddChild(barrier);
    }

    internal void Show(NTexture role, NTexture[] frames, bool visible)
    {
        idle = role;
        attackFrames = frames;
        layer.visible = visible;
        if (attack == null && figure.texture != idle) figure.texture = idle;
        if (!visible) return;
        var resources = ResourceManager.Instance;
        if (resources && !art && loadingWith != resources)
        {
            loadingWith = resources;
            resources.StartCoroutine(LoadGuard(resources));
        }
        TryStartAttack();
    }

    IEnumerator LoadGuard(ResourceManager resources)
    {
        if (!resources.GetGameObject(BarrierPrefabKey))
            yield return resources.LoadRegisteredGameObject(BarrierPrefabKey);
        if (layer.isDisposed || resources != loadingWith) yield break;
        var prefab = resources.GetGameObject(BarrierPrefabKey);
        var source = prefab ? prefab.GetComponent<CageEnvoyBarrier>() : null;
        if (!source || !source.PresentationArt) yield break;
        art = source.PresentationArt;
        guardFrames = new NTexture[art.Get(Clip.Guard).frames.Length];
        TryStartAttack();
    }

    internal void Play()
    {
        StopAttack();
        motion.Play(EntryId);
        waitingToAttack = true;
        TryStartAttack();
    }

    internal void Hide()
    {
        StopAttack();
        motion.Stop();
        layer.visible = false;
    }

    void TryStartAttack()
    {
        if (!waitingToAttack || !layer.visible || attackFrames == null || !art) return;
        for (int i = 0; i < AttackFrameKeys.Length; i++)
            if (attackFrames[i] == null) return;

        waitingToAttack = false;
        float duration = BarrierLaunch + 1.02f;
        attack = GTween.To(0, duration, duration).SetDelay(.37f).SetEase(EaseType.Linear)
            .SetIgnoreEngineTimeScale(true).OnUpdate(t => PoseAttack(t.value.x)).OnComplete(() =>
            {
                attack = null;
                ResetAttackVisuals();
            });
    }

    void PoseAttack(float time)
    {
        if (layer.isDisposed) return;
        int step = (int)(time / FrameDuration);
        var sprite = step < FrameOrder.Length ? attackFrames[FrameOrder[step]] : idle;
        if (figure.texture != sprite) figure.texture = sprite;

        float age = time - BarrierLaunch;
        var sequence = art.Get(Clip.Guard);
        int index = Mathf.FloorToInt(age * sequence.fps);
        barrier.visible = false;
        if (index < 0 || index >= guardFrames.Length) return;
        var cel = sequence.frames[index];
        if (cel.page < 0) return;
        var bitmap = art.Page(cel.page).mainTexture;
        if (!bitmap) return;
        var r = cel.uv;
        if (guardFrames[index] == null)
        {
            // The original cels store bottom-origin normalized UVs; FairyGUI takes top-origin pixels.
            var region = new Rect(r.x * bitmap.width, (1f - r.y - r.w) * bitmap.height,
                r.z * bitmap.width, r.w * bitmap.height);
            guardFrames[index] = new NTexture(bitmap, region) { destroyMethod = DestroyMethod.None };
        }
        barrier.texture = guardFrames[index];
        const float scale = 23f;
        var pos = cel.geometry;
        barrier.SetSize(pos.z * scale, pos.w * scale);
        barrier.SetXY(Mathf.Lerp(399, 508, Mathf.Clamp01(age / 1.02f)) + pos.x * scale,
            421 - pos.y * scale);
        barrier.alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.68f, 1.02f, age));
        barrier.visible = true;
    }

    void ResetAttackVisuals()
    {
        if (layer.isDisposed) return;
        figure.texture = idle;
        barrier.visible = false;
        barrier.alpha = 0;
    }

    void StopAttack()
    {
        waitingToAttack = false;
        attack?.Kill(false);
        attack = null;
        ResetAttackVisuals();
    }

    sealed class CagePaperMotion : BookPaperMotion
    {
        internal CagePaperMotion(GLoader figure, GLoader hinge) : base(figure, hinge) { }
        protected override NTexture SceneryArt(string key) => null;
        protected override void Arrange(string id)
        {
            subject = Figure(Motion.Fold, 0, -5, x: 262, foot: 442, w: 316, h: 278);
        }
    }
}

