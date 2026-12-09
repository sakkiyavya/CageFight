using System.Collections;
using FairyGUI;
using UnityEngine;

/// <summary>Die-cut sets for the enemy, goat and chicken spreads, folded on independent paper hinges.</summary>
internal sealed class BookFactionScenery
{
    private enum Fold { Rise, Deck, Swing, Drop }
    private readonly struct Piece
    {
        internal readonly int artwork;
        internal readonly float x, foot, width, height, starts, lean;
        internal readonly Fold fold;
        internal readonly bool mirror;

        internal Piece(int artwork, float x, float foot, float width, float height, int starts,
            Fold fold, float lean = 0, bool mirror = false)
        {
            this.artwork = artwork; this.x = x; this.foot = foot; this.width = width;
            this.height = height; this.starts = starts; this.fold = fold; this.lean = lean;
            this.mirror = mirror;
        }
    }

    private sealed class SetDesign
    {
        internal readonly string name;
        internal readonly Piece[] layers;
        internal SetDesign(string name, params Piece[] layers) { this.name = name; this.layers = layers; }
        internal string SpriteKey(int index) => "Book Scenery " + name + " " + SpriteParts[index];
    }

    private static readonly string[] SpriteParts = { "Backdrop", "Midground", "Deck", "Accent" };
    // Coordinates are in the authored 600 x 522 stage; each stamp has its own bottom anchor.
    private static readonly SetDesign Laboratory = new SetDesign("Dark Laboratory",
        new Piece(0, 302, 437, 507, 320, 1, Fold.Rise),
        new Piece(2, 300, 489, 546, 117, 0, Fold.Deck),
        new Piece(1, 115, 449, 177, 242, 10, Fold.Swing, -10),
        new Piece(3, 481, 478, 181, 99, 17, Fold.Swing, 12));
    private static readonly SetDesign Forge = new SetDesign("Slate Forge",
        new Piece(0, 304, 419, 519, 310, 1, Fold.Rise),
        new Piece(2, 300, 493, 550, 140, 0, Fold.Deck),
        new Piece(1, 466, 438, 205, 215, 10, Fold.Swing, 9),
        new Piece(3, 155, 478, 208, 129, 17, Fold.Swing, -13));
    private static readonly SetDesign Theatre = new SetDesign("Chicken Theatre",
        new Piece(0, 300, 429, 514, 327, 1, Fold.Rise),
        new Piece(2, 300, 491, 548, 128, 0, Fold.Deck),
        new Piece(1, 123, 450, 178, 114, 10, Fold.Swing, -9),
        new Piece(1, 477, 450, 178, 114, 12, Fold.Swing, 9, true),
        new Piece(3, 311, 429, 185, 344, 15, Fold.Drop));

    private readonly GComponent _stage;
    private readonly GComponent _set;
    private readonly GLoader[] _layers = new GLoader[5];
    private readonly NTexture[] _textures = new NTexture[4];
    private readonly GObject[] _originalProps;
    private SetDesign _design;
    private int _request;
    private ResourceManager _manager;
    private bool _ready, _raised;
    private GTweener _clock;

    internal BookFactionScenery(GComponent stage, bool sharedFactionStage)
    {
        _stage = stage;
        _set = new GComponent { name = "FactionPaperSet", touchable = false, visible = false };
        _set.SetSize(stage.width, stage.height);
        _stage.AddChildAt(_set, 0);
        for (int i = 0; i < _layers.Length; i++)
        {
            var layer = new GLoader { name = "PaperLayer" + i, touchable = false, visible = false,
                fill = FillType.ScaleFree, align = AlignType.Center, verticalAlign = VertAlignType.Bottom };
            layer.SetPivot(.5f, 1f, true);
            _layers[i] = layer;
            _set.AddChild(layer);
        }
        _originalProps = sharedFactionStage
            ? new[] { stage.GetChild("Floor"), stage.GetChild("PerchCrown"),
                stage.GetChild("InductionCoil"), stage.GetChild("Arc") }
            : new[] { stage.GetChild("Floor") };
    }

