using System.Collections.Generic;
using UnityEngine;
using static SpellVfxMesh;

internal sealed class HealingCircleVisual
{
    public const float FeedbackDuration = .54f;
    static readonly Color Leaf = new Color(.71f, .89f, .31f);
    static readonly Color Pale = new Color(.93f, 1f, .59f);
    readonly SpellVfxMesh ground, symbols;
    readonly List<Marker> markers = new List<Marker>(32);

    struct Marker
    {
        public Vector3 Position;
        public float Time;
        public float Seed;
    }

    public HealingCircleVisual(Transform root, Material material)
    {
        ground = new SpellVfxMesh(root, material, null, -2);
        symbols = new SpellVfxMesh(root, material, null, 18);
    }

    public void Healed(GameObjectProperty unit, float time)
    {
        Vector3 head = unit.transform.position + Vector3.up * 1.6f;
        var body = unit.GetComponentInChildren<SpriteRenderer>();
        if (body) head.y = body.bounds.max.y + .14f;
        markers.Add(new Marker { Position = head, Time = time, Seed = markers.Count * 2.4f });
    }

    public void Draw(Vector3 center, float radius, float flatten, float elapsed, int duration, bool pulsed)
    {
        float age = elapsed - Mathf.Min(Mathf.Floor(elapsed), duration);
        float opacity = Mathf.SmoothStep(0f, 1f, elapsed / .14f) *
            (1f - Mathf.SmoothStep(0f, 1f, (elapsed - duration) / .40f));
        float pulse = pulsed ? Mathf.Clamp01(age / .58f) : 1f;
        DrawGround(center, radius, flatten, elapsed, opacity, pulse);
        DrawMarkers(elapsed);
    }

    void DrawGround(Vector3 center, float radius, float flatten, float elapsed, float opacity, float pulse)
    {
        ground.Begin();
        ground.Glow(center, radius, radius * flatten, Alpha(Leaf, .30f * opacity));
        ground.Ring(center, radius, .125f, flatten, Alpha(Leaf, .38f * opacity), steps: 52);
        DrawRim(center, radius, flatten, (.68f + .24f * (1f - pulse)) * opacity);
        float rippleRadius = radius * Mathf.Lerp(.64f, .96f, Mathf.Sqrt(pulse));
        ground.Ring(center, rippleRadius, .22f, flatten, Alpha(Pale, .37f * (1f - pulse) * opacity),
            steps: 37);

        for (int i = 0; i < 13; i++)
        {
            float age = Mathf.Repeat(elapsed * .72f + i * .29f, 1f);
            Vector3 axis = Dir(i * 2.39996f);
            float distance = radius * (.75f + .24f * (i % 3) / 2f);
            Vector3 position = center + new Vector3(axis.x, axis.y * flatten) * distance +
                Vector3.up * (.12f + age * .38f);
            float size = .023f + .020f * (i % 3) / 2f;
            Color tint = Alpha(Pale, .8f * Mathf.Sin(Mathf.PI * age) * opacity);
            ground.Strip(position - Vector3.up * size, position, 0f, size * .77f, tint, tint);
            ground.Strip(position, position + Vector3.up * size, size * .77f, 0f, tint, tint);
        }
        ground.Submit();
    }

    void DrawRim(Vector3 center, float radius, float flatten, float opacity)
    {
        const int steps = 72;
        Vector3 previous = center + Vector3.right * radius;
        float previousWidth = .019f;
        for (int i = 1; i <= steps; i++)
        {
            float angle = i * Mathf.PI * 2f / steps;
            Vector3 axis = Dir(angle);
            float brush = .6f * Mathf.Sin(angle * 13f) + .4f * Mathf.Sin(angle * 21f);
            float width = .019f + .008f * brush;
            Vector3 point = center + new Vector3(axis.x, axis.y * flatten) * radius +
                new Vector3(axis.x, axis.y) * (.017f * brush);
            Color tint = Alpha(Pale, opacity * (.89f + .11f * brush));
            ground.Strip(previous, point, previousWidth, width, tint, tint);
            previous = point;
            previousWidth = width;
        }
    }

    void DrawMarkers(float elapsed)
    {
        for (int i = markers.Count - 1; i >= 0; i--)
            if (elapsed - markers[i].Time >= FeedbackDuration) markers.RemoveAt(i);
        symbols.Begin();
        foreach (var marker in markers)
        {
            float age = (elapsed - marker.Time) / FeedbackDuration;
            float opacity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.49f, 1f, age));
            float size = Mathf.Lerp(.113f, .155f, Mathf.Clamp01(age * 4f));
            Vector3 position = marker.Position + Vector3.up * (.18f + .48f * age);
            Color tint = Alpha(Pale, opacity);
            Cross(position, size, size * .35f, tint);
        }
        foreach (var marker in markers)
        {
            float age = (elapsed - marker.Time) / FeedbackDuration;
            float fade = 1f - age;
            Vector3 position = marker.Position + Vector3.up * (.18f + .48f * age);
            symbols.Glow(position, .28f, .26f, Alpha(Leaf, .24f * fade));
            for (int i = 0; i < 3; i++)
            {
                Vector3 point = position + Dir(marker.Seed + i * 2.39f) * (.2f + .26f * age);
                Color tint = Alpha(Pale, fade * .83f);
                symbols.Strip(point - Vector3.up * .023f, point + Vector3.up * .023f,
                    .021f, .008f, tint, tint);
            }
        }
        symbols.Submit();
    }

    void Cross(Vector3 center, float size, float width, Color tint)
    {
        symbols.Strip(center - Vector3.right * size, center + Vector3.right * size, width, width, tint, tint);
        symbols.Strip(center - Vector3.up * size, center + Vector3.up * size, width, width, tint, tint);
    }

    public void Reset()
    {
        markers.Clear();
        ground.Hide();
        symbols.Hide();
    }

    public void Dispose()
    {
        ground.Dispose();
        symbols.Dispose();
    }
}
