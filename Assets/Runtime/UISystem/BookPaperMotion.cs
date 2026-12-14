using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Hinged scenery and pull-tabs for the handbook exhibits.</summary>
internal abstract class BookPaperMotion
{
    // Frame numbers and easing follow UnfoldMineral in SpellSpecimenStage (60 fps).
    const int LastFrame = 50;
    protected enum Motion { Fold, Fan, Slide, Lift, Descend, Turn, Bloom }

    protected readonly struct Card
    {
        public readonly string art;
        public readonly Motion motion;
        public readonly float x, foot, width, height, delay, travel, turn;
        public readonly bool mirror;
        public Card(string art, float x, float foot, float width, float height, Motion motion,
            int delay, float travel = 0, float turn = 0, bool mirror = false)
        {
            this.art = art; this.x = x; this.foot = foot; this.width = width; this.height = height;
            this.motion = motion; this.delay = delay; this.travel = travel; this.turn = turn; this.mirror = mirror;
        }
    }

    protected readonly GLoader actor, left, right;
    readonly GLoader floor;
    readonly GGraph shadow;
    readonly Vector2 actorPosition, actorSize, floorPosition, floorSize;
    readonly VertAlignType originalAlign;
    protected Card back, accent, subject;
    protected GTweener clock;
    GTweener hover;
    bool displayed;

    static NTexture wheat, sheet;
    static readonly Dictionary<string, NTexture> cutouts = new Dictionary<string, NTexture>();
    // Pixel rectangles in the small, shared die-cut sheet (top-left origin).
    static readonly Dictionary<string, Rect> regions = new Dictionary<string, Rect>
    {
        { "crystal", new Rect(0, 0, 116, 110) },
        { "oreChip", new Rect(118, 0, 103, 110) },
        { "iceChip", new Rect(223, 0, 99, 110) },
        { "nail", new Rect(324, 0, 45, 110) },
        { "fork", new Rect(371, 0, 79, 110) },
        { "star", new Rect(0, 112, 104, 110) },
        { "hook", new Rect(106, 112, 113, 110) },
        { "fang", new Rect(221, 112, 98, 110) },
        { "coilChip", new Rect(321, 112, 118, 92) },
        { "fin", new Rect(0, 224, 128, 80) },
        { "vine", new Rect(130, 224, 128, 71) },
        { "crater", new Rect(260, 224, 128, 58) },
        { "brick", new Rect(0, 306, 128, 47) },
        { "rails", new Rect(130, 306, 128, 45) },
        { "scorch", new Rect(260, 306, 128, 42) },
        { "tide", new Rect(269, 355, 109, 109) },
        { "windingKey", new Rect(401, 355, 61, 71) },
        { "branch", new Rect(130, 355, 128, 30) },
    };

    protected BookPaperMotion(GLoader figure, GLoader platform)
    {
        actor = figure;
        floor = platform;
        actorPosition = actor.xy;
        actorSize = actor.size;
        originalAlign = actor.verticalAlign;
        floorPosition = floor.xy;
        floorSize = floor.size;
        shadow = new GGraph { name = "ExhibitShadow", touchable = false, visible = false };
        shadow.DrawEllipse(214, 25, new Color(.19f, .12f, .08f, .24f));
        actor.parent.AddChildAt(shadow, actor.parent.GetChildIndex(actor));
        left = MakeWing("ExhibitLeft");
        right = MakeWing("ExhibitRight");
    }

    GLoader MakeWing(string name)
    {
        var wing = new GLoader { name = name, touchable = false, visible = false,
            fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Bottom };
        wing.SetPivot(.5f, 1f, true);
        actor.parent.AddChildAt(wing, actor.parent.GetChildIndex(actor));
        return wing;
    }

    static NTexture LoadPaper(string name)
    {
        var tex = Resources.Load<Texture2D>("FairyGUI/BookCards/" + name);
        return tex == null ? null : new NTexture(tex) { destroyMethod = DestroyMethod.None };
    }

    protected static NTexture Art(string key)
    {
        if (key == "wheat") return wheat ?? (wheat = LoadPaper("ExhibitWheat"));
        if (!regions.TryGetValue(key, out var rect))
            return UIPackage.GetItemAssetByURL("ui://cgpanl01" + key) as NTexture;
        if (cutouts.TryGetValue(key, out var texture)) return texture;
        if (sheet == null) sheet = LoadPaper("ExhibitPaper");
        if (sheet == null) return null;
        return cutouts[key] = new NTexture(sheet, rect, false);
    }

    // All coordinates are feet on the right-hand page. The catalogue supplies the subject texture.
    protected static Card Figure(Motion motion, float travel, float turn = 0, int x = 312, int foot = 468,
        int w = 244, int h = 244) => new Card(null,x,foot,w,h,motion,12,travel,turn);

