using UnityEngine;

/// <summary>Reusable short trails. Explicit launch reset prevents pooled teleport streaks.</summary>
public sealed class CompanionProjectileFeedback : MonoBehaviour
{
    public CompanionFeedback.Style style;
    public TrailRenderer trail;
    SpriteRenderer sprite;
    CompanionFeedback source;
    float age;
    float trailWidth;
    bool running;
    void Awake()
    {
        sprite = GetComponent<SpriteRenderer>();
        if (trail) trailWidth = trail.widthMultiplier;
    }
    void OnEnable() { running = false; age = 0; if (trail) { trail.emitting = false; trail.Clear(); } }
    void OnDisable()
    {
        running = false; source = null;
        if (trail) { trail.emitting = false; trail.Clear(); }
        transform.localScale = Vector3.one;
        if (sprite) sprite.color = Color.white;
    }
    public void Begin(CompanionFeedback owner)
    {
        source = owner; running = true; age = 0;
        if (trail)
        {
            trail.Clear(); trail.sortingLayerID = sprite.sortingLayerID;
            trail.sortingOrder = sprite.sortingOrder - 1;
            trail.widthMultiplier = trailWidth * (style == CompanionFeedback.Style.Rivet ? 1.45f : 1.3f);
            trail.emitting = true;
        }
        if (style == CompanionFeedback.Style.Broom) transform.localScale = Vector3.one * .65f;
    }
    void LateUpdate()
    {
        if (!running || Time.deltaTime <= 0) return;
        age += Time.deltaTime;
        if (style == CompanionFeedback.Style.Broom)
        {
            float expand = 1 - Mathf.Pow(1 - Mathf.Clamp01(age / .13f), 3);
            transform.localScale = new Vector3(Mathf.Lerp(.65f, 1, expand), Mathf.Lerp(.5f, 1.08f, expand), 1);
        }
    }
    public void Impact(Vector3 position, Vector2 direction) { if (source) source.Impact(position, direction); }
}
