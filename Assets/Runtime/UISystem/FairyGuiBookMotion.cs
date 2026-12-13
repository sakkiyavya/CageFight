using System;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>One set of moving leaves shared by all spreads in a BookPanel.</summary>
internal sealed class FairyGuiBookMotion
{
    readonly GComponent book;
    readonly GObject scrim, close;
    readonly GObject[] tabs = new GObject[8];
    readonly float[] tabX = new float[8];
    readonly GObject[] captions = new GObject[4];
    readonly float[] captionY = new float[4];
    readonly GButton[] printed = new GButton[TroopTheatreBook.Capacity];
    readonly Vector2[] centres = new Vector2[TroopTheatreBook.Capacity];
    GComponent layer, spread, stage, ink;
    GButton[] roster;
    Transition pendingRoster, pendingStage;
    GGraph ground;
    GImage right;
    GTextField heading, pager, printHeading, printPager;
    BookLeafMesh cover, inside, coverShade;
    BookPageTurn leaf;
    Vector2 spine, origin, titleCentre, numberCentre;
    GTweener clock;
    bool opening, reverse;
    Action commit;
    Action<GButton[]> bindPrint;

    internal FairyGuiBookMotion(GComponent book)
    {
        this.book = book;
        scrim = book.GetChild("Scrim");
        close = book.GetChild("CloseButton");
    }

    bool Prepare(TroopTheatreBook theatre)
    {
        if (theatre == null || !book.onStage) return false;
        if (layer == null)
        {
            var tome = FairyGuiBookArt.Load("Tome");
            var jacket = FairyGuiBookArt.Load("Cover");
            if (tome == null || jacket == null) return false;

            ground = new GGraph { name = "TomeShadow", touchable = false };
            ground.DrawEllipse(1160, 92, new Color(.035f, .01f, .001f, .33f));
            ground.SetPivot(.5f, .5f, true);
            book.AddChildAt(ground, book.GetChildIndex(scrim) + 1);
            layer = new GComponent { name = "BookLeaves", touchable = false };
            layer.SetSize(1, 1);
            book.AddChildAt(layer, book.GetChildIndex(close));
            right = new GImage { name = "Endpaper", touchable = false,
                texture = new NTexture(tome, new Rect(tome.width / 2, 0, tome.width / 2, tome.height), false) };
            right.SetSize(668, 630);
            right.SetXY(0, -315);
            layer.AddChild(right);
            coverShade = new BookLeafMesh(layer, BookLeafMesh.Face.CoverShadow, NTexture.Empty);
            inside = new BookLeafMesh(layer, BookLeafMesh.Face.Inside, tome);
            cover = new BookLeafMesh(layer, BookLeafMesh.Face.Cover, jacket);
            leaf = new BookPageTurn(layer, tome);
            ink = new GComponent { name = "PageInk", touchable = false, visible = false };
            layer.AddChild(ink);
        }

        spread = theatre.Spread;
        var paper = spread.GetChild("Paper");
        spine = spread.xy + paper.xy + paper.size * .5f;
        stage = spread.GetChild("Stage").asCom;
        stage.SetPivot(.5f, 1);
        heading = spread.GetChild("Heading").asTextField;
        pager = spread.GetChild("Pager").asTextField;
        captions[0] = spread.GetChild("Plate");
        captions[1] = spread.GetChild("Name");
        captions[2] = spread.GetChild("Quote");
        captions[3] = spread.GetChild("ViewInfoButton");
        for (int i = 0; i < captions.Length; i++)
            if (captions[i] != null) captionY[i] = captions[i].y;
        layer.xy = spine;
        layer.visible = true;
        return true;
    }