    internal void Set(string category)
    {
        var design = category switch { "en" => Laboratory, "goat" => Forge, "chicken" => Theatre, _ => null };
        if (_design != design)
        {
            _design = design;
            _request++;
            _manager = null;
            Stop();
            ClearSet();
        }
        if (_design == null || _ready) return;
        var resources = ResourceManager.Instance;
        if (!resources || _manager == resources) return;
        _manager = resources;
        resources.StartCoroutine(Load(resources, design, _request));
    }

    private IEnumerator Load(ResourceManager resources, SetDesign design, int request)
    {
        var sprites = new Sprite[_textures.Length];
        for (int i = 0; i < sprites.Length; i++)
        {
            string key = design.SpriteKey(i);
            var sprite = resources.GetSprite(key);
            if (!sprite)
            {
                yield return resources.LoadPresentationSprite(key);
                if (_stage.isDisposed || _request != request || _manager != resources) yield break;
                sprite = resources.GetSprite(key);
            }
            if (!sprite) yield break; // Keep the authored floor visible on a missing bundle.
            sprites[i] = sprite;
        }
        if (_stage.isDisposed || _request != request || _manager != resources) yield break;
        for (int i = 0; i < sprites.Length; i++)
            _textures[i] = new NTexture(sprites[i]) { destroyMethod = DestroyMethod.None };
        for (int i = 0; i < design.layers.Length; i++)
        {
            var piece = design.layers[i];
            var layer = _layers[i];
            layer.texture = _textures[piece.artwork];
            layer.SetSize(piece.width, piece.height);
            layer.visible = true;
        }
        _ready = true;
        _set.visible = true;
        foreach (var prop in _originalProps)
            if (prop != null) prop.visible = false;
        if (_stage.onStage && _stage.visible) Raise();
        else Pose(54);
    }

    private void ClearSet()
    {
        _ready = false;
        _set.visible = false;
        foreach (var layer in _layers)
        {
            layer.texture = null;
            layer.visible = false;
        }
        for (int i = 0; i < _textures.Length; i++)
        {
            _textures[i]?.Dispose();
            _textures[i] = null;
        }
        foreach (var prop in _originalProps)
            if (prop != null) prop.visible = true;
    }

    internal void Raise()
    {
        if (!_ready || _raised) return;
        _raised = true;
        Pose(0);
        _clock = GTween.To(0, 54, .9f).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t => Pose(t.value.x)).OnComplete(() => _clock = null);
    }

    private void Pose(float frame)
    {
        if (!_ready || _design == null) return;
        for (int i = 0; i < _design.layers.Length; i++)
        {
            var p = _design.layers[i];
            var layer = _layers[i];
            float time = frame - p.starts;
            float t = Mathf.Clamp01(time / (p.fold == Fold.Deck ? 14 : 20));
            float slide = (1 - t) * (1 - t);
            // A short paper spring, then a complete stop, like the mouse/cat props.
            float spring = Mathf.Sin(Mathf.Clamp01((time - 14) / 16f) * Mathf.PI) * (1 - slide);
            float dx = 0, dy = 0, sy = 1, sx = 1, angle = 0;
            switch (p.fold)
            {
                case Fold.Rise: sy = 1 - .94f * slide + .035f * spring; dy = 38 * slide; break;
                case Fold.Deck: sy = 1 - .83f * slide + .025f * spring; break;
                case Fold.Swing:
                    sx = 1 - .33f * slide; sy = 1 - .88f * slide + .05f * spring;
                    dx = p.lean * 2 * slide; angle = p.lean * (slide - .12f * spring);
                    break;
                case Fold.Drop: sy = 1 - .38f * slide; dy = -68 * slide + 4 * spring; break;
            }
            layer.SetScale(p.mirror ? -sx : sx, sy);
            layer.SetXY(p.x + dx, p.foot + dy);
            layer.rotation = angle;
            layer.alpha = Mathf.Clamp01(time / (p.fold == Fold.Drop ? 14f : 6f));
        }
    }

    internal void Stop()
    {
        _clock?.Kill();
        _clock = null;
        _raised = false;
        Pose(54);
    }
}
