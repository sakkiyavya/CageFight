using UnityEngine;

/// <summary>Fixed-capacity presentation accents owned by a companion's pooled visual root.</summary>
internal sealed class UniversalWeaponAccents
{
    struct Spark
    {
        public SpriteRenderer renderer;
        public Vector3 origin, velocity;
        public float started, duration, size;
        public Color color;
    }

    static Sprite art;
    readonly Spark[] sparks = new Spark[48];
    readonly SpriteRenderer reference;
    int cursor;

    public UniversalWeaponAccents(Transform parent, SpriteRenderer reference)
    {
        this.reference = reference;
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
        for (int i = 0; i < sparks.Length; i++)
        {
            var node = new GameObject("WeaponSpark");
            node.transform.SetParent(parent, false);
            var sprite = node.AddComponent<SpriteRenderer>();
            sprite.sprite = art;
            if (reference) sprite.sharedMaterial = reference.sharedMaterial;
            sprite.enabled = false;
            sparks[i].renderer = sprite;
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
            Emit(position, velocity, color, .12f + i % 3 * .032f, .17f + i % 3 * .039f);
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

    void Emit(Vector3 position, Vector3 velocity, Color color, float size, float duration)
    {
        ref Spark spark = ref sparks[cursor];
        cursor = (cursor + 1) % sparks.Length;
        spark.origin = position;
        spark.velocity = velocity;
        spark.color = color;
        spark.size = size;
        spark.started = Time.time;
        spark.duration = duration;
    }

    public void Draw(float now)
    {
        foreach (var spark in sparks)
        {
            var sprite = spark.renderer;
            float t = spark.duration > 0 ? (now - spark.started) / spark.duration : 1f;
            sprite.enabled = t < 1f;
            if (!sprite.enabled) continue;
            sprite.sortingLayerID = reference ? reference.sortingLayerID : 0;
            sprite.sortingOrder = (reference ? reference.sortingOrder : 0) + 15;
            sprite.color = new Color(spark.color.r, spark.color.g, spark.color.b, spark.color.a * (1f - t));
            sprite.transform.SetPositionAndRotation(spark.origin + spark.velocity * (spark.duration * t),
                Quaternion.Euler(0, 0, 45f + t * 65f));
            sprite.transform.localScale = new Vector3(1.2f, .76f, 1f) * (spark.size * (1f - .55f * t));
        }
    }

    public void Clear()
    {
        for (int i = 0; i < sparks.Length; i++)
        {
            sparks[i].duration = 0f;
            sparks[i].renderer.enabled = false;
        }
    }
}
