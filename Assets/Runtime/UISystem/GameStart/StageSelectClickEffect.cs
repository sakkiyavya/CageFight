using System;
using FairyGUI;
using UnityEngine;

internal sealed class StageSelectClickEffect : IDisposable
{
    private const float Lifetime = .38f;
    private const int SparkCount = 7;
    private readonly GComponent view;
    private readonly GComponent layer = new GComponent { name = "StageClickEffect", touchable = false };
    private readonly Burst[] bursts = new Burst[6];
    private int next;
    private float spin;
    private readonly Func<bool> enabled;

    private sealed class Burst
    {
        public GComponent node;
        public GGraph ring, flash;
        public readonly GGraph[] sparks = new GGraph[SparkCount];
        public float started, angle;
    }

    public StageSelectClickEffect(GComponent view, Func<bool> enabled = null)
    {
        this.view = view;
        this.enabled = enabled;
        view.AddChild(layer);
        for (int i = 0; i < bursts.Length; i++)
        {
            var node = new GComponent { visible = false, touchable = false };
            var burst = new Burst { node = node };
            layer.AddChild(node);
            burst.ring = new GGraph { touchable = false };
            burst.ring.SetSize(52, 52);
            burst.ring.SetPivot(.5f, .5f, true);
            ((Shape)burst.ring.displayObject).DrawEllipse(2f, Color.clear,
                new Color(1f, .83f, .51f), Color.clear, 0f, 360f);
            node.AddChild(burst.ring);
            burst.flash = Spark(node, 22, new Color(1f, .94f, .72f));
            for (int j = 0; j < SparkCount; j++)
                burst.sparks[j] = Spark(node, j % 2 == 0 ? 12 : 8, new Color(1f, .80f, .44f));
            bursts[i] = burst;
        }
        view.onTouchBegin.AddCapture(OnPress);
    }

    internal static GGraph Spark(GComponent parent, float size, Color color)
    {
        float c = size * .5f;
        var graph = new GGraph { touchable = false };
        graph.DrawPolygon(size, size, new[]
        {
            new Vector2(c, 0), new Vector2(c * 1.24f, c * .79f), new Vector2(size, c),
            new Vector2(c * 1.24f, c * 1.21f), new Vector2(c, size),
            new Vector2(c * .76f, c * 1.21f), new Vector2(0, c), new Vector2(c * .76f, c * .79f)
        }, color);
        graph.SetPivot(.5f, .5f, true);
        parent.AddChild(graph);
        return graph;
    }

    private void OnPress(EventContext context)
    {
        if (view.parent == null || context.inputEvent == null || (enabled != null && !enabled()) ||
            context.inputEvent.button != 0 || SceneFSM.Instance == null || SceneFSM.Instance.IsTransitioning)
            return;
        Vector2 point = view.GlobalToLocal(context.inputEvent.position);
        var burst = bursts[next];
        next = (next + 1) % bursts.Length;
        spin = Mathf.Repeat(spin + 2.39996f, Mathf.PI * 2f);
        burst.angle = spin;
        burst.started = Time.unscaledTime;
        view.SetChildIndex(layer, view.numChildren - 1);
        burst.node.SetXY(point.x, point.y);
        burst.node.visible = true;
        Draw(burst, 0f);
    }

    public void Tick()
    {
        float now = Time.unscaledTime;
        foreach (var burst in bursts)
        {
            if (!burst.node.visible) continue;
            float t = (now - burst.started) / Lifetime;
            if (t >= 1f) burst.node.visible = false;
            else Draw(burst, t);
        }
    }

    private static void Draw(Burst burst, float t)
    {
        float eased = 1f - (1f - t) * (1f - t);
        float ringScale = .28f + 1.2f * eased;
        burst.ring.SetScale(ringScale, ringScale * .85f);
        burst.ring.alpha = .71f * (1f - eased);
        burst.flash.alpha = Mathf.Clamp01(1f - t * 4f);
        burst.flash.rotation = 15f + 55f * t;
        for (int i = 0; i < SparkCount; i++)
        {
            float angle = burst.angle + i * (Mathf.PI * 2f / SparkCount);
            float distance = 5f + eased * (24f + i % 3 * 7f);
            var spark = burst.sparks[i];
            spark.SetXY(Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance + 8f * t * t);
            spark.rotation = angle * Mathf.Rad2Deg + 12f;
            spark.SetScale(1f - .73f * t, 1f - .73f * t);
            spark.alpha = (1f - t) * (1f - t);
        }
    }

    public void Clear()
    {
        foreach (var burst in bursts) burst.node.visible = false;
    }

    public void Dispose()
    {
        view.onTouchBegin.RemoveCapture(OnPress);
        layer.Dispose();
    }
}
