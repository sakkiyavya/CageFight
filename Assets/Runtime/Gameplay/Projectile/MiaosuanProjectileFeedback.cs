using UnityEngine;

/// <summary>Visual-only abacus-bead flutter; projectile root and collider retain their existing trajectory.</summary>
[DefaultExecutionOrder(200)]
public sealed class MiaosuanProjectileFeedback : MonoBehaviour
{
    public TrailRenderer trail;
    public Material unlit;
    public Transform projectileVisual;
    public float spinSpeed = 720;
    float spin;
    DamageSource damage;
    SpriteRenderer sprite;
    Material originalMaterial;
    int originalOrder, originalLayer;
    MiaosuanFeedback owner;
    bool initialized;
    void Awake()
    {
        damage = GetComponent<DamageSource>(); sprite = GetComponentInChildren<SpriteRenderer>();
        trail.time = .035f; trail.widthMultiplier = .022f;
        trail.startColor = new Color(.75f, .57f, .33f, .25f); trail.endColor = new Color(.6f, .55f, .44f, 0);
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
        if (damage.damage.source) owner = damage.damage.source.GetComponent<MiaosuanFeedback>();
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
        projectileVisual.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(spin * Mathf.Deg2Rad) * 12);
    }
    void Hit(Vector3 point)
    {
        ResolveOwner();
        if (owner) owner.Impact(point, transform.right);
    }
}


