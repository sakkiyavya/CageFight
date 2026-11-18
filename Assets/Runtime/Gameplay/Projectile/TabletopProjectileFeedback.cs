using UnityEngine;

/// <summary>Visual-only card flutter or dice tumble; projectile root and collider retain their existing trajectory.</summary>
[DefaultExecutionOrder(200)]
public sealed class TabletopProjectileFeedback : MonoBehaviour
{
    public TrailRenderer trail;
    public Material unlit;
    public Transform projectileVisual;
    public TabletopAttackFeedback.Style style;
    public float spinSpeed = 540;
    float spin;
    DamageSource damage;
    SpriteRenderer sprite;
    Material originalMaterial;
    int originalOrder, originalLayer;
    TabletopAttackFeedback owner;
    bool initialized;
    void Awake()
    {
        damage = GetComponent<DamageSource>(); sprite = GetComponentInChildren<SpriteRenderer>();
        trail.time = style == TabletopAttackFeedback.Style.Card ? .06f : .045f; trail.widthMultiplier = style == TabletopAttackFeedback.Style.Card ? .035f : .055f;
        trail.startColor = new Color(.73f, .68f, .53f, .32f); trail.endColor = new Color(.6f, .55f, .44f, 0);
        if (style == TabletopAttackFeedback.Style.IronShot)
        {
            trail.time = .075f;
            trail.widthMultiplier = .08f;
            trail.startColor = new Color(.53f, .49f, .42f, .45f);
        }
        if (style == TabletopAttackFeedback.Style.Barrel)
        {
            trail.time = .055f;
            trail.widthMultiplier = .07f;
            trail.startColor = new Color(.69f, .51f, .31f, .35f);
        }
        if (style == TabletopAttackFeedback.Style.IronShot || style == TabletopAttackFeedback.Style.Barrel)
        {
            var wake = trail.colorGradient;
            wake.SetKeys(wake.colorKeys, new[] {
                new GradientAlphaKey(trail.startColor.a, 0f),
                new GradientAlphaKey(trail.startColor.a * .30f, .55f),
                new GradientAlphaKey(0f, 1f)
            });
            trail.colorGradient = wake;
        }
        originalMaterial = sprite.sharedMaterial; originalOrder = sprite.sortingOrder; originalLayer = sprite.sortingLayerID;
    }
    void OnEnable()
    {
        initialized = false; owner = null; spin = 0; if (projectileVisual) projectileVisual.localRotation = Quaternion.identity; trail.emitting = false; trail.Clear();
        damage.HitConfirmed += Hit;
    }
    void OnDisable()
    {
        if (projectileVisual) projectileVisual.localRotation = Quaternion.identity;
        damage.HitConfirmed -= Hit; owner = null; initialized = false;
        trail.emitting = false; trail.Clear();
        sprite.sharedMaterial = originalMaterial; sprite.sortingOrder = originalOrder; sprite.sortingLayerID = originalLayer;
    }
    void ResolveOwner()
    {
        if (initialized) return;
        initialized = true;
        if (damage.damage.source) owner = damage.damage.source.GetComponent<TabletopAttackFeedback>();
        if (!owner || !owner.isActiveAndEnabled) return;
        var reference = owner.GetComponent<SpriteRenderer>();
        sprite.sortingLayerID = reference.sortingLayerID; sprite.sortingOrder = reference.sortingOrder + 4;
        if (unlit) sprite.sharedMaterial = unlit;
        trail.sortingLayerID = sprite.sortingLayerID; trail.sortingOrder = sprite.sortingOrder - 1;
        trail.Clear(); trail.emitting = true;
    }
    void LateUpdate()
    {
        if (Time.deltaTime <= 0) return;
        ResolveOwner();
        if (!owner || !projectileVisual) return;
        spin += spinSpeed * Time.deltaTime * (transform.right.x < 0 ? 1 : -1);
        // Only the rendered child turns; collision orientation and forward flight remain unchanged.
        float angle = style == TabletopAttackFeedback.Style.Card
            ? Mathf.Sin(spin * Mathf.Deg2Rad) * 18
            : spin;
        projectileVisual.localRotation = Quaternion.Euler(0, 0, angle);
    }
    void Hit(Vector3 point)
    {
        ResolveOwner();
        if (owner) owner.Impact(point, transform.right);
    }
}



