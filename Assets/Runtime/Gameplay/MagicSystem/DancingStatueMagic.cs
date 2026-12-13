using System.Collections.Generic;
using UnityEngine;

public sealed class DancingStatueMagic : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea, IActiveSpellWarning
{
    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);

    [SerializeField] ParalysisDebuff paralysisBuff;
    [SerializeField] SpriteRenderer body;
    [SerializeField, Min(.1f)] float radius = 6.3f;
    [SerializeField, Min(.1f)] float duration = 8.5f;
    [SerializeField, Min(.05f)] float tickInterval = 1.3f;
    [SerializeField, Min(.05f)] float fadeOutTime = .45f;
    [SerializeField] LayerMask targetLayers = ~0;

    const int PulseDamage = 10;

    readonly List<Collider2D> hits = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> targets = new HashSet<GameObjectProperty>();
    ClockworkDancerVisual dance;
    ContactFilter2D filter;
    double start;
    int side, lastBeat;
    bool active, ending;

    void Awake()
    {
        dance = GetComponent<ClockworkDancerVisual>();
        filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(targetLayers);
    }

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        if (!caster || !paralysisBuff || !GameObjectPool.Instance || !GameObjectPool.Instance.GetPrefab(gameObject))
        {
            gameObject.SetActive(false);
            return;
        }
        transform.position = target;
        start = Time.timeAsDouble;
        side = caster.Side;
        active = true;
        ending = false;
        lastBeat = 0;
        dance.Begin(body, radius, tickInterval, NextBeat());
    }

    float NextBeat()
    {
        double offset = (lastBeat + 1) * (double)tickInterval;
        return offset < duration ? (float)(start + offset) : float.PositiveInfinity;
    }

    void Update()
    {
        if (!active) return;
        double age = Time.timeAsDouble - start;
        if (age >= duration)
        {
            if (!ending) dance.Retire(fadeOutTime);
            ending = true;
            if (age >= duration + fadeOutTime) GameObjectPool.Instance.Release(gameObject);
            return;
        }
        int beat = (int)((age + .000001) / tickInterval);
        if (beat <= lastBeat) return;
        lastBeat = beat;
        targets.Clear();
        dance.ClearContacts();
        Physics2D.OverlapCircle(transform.position, radius, filter, hits);
        foreach (var collider in hits)
        {
            if (!collider) continue;
            var target = collider.GetComponentInParent<GameObjectProperty>();
            if (!target || target.isDead || TeamRules.IsSameAlliance(target.side, side) ||
                !target.TryGetComponent<CharacterHealth>(out var health)) continue;

            if (health.EffectReceiver is CharacterHealth receiver) health = receiver;
            if (!health.TryGetComponent(out GameObjectProperty victim) || victim.isDead ||
                TeamRules.IsSameAlliance(victim.side, side) || DamageComputor.HasBuildingTrait(victim) ||
                !targets.Add(victim)) continue;

            if (health.ApplyBuff(paralysisBuff))
            {
                var state = victim.GetComponent<ParalysisState>();
                dance.AddContact(state ? state.ContactPoint : collider.bounds.center);
            }

            if (victim.isUntargetable) continue;
            var hit = Damage.DefaultDamage;
            hit.source = gameObject;
            hit.target = victim.gameObject;
            hit.side = side;
            hit.type = DamageType.magic;
            hit.initialDamage = PulseDamage;
            health.TakeDamage(hit);
        }
        dance.Stamp(NextBeat());
    }

    void OnDisable()
    {
        active = false;
        hits.Clear();
        targets.Clear();
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.pulse = Mathf.Repeat((float)(Time.timeAsDouble - start) / tickInterval, 1f);
        return active && !ending;
    }
}
