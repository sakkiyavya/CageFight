using UnityEngine;

// Ordered by row in the painted sheet, independently of the equipment save indices.
internal enum WeaponStroke
{
    Magnet, Brass, Gale, Leaf, Firefly, Crystal, Lightning = 7,
    Slag, Pressure, Earth = 13, Ember, Wind,
    // Highlights atlas, six columns per row.
    ShellPop = 16, RivetSpark, MagneticTurn, FurnaceJet, AirRing, SpinRing,
    Breeze, EchoRing, FireflyWake, GemShine, CrystalDirt, Splash,
    Refraction, JadeSlash, ArcRing, Vortex, HeatRing, WindFoot
}

internal enum StrokeMotion { Expand, Sweep, Contract }

internal sealed class WeaponStrokePlayer
{
    struct Stroke
    {
        public SpriteRenderer renderer;
        public Vector3 origin, travel;
        public float start, duration, angle, turn, width, aspect, opacity;
        public int order;
        public StrokeMotion motion;
    }

    static readonly Sprite[] brushes = new Sprite[(int)WeaponStroke.WindFoot + 1];
    static readonly int InkId = Shader.PropertyToID("_Ink");
    static Material ink, highlights;
    readonly Stroke[] strokes = new Stroke[6];
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    readonly Transform parent;
    readonly SpriteRenderer reference;
    int cursor;

    public WeaponStrokePlayer(Transform parent, SpriteRenderer reference)
    {
        this.parent = parent;
        this.reference = reference;
    }

    static Material LoadSheet(Texture2D sheet, int first, int columns, int rows)
    {
        var material = new Material(Resources.Load<Shader>("WeaponInk")) { name = sheet.name };
        material.SetTexture("_BrushAtlas", sheet);
        material.SetVector("_Grid", new Vector4(columns, rows, 0f, 0f));
        int size = sheet.width / columns;
        foreach (WeaponStroke brush in System.Enum.GetValues(typeof(WeaponStroke)))
        {
            int i = (int)brush - first;
            if (i < 0 || i >= columns * rows) continue;
            var cell = new Rect(i % columns * size, (rows - 1 - i / columns) * size, size, size);
            var sprite = Sprite.Create(sheet, cell, Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
            sprite.name = brush.ToString();
            brushes[(int)brush] = sprite;
        }
        return material;
    }

    internal static Sprite Brush(WeaponStroke brush)
    {
        if ((int)brush >= (int)WeaponStroke.ShellPop)
        {
            if (!highlights) highlights = LoadSheet(UniversalEngineerWeaponSettings.Current.highlights, (int)WeaponStroke.ShellPop, 6, 3);
        }
        else if (!ink) ink = LoadSheet(UniversalEngineerWeaponSettings.Current.strokes, 0, 4, 4);
        return brushes[(int)brush];
    }

    public void Play(WeaponStroke brush, Vector3 point, Vector2 direction, float width, float duration,
        StrokeMotion motion = StrokeMotion.Expand, float travel = 0f, float turn = 0f, float aspect = 1f, float delay = 0f,
        float opacity = 1f, int order = 15)
    {
        ref Stroke stroke = ref strokes[cursor];
        cursor = (cursor + 1) % strokes.Length;
        if (!stroke.renderer)
        {
            var node = new GameObject("Painted weapon stroke");
            node.transform.SetParent(parent, false);
            node.layer = parent.gameObject.layer;
            stroke.renderer = node.AddComponent<SpriteRenderer>();
        }
        direction.Normalize();
        stroke.renderer.sprite = Brush(brush);
        stroke.renderer.sharedMaterial = (int)brush >= (int)WeaponStroke.ShellPop ? highlights : ink;
        stroke.opacity = opacity;
        stroke.order = order;
        stroke.renderer.enabled = true;
        stroke.origin = point;
        stroke.travel = (Vector3)direction * travel;
        stroke.start = GlobalRuleManager.WeaponTime + delay;
        stroke.duration = duration;
        stroke.width = width;
        stroke.aspect = aspect;
        stroke.angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        stroke.turn = turn;
        stroke.motion = motion;
        if (delay > 0f) stroke.renderer.color = Color.clear;
        else Pose(ref stroke, 0f);
    }

    public void Draw(float now)
    {
        for (int i = 0; i < strokes.Length; i++)
        {
            ref Stroke stroke = ref strokes[i];
            if (!stroke.renderer || !stroke.renderer.enabled) continue;
            float t = (now - stroke.start) / stroke.duration;
            if (t >= 1f) stroke.renderer.enabled = false;
            else if (t >= 0f) Pose(ref stroke, t);
        }
    }

    void Pose(ref Stroke s, float t)
    {
        float ease = 1f - (1f - t) * (1f - t);
        float spread = 1f - (1f - ease) * (1f - t);
        float width = s.width * (s.motion == StrokeMotion.Contract ? 1f - .85f * t * t :
            s.motion == StrokeMotion.Sweep ? .73f + .30f * ease : .40f + .65f * spread);
        var r = s.renderer;
        r.color = new Color(1f, 1f, 1f, s.opacity);
        r.transform.SetPositionAndRotation(s.origin + s.travel * ease,
            Quaternion.Euler(0f, 0f, s.angle + s.turn * ease));
        r.transform.localScale = new Vector3(width, width * s.aspect, 1f);
        r.sortingLayerID = reference ? reference.sortingLayerID : 0;
        r.sortingOrder = (reference ? reference.sortingOrder : 0) + s.order;
        block.SetVector(InkId, new Vector4(t, (int)s.motion, 0, 0));
        r.SetPropertyBlock(block);
    }

    public void Clear()
    {
        foreach (var s in strokes) if (s.renderer) s.renderer.enabled = false;
    }
}
