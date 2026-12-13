using UnityEngine;

// Coordinates and sprite rectangles are measured in the approved three-panel painting.
internal sealed class SteamRotaryPresentation
{
    struct Particle
    {
        public SpriteRenderer art;
        public Vector3 origin, velocity;
        public float born, rotation, spin, floor;
    }

    readonly Transform world, rig;
    readonly WeaponStrokePlayer strokes;
    readonly SpriteRenderer owner, housing, flash;
    readonly SpriteRenderer[] tubes = new SpriteRenderer[6];
    readonly LineRenderer[] rotationArcs = new LineRenderer[2];
    readonly Particle[] brass = new Particle[20], steam = new Particle[12], impacts = new Particle[12];
    readonly Material housingPaint, tubePaint;
    readonly int heatId = Shader.PropertyToID("_Heat"), tensionId = Shader.PropertyToID("_Tension");
    readonly Particle[] filings = new Particle[24];
    int brassCursor, steamCursor, impactCursor, filingCursor;
    float flashAt = float.NegativeInfinity;
    int flashIndex;
    static Sprite tracer, tube, flare, casing, puff, impact;
    static Texture2D sourceAtlas;

    public Sprite Tracer => tracer;
    public Vector3 Muzzle => rig.TransformPoint(new Vector3(.48f, .031f));
    Vector3 Valve => rig.TransformPoint(new Vector3(0, .277f));

    public SteamRotaryPresentation(Transform world, SpriteRenderer owner, UniversalEngineerWeaponSettings.RotaryCannon config)
    {
        this.world = world;
        strokes = new WeaponStrokePlayer(world, owner);
        this.owner = owner;
        var atlas = config.effectsAtlas;
        if (atlas != sourceAtlas || !tracer)
        {
            sourceAtlas = atlas;
            tube = Slice(atlas, 2, 2, 52, 22);
            tracer = Slice(atlas, 57, 2, 92, 22);
            flare = Slice(atlas, 153, 2, 65, 80);
            casing = Slice(atlas, 222, 2, 28, 26);
            puff = Slice(atlas, 2, 32, 52, 38);
            impact = Slice(atlas, 58, 32, 57, 64);
        }
        rig = new GameObject("Cannon Mount").transform;
        rig.SetParent(world, false);
        var paint = Resources.Load<Shader>("SteamRotaryPaint");
        housingPaint = new Material(paint);
        tubePaint = new Material(paint);
        tubePaint.SetFloat("_Tube", 1f);
        housing = Make("Brass housing", UniversalEngineerWeaponSettings.SpriteFor(config.bodyTexture, false), rig);
        housing.sharedMaterial = housingPaint;
        for (int i = 0; i < tubes.Length; i++)
        {
            tubes[i] = Make("Rotating barrel", tube, rig);
            tubes[i].sharedMaterial = tubePaint;
        }
        flash = Make("Muzzle flash", flare, rig);
        for (int i = 0; i < rotationArcs.Length; i++)
        {
            var node = new GameObject("Pre-spin arc");
            node.transform.SetParent(rig, false);
            var arc = node.AddComponent<LineRenderer>();
            rotationArcs[i] = arc;
            arc.useWorldSpace = false;
            arc.sharedMaterial = flash.sharedMaterial;
            arc.positionCount = 15;
            arc.widthCurve = new AnimationCurve(new Keyframe(0, .05f), new Keyframe(.49f, 1), new Keyframe(1, .05f));
            arc.widthMultiplier = .019f;
            for (int n = 0; n < arc.positionCount; n++)
            {
                float a = Mathf.Lerp(-1.32f, 1.32f, n / (arc.positionCount - 1f));
                arc.SetPosition(n, new Vector3(.43f + .045f * i + (.13f + .02f * i) * Mathf.Cos(a),
                    .03f + (.16f + .028f * i) * Mathf.Sin(a)));
            }
        }
        Init(brass, "Ejected case", casing);
        Init(steam, "Valve steam", puff);
        Init(impacts, "Impact sparks", impact);
        Init(filings, "Shield fleck", tracer);
        Clear();
    }

    static Sprite Slice(Texture2D atlas, int x, int top, int width, int height)
    {
        return Sprite.Create(atlas, new Rect(x, atlas.height - top - height, width, height), Vector2.one * .5f,
            200f, 0, SpriteMeshType.FullRect);
    }

