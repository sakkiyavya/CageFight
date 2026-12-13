using UnityEngine;

/// <summary>Fixed-capacity presentation accents owned by a companion's pooled visual root.</summary>
internal sealed class UniversalWeaponAccents
{
    struct Spark
    {
        public SpriteRenderer renderer;
        public Vector3 origin, velocity;
        public float started, duration, size, angle;
        public Color color;
        public bool steam, scatter;
    }

    static Sprite art, steamArt;
    readonly Spark[] sparks = new Spark[48];
    readonly Transform parent;
    readonly SpriteRenderer reference;
    int cursor;
    public readonly WeaponStrokePlayer strokes;

    public UniversalWeaponAccents(Transform parent, SpriteRenderer reference)
    {
        this.parent = parent;
        this.reference = reference;
        strokes = new WeaponStrokePlayer(parent, reference);
        if (!art)
        {
            const int size = 24;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "CompanionSpark", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float edge = Mathf.Abs(x + .5f - size * .5f) + Mathf.Abs(y + .5f - size * .5f);
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((size * .5f - edge) * .65f)));
            }
            texture.Apply(false, true);
            art = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size);
        }
    }

    public void Burst(Vector3 position, Vector2 direction, Color color, int count = 7)
    {
        Emit(position, Vector3.zero, Color.Lerp(color, Color.white, .65f), .31f, .12f);
        for (int i = 0; i < count; i++)
        {
            float angle = direction.sqrMagnitude < .01f ? i * (360f / count) :
                Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + (i - (count - 1) * .5f) * 23f;
            Vector3 velocity = Quaternion.Euler(0, 0, angle) * Vector3.right * (1.4f + i % 3 * .55f);
            Emit(position, velocity, color, .115f + i % 3 * .024f, .19f + i % 3 * .042f, scatter: true);
        }
    }

    public void Gather(Vector3 target, Color color, float angle)
    {
        Vector3 offset = Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg) * Vector3.right * .7f;
        const float lifetime = .17f;
        Emit(target + offset, -offset / lifetime, color, .12f, lifetime);
    }

    public void Trail(Vector3 position, Vector2 heading, Color color) =>
        Emit(position, -(Vector3)heading * .55f, color, .10f, .16f);

    public void Steam(Vector3 position) => Steam(position, Vector2.up);

    public void Steam(Vector3 position, Vector2 direction)
    {
        if (!steamArt)
        {
            const int size = 24;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "WeaponSteamPuff", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var offset = new Vector2(x + .5f, y + .5f) / size - Vector2.one * .5f;
                float opacity = Mathf.SmoothStep(0f, 1f, 1f - offset.magnitude * 2f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(opacity * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            steamArt = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size);
        }

        var cloud = new Color(.83f, .88f, .89f, .86f);
        Vector3 axis = direction.normalized;
        Vector3 side = Vector2.Perpendicular(direction.normalized);
        Emit(position, axis * 1.05f + side * .22f, cloud, .35f, .4f, true);
        Emit(position, axis * 1.35f - side * .22f, cloud, .32f, .45f, true);
        Emit(position, axis * 1.65f + side * .12f, cloud, .28f, .48f, true);
    }

    void Emit(Vector3 position, Vector3 velocity, Color color, float size, float duration, bool steam = false, bool scatter = false)
    {
        ref Spark spark = ref sparks[cursor];
        cursor = (cursor + 1) % sparks.Length;
        if (!spark.renderer)
        {
            var node = new GameObject("WeaponSpark");
            node.transform.SetParent(parent, false);
            node.layer = parent.gameObject.layer;
            spark.renderer = node.AddComponent<SpriteRenderer>();
            spark.renderer.sprite = art;
            if (reference) spark.renderer.sharedMaterial = reference.sharedMaterial;
            spark.renderer.enabled = false;
        }
        spark.scatter = scatter;
        spark.angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
        spark.origin = position;
        spark.velocity = velocity;
        spark.color = color;
        spark.size = size;
        spark.started = GlobalRuleManager.WeaponTime;
        spark.duration = duration;
        if (spark.steam != steam)
        {
            spark.steam = steam;
            spark.renderer.sprite = steam ? steamArt : art;
        }
    }

    public void Draw(float now)
    {
        strokes.Draw(now);
        for (int i = 0; i < sparks.Length; i++)
        {
            ref Spark spark = ref sparks[i];
            if (spark.duration <= 0f) continue;
            var sprite = spark.renderer;
            float t = (now - spark.started) / spark.duration;
            if (t < 0f || t >= 1f)
            {
                sprite.enabled = false;
                spark.duration = 0f;
                continue;
            }
            if (!sprite.enabled) sprite.enabled = true;
            sprite.sortingLayerID = reference ? reference.sortingLayerID : 0;
            sprite.sortingOrder = (reference ? reference.sortingOrder : 0) + 15;
            var color = spark.color;
            float travel = t, angle = spark.angle;
            Vector3 offset = Vector3.zero;
            float width = spark.size * (1f - .64f * t);
            float height = width;
            if (spark.steam)
            {
                width = spark.size * Mathf.Lerp(.52f, 1.66f, t);
                height = width * .9f;
                offset.y = .12f * t * t;
                color.a *= 1f - t;
            }
            else if (spark.scatter)
            {
                // The streak loses speed and falls away from the point of contact.
                travel = t * (2f - t);
                offset.y = -.14f * t * t;
                height *= .63f;
                width *= 2.1f - t;
                angle -= 24f * t * Mathf.Sign(spark.velocity.x);
                color.a *= 1f - t * t;
            }
            else
            {
                angle += t * 60f;
                color.a *= 1f - t;
            }
            sprite.color = color;
            sprite.transform.SetPositionAndRotation(spark.origin + spark.velocity * (spark.duration * travel) + offset,
                Quaternion.Euler(0, 0, angle));
            sprite.transform.localScale = new Vector3(width, height, 1f);
        }
    }

    public void Clear()
    {
        strokes.Clear();
        for (int i = 0; i < sparks.Length; i++)
        {
            sparks[i].duration = 0f;
            if (sparks[i].renderer) sparks[i].renderer.enabled = false;
        }
    }
}
