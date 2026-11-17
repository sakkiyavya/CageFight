using UnityEngine;

/// <summary>Visual-only stone tumble; projectile root and collider retain their existing trajectory.</summary>
[DefaultExecutionOrder(200)]
public sealed class ScavengerStoneFeedback : MonoBehaviour
{
    public TrailRenderer trail;
    public Material unlit;
    public Transform stoneVisual;
    public float spinSpeed = 640;
    float spin;
    DamageSource damage;
    SpriteRenderer sprite;
    Material originalMaterial;
    int originalOrder, originalLayer;
    ScavengerFeedback owner;
    bool initialized;
    void Awake()
    {
        damage = GetComponent<DamageSource>(); sprite = GetComponentInChildren<SpriteRenderer>();
        trail.time = .07f; trail.widthMultiplier = .055f;
        trail.startColor = new Color(.73f, .68f, .53f, .32f); trail.endColor = new Color(.6f, .55f, .44f, 0);
        originalMaterial = sprite.sharedMaterial; originalOrder = sprite.sortingOrder; originalLayer = sprite.sortingLayerID;
    }
    void OnEnable()
    {
        initialized = false; owner = null; spin = 0; if (stoneVisual) stoneVisual.localRotation = Quaternion.identity; trail.emitting = false; trail.Clear();
        damage.HitConfirmed += Hit;
    }
    void OnDisable()
    {
        if (stoneVisual) stoneVisual.localRotation = Quaternion.identity;
        damage.HitConfirmed -= Hit; owner = null; initialized = false;
        trail.emitting = false; trail.Clear();
        sprite.sharedMaterial = originalMaterial; sprite.sortingOrder = originalOrder; sprite.sortingLayerID = originalLayer;
    }
    void ResolveOwner()
    {
        if (initialized) return;
        initialized = true;
        if (damage.damage.source) owner = damage.damage.source.GetComponent<ScavengerFeedback>();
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
        if (!owner || !stoneVisual) return;
        spin += spinSpeed * Time.deltaTime * (transform.right.x < 0 ? 1 : -1);
        stoneVisual.localRotation = Quaternion.Euler(0, 0, spin);
    }
    void Hit(Vector3 point)
    {
        ResolveOwner();
        if (owner) owner.Impact(point, transform.right);
    }
}