    SpriteRenderer Make(string name, Sprite sprite, Transform parent)
    {
        var node = new GameObject(name);
        node.transform.SetParent(parent, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        return renderer;
    }

    void Init(Particle[] particles, string name, Sprite art)
    {
        for (int i = 0; i < particles.Length; i++) particles[i].art = Make(name, art, world);
    }

    void Sort(SpriteRenderer sprite, int order)
    {
        sprite.sortingLayerID = owner ? owner.sortingLayerID : 0;
        sprite.sortingOrder = (owner ? owner.sortingOrder : 0) + order;
    }

    public void Pose(Vector3 center, float angle, float turn, float tension, float heat, float recoil)
    {
        var rotation = Quaternion.Euler(0, 0, angle);
        rig.SetPositionAndRotation(center - rotation * Vector3.right * recoil, rotation);
        rig.localScale = new Vector3(1.72f, 1.72f, 1f);
        housingPaint.SetFloat(tensionId, tension);
        housingPaint.SetFloat(heatId, heat);
        tubePaint.SetFloat(heatId, heat);
        Sort(housing, 15);
        for (int i = 0; i < tubes.Length; i++)
        {
            float phase = turn + i * (Mathf.PI / 3);
            float depth = Mathf.Cos(phase);
            // An elliptical path in this side view spins just the barrel cluster.
            tubes[i].transform.localPosition = new Vector3((627 + 8.0f * depth - 24f - 544f) / 200f,
                (6f + 15.4f * Mathf.Sin(phase)) / 200f, 0);
            Sort(tubes[i], 8 + Mathf.RoundToInt(3f * (1f + depth)));
        }
    }

    public void Fired(Vector2 direction, float floor, bool first, float now)
    {
        flashAt = now;
        if (first)
        {
            strokes.Play(WeaponStroke.Pressure, Muzzle, direction, .65f, .18f, travel: .30f, aspect: 1.3f, order: -1);
            strokes.Play(WeaponStroke.SpinRing, Muzzle - (Vector3)direction * .25f, direction,
                1.04f, .31f, turn: -165f, opacity: .9f, order: 16);
        }
        flashIndex++;
        int slot = brassCursor++ % brass.Length;
        ref Particle shell = ref brass[slot];
        shell.born = now;
        shell.floor = floor - .055f * (slot % 3);
        shell.origin = rig.TransformPoint(new Vector3(.12f, -.14f));
        float side = direction.x < 0 ? -1f : 1f;
        shell.velocity = new Vector3(side * (.42f + .15f * (slot % 4)), .48f + .11f * (slot % 3));
        shell.spin = side * (260f + 41f * (slot % 5));
        shell.rotation = first ? 0f : 27f * slot;
        shell.art.enabled = true;
        Sort(shell.art, 16);
    }

    public void VentPuff(float now)
    {
        int slot = steamCursor++ % steam.Length;
        ref Particle cloud = ref steam[slot];
        cloud.born = now;
        cloud.origin = Valve;
        cloud.velocity = new Vector3(.54f + .13f * (slot % 3), 1.05f + .12f * (slot % 4));
        cloud.rotation = slot % 3 * 17f;
        cloud.art.enabled = true;
        Sort(cloud.art, 18);
    }

    public void Impact(Vector3 point, Vector2 direction)
    {
        if (impactCursor % 4 == 0)
            strokes.Play(WeaponStroke.Brass, point, -direction, .84f, .17f, travel: .08f);
        int slot = impactCursor++ % impacts.Length;
        ref Particle spark = ref impacts[slot];
        spark.born = GlobalRuleManager.WeaponTime;
        spark.art.transform.position = point;
        spark.art.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + slot % 3 * 19f);
        spark.art.enabled = true;
        Sort(spark.art, 20);
        float normal = Mathf.Atan2(-direction.y, -direction.x) * Mathf.Rad2Deg;
        for (int i = 0; i < 5; i++)
        {
            ref Particle fleck = ref filings[filingCursor++ % filings.Length];
            float angle = normal - 68f + i * 32f + (slot % 3) * 9f;
            fleck.born = GlobalRuleManager.WeaponTime;
            fleck.origin = point;
            fleck.velocity = Quaternion.Euler(0, 0, angle) * Vector3.right * (1.7f + .6f * ((i + slot) % 3));
            fleck.art.transform.rotation = Quaternion.Euler(0, 0, angle);
            fleck.art.enabled = true;
            Sort(fleck.art, 21);
        }
    }