    internal void Open(TroopTheatreBook theatre)
    {
        Stop();
        if (!Prepare(theatre)) return;
        opening = true;
        var button = book.parent?.GetChild("Hand_bookButton");
        origin = button == null ? book.size * .5f : button.TransformPoint(new Vector2(button.width * .5f, 48), book);
        close.SetPivot(.5f, .5f);
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i] = theatre.Bookmark(i);
            tabX[i] = tabs[i].x;
        }
        // Use the authored stagger, after the boards have reached the table.
        pendingRoster = spread.GetTransition("UnfoldRoster");
        if (pendingRoster != null)
        {
            pendingRoster.Stop(true, false);
            roster = theatre.Slots;
            foreach (var slot in roster) slot.alpha = 0;
        }
        if (!theatre.IsSpell && !theatre.IsStatus)
        {
            pendingStage = stage.GetTransition("RaiseStage");
            pendingStage?.Stop(true, false);
        }
        ground.SetXY(spine.x, spine.y + 285);
        ground.visible = true;
        PoseOpen(0);
        Play(1.32f);
    }

    // Roster controls are instances of the same packaged slot as the flat page.
    // No camera, CPU readback or second copy of the catalogue is needed.
    internal void Turn(TroopTheatreBook theatre, bool backwards, int number, int total,
        Action<GButton[]> bind, Action change)
    {
        if (!Prepare(theatre)) { change(); return; }
        reverse = backwards;
        commit = change;
        spread.GetTransition("UnfoldRoster")?.Stop(true, false);
        for (int i = 0; i < printed.Length; i++)
        {
            var source = theatre.Slots[i];
            if (printed[i]?.resourceURL != source.resourceURL)
            {
                if (printed[i] != null) ink.RemoveChild(printed[i], true);
                var slot = UIPackage.CreateObjectFromURL(source.resourceURL).asButton;
                TroopTheatreBook.FitSlot(slot);
                slot.SetPivot(.5f, .5f, true);
                slot.touchable = false;
                ink.AddChild(slot);
                printed[i] = slot;
            }
            // StageSelect can load between creating the spread and the turning leaf.
            // Match the spread's actual lock art, including an unresolved (empty) icon.
            if (printed[i].GetChild("Lock") is GLoader printLock && source.GetChild("Lock") is GLoader pageLock
                && printLock.texture != pageLock.texture)
                printLock.texture = pageLock.texture;
            centres[i] = spread.xy + source.xy + new Vector2(source.width, source.height * source.scaleY) * .5f - spine;
        }
        bindPrint = bind;
        RefreshPrint();
        titleCentre = CopyText(ref printHeading, heading, heading.text);
        numberCentre = CopyText(ref printPager, pager, number + " / " + total);
        layer.alpha = 1;
        layer.rotation = 0;
        layer.SetScale(1, 1);
        PoseTurn(0);
        Play(1.02f);
        leaf.PlaySound();
    }

    internal void RefreshPrint() => bindPrint?.Invoke(printed);

    Vector2 CopyText(ref GTextField copy, GTextField source, string text)
    {
        if (copy == null)
        {
            copy = new GTextField { autoSize = AutoSizeType.Shrink, touchable = false };
            copy.SetPivot(.5f, .5f, true);
            ink.AddChild(copy);
        }
        copy.size = source.size;
        copy.textFormat = source.textFormat;
        copy.align = source.align;
        copy.verticalAlign = source.verticalAlign;
        copy.text = text;
        return spread.xy + source.xy + source.size * .5f - spine;
    }

    void Play(float duration)
    {
        clock = GTween.To(0, duration, duration).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .SetTarget(layer).OnUpdate(t =>
            {
                if (opening) PoseOpen(t.value.x);
                else PoseTurn(t.value.x);
            }).OnComplete(() => { clock = null; Finish(); });
    }

    static float Ease(float value) => SmoothStep(0, 1, value);
    static float Pop(float value)
    {
        float t = Clamp01(value) - 1;
        return 1 + t * t * (2.42f * t + 1.42f);
    }

    void PoseOpen(float time)
    {
        // Transition.Play's delay uses scaled time, which stops in a paused battle.
        if (time >= .74f && pendingStage != null)
        {
            pendingStage.Play();
            pendingStage = null;
        }
        if (time >= .91f && pendingRoster != null)
        {
            pendingRoster.Play();
            pendingRoster = null;
        }
        float zoom = Clamp01(time / .335f);
        float t = time - Clamp(time - .26f, 0, .115f);
        float turn = Ease((t - .26f) / .48f);
        float open = Ease((t - .32f) / .33f);
        float fly = 1 - Pow(1 - zoom, 3);
        float scale = .125f + .875f * Pop(zoom);
        float lift = Sin(PI * turn);
        layer.SetScale(scale, scale);
        layer.rotation = -17 * (1 - fly) + 4 * Sin(PI * zoom) - 2.8f * lift;
        layer.SetXY(Lerp(origin.x, spine.x, fly) - 334 * scale * (1 - open),
            Max(scale * (328 + Abs(layer.rotation) * 5.6f) + 8, Lerp(origin.y, spine.y, fly) + 80 * Sin(PI * fly) - 9 * lift));
        ground.SetScale((.54f + .46f * open) * scale, scale * .84f);
        ground.alpha = Ease(t / .32f);
        scrim.alpha = Ease(t / .26f);
        layer.alpha = Ease(t / .05f);
        spread.alpha = Ease((t - .695f) / .04f);
        spread.touchable = t >= .735f;
        right.alpha = Ease((turn - .02f) / .28f) * (1 - spread.alpha);
        cover.Pose(turn, 1 - spread.alpha);
        inside.Pose(turn, 1 - spread.alpha);
        coverShade.Pose(turn, right.alpha);
        float fan = Ease((t - .405f) / .43f);
        float weight = Ease((t - .484f) / .046f) * (1 - Ease((t - .77f) / .065f));
        leaf.Fan(fan, weight);
        close.alpha = Ease((t - .74f) / .14f);
        float size = .65f + .35f * Pop((t - .74f) / .23f);
        close.SetScale(size, size);
        for (int i = 0; i < tabs.Length; i++)
        {
            float z = (t - .715f - i % 4 * .026f) / .205f;
            tabs[i].alpha = Ease(z * 1.5f);
            tabs[i].x = tabX[i] + (i < 4 ? 69 : -69) * (1 - Pop(z));
        }
        heading.alpha = pager.alpha = Ease((t - .773f) / .155f);
        Stand(t - .65f);
    }

    void Stand(float t)
    {
        float rise = Pop(t / .36f);
        stage.SetScale(.96f + .04f * rise, .056f + .944f * rise);
        stage.alpha = Ease(t / .115f);
        float label = (t - .12f) / .24f;
        for (int i = 0; i < captions.Length; i++)
        {
            if (captions[i] == null) continue;
            captions[i].alpha = Ease(label * 1.6f);
            captions[i].y = captionY[i] + (1 - Pop(label)) * 19;
        }
    }

    void PoseTurn(float t)
    {
        if (t >= (reverse ? .126f : .60f)) Commit();
        float weight = leaf.Pose(t, reverse);
        // The live roster sits beneath an opaque sheet. Keep print solid
        // through the handoff so the two fades don't wash out the labels.
        ink.visible = weight > 0;
        if (weight > 0)
        {
            for (int i = 0; i < printed.Length; i++)
                leaf.Page.Place(printed[i], centres[i], TroopTheatreBook.SlotScale);
            leaf.Page.Place(printHeading, titleCentre, 1);
            leaf.Page.Place(printPager, numberCentre, 1);
        }
        Stand(t < .31f ? .52f * (1 - Ease(t / .172f)) : t - (reverse ? .50f : .60f));
    }

    void Commit()
    {
        if (commit == null) return;
        var change = commit;
        commit = null;
        change();
        spread.GetTransition("UnfoldRoster")?.Stop(true, false);
    }

    internal void Finish()
    {
        Commit();
        Stop();
    }

    internal void Stop()
    {
        leaf?.StopSound();
        clock?.Kill(false);
        clock = null;
        commit = null;
        bindPrint = null;
        pendingStage = pendingRoster = null;
        if (spread != null && !spread.isDisposed && !book.isDisposed)
        {
            if (opening)
            {
                PoseOpen(1.32f);
                spread.GetTransition("UnfoldRoster")?.Stop(true, false);
                stage.GetTransition("RaiseStage")?.Stop(true, false);
                if (roster != null)
                    foreach (var slot in roster) slot.alpha = 1;
            }
            else Stand(1);
            ink.visible = false;
            layer.visible = false;
            leaf.Pose(0, false);
        }
        opening = false;
        roster = null;
        spread = null;
    }
}
