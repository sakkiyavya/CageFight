using UnityEngine;

/// <summary>World-space visuals for a single firelock blast. The weapon resolves damage.</summary>
[DisallowMultipleComponent]
public sealed class SlagBlunderbussBarrage : MonoBehaviour
{
    [SerializeField] Texture2D shardTexture;
    [SerializeField] Material unlitMaterial;
    [SerializeField, Range(5, 17)] int shardCount = 11;
    [SerializeField, Min(.1f)] float shardWidth = .76f;
    [SerializeField, Min(.12f)] float flightDuration = .36f;
    [SerializeField, Range(0f, .12f)] float secondRowDelay = .055f;

    struct Shard
    {
        public SpriteRenderer renderer;
        public Vector3 travel;
        public float width, delay;
    }

    Shard[] shards;
    SpriteRenderer flash;
    float firedAt;

    internal SpriteRenderer SecondRowLead => shards[(shards.Length + 1) / 2].renderer;

    void Awake()
    {
        var sprite = UniversalEngineerWeaponSettings.SpriteFor(shardTexture, false);
        shards = new Shard[Mathf.Clamp(shardCount, 5, 17)];
        for (int i = 0; i < shards.Length; i++)
            shards[i].renderer = MakeRenderer("Molten Slag", sprite);
        flash = MakeRenderer("Muzzle Flash", sprite);
        enabled = false;
    }

    SpriteRenderer MakeRenderer(string label, Sprite sprite)
    {
        var node = new GameObject(label);
        node.transform.SetParent(transform, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (unlitMaterial) renderer.sharedMaterial = unlitMaterial;
        renderer.enabled = false;
        return renderer;
    }

    internal void Play(Vector3 origin, Vector2 heading, float range, float halfAngle, SpriteRenderer ownerArt)
    {
        if (!shardTexture) return;
        float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
        transform.SetPositionAndRotation(origin, Quaternion.Euler(0f, 0f, angle));
        int layer = ownerArt ? ownerArt.gameObject.layer : gameObject.layer;
        int sortingLayer = ownerArt ? ownerArt.sortingLayerID : 0;
        int order = ownerArt ? ownerArt.sortingOrder : 0;

        int frontCount = (shards.Length + 1) / 2;
        for (int i = 0; i < shards.Length; i++)
        {
            ref var shard = ref shards[i];
            bool front = i < frontCount;
            float slot = front ? i / (float)(frontCount - 1) : (i - frontCount + .5f) / (shards.Length - frontCount);
            float spread = Mathf.Lerp(-halfAngle, halfAngle, slot);
            var rotation = Quaternion.Euler(0f, 0f, spread);
            float reach = front ? Mathf.Lerp(.86f, 1f, (i * 3 % 5) * .25f) : .65f + .04f * (i % 3);
            shard.travel = rotation * Vector3.right * (range * reach);
            shard.width = shardWidth * (front ? 1f + (i % 3) * .08f : .72f + (i % 3) * .07f);
            shard.delay = (front ? 0f : secondRowDelay) + .01f * (i % 3);
            shard.renderer.gameObject.layer = layer;
            shard.renderer.sortingLayerID = sortingLayer;
            shard.renderer.sortingOrder = order + (front ? 23 : -1);
            shard.renderer.transform.localRotation = rotation;
        }

        flash.gameObject.layer = layer;
        flash.sortingLayerID = sortingLayer;
        flash.sortingOrder = order + 24;
        flash.transform.localPosition = Vector3.right * (shardWidth * .35f);
        flash.transform.localScale = new Vector3(shardWidth * 1.38f, shardWidth * 1.62f, 1f);
        firedAt = Time.time;
        enabled = true;
        Draw(0f);
    }

    void Update() => Draw(Time.time - firedAt);

    void Draw(float age)
    {
        const float flashDuration = .075f;
        flash.enabled = age < flashDuration;
        if (flash.enabled)
            flash.color = new Color(1f, .93f, .72f, 1f - age / flashDuration);

        bool active = flash.enabled;
        foreach (var shard in shards)
        {
            float ageSinceLaunch = age - shard.delay;
            float progress = ageSinceLaunch / flightDuration;
            active |= progress < 1f;
            shard.renderer.enabled = progress >= 0f && progress < 1f;
            if (!shard.renderer.enabled) continue;

            float advance = progress * (1.34f - .34f * progress);
            float fade = Mathf.InverseLerp(1f, .68f, progress);
            // Keep the jet visible until the individual streaks separate.
            float spread = Mathf.SmoothStep(0f, 1f, progress / .32f);
            shard.renderer.color = new Color(1f, Mathf.Lerp(.82f, 1f, fade), Mathf.Lerp(.6f, 1f, fade),
                fade * Mathf.Lerp(.48f, 1f, spread));
            var node = shard.renderer.transform;
            node.localPosition = shard.travel * advance;
            float width = shard.width * Mathf.Lerp(.76f, 1f, fade);
            node.localScale = new Vector3(width, width * Mathf.Lerp(.48f, 1f, spread), 1f);
        }
        if (!active) Stop();
    }

    internal void Stop() => enabled = false;

    void OnDisable()
    {
        if (shards == null) return;
        flash.enabled = false;
        foreach (var shard in shards) shard.renderer.enabled = false;
    }
}
