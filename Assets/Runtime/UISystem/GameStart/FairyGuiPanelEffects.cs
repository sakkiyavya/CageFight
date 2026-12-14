using System;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Each presenter owns its unscaled FairyGUI tweens and can cancel them as a group.</summary>
internal abstract class FairyGuiPanelEffects
{
    internal GTweener Animate(float duration, Action<float> update, Action done = null, float delay = 0)
    {
        update(0);
        return GTween.To(0, 1, duration).SetTarget(this).SetDelay(delay).SetEase(EaseType.Linear)
            .SetIgnoreEngineTimeScale(true).OnUpdate(t => update(t.value.x)).OnComplete(() => done?.Invoke());
    }

    // Preserve the named children (including asynchronously loaded portraits) and their original pivots.
    internal void Pop(float delay, Vector2 center, float rise, params GObject[] pieces)
    {
        foreach (var piece in pieces)
        {
            Vector2 xy = piece.xy, scale = piece.scale;
            float alpha = piece.alpha;
            Vector2 pivot = piece.pivotAsAnchor ? Vector2.zero : Vector2.Scale(piece.pivot, piece.size);
            Animate(.36f, p =>
            {
                if (piece.isDisposed) return;
                float k = FairyGuiCampMotion.Spring(p);
                piece.scale = scale * k;
                piece.xy = xy + (center - xy - pivot + Vector2.up * rise) * (1 - k);
                piece.alpha = alpha * Clamp01(p * 1.6f);
            }, delay: delay);
        }
    }

    internal void Burst(GComponent host, Vector2 center, float radius, float delay, bool ice = false, int count = 9, Color? color = null)
    {
        Color tint = color ?? (ice ? new Color(.54f, .9f, 1) : new Color(1, .74f, .16f));
        var group = new GComponent { touchable = false, xy = center };
        host.AddChild(group);
        var halo = Glow(group, Vector2.zero, radius * 2.2f, tint);
        var stars = new GGraph[count];
        for (int i = 0; i < count; i++)
            stars[i] = StageSelectClickEffect.Spark(group, 7 + i % 4 * 2, i % 3 == 0 ? Color.white : tint);
        Animate(.54f, p =>
        {
            group.visible = p > 0;
            halo.alpha = .85f * (1 - p) * (1 - p);
            for (int i = 0; i < stars.Length; i++)
            {
                float a = i * 2.4f;
                float r = radius * (.65f + i % 5 * .1f) * (.28f + .72f * p * (2 - p));
                stars[i].SetXY(Cos(a) * r, Sin(a) * r + 18 * p * p);
                stars[i].rotation = 30 * i + 90 * p;
                stars[i].SetScale(1 - p, 1 - p);
            }
        }, group.Dispose, delay);
    }

    internal static GImage Glow(GComponent parent, Vector2 center, float size, Color tint)
    {
        var light = new GImage { touchable = false, texture = ChestEffects.Glow, color = tint };
        light.SetSize(size, size);
        light.SetPivot(.5f, .5f, true);
        light.xy = center;
        parent.AddChild(light);
        return light;
    }
}
