using UnityEngine;

/// <summary>The shared arrow opts in only when fired by MouseEyesFeedback; towers remain unchanged.</summary>
[DefaultExecutionOrder(200)]
public sealed class MouseEyesArrowFeedback : MonoBehaviour
{
    public TrailRenderer trail;
    public Material unlit;
    DamageSource damage;
    SpriteRenderer sprite;
    Material originalMaterial;
    int originalOrder, originalLayer;
    MouseEyesFeedback owner;
    bool initialized;
    void Awake()
    {
        damage = GetComponent<DamageSource>(); sprite = GetComponent<SpriteRenderer>();
        originalMaterial = sprite.sharedMaterial; originalOrder = sprite.sortingOrder; originalLayer = sprite.sortingLayerID;
    }
    void OnEnable()
    {
        initialized = false; owner = null; trail.emitting = false; trail.Clear();
        damage.HitConfirmed += Hit;
    }
    void OnDisable()
    {
        damage.HitConfirmed -= Hit; owner = null; initialized = false;
        trail.emitting = false; trail.Clear();
        sprite.sharedMaterial = originalMaterial; sprite.sortingOrder = originalOrder; sprite.sortingLayerID = originalLayer;
    }
    void ResolveOwner()
    {
        if (initialized) return;
        initialized = true;
        if (damage.damage.source) owner = damage.damage.source.GetComponent<MouseEyesFeedback>();
        if (!owner || !owner.isActiveAndEnabled) return;
        var reference = owner.GetComponent<SpriteRenderer>();
        sprite.sortingLayerID = reference.sortingLayerID; sprite.sortingOrder = reference.sortingOrder + 4;
        if (unlit) sprite.sharedMaterial = unlit;
        trail.sortingLayerID = sprite.sortingLayerID; trail.sortingOrder = sprite.sortingOrder - 1;
        trail.Clear(); trail.emitting = true;
    }
    void LateUpdate() { if (Time.deltaTime > 0) ResolveOwner(); }
    void Hit(Vector3 point)
    {
        ResolveOwner();
        if (owner) owner.Impact(point, transform.right);
    }
}
