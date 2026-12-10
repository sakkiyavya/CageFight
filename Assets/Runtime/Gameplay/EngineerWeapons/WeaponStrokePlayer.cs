using UnityEngine;

// Ordered by row in the painted sheet, independently of the equipment save indices.
internal enum WeaponStroke
{
    Magnet, Brass, Gale, Leaf, Firefly, Crystal, Lightning = 7,
    Slag, Pressure, Earth = 13, Ember, Wind
}

internal enum StrokeMotion { Expand, Sweep, Contract }

internal sealed class WeaponStrokePlayer
{
    struct Stroke
    {
        public SpriteRenderer renderer;
        public Vector3 origin, travel;
        public float start, duration, angle, turn, width, aspect;
        public StrokeMotion motion;
    }

    static readonly Sprite[] brushes = new Sprite[16];
    static readonly int InkId = Shader.PropertyToID("_Ink");
    static Material ink;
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

    static void LoadBrushes()
    {
        if (ink) return;
        var sheet = Resources.Load<Texture2D>("EngineerWeaponStrokes");
        ink = new Material(Resources.Load<Shader>("WeaponInk")) { name = "Painted weapon strokes" };
        ink.SetTexture("_BrushAtlas", sheet);
        foreach (WeaponStroke brush in System.Enum.GetValues(typeof(WeaponStroke)))
        {
            int i = (int)brush;
            int size = sheet.width / 4;
            var cell = new Rect(i % 4 * size, (3 - i / 4) * size, size, size);
            brushes[i] = Sprite.Create(sheet, cell, Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
            brushes[i].name = brush.ToString();
        }
    }

    public void Play(WeaponStroke brush, Vector3 point, Vector2 direction, float width, float duration,
        StrokeMotion motion = StrokeMotion.Expand, float travel = 0f, float turn = 0f, float aspect = 1f, float delay = 0f)
    {
        LoadBrushes();
        ref Stroke stroke = ref strokes[cursor];
        cursor = (cursor + 1) % strokes.Length;
        if (!stroke.renderer)
        {
            var node = new GameObject("Painted weapon stroke");
            node.transform.SetParent(parent, false);
            node.layer = parent.gameObject.layer;
            stroke.renderer = node.AddComponent<SpriteRenderer>();
            stroke.renderer.sharedMaterial = ink;
        }
        direction.Normalize();
        stroke.renderer.sprite = brushes[(int)brush];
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
        float width = s.width * (s.motion == StrokeMotion.Contract ? 1f - .85f * t * t :
            s.motion == StrokeMotion.Sweep ? .76f + .30f * ease : .39f + .72f * ease);
        var r = s.renderer;
        r.color = Color.white;
        r.transform.SetPositionAndRotation(s.origin + s.travel * ease,
            Quaternion.Euler(0f, 0f, s.angle + s.turn * ease));
        r.transform.localScale = new Vector3(width, width * s.aspect, 1f);
        r.sortingLayerID = reference ? reference.sortingLayerID : 0;
        r.sortingOrder = (reference ? reference.sortingOrder : 0) + 15;
        block.SetVector(InkId, new Vector4(t, (int)s.motion, 0, 0));
        r.SetPropertyBlock(block);
    }

    public void Clear()
    {
        foreach (var s in strokes) if (s.renderer) s.renderer.enabled = false;
    }
}
