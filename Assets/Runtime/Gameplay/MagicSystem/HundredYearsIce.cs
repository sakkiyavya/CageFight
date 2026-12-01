using System.Collections.Generic;
using UnityEngine;

public sealed class HundredYearsIce : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea
{
    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);

    [SerializeField] ColdDebuff coldDebuff;
    [SerializeField] SpriteRenderer body;
    [SerializeField, Min(.1f)] float radius = 2f;
    [SerializeField, Min(.1f)] float duration = 5f;
    [SerializeField, Min(.05f)] float tickInterval = .3f;
    [SerializeField] LayerMask targetLayers = ~0;
    [SerializeField, Min(.05f)] float fadeFallTime = .45f;

    readonly List<Collider2D> hits = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> targets = new HashSet<GameObjectProperty>();
    AncientIceVisual visual;
    ContactFilter2D filter;
    double startedAt;
    int side, lastPulse;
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
        lastPulse = 0;
        ending = false;
        active = true;
        if (visual) visual.Begin(target, radius, body);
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

        // Sample current occupants once. Birth and expiry share the same pulse clock even on uneven frames.
        int due = (int)((elapsed + .00001) / tickInterval);
        if (due <= lastPulse) return;
        lastPulse = due;
        double expiresAt = startedAt + due * (double)tickInterval + coldDebuff.duration;
        targets.Clear();
        Physics2D.OverlapCircle(transform.position, radius, filter, hits);
        foreach (Collider2D hit in hits)
        {
            var target = hit.GetComponentInParent<GameObjectProperty>();
            if (!target || target.isDead || TeamRules.IsSameAlliance(target.side, side) || !targets.Add(target)) continue;
            if (target.TryGetComponent<CharacterHealth>(out var health))
                coldDebuff.ApplyFieldPulse(health, expiresAt);
        }
    }

    void OnDisable()
    {
        active = false;
        hits.Clear();
        targets.Clear();
    }
}
