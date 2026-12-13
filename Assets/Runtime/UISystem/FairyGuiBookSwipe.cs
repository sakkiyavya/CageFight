using System;
using FairyGUI;
using UnityEngine;

internal static class FairyGuiBookSwipe
{
    internal static void BindSpellBook(GComponent page, GImage book,
        Func<int, bool> canTurn, Action<int> changePage)
    {
        var sheet = new GComponent { name = "TurningLeaf", touchable = false, visible = false };
        page.AddChild(sheet);
        BookPageTurn leaf = null;
        void Stop()
        {
            GTween.Kill(sheet);
            leaf?.StopSound();
            sheet.visible = false;
        }

        BindGesture(page, book, canTurn, direction =>
        {
            Stop();
            changePage(direction);
            if (sheet.isDisposed || !page.onStage || book.texture == null) return;
            // Fit the catalogue's curved sheet to the parchment inside the shop's brass binding.
            leaf ??= new BookPageTurn(sheet, book.texture);
            sheet.xy = book.TransformPoint(new Vector2(book.width * .502f, book.height * .544f), page);
            sheet.SetScale(book.width * .40f / 548f, book.height * .84f / 505f);
            page.SetChildIndex(sheet, page.numChildren - 1);
            sheet.visible = true;
            leaf.Pose(0, direction < 0);
            leaf.PlaySound();
            const float duration = .68f;
            GTween.To(0, duration, duration).SetEase(EaseType.Linear).SetTarget(sheet)
                .SetIgnoreEngineTimeScale(true).OnUpdate(t => leaf.Pose(t.value.x, direction < 0))
                .OnComplete(() => sheet.visible = false);
        });
        page.onRemovedFromStage.Add(Stop);
    }

    internal static void Bind(GComponent page, GObject book, NTexture texture,
        Func<int, bool> canTurn, Action<int> changePage, Func<bool> active = null)
    {
        var sheet = new GComponent { name = "TurningLeaf", touchable = false, visible = false };
        float width = book.width * .40f;
        float height = book.height * .82f;
        sheet.SetSize(width, height);
        sheet.rootContainer.clipRect = new Rect(0, 0, width, height);
        // Sample the parchment inside the existing book illustration, excluding its binding.
        var paper = new GImage { texture = texture, touchable = false };
        paper.SetSize(book.width, book.height);
        paper.SetXY(-book.width * .505f, -book.height * .07f);
        sheet.AddChild(paper);
        page.AddChild(sheet);

        BindGesture(page, book, canTurn, direction =>
        {
            // Commit once on release. A second gesture can tap or reverse immediately,
            // even if the previous decorative leaf was interrupted.
            GTween.Kill(sheet);
            sheet.visible = false;
            changePage(direction);
            if (texture == null || sheet.isDisposed || !page.onStage || active?.Invoke() == false) return;
            Vector2 hinge = book.TransformPoint(new Vector2(book.width * .502f, book.height * .066f), page);
            float spine = hinge.x;
            float top = hinge.y;
            page.SetChildIndex(sheet, page.numChildren - 1);
            sheet.alpha = 0;
            sheet.visible = true;
            GTween.To(0f, 1f, .34f).SetTarget(sheet).SetEase(EaseType.SineInOut)
                .SetIgnoreEngineTimeScale(true).OnUpdate(t =>
                {
                    float progress = t.value.x;
                    float angle = progress * Mathf.PI;
                    float projected = Mathf.Cos(angle) * direction;
                    float lift = Mathf.Sin(angle);
                    sheet.SetScale(Mathf.Max(.003f, Mathf.Abs(projected)), 1f + .045f * lift);
                    sheet.SetXY(spine + Mathf.Min(0f, projected) * width, top - lift * height * .03f);
                    sheet.alpha = Mathf.Clamp01(Mathf.Min(progress, 1f - progress) * 9f);
                    paper.color = Color.Lerp(Color.white, new Color(.70f, .56f, .40f), lift);
                }).OnComplete(() => sheet.visible = false);
        }, active);
        page.onRemovedFromStage.Add(() =>
        {
            GTween.Kill(sheet);
            sheet.visible = false;
        });
    }

    // All book surfaces share the same gesture recognition, including touch cancellation.
    internal static void BindGesture(GComponent page, GObject book, Func<int, bool> canTurn,
        Action<int> changePage, Func<bool> active = null)
    {
        // Make the blank parchment draggable as well as the interactive entries.
        var surface = new GGraph { name = "BookSwipeArea" };
        surface.DrawRect(book.width, book.height, 0, Color.clear, Color.clear);
        surface.SetXY(book.x, book.y);
        book.parent.AddChildAt(surface, book.parent.GetChildIndex(book) + 1);

        int finger = -1;
        float beganAt = 0;
        Vector2 origin = Vector2.zero;
        page.onTouchBegin.Add(context =>
        {
            var evt = context.inputEvent;
            if (evt.button != 0 || active?.Invoke() == false) return;
            if (finger != -1 && finger != evt.touchId && Stage.inst.GetTouchTarget(finger) != null) return;
            Vector2 point = book.parent.GlobalToLocal(evt.position);
            if (!new Rect(book.x, book.y - 12, book.width, book.height + 12).Contains(point)) return;
            finger = evt.touchId;
            origin = point;
            beganAt = Time.unscaledTime;
            context.CaptureTouch();
        });
        page.onTouchEnd.Add(context =>
        {
            var evt = context.inputEvent;
            if (evt.touchId != finger || finger == -1) return;
            finger = -1;
            if (active?.Invoke() == false || FairyGuiPointer.WasCanceled(evt.touchId)) return;
            Vector2 drag = book.parent.GlobalToLocal(evt.position) - origin;
            // A deliberate short flick also turns a page. Diagonal scrolling stays with the list.
            float distance = Mathf.Clamp(book.width * .05f, 36f, 64f);
            if (Time.unscaledTime - beganAt < .22f) distance *= .7f;
            if (Mathf.Abs(drag.x) < distance || Mathf.Abs(drag.x) < Mathf.Abs(drag.y) * 1.35f) return;
            Stage.inst.CancelClick(evt.touchId);
            int direction = drag.x < 0 ? 1 : -1;
            if (!canTurn(direction)) return;
            changePage(direction);
        });
        page.onRemovedFromStage.Add(() => finger = -1);
    }
}
