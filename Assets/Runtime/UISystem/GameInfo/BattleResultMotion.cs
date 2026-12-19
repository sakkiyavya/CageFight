using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>All motion is local to the frozen result view. Only GameOverRewards changes the payout.</summary>
internal sealed partial class BattleResultPresentation
{
    GComponent primary, loading, recordingButton;
    GTweener loadingTween;
    GImage brassIcon, crystalIcon;
    long goldTarget, diamondTarget;
    bool doubled;

    void RevealVictory()
    {
        title.SetPivot(.5f, .5f);
        title.y = TitleBottom - titleHeight;
        Animate(.5f, p =>
        {
            float k = FairyGuiCampMotion.Spring(p);
            title.scale = Vector2.one * (1 + .82f * (1 - k));
            title.rotation = -4.5f * (1 - k);
            title.alpha = Clamp01(p * 3);
            shadow.alpha = Clamp01(p * 1.4f);
            shade.alpha = .85f * (1 - Pow(1 - p, 3));
        });
        Landing(true, .36f);
        Glint(layout, new Vector2(960, TitleBottom - .57f * titleHeight), 618, .5f);
    }

    void Landing(bool won, float delay)
    {
        // Leave the camera and battle actors frozen. Only the title rebounds.
        float bottom = TitleBottom - titleHeight;
        Animate(.28f, p =>
        {
            if (p > 0) title.y = bottom - (won ? 12 : 24) * Sin(PI * p) * (1 - p);
        }, delay: delay + (won ? 0 : .06f));
        var color = won ? new Color32(255, 192, 71, 255) : new Color32(209, 112, 61, 255);
        for (int i = 0; i < 4; i++)
            Burst(layout, new Vector2(702 + i * 172, TitleBottom - (won ? 91 : 46)),
                won ? 144 : 99, delay + i * .038f, count: 12, color: color);
    }

    void Glint(GComponent parent, Vector2 center, float width, float delay, float size = 68)
    {
        var halo = Glow(parent, center, size * 2.5f, new Color(1, .7f, .23f));
        var star = StageSelectClickEffect.Spark(parent, size, new Color(1, .96f, .72f));
        Animate(.6f, p =>
        {
            float a = Max(0, Sin(PI * p));
            star.xy = halo.xy = center + new Vector2(width * (p - .5f), (.5f - p) * size * .7f);
            star.rotation = p * 100;
            star.alpha = a;
            halo.alpha = .58f * a;
        }, () => { star.Dispose(); halo.Dispose(); }, delay);
    }

    static void Rise(GObject node, float restY, float p)
    {
        if (node == null) return;
        float scale = FairyGuiCampMotion.Spring(p);
        node.alpha = Clamp01(2 * p);
        node.scale = Vector2.one * Max(.001f, scale);
        node.y = restY + 58 * (1 - scale);
    }

    void EnterControls(GComponent back)
    {
        bool won = defeatReason == BattleDefeatReason.None;
        var strip = controls.GetChild("VictoryRewards");
        float backY = back.y, primaryY = primary.y, stripY = strip?.y ?? 0;
        strip?.SetPivot(.5f, .5f);
        float start = won ? .45f : 0;
        float duration = start + .63f;
        void Pose(float t)
        {
            float age = t - start;
            controls.alpha = Clamp01(age / .21f);
            Rise(strip, stripY, age / .36f);
            Rise(back, backY, (age - .16f) / .34f);
            Rise(primary, primaryY, (age - .27f) / .34f);
            Rise(recordingButton, primaryY, (age - .27f) / .34f);
            if (strip != null && !doubled)
            {
                float p = Clamp01((age - .19f) / .4f);
                Count(goldCount, 0, goldTarget, p);
                Count(diamondCount, 0, diamondTarget, p);
            }
        }
        Pose(0);
        GTween.To(0, duration, duration).SetIgnoreEngineTimeScale(true).SetTarget(controls)
            .SetEase(EaseType.Linear).OnUpdate(t => Pose(t.value.x)).OnComplete(() =>
            {
                Pose(duration);
                // VictoryKeyDrop samples the final slot coordinates once and handles input, audio and skip.
                if (brassIcon != null || crystalIcon != null)
                    keyDrop = new VictoryKeyDrop(viewport, layout, brassIcon, crystalIcon);
                controls.touchable = true;
            });
    }

    static void Count(GTextField label, long from, long to, float p)
    {
        if (label == null) return;
        long amount = p >= 1 ? to : from + (long)((to - from) * (1 - System.Math.Pow(1 - p, 3)));
        label.text = "+" + amount.ToString("N0");
    }

    void UpdateAmounts(GameOverRewards source)
    {
        long gold = source.GoldReward, diamonds = source.DiamondReward;
        if (source.Doubled && !doubled)
        {
            DoubleAmount(goldCount, "Gold", goldTarget, gold);
            DoubleAmount(diamondCount, "Diamond", diamondTarget, diamonds);
            if (primary != null) Glint(primary, new Vector2(primary.width * .5f, 9), primary.width * .78f, .45f, 40);
        }
        goldTarget = gold;
        diamondTarget = diamonds;
        doubled = source.Doubled;
    }

    void DoubleAmount(GTextField label, string currency, long before, long after)
    {
        if (label == null) return;
        var icon = label.parent.GetChild(currency);
        icon?.SetPivot(.5f, .5f);
        label.SetPivot(.5f, .5f);
        if (icon != null) Burst(label.parent, icon.xy + icon.size * .5f, 77, 0, currency == "Diamond");
        Animate(.43f, p =>
        {
            Count(label, before, after, p);
            label.scale = Vector2.one * (1 + .12f * Sin(PI * p));
            if (icon != null) icon.scale = label.scale;
        });
    }

    void SetLoading(bool pending)
    {
        if (!pending)
        {
            loadingTween?.Kill(false);
            loadingTween = null;
            loading?.Dispose();
            loading = null;
            return;
        }
        if (loading != null) return;
        loading = new GComponent { name = "AdPending", touchable = false, xy = new Vector2(65, 46) };
        doubleOffer.AddChild(loading);
        for (int i = 0; i < 8; i++)
        {
            var dot = Ellipse(7, 7, new Color(.29f, .14f, .035f, (i + 1) / 8f));
            dot.SetXY(14 * Cos(i * PI / 4) - 3.5f, 14 * Sin(i * PI / 4) - 3.5f);
            loading.AddChild(dot);
        }
        loadingTween = GTween.To(0, 360, .82f).SetTarget(this).SetIgnoreEngineTimeScale(true)
            .SetEase(EaseType.Linear).SetRepeat(-1).OnUpdate(t => loading.rotation = t.value.x);
    }
}
