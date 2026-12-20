using System.Collections.Generic;
using UnityEngine;

internal sealed class ThunderKettleVisuals
{
    public const float RecoveryTime = 1.32f;
    public const float Depth = .30f;
    const float Height = 2.85f;
    readonly Transform owner;
    readonly WeaponStrokePlayer strokes;
    int lastSplash;
    readonly SpriteRenderer reference;
    readonly UniversalEngineerWeaponSettings.ThunderKettle settings;
    readonly List<(SpriteRenderer layer, int offset)> layers = new List<(SpriteRenderer, int)>();
    int layerID = int.MinValue, sortingOrder;
    readonly List<Sprite> parts = new List<Sprite>();
    readonly SpriteRenderer bottle, cork, cloud, spark, left, right, pool, bolt;
    readonly SpriteRenderer[] drops = new SpriteRenderer[18];
    readonly Sprite[] water = new Sprite[3], lightning = new Sprite[9];
    readonly Sprite calm, angry;
    Vector3 follow, velocity;
    float now;
    bool returning;
    public Transform Root { get; }

    public ThunderKettleVisuals(Transform owner, SpriteRenderer reference, UniversalEngineerWeaponSettings.ThunderKettle settings)
    {
        this.owner = owner;
        this.reference = reference;
        this.settings = settings;
        Root = new GameObject("ThunderKettleVisuals").transform;
        Root.SetParent(owner, false);
        strokes = new WeaponStrokePlayer(Root, reference);
        // Coordinates in the 1024px atlas use its top-left corner. Each sprite is one unit wide.
        bottle = Layer("Bottle", Slice(0, 0, 256, 256), 8);
        cork = Layer("Cork", Slice(256, 0, 128, 128), 12);
        spark = Layer("Blue spark", Slice(384, 0, 128, 128), 9);
        calm = Slice(512, 0, 256, 256);
        angry = Slice(768, 0, 256, 256);
        cloud = Layer("Cloud", calm, 11);
        var arc = Slice(320, 128, 80, 128);
        left = Layer("Left arc", arc, 10);
        left.flipX = true;
        right = Layer("Right arc", arc, 10);
        var drop = Slice(256, 128, 64, 96);
        for (int i = 0; i < drops.Length; i++) drops[i] = Layer("Rain", drop, 6);
        for (int i = 0; i < water.Length; i++) water[i] = Slice(i * 340, 256, 340, 128);
        for (int i = 0; i < lightning.Length; i++)
            lightning[i] = Slice(i % 3 * 340, 384 + i / 3 * 212, 340, 212);
        pool = Layer("Puddle", water[0], -1);
        pool.sortingLayerName = "OnMap";
        pool.sortingOrder = -1;
        bolt = Layer("Blue lightning", lightning[0], 10);
        Root.gameObject.SetActive(false);
    }

    Sprite Slice(int x, int y, int width, int height)
    {
        var tex = settings.projectileTexture;
        float scale = tex.width / 1024f;
        var rect = new Rect(x * scale, (1024 - y - height) * scale, width * scale, height * scale);
        var part = Sprite.Create(tex, rect, Vector2.one * .5f, width * scale, 0, SpriteMeshType.FullRect);
        parts.Add(part);
        return part;
    }

    SpriteRenderer Layer(string name, Sprite sprite, int order)
    {
        var layer = new GameObject(name).AddComponent<SpriteRenderer>();
        layer.transform.SetParent(Root, false);
        layer.sprite = sprite;
        if (reference) layer.sharedMaterial = reference.sharedMaterial;
        if (order >= 0) layers.Add((layer, order));
        layer.enabled = false;
        return layer;
    }

    public void Dispose()
    {
        foreach (var part in parts) if (part) Object.Destroy(part);
        if (Root) Object.Destroy(Root.gameObject);
    }

    public void Hide()
    {
        if (!Root) return;
        strokes.Clear();
        if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(Root);
        Root.gameObject.SetActive(false);
    }

