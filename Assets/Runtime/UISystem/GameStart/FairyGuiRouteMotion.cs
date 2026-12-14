using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Presentation only. The route, chapters and transient notices have separate tween lifetimes.</summary>
internal sealed class FairyGuiRouteMotion : FairyGuiPanelEffects
{
    GImage ink;

    internal void Reset()
        => Reset(true);

    internal void Reset(bool complete)
    {
        GTween.Kill(this, complete);
        if (FairyGuiMotion.IsAlive(ink)) ink.Dispose();
        ink = null;
    }

    void Unroll(GImage paper)
    {
        // Reuse the rolled end of this very scroll as its moving edge.
        var edge = new GImage { name = "ScrollEdge", texture = paper.texture, touchable = false,
            size = paper.size, fillMethod = FillMethod.Horizontal, fillAmount = .115f, scaleX = -1 };
        paper.parent.AddChildAt(edge, paper.parent.GetChildIndex(paper) + 1);
        paper.fillMethod = FillMethod.Horizontal;
        Animate(.52f, p =>
        {
            paper.fillAmount = 1 - Pow(1 - p, 3);
            edge.visible = paper.visible;
            edge.SetXY(paper.x + paper.width * (paper.fillAmount + .04f), paper.y);
            edge.alpha = paper.alpha * Clamp01((1 - p) * 5);
        }, () =>
        {
            paper.fillMethod = FillMethod.None;
            edge.Dispose();
        });
    }

    internal void Chapters(GComponent panel, GButton[] cards)
    {
        Reset();
        Unroll(panel.GetChild("Scroll").asImage);
        var title = panel.GetChild("Title");
        Animate(.24f, p => title.alpha = p, delay: .1f);
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            float y = card.y;
            Animate(.36f, p =>
            {
                card.y = y + 70 * (1 - FairyGuiCampMotion.Spring(p));
                card.alpha = Clamp01(2 * p);
            }, delay: .18f + i * .08f);
        }
        // Keep the button's enabled alpha and all artwork bindings owned by ChapterSelect.
        foreach (string name in new[] { "Details", "SelectedChapter", "DividerTop", "SelectedArtwork",
            "DividerBottom", "ChapterStatus", "EnterChapter" })
        {
            var part = panel.GetChild(name);
            float x = part.x;
            Animate(.44f, p => part.x = x + 480 * (1 - FairyGuiCampMotion.Spring(p)), delay: .33f);
        }
    }

    internal void Route(GComponent view, GComponent track, List<GComponent> slots, bool animate)
    {
        Reset();
        if (animate)
        {
            Unroll(view.GetChild("Map").asImage);
            var bar = track.scrollPane.hzScrollBar;
            // ScrollPane owns the bar's alpha and resets it when the content bounds change.
            if (bar != null) Animate(.52f, p => bar.scaleX = Max(.001f, 1 - Pow(1 - p, 3)));
        }
        var path = new Path();
        for (int i = 0; i < slots.Count; i++)
        {
            var node = slots[i];
            if (!node.visible) continue;
            path.Append(node.xy + new Vector2(80, 70), track.width);
            if (!animate || node.x >= track.width) continue;
            node.SetPivot(.5f, .5f);
            Animate(.32f, p =>
            {
                node.scale = Vector2.one * (.56f + .44f * FairyGuiCampMotion.Spring(p));
                node.alpha = Clamp01(p * 2);
            }, delay: .16f + i * .067f);
        }
        if (path.dots.Count == 0) return;
        ink = new GImage { name = "RouteInk", texture = NTexture.Empty, touchable = false };
        ink.SetSize(slots[slots.Count - 1].x + 80, track.height);
        ink.displayObject.graphics.meshFactory = path;
        track.AddChildAt(ink, 0);
        if (animate)
            Animate(.46f, p =>
            {
                path.count = p >= 1 ? path.dots.Count : FloorToInt(p * path.initialCount);
                ink.displayObject.graphics.SetMeshDirty();
            }, delay: .2f);
        else path.count = path.dots.Count;
    }

    // A single non-interactive mesh in the scroll content, behind the original stage badges.
    sealed class Path : IMeshFactory
    {
        internal readonly List<Vector2> dots = new List<Vector2>();
        internal int count;
        internal int initialCount;
        Vector2 previous;
        internal void Append(Vector2 point, float viewportWidth)
        {
            if (previous != Vector2.zero)
            {
                float length = Vector2.Distance(previous, point);
                for (float d = 62; d < length - 62; d += 16)
                {
                    float t = d / length;
                    dots.Add(Vector2.Lerp(previous, point, t) + Vector2.up * (14 * Sin(PI * t)));
                    if (dots[dots.Count - 1].x <= viewportWidth) initialCount++;
                }
            }
            previous = point;
        }

        public void OnPopulateMesh(VertexBuffer vb)
        {
            Color32 color = new Color32(92, 47, 18, 196);
            for (int i = 0; i < count; i++)
            {
                var dot = dots[i];
                vb.AddQuad(new Rect(dot.x - 2, dot.y - 3.5f, 4, 7), color);
                vb.AddQuad(new Rect(dot.x - 3.5f, dot.y - 2, 1.5f, 4), color);
                vb.AddQuad(new Rect(dot.x + 2, dot.y - 2, 1.5f, 4), color);
            }
            vb.AddTriangles();
        }
    }

    internal void Locked(GComponent view, GComponent slot, string message)
    {
        Reset();
        var mark = slot.GetChild("LockMark");
        float x = mark.x;
        Animate(.32f, p => mark.x = x + Sin(p * PI * 6) * 11 * (1 - p));
        ShowTip(view, slot, message, 1.1f);
    }

    internal void ShowTip(GComponent view, GComponent slot, string message, float seconds)
    {
        var tip = new GComponent { name = "RouteLocked", touchable = false };
        var plate = new GGraph { touchable = false };
        plate.DrawRect(240, 54, 2, new Color32(91, 30, 14, 255), new Color32(52, 21, 13, 245));
        tip.AddChild(plate);
        var label = new GTextField { touchable = false, singleLine = true, autoSize = AutoSizeType.Shrink,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        label.SetSize(224, 52);
        label.x = 8;
        var format = label.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = 27;
        format.color = new Color32(255, 212, 164, 255);
        label.textFormat = format;
        label.text = message;
        tip.AddChild(label);
        view.AddChild(tip);
        Animate(seconds, p =>
        {
            Vector2 at = slot.TransformPoint(new Vector2(80, -58), view);
            tip.SetXY(Clamp(at.x - 120, 210, 1080), at.y + (slot.y > 150 ? 78 : 0) - 12 * p);
            tip.alpha = Clamp01((1 - p) * 5);
        }, tip.Dispose);
    }
}
