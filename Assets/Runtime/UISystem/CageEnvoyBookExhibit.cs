using FairyGUI;
using UnityEngine;

/// <summary>The Cage Envoy's die-cut act on the existing enemy book stage.</summary>
internal sealed class CageEnvoyBookExhibit
{
    const string EntryId = "Cage Envoy";
    internal const string CageSpriteKey = "Cage Envoy Soul Cage";
    internal const string BarrierSpriteKey = "Cage Envoy Arcane Barrier";

    // Sprite IDs from Cage Envoy-Barrier.anim, in a compact set for the book.
    // AP_20 is the held release pose at the original SendBarrier event.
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
    NTexture[] attackFrames;
    GTweener attack;
    bool waitingToAttack;

    internal static bool Matches(BookEntry entry) => entry != null && entry.id == EntryId;

    internal CageEnvoyBookExhibit(GComponent stage)
    {
        layer = new GComponent { name = "CageEnvoyExhibit", touchable = false, visible = false };
        layer.SetSize(stage.width, stage.height);
        stage.AddChild(layer);
        // The enemy spread owns its floor, just as the hero exhibit owns no authored floor.
        var hinge = new GLoader { touchable = false };
        figure = new GLoader { name = "CageEnvoyFigure", touchable = false, fill = FillType.Scale,
            align = AlignType.Center, verticalAlign = VertAlignType.Bottom };
        layer.AddChild(hinge);
        layer.AddChild(figure);
        motion = new CagePaperMotion(figure, hinge);

        barrier = new GLoader { name = "CageEnvoyBarrier", touchable = false, fill = FillType.ScaleFree,
            alpha = 0, visible = false };
        barrier.SetPivot(.5f, .5f, true);
        barrier.SetSize(110, 148);
        layer.AddChild(barrier);
    }

    internal void Show(NTexture role, NTexture cage, NTexture[] frames, NTexture barrierArt, bool visible)
    {
        idle = role;
        attackFrames = frames;
        barrier.texture = barrierArt ?? FallbackBarrierArt();
        motion.SetCage(cage);
        layer.visible = visible;
        if (attack == null && figure.texture != idle) figure.texture = idle;
        if (visible) TryStartAttack();
    }

    static NTexture FallbackBarrierArt() => UIPackage.GetItemAssetByURL("ui://cgpanl01foShield") as NTexture;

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
        if (!waitingToAttack || !layer.visible || attackFrames == null) return;
        // First selection can precede the addressable sprite sheet loading. Begin only once
        // the charge, release and recovery cels are ready, without restarting on other redraws.
        for (int i = 0; i < AttackFrameKeys.Length; i++)
            if (attackFrames[i] == null) return;

        waitingToAttack = false;
        float duration = FrameOrder.Length * FrameDuration;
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
        int step = Mathf.Min((int)(time / FrameDuration), FrameOrder.Length - 1);
        var sprite = attackFrames[FrameOrder[step]];
        if (figure.texture != sprite) figure.texture = sprite;

        float outward = Mathf.Clamp01((time - BarrierLaunch) / .46f);
        barrier.visible = barrier.texture != null && time >= BarrierLaunch && outward < 1;
        if (!barrier.visible) return;
        // A small paper wave pops outward from the staff; keep it inside the spread.
        float travel = 1 - (1 - outward) * (1 - outward);
        float bloom = Mathf.Clamp01(outward * 5);
        barrier.SetXY(Mathf.Lerp(385, 506, travel), Mathf.Lerp(252, 336, travel));
        barrier.SetScale(Mathf.Lerp(.12f, 1f, bloom), Mathf.Lerp(.38f, 1f, bloom));
        barrier.rotation = Mathf.Lerp(-13, 1, bloom);
        barrier.alpha = Mathf.Lerp(.86f, 0, outward * outward);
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
        NTexture cage;
        internal CagePaperMotion(GLoader figure, GLoader hinge) : base(figure, hinge) { }

        protected override void Arrange(string id)
        {
            // The 600x522 authored stage leaves its right-side info button and lower nameplate clear.
            back = new Card("ewCrownSeal", 294, 450, 330, 91, Motion.Fold, 0);
            accent = new Card("Cage", 431, 414, 78, 143, Motion.Lift, 24, 32, 11);
            subject = Figure(Motion.Fold, 0, -5, x: 262, foot: 442, w: 316, h: 278);
        }

        internal void SetCage(NTexture texture)
        {
            if (cage == texture) return;
            cage = texture;
            // Registry loading can finish during an unfolding animation or after it settles.
            right.texture = cage;
            right.visible = cage != null;
        }

        protected override NTexture SceneryArt(string key) => key == "Cage" ? cage : base.SceneryArt(key);

        protected override void React(float frame) => left.color = new Color(.81f, .76f, .98f, 1);
    }
}