    public void Play(AudioClip clip, float duration)
    {
        if (!AudioManager.Instance || !clip) return;
        float speed = GlobalRuleManager.WeaponDeltaTime / Mathf.Max(Time.deltaTime, .0001f);
        AudioManager.Instance.PlayEffectClip(clip, 100, Root, settings.volume,
            AudioManager.PitchForDuration(clip, duration, speed));
    }

    public void Follow(float time)
    {
        now = time;
        strokes.Draw(now);
        if (reference && (layerID != reference.sortingLayerID || sortingOrder != reference.sortingOrder))
        {
            layerID = reference.sortingLayerID;
            sortingOrder = reference.sortingOrder;
            foreach (var (layer, offset) in layers)
            {
                layer.sortingLayerID = layerID;
                layer.sortingOrder = sortingOrder + offset;
            }
        }
        var desired = settings.FollowPosition(owner.position, time);
        if (!Root.gameObject.activeSelf || (desired - follow).sqrMagnitude > 16f)
        {
            follow = desired;
            velocity = Vector3.zero;
            Root.gameObject.SetActive(true);
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref velocity, settings.followSmoothTime);
        var s = owner.lossyScale;
        Root.rotation = Quaternion.identity;
        Root.localScale = new Vector3(Inverse(s.x), Inverse(s.y), Inverse(s.z));
        float Inverse(float v) => Mathf.Abs(v) < .001f ? 1f : 1f / v;
    }