    protected abstract void Arrange(string id);
    protected virtual bool Floats(string id) => false;
    protected virtual void React(float frame) { }

    public void Play(string id)
    {
        Stop();
        displayed = true;
        Arrange(id);
        SetWing(left, back);
        SetWing(right, accent);
        actor.verticalAlign = VertAlignType.Bottom;
        actor.SetPivot(.5f, 1f, true);
        actor.SetSize(subject.width, subject.height);
        floor.SetSize(480,82);
        floor.SetXY(72,414);
        shadow.SetXY(subject.x - shadow.width / 2,449);
        shadow.visible = true;
        Pose(0);
        clock = GTween.To(0, LastFrame, LastFrame / 60f).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t => Pose(t.value.x)).OnComplete(() =>
            {
                clock = null;
                if (Floats(id))
                {
                    // The mineral's airborne card travels five units in eighty frames per half-cycle.
                    hover = GTween.To(subject.foot, subject.foot - 5, 80f / 60f)
                        .SetEase(EaseType.SineInOut).SetRepeat(-1, true).SetIgnoreEngineTimeScale(true)
                        .OnUpdate(t => actor.y = t.value.x);
                }
            });
    }

    protected virtual NTexture SceneryArt(string key) => Art(key);

    void SetWing(GLoader layer, Card card)
    {
        layer.fill = card.art == "rails" ? FillType.ScaleFree : FillType.Scale;
        layer.texture = SceneryArt(card.art);
        layer.visible = layer.texture != null;
        layer.SetSize(card.width, card.height);
    }

    static float QuadOut(float t)
    {
        t = Mathf.Clamp01(t);
        return t * (2 - t);
    }

    // RaiseStage opens the floor in 14 frames. Hinges overshoot at frame 18;
    // lifted pieces take 15 frames to clear their stop and 10 frames to settle.
    static void Move(GLoader layer, Card card, float frame)
    {
        float time = frame - card.delay;
        bool hinge = card.motion == Motion.Fold || card.motion == Motion.Fan;
        float attack = hinge ? 18 : 15;
        float settle = hinge ? 9 : 10;
        float eased = QuadOut(time / attack);
        float returnWeight = .5f + .5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01((time - attack) / settle));
        float remaining = 1 - eased;
        float rebound = eased * returnWeight;
        float offset = remaining - .11f * rebound;
        float sx = 1, sy = 1, dx = 0, dy = 0;
        switch (card.motion)
        {
            case Motion.Fold:
            case Motion.Fan:
                sx = 1 - .08f * remaining + .02f * rebound;
                sy = 1 - .94f * remaining + .06f * rebound;
                if (card.motion == Motion.Fan) sx -= .24f * remaining;
                break;
            case Motion.Slide: dx = card.travel * offset; break;
            case Motion.Lift: dy = card.travel * offset; break;
            case Motion.Descend: dx = card.travel * offset; dy = -83 * offset; break;
            case Motion.Turn: dy = card.travel * offset; break;
            case Motion.Bloom:
                sx = 1 - .47f * remaining + .045f * rebound;
                sy = 1 - .69f * remaining + .06f * rebound;
                dy = card.travel * offset;
                break;
        }
        layer.SetScale(card.mirror ? -sx : sx, sy);
        layer.SetXY(card.x + dx, card.foot + dy);
        layer.rotation = card.turn * offset;
        layer.alpha = hinge ? (time < 0 ? 0 : 1) : QuadOut(time / 6);
    }

    void Pose(float frame)
    {
        floor.scaleY = Mathf.Lerp(.22f,1,QuadOut(frame/14));
        Move(left,back,frame);
        Move(right,accent,frame);
        Move(actor,subject,frame);
        React(frame);
        shadow.alpha = actor.alpha;
    }

    public void Stop()
    {
        if (!displayed) return;
        displayed = false;
        clock?.Kill(false);
        clock = null;
        hover?.Kill(false);
        hover = null;
        if (!FairyGuiMotion.IsAlive(actor) || !FairyGuiMotion.IsAlive(floor)
            || !FairyGuiMotion.IsAlive(left) || !FairyGuiMotion.IsAlive(right) || !FairyGuiMotion.IsAlive(shadow)) return;
        left.visible = right.visible = shadow.visible = false;
        actor.SetPivot(.5f,1f,false);
        actor.SetSize(actorSize.x,actorSize.y);
        actor.xy = actorPosition;
        actor.verticalAlign = originalAlign;
        actor.SetScale(1,1);
        actor.color = Color.white;
        actor.rotation = 0;
        actor.alpha = floor.scaleY = 1;
        floor.SetSize(floorSize.x,floorSize.y);
        floor.xy = floorPosition;
    }
}

