using UnityEngine;
using static SpellVfxMesh;

/// <summary>Layered minecart art, rail timing, and the purple crystal dump.</summary>
public sealed class LastMinecartVisual : MonoBehaviour
{
    const int RailLimit = 12;
    const int ShardCount = 12;
    static readonly Color Purple = new Color(.71f, .36f, 1f);
    static readonly Color Spark = new Color(1f, .72f, .32f);

    [SerializeField] Sprite chassisSprite, hopperSprite, emptyHopperSprite, railSprite, crystalSprite;
    [SerializeField] Material spriteMaterial, effectMaterial;
    [SerializeField] AudioClip bell, brakeAndDump;

    Transform cart, hinge;
    SpriteRenderer chassis, hopper;
    readonly SpriteRenderer[] rails = new SpriteRenderer[RailLimit];
    readonly SpriteRenderer[] shards = new SpriteRenderer[ShardCount];
    SpellVfxMesh effects;
    Vector3 stop;
    Vector2 direction;
    int facing, railCount;
    float radius;

    void Awake()
    {
        cart = new GameObject("Minecart").transform;
        cart.SetParent(transform, false);
        chassis = MakeSprite("Chassis", chassisSprite, 2, cart);
        SetWidth(chassis, 2.14f);
        hinge = new GameObject("Dump hinge").transform;
        hinge.SetParent(cart, false);
        hinge.localPosition = new Vector3(.30f, .11f);
        hopper = MakeSprite("Crystal hopper", hopperSprite, 3, hinge);
        SetWidth(hopper, 1.62f);
        hopper.transform.localPosition = new Vector3(-.64f, .44f);

        for (int i = 0; i < rails.Length; i++)
            rails[i] = MakeSprite("Rail section", railSprite, -2, transform);
        for (int i = 0; i < shards.Length; i++)
        {
            shards[i] = MakeSprite("Flying crystal", crystalSprite, 4, transform);
            SetWidth(shards[i], .19f + (i % 4) * .04f);
        }
        if (effectMaterial) effects = new SpellVfxMesh(transform, effectMaterial, chassis, 3);
        Hide();
    }

    public void Begin(Vector3 origin, Vector3 destination, Vector2 axis, int horizontalFacing, float dumpRadius)
    {
        stop = destination;
        direction = axis;
        facing = horizontalFacing;
        radius = dumpRadius;
        cart.localScale = new Vector3(facing, 1f, 1f);
        hinge.localRotation = Quaternion.identity;
        hopper.sprite = hopperSprite;
        Vector3 railStart = origin - (Vector3)(axis * 1.05f);
        Vector3 railEnd = stop + (Vector3)(axis * .85f);
        float length = Vector3.Distance(railStart, railEnd);
        railCount = Mathf.Clamp(Mathf.CeilToInt(length), 1, RailLimit);
        float angle = Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
        for (int i = 0; i < railCount; i++)
        {
            var rail = rails[i];
            rail.transform.SetPositionAndRotation(Vector3.Lerp(railStart, railEnd, (i + .5f) / railCount),
                Quaternion.Euler(0f, 0f, angle));
            SetWidth(rail, Mathf.Max(.8f, length / railCount * 1.15f));
        }
        Play(bell, .65f);
    }