    static void Pose(SpriteRenderer layer, Vector3 position, float width, float angle = 0f, float stretch = 1f)
    {
        layer.enabled = width > .001f;
        layer.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, angle));
        layer.transform.localScale = new Vector3(width, width * stretch, 1f);
    }

    static float Ease(float t) => Mathf.SmoothStep(0, 1, t);

    Vector3 Pour(int facing, float tilt, float open)
    {
        float angle = (2.5f * Mathf.Sin(now * 4) - facing * 48f * tilt) * settings.motion;
        Pose(bottle, follow, 1.04f, angle);
        var neck = follow + bottle.transform.up * .46f - bottle.transform.right * .04f;
        var loose = follow + new Vector3(-facing * .68f, .46f + .06f * Mathf.Cos(now * 5));
        Pose(cork, Vector3.Lerp(neck, loose, open) + Vector3.up * (.45f * Mathf.Sin(open * Mathf.PI)),
            .37f, angle - facing * 360 * open);
        return neck;
    }

    public void Docked(int facing, float charge)
    {
        lastSplash = 0;
        returning = false;
        left.enabled = right.enabled = pool.enabled = bolt.enabled = false;
        foreach (var drop in drops) drop.enabled = false;
        float open = Ease((charge - .53f) / .34f);
        var neck = Pour(facing, Ease(charge * 1.45f), open);
        float exit = Ease((charge - .65f) / .35f);
        Pose(spark, follow - bottle.transform.up * .17f, .23f * (1 - exit));
        cloud.sprite = calm;
        Pose(cloud, Vector3.Lerp(follow - bottle.transform.right * .04f, neck, exit), Mathf.Lerp(.55f, .26f, exit));
    }

    public void Fly(int facing, Vector3 point, float progress)
    {
        var neck = Pour(facing, 1 - Ease(progress), 1);
        Travel(neck, point, Ease(progress));
    }

    void Travel(Vector3 neck, Vector3 point, float progress)
    {
        float lift = .46f * Mathf.Sin(progress * Mathf.PI);
        var position = Vector3.Lerp(neck, point + Vector3.up * Height, progress);
        cloud.sprite = calm;
        Pose(cloud, position + Vector3.up * lift, Mathf.Lerp(.26f, 1.68f, Ease(progress * 1.8f)), lift * 12);
    }

    void Storm(Vector3 point, bool charged)
    {
        var center = point + Vector3.up * (Height + .06f * Mathf.Sin(now * 6));
        cloud.sprite = charged ? angry : calm;
        Pose(cloud, center, charged ? 1.82f : 1.68f, Mathf.Sin(now * 8) * 2f);
        if (!charged) { left.enabled = right.enabled = false; return; }
        float flicker = Mathf.Sin(now * 47);
        Pose(left, center - Vector3.right * .94f, .36f + flicker * .04f, 9 * flicker);
        Pose(right, center + Vector3.right * .94f, .36f - flicker * .04f, -9 * flicker);
    }

    void Puddle(Vector3 point, float amount, bool lit)
    {
        pool.sprite = water[lit ? 2 : Mathf.FloorToInt(now * 8) % 2];
        Pose(pool, point, 2.25f * settings.radius * amount, 0, Depth * 3.35f);
    }

    public void Rain(int facing, Vector3 point, float progress)
    {
        Pour(facing, 0, 1);
        Storm(point, progress > .66f);
        Puddle(point, Ease((progress - .19f) / .66f), false);
        // Follow every fourth drop to its actual landing point, once per crossing.
        int landed = Mathf.FloorToInt((progress * 2.65f - 1f) * drops.Length);
        if (landed >= lastSplash)
        {
            int index = landed / 4 * 4;
            lastSplash = index + 4;
            int drop = index % drops.Length;
            float x = Mathf.Sin(drop * 7.4f + index / drops.Length * 19) * settings.radius * .88f;
            Vector3 surface = point + new Vector3(x, .08f * Mathf.Cos(drop * 3) + .055f);
            strokes.Play(WeaponStroke.Splash, surface, Vector2.right, .46f, .21f, opacity: .84f, order: 7);
        }
        for (int i = 0; i < drops.Length; i++)
        {
            float cycle = progress * 2.65f - i / (float)drops.Length;
            float t = Mathf.Repeat(cycle, 1f);
            float offset = Mathf.Sin(i * 7.4f + Mathf.Floor(cycle) * 19);
            float x = offset * Mathf.Lerp(.52f, settings.radius * .88f, t);
            float y = Mathf.Lerp(Height - .37f, .08f * Mathf.Cos(i * 3), .4f * t + .6f * t * t);
            if (cycle < 0 || cycle - t > 1.65f) drops[i].enabled = false;
            else Pose(drops[i], point + new Vector3(x, y), .081f + .014f * (i % 3), 18 * offset);
        }
    }

    public void Recover(int facing, Vector3 point, float age)
    {
        if (age == 0)
        {
            foreach (var drop in drops) drop.enabled = false;
            strokes.Play(WeaponStroke.Splash, point + Vector3.up * .31f, Vector2.right,
                settings.radius * 2f, .36f, aspect: .72f, delay: .035f, order: 8);
        }
        float back = Ease((age - .55f) / .51f);
        var neck = Pour(facing, Mathf.Sin(back * Mathf.PI), 1 - Ease((age - 1.1f) / .21f));
        if (age < .55f) Storm(point, age < .42f);
        else
        {
            if (!returning) { Play(settings.returnSound, RecoveryTime - .55f); returning = true; }
            left.enabled = right.enabled = false;
            Travel(neck, point, 1 - back);
            float inside = Ease((age - 1.06f) / .17f);
            Pose(cloud, Vector3.Lerp(cloud.transform.position, follow - bottle.transform.right * .04f, inside),
                Mathf.Lerp(cloud.transform.localScale.x, .55f, inside));
            Pose(spark, follow - bottle.transform.up * .17f, .23f * inside);
        }
        Puddle(point, 1 - Ease((age - .49f) / .65f), age < .42f);
        int frame = (int)(age / .075f);
        if (frame >= lightning.Length) { bolt.enabled = false; return; }
        bolt.sprite = lightning[frame];
        // The strike lands 20 pixels above the bottom of each 340 x 212 frame.
        float width = settings.radius * 2.56f;
        Pose(bolt, point + Vector3.up * 1.34f, width, 0, 5.3f / width);
    }
}

