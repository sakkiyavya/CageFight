using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(GameObjectProperty), typeof(CharacterHealth), typeof(SpriteRenderer))]
public sealed class Y3SupportDrone : MonoBehaviour
{
    [SerializeField] private Sprite droneSprite;
    [SerializeField] private DamageSource mouseProjectile;
    [SerializeField] private Vector2 hoverOffset = new Vector2(-2.45f, 2.3f);
    [SerializeField, Min(.1f)] private float shotInterval = 5f;
    [SerializeField, Min(.1f)] private float supportInterval = 10f;
    [SerializeField, Range(0f, 1f)] private float healFraction = .0075f;

    private const float PulseDuration = 1.5f;
    private static readonly Color CleanseGreen = new Color(.06f, 1f, .32f);
    private static readonly Color CleanseMint = new Color(.73f, 1f, .78f);
    private GameObjectProperty owner;
    private CharacterHealth health;
    private SpriteRenderer body, drone, repairTint;
    private Collider2D bodyCollider;
    private Transform visuals;
    private SpellVfxMesh repairFx;
    private float age, nextShot, nextSupport, pulseAt, shotAt;

    private void Awake()
    {
        owner = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
        body = GetComponent<SpriteRenderer>();
        bodyCollider = GetComponent<Collider2D>();
        if (!droneSprite || !mouseProjectile)
        {
            Debug.LogError("Y3 无人机缺少精灵或愚鼠弹幕。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        age = 0f;
        nextShot = shotInterval;
        nextSupport = supportInterval;
        pulseAt = shotAt = float.NegativeInfinity;
    }

    private void OnDisable()
    {
        if (visuals) visuals.gameObject.SetActive(false);
    }

    private void OnDestroy() => repairFx?.Dispose();

    private void LateUpdate()
    {
        if (owner.isDead || owner.currentHp <= 0)
        {
            if (visuals && visuals.gameObject.activeSelf) visuals.gameObject.SetActive(false);
            return;
        }
        if (!visuals) BuildVisuals();
        if (!visuals.gameObject.activeSelf) visuals.gameObject.SetActive(true);
        age += Time.deltaTime;
        // Keep the escort on the same side of the screen when the boss flips its scale.
        visuals.localScale = new Vector3(Mathf.Sign(transform.lossyScale.x), 1f, 1f);
        drone.transform.localPosition = new Vector3(hoverOffset.x + .18f * Mathf.Sin(age * 1.6f),
            hoverOffset.y + .24f * Mathf.Sin(age * 2.2f), 0f);
        drone.flipX = !owner.isFacingLeft;
        drone.sortingOrder = body.sortingOrder + 3;
        if (age >= nextShot && GameObjectPool.Instance)
        {
            nextShot += (1f + Mathf.Floor((age - nextShot) / shotInterval)) * shotInterval;
            LaunchMouse();
        }
        if (age >= nextSupport)
        {
            nextSupport += (1f + Mathf.Floor((age - nextSupport) / supportInterval)) * supportInterval;
            owner.CleanseDebuffs();
            health.Heal(Mathf.RoundToInt(owner.maxHp * healFraction));
            pulseAt = age;
        }
        drone.color = Color.Lerp(new Color(1f, .62f, 1f), Color.white, (age - shotAt) / .20f);
        float t = (age - pulseAt) / PulseDuration;
        if (t < 1f)
        {
            DrawRepair(t);
        }
        else if (repairTint.enabled)
        {
            repairTint.enabled = false;
            repairFx.Hide();
        }
    }

    private void LaunchMouse()
    {
        var shot = GameObjectPool.Instance.Get(mouseProjectile.gameObject);
        if (!shot) return;
        Vector3 origin = drone.transform.position;
        GameObject target = owner.target;
        if (target && (!target.TryGetComponent(out GameObjectProperty enemy) || !enemy.isActiveAndEnabled ||
            enemy.isDead || enemy.isUntargetable || TeamRules.IsSameAlliance(owner.side, enemy.side))) target = null;
        Vector3 heading = target ? target.transform.position - origin : Vector3.zero;
        if (heading.sqrMagnitude < .001f) heading = owner.isFacingLeft ? Vector3.left : Vector3.right;
        shot.transform.position = origin;
        shot.transform.right = heading;
        var source = shot.GetComponent<DamageSource>();
        source.damage = mouseProjectile.damage;
        source.damage.side = owner.side;
        source.damage.source = gameObject;
        source.target = target;
        shot.GetComponent<SummonUnitOnHit>().SummonOnConfirmedContact();
        shotAt = age;
    }

    private void BuildVisuals()
    {
        visuals = new GameObject("Y3 辅助无人机").transform;
        visuals.SetParent(transform, false);
        drone = new GameObject("护航机体").AddComponent<SpriteRenderer>();
        drone.transform.SetParent(visuals, false);
        drone.sprite = droneSprite;
        drone.transform.localScale = Vector3.one * (1.25f / droneSprite.bounds.size.y);
        drone.sortingLayerID = body.sortingLayerID;
        repairTint = new GameObject("本体净化显色").AddComponent<SpriteRenderer>();
        repairTint.transform.SetParent(visuals, false);
        repairTint.enabled = false;
        repairFx = new SpellVfxMesh(visuals, drone.sharedMaterial, body, 4, initialCapacity: 420);
    }

    private void DrawRepair(float t)
    {
        float strength = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1f, t));
        Color green = SpellVfxMesh.Alpha(CleanseGreen, strength);
        Color mint = SpellVfxMesh.Alpha(CleanseMint, strength);
        drone.color = Color.Lerp(drone.color, CleanseGreen, strength);

        // Overlay the current animation frame without replacing hit flashes or buff materials.
        repairTint.sprite = body.sprite;
        repairTint.flipX = body.flipX;
        repairTint.flipY = body.flipY;
        repairTint.transform.localScale = visuals.localScale;
        repairTint.sortingLayerID = body.sortingLayerID;
        repairTint.sortingOrder = body.sortingOrder + 1;
        repairTint.color = green;
        repairTint.enabled = true;

        Bounds bounds = bodyCollider ? bodyCollider.bounds : body.bounds;
        Vector3 center = bounds.center;
        float radius = Mathf.Max(.4f, bounds.extents.x);
        float height = Mathf.Max(.4f, bounds.extents.y);
        Vector3 emitter = drone.bounds.center;
        repairFx.SetSorting(body.sortingLayerID, drone.sortingOrder + 1);
        repairFx.Begin();
        repairFx.Glow(center, radius * 1.45f, height * 1.45f, SpellVfxMesh.Alpha(green, .53f * strength));
        repairFx.Glow(emitter, radius * .48f, radius * .48f, green);
        repairFx.FeatheredStrip(emitter, center, radius * .14f, radius * .19f, green);
        repairFx.FeatheredStrip(emitter, center, radius * .045f, radius * .065f, mint);
        Vector3 sweep = center + Vector3.up * Mathf.Lerp(-height * .85f, height, t);
        repairFx.Ring(sweep, radius * 1.08f, radius * .19f, .32f, green);
        repairFx.Ring(sweep, radius * 1.08f, radius * .05f, .32f, mint);
        for (int i = 0; i < 3; i++)
        {
            Vector3 p = center + Vector3.right * ((i - 1) * radius * .94f)
                + Vector3.up * (height * (.78f * t + (i == 1 ? .02f : -.54f + .15f * i)));
            float size = radius * .20f;
            DrawCross(p, size, size * .39f, SpellVfxMesh.Alpha(new Color(.015f, .30f, .12f), strength));
            DrawCross(p, size * .84f, size * .25f, mint);
        }
        repairFx.Submit();
    }

    private void DrawCross(Vector3 p, float length, float width, Color color)
    {
        repairFx.Strip(p - Vector3.right * length, p + Vector3.right * length, width, width, color, color);
        repairFx.Strip(p - Vector3.up * length, p + Vector3.up * length, width, width, color, color);
    }
}
