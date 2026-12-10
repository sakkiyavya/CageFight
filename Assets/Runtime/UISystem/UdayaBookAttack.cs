using FairyGUI;
using UnityEngine;

/// <summary>Book-only paper poses cut from existing combat atlases; no Animator or battle events.</summary>
internal sealed class BookSpriteAttack
{
    internal sealed class Profile
    {
        internal readonly string[] Keys;
        internal readonly float IdleScale, Height, Foot, TargetHeight, TargetGap, TargetTilt;
        internal readonly Color ImpactColor;

        internal Profile(string prefix, int[] frames, float idleScale, float height, float foot,
            float targetHeight, float targetGap, float targetTilt, Color impactColor)
        {
            Keys = new string[frames.Length];
            for (int i = 0; i < frames.Length; i++) Keys[i] = $"{prefix}{frames[i]:D3}";
            IdleScale = idleScale;
            Height = height;
            Foot = foot;
            TargetHeight = targetHeight;
            TargetGap = targetGap;
            TargetTilt = targetTilt;
            ImpactColor = impactColor;
        }
    }

    // Five hand-picked poses: ready, wind-up, impact, follow-through, recover.
    static readonly float[] Times = { 0f, .085f, .19f, .29f, .42f };
    const float Duration = .55f;
    static readonly Color RuneFlash = new Color(1f, .72f, 1f);
    static readonly Profile Udaya = new Profile("Udaya-Draw-", new[] {8,38,51,61,74},
        .79f, .76f, .945f, .37f, .45f, 7f, RuneFlash);
    static readonly Profile Srsti = new Profile("Srsti-Attack-", new[] {0,8,11,16,26},
        .49f, .48f, .928f, .31f, .28f, 13f, new Color(1f, .84f, .66f));
    static readonly Profile Uthana = new Profile("Rune Summoner-Attack-", new[] {0,27,36,40,48},
        .78f, .76f, .935f, .35f, .38f, 11f, RuneFlash);

    internal static Profile For(BookEntry entry)
    {
        switch (entry?.id)
        {
            case "udaya": return Udaya;
            case "srsti": return Srsti;
            case "rune_summoner": return Uthana;
            default: return null;
        }
    }

    internal readonly struct Frame
    {
        internal readonly NTexture Texture;
        internal readonly Vector2 Size, Pivot;
        internal Frame(NTexture texture, Sprite sprite) { Texture = texture; Size = sprite.rect.size; Pivot = sprite.pivot; }
    }

    readonly GLoader anchor, figure, target;
    Frame[] frames;
    Profile profile;
    GTweener motion;
    int poseIndex;
    bool queued, hidingAnchor, priorVisibility;
    Vector2 originalXY, originalSize;
    VertAlignType originalAlign;
    float centerX, footY, targetX;

    internal BookSpriteAttack(GComponent stage, GLoader anchor)
    {
        this.anchor = anchor;
        target = new GLoader { name = "Paper Practice Target", touchable = false, visible = false, fill = FillType.Scale,
            align = AlignType.Center, verticalAlign = VertAlignType.Bottom, url = "ui://cgpanl01msTarget" };
        target.SetPivot(.5f, 1f, true);
        stage.AddChildAt(target, stage.GetChildIndex(anchor));
        figure = new GLoader { name = "Paper Attack", touchable = false, visible = false, fill = FillType.ScaleFree };
        stage.AddChild(figure);
    }

    internal void Show(Profile selected, Frame[] selectedFrames)
    {
        if (profile == null)
        {
            originalXY = anchor.xy;
            originalSize = anchor.size;
            originalAlign = anchor.verticalAlign;
            centerX = anchor.xMin + originalSize.x * .36f;
            footY = anchor.yMin + originalSize.y * selected.Foot;
            targetX = centerX + originalSize.x * selected.TargetGap;
            anchor.verticalAlign = VertAlignType.Bottom;
            anchor.SetSize(originalSize.x * selected.IdleScale, originalSize.y * selected.IdleScale);
            // Position with xMin/yMin to respect the package's authored pivot.
            anchor.xMin = centerX - anchor.width * .5f;
            anchor.yMin = footY - anchor.height;
            target.SetSize(originalSize.x * .31f, originalSize.y * selected.TargetHeight);
            target.SetXY(targetX, footY + originalSize.y * .012f);
            target.visible = true;
        }
        profile = selected;
        frames = selectedFrames;
        StartIfReady();
    }

    internal void Play()
    {
        Hide();
        queued = true;
        StartIfReady();
    }

    internal void Clear()
    {
        Hide();
        if (profile != null && !anchor.isDisposed)
        {
            anchor.SetSize(originalSize.x, originalSize.y);
            anchor.SetXY(originalXY.x, originalXY.y);
            anchor.verticalAlign = originalAlign;
        }
        if (!target.isDisposed) target.visible = false;
        frames = null;
        profile = null;
    }

    void Hide()
    {
        queued = false;
        motion?.Kill(false);
        motion = null;
        if (!figure.isDisposed) { figure.visible = false; figure.texture = null; }
        if (hidingAnchor && !anchor.isDisposed) anchor.visible = priorVisibility;
        if (!target.isDisposed) { target.rotation = 0f; target.color = Color.white; }
        hidingAnchor = false;
    }

    void StartIfReady()
    {
        if (!queued || profile == null || frames == null || frames.Length != Times.Length) return;
        foreach (var frame in frames) if (frame.Texture == null) return;
        queued = false;
        priorVisibility = anchor.visible;
        hidingAnchor = true;
        anchor.visible = false;
        figure.visible = true;
        poseIndex = -1;
        Pose(0f);
        motion = GTween.To(0, Duration, Duration).SetIgnoreEngineTimeScale(true).SetEase(EaseType.Linear)
            .OnUpdate(t => Pose(t.value.x)).OnComplete(() => { motion = null; Hide(); });
    }

    void Pose(float time)
    {
        if (figure.isDisposed || frames == null) return;
        float hit = time >= Times[2] ? 1f - Mathf.Clamp01((time - Times[2]) / .20f) : 0f;
        target.rotation = hit * profile.TargetTilt;
        target.color = Color.Lerp(Color.white, profile.ImpactColor, hit);

        int index = 0;
        while (index < frames.Length - 1 && Times[index + 1] <= time) index++;
        if (index == poseIndex) return;
        var frame = frames[index];
        poseIndex = index;
        float scale = originalSize.y * profile.Height / Mathf.Max(1f, frames[0].Size.y);
        figure.texture = frame.Texture;
        figure.SetSize(frame.Size.x * scale, frame.Size.y * scale);
        figure.SetXY(centerX - frame.Pivot.x * scale, footY - (frame.Size.y - frame.Pivot.y) * scale);
    }
}