    public void Draw(float now)
    {
        strokes.Draw(now);
        float age = now - flashAt;
        flash.enabled = age < .050f;
        if (flash.enabled)
        {
            float size = (1f - age / .07f) * (.94f + (flashIndex % 3) * .09f);
            flash.transform.localPosition = new Vector3(.475f + .14f * size, .031f);
            flash.transform.localScale = Vector3.one * size;
            flash.flipY = (flashIndex & 1) == 0;
            Sort(flash, 19);
        }
        for (int i = 0; i < brass.Length; i++)
        {
            ref Particle p = ref brass[i];
            if (!p.art.enabled) continue;
            float t = now - p.born;
            if (t >= 1.18f) { p.art.enabled = false; continue; }
            // Analytic contact time keeps brass on the original lane as the engineer moves.
            float fall = (p.velocity.y + Mathf.Sqrt(p.velocity.y * p.velocity.y + 14f * Mathf.Max(0f, p.origin.y - p.floor))) / 7f;
            float flight = Mathf.Min(t, fall);
            Vector3 pos = p.origin + p.velocity * flight + Vector3.down * (3.5f * flight * flight);
            float bounce = Mathf.Clamp(t - fall, 0, .18f);
            pos.x += p.velocity.x * bounce * .55f;
            pos.y += .07f * Mathf.Sin(Mathf.PI * bounce / .18f);
            p.art.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, 0, p.rotation + p.spin * (flight + bounce)));
            p.art.transform.localScale = Vector3.one * 1.75f;
            p.art.color = new Color(1, 1, 1, Mathf.Clamp01((1.18f - t) / .32f));
        }
        for (int i = 0; i < steam.Length; i++)
        {
            ref Particle p = ref steam[i];
            if (!p.art.enabled) continue;
            float t = (now - p.born) / .51f;
            if (t >= 1f) { p.art.enabled = false; continue; }
            p.art.transform.SetPositionAndRotation(p.origin + p.velocity * (t * .51f) + Vector3.right * (.14f * t * t),
                Quaternion.Euler(0, 0, p.rotation + t * 15f));
            p.art.transform.localScale = Vector3.one * Mathf.Lerp(.53f, 2.30f, t);
            p.art.color = new Color(1, 1, 1, Mathf.Min(1f, t * 10f) * (1f - t * t));
        }
        for (int i = 0; i < impacts.Length; i++)
        {
            ref Particle p = ref impacts[i];
            if (!p.art.enabled) continue;
            float t = (now - p.born) / .115f;
            if (t >= 1f) { p.art.enabled = false; continue; }
            p.art.transform.localScale = Vector3.one * (1.95f - .62f * t);
            p.art.color = new Color(1, 1, 1, 1f - t * t);
        }
        foreach (var fleck in filings)
        {
            if (!fleck.art.enabled) continue;
            float t = (now - fleck.born) / .17f;
            if (t >= 1f) { fleck.art.enabled = false; continue; }
            fleck.art.transform.position = fleck.origin + fleck.velocity * (.17f * t) + Vector3.down * (.05f * t * t);
            fleck.art.transform.localScale = new Vector3(.34f, .24f, 1f) * (1f - .45f * t);
            fleck.art.color = new Color(1f, .81f, .49f, 1f - t * t);
        }
    }

    public void Clear()
    {
        strokes.Clear();
        flashAt = float.NegativeInfinity;
        flash.enabled = false;
        foreach (var arc in rotationArcs) arc.enabled = false;
        foreach (var p in brass) p.art.enabled = false;
        foreach (var p in steam) p.art.enabled = false;
        foreach (var p in impacts) p.art.enabled = false;
        foreach (var p in filings) p.art.enabled = false;
    }

    public void SpinCue(float speed, float turn)
    {
        for (int i = 0; i < rotationArcs.Length; i++)
        {
            var arc = rotationArcs[i];
            arc.enabled = speed > .08f;
            if (!arc.enabled) continue;
            arc.sortingLayerID = housing.sortingLayerID;
            arc.sortingOrder = housing.sortingOrder + 1;
            float alpha = speed * (.33f + .14f * Mathf.Sin(turn * 5f - i));
            arc.startColor = arc.endColor = new Color(.92f, .72f, .43f, alpha);
        }
    }

    public void Dispose()
    {
        Object.Destroy(housingPaint);
        Object.Destroy(tubePaint);
    }
}