    public void Tick(Vector3 position, float age, float warning, float drive, float brake, bool dumped)
    {
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.46f, LastMinecartSpell.ExitTime, brake));
        float layout = Mathf.Clamp01(drive + warning * .24f);
        for (int i = 0; i < railCount; i++)
        {
            float placed = Mathf.Clamp01((layout * railCount - i) * 2f);
            rails[i].enabled = placed > 0f;
            rails[i].color = Alpha(Color.white, placed * fade);
        }

        float roll = Mathf.Sin(age * 63f) * .038f * (1f - Mathf.Clamp01(brake * 12f));
        cart.position = position + Vector3.up * (.61f + roll);
        float tip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .23f, brake));
        hinge.localRotation = Quaternion.Euler(0f, 0f, -tip * 67f);
        chassis.enabled = hopper.enabled = true;
        float cartAlpha = warning * fade;
        chassis.color = hopper.color = Alpha(Color.white, cartAlpha);

        if (dumped) ShowShards(brake);
        if (effects == null) return;

        effects.Begin();
        Vector3 nose = position + (Vector3)(direction * .85f) + Vector3.up * .18f;
        if (drive > 0f && drive < 1f)
        {
            effects.Glow(nose, .45f, .18f, Alpha(Spark, .55f));
            for (int i = 0; i < 5; i++)
            {
                float distance = Mathf.Repeat(age * (3f + i * .3f) + i * .2f, 1f);
                Vector3 end = nose - (Vector3)(direction * (distance + .4f))
                    + Vector3.up * (i * .14f + distance * .18f);
                effects.Strip(end - (Vector3)(direction * .48f), end, 0f, .048f,
                    Alpha(Spark, 0f), Alpha(Spark, .65f * (1f - distance)));
            }
        }
        float angle = Mathf.Atan2(direction.y, direction.x);
        float warningAlpha = dumped ? 0f : Mathf.Lerp(.33f, .72f, Mathf.InverseLerp(.45f, 1f, drive));
        effects.Ring(stop, radius, .08f, 1f, Alpha(Purple, warningAlpha), angle - Mathf.PI / 3f,
            Mathf.PI * 2f / 3f, 15);
        float blast = Mathf.Clamp01((brake - LastMinecartSpell.DumpTime) / .43f);
        if (dumped && blast < 1f)
        {
            effects.Glow(stop + (Vector3)(direction * .85f), radius * .76f, .62f,
                Alpha(Purple, (1f - blast) * .75f));
            effects.Ring(stop, .45f + (radius - .45f) * blast, .18f, 1f,
                Alpha(Purple, 1f - blast), angle - Mathf.PI / 3f, Mathf.PI * 2f / 3f, 15);
        }
        effects.Submit();
    }

    public void Dump()
    {
        if (emptyHopperSprite) hopper.sprite = emptyHopperSprite;
        Play(brakeAndDump, .75f);
    }

    void ShowShards(float brake)
    {
        float progress = Mathf.InverseLerp(LastMinecartSpell.DumpTime, .78f, brake);
        for (int i = 0; i < shards.Length; i++)
        {
            var shard = shards[i];
            float t = Mathf.Clamp01(progress * (1f + i % 4 * .09f));
            float spread = Mathf.Lerp(-.93f, .93f, i / (float)(shards.Length - 1));
            Vector2 path = new Vector2(direction.x * Mathf.Cos(spread) - direction.y * Mathf.Sin(spread),
                direction.x * Mathf.Sin(spread) + direction.y * Mathf.Cos(spread));
            float length = radius * (.61f + (i % 4) * .12f);
            float height = (1f - t) * .89f + 4f * t * (1f - t) * (.65f + .12f * (i % 5));
            shard.enabled = t < 1f;
            shard.transform.position = stop + (Vector3)(path * (.32f + t * length)) + Vector3.up * height;
            shard.transform.localRotation = Quaternion.Euler(0f, 0f, i * 32f + facing * t * 340f);
            shard.color = Alpha(Color.white, 1f - Mathf.InverseLerp(.77f, 1f, t));
        }
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite, int order, Transform parent)
    {
        var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(parent, false);
        renderer.sprite = sprite;
        if (spriteMaterial) renderer.sharedMaterial = spriteMaterial;
        renderer.sortingLayerID = SortingLayer.NameToID("OnMap");
        renderer.sortingOrder = order;
        return renderer;
    }

    static void SetWidth(SpriteRenderer renderer, float width)
    {
        if (renderer.sprite) renderer.transform.localScale = Vector3.one * (width / renderer.sprite.bounds.size.x);
    }

    void Play(AudioClip clip, float volume)
    {
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 32, transform, volume);
    }

    public void Hide()
    {
        if (!chassis) return;
        chassis.enabled = hopper.enabled = false;
        foreach (var rail in rails) rail.enabled = false;
        foreach (var shard in shards) shard.enabled = false;
        effects?.Hide();
    }

    void OnDestroy() => effects?.Dispose();
}
