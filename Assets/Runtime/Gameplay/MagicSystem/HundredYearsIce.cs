using System.Collections.Generic;
using UnityEngine;

public sealed class HundredYearsIce : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea, IActiveSpellWarning
{
    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);
    internal Vector2 InnerRadii => SpellWarningFootprint.GroundRadii(Mathf.Min(radius, innerRadius));

    [SerializeField] ColdDebuff coldDebuff;
    [SerializeField] SpriteRenderer body;
    [SerializeField, Min(.1f)] float radius = 9f;
    [SerializeField, Min(.1f)] float innerRadius = 4.5f;
    [SerializeField, Min(.1f)] float duration = 7f;
    const double InnerInterval = .5, OuterInterval = 1.0;
    [SerializeField] LayerMask targetLayers = ~0;
    [SerializeField, Min(.05f)] float fadeFallTime = .45f;

    readonly List<Collider2D> hits = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> targets = new HashSet<GameObjectProperty>();
    AncientIceVisual visual;
    ContactFilter2D filter;
    double startedAt;
    int side, lastInnerPulse, lastOuterPulse;
    bool active, ending;

    void Awake()
    {
        visual = GetComponent<AncientIceVisual>();
        filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(targetLayers);
    }

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        if (!caster || !coldDebuff || !GameObjectPool.Instance || !GameObjectPool.Instance.GetPrefab(gameObject))
        {
            gameObject.SetActive(false);
            return;
        }
        side = caster.Side;
        transform.position = target;
        startedAt = Time.timeAsDouble;
        lastInnerPulse = lastOuterPulse = 0;
        ending = false;
        active = true;
        if (visual) visual.Begin(target, InnerRadii, WarningRadii, body);
    }

    void Update()
    {
        if (!active) return;
        double elapsed = Time.timeAsDouble - startedAt;
        if (elapsed >= duration)
        {
            if (!ending && visual) visual.Retreat(fadeFallTime);
            ending = true;
            if (elapsed >= duration + fadeFallTime) GameObjectPool.Instance.Release(gameObject);
            return;
        }

        // Both rings use the same cast clock. At common beats an inner target gets only its inner pulse.
        int innerDue = DuePulse(elapsed, InnerInterval);
        int outerDue = DuePulse(elapsed, OuterInterval);
        bool innerChanged = innerDue > lastInnerPulse;
        bool outerChanged = outerDue > lastOuterPulse;
        if (!innerChanged && !outerChanged) return;
        lastInnerPulse = innerDue;
        lastOuterPulse = outerDue;
        Vector2 center = transform.position;
        Vector2 outer = WarningRadii;
        Vector2 inner = InnerRadii;
        targets.Clear();
        Physics2D.OverlapBox(center, outer * 2f, 0f, filter, hits);
        foreach (Collider2D hit in hits)
        {
            if (!hit) continue;
            var target = hit.GetComponentInParent<GameObjectProperty>();
            if (!target || target.isDead || TeamRules.IsSameAlliance(target.side, side) || !targets.Add(target))
                continue;
            // Troop ground position, independent of collider height; same metric as the warning ellipse.
            Vector2 offset = (Vector2)target.transform.position - center;
            if (!InRing(offset, outer)) continue;
            bool inCore = InRing(offset, inner);
            if (!(inCore ? innerChanged : outerChanged) || !target.TryGetComponent<CharacterHealth>(out var health))
                continue;
            double pulse = inCore ? innerDue * InnerInterval : outerDue * OuterInterval;
            coldDebuff.ApplyFieldPulse(health, startedAt + pulse + coldDebuff.duration);
        }
    }

    internal static bool InRing(Vector2 offset, Vector2 radii) =>
        new Vector2(offset.x / radii.x, offset.y / radii.y).sqrMagnitude <= 1f;

    // The exact end belongs to the fade, not to the active field.
    int DuePulse(double elapsed, double interval) =>
        System.Math.Min((int)((elapsed + .00001) / interval),
                        (int)System.Math.Ceiling(duration / interval) - 1);

    void OnDisable()
    {
        active = false;
        hits.Clear();
        targets.Clear();
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        return active && !ending;
    }
}
