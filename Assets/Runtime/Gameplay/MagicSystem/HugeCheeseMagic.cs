using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CheesePressVisual))]
public sealed class HugeCheeseMagic : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea, IActiveSpellWarning
{
    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);

    [SerializeField] GiantBuff giantBuff;
    [SerializeField, Min(.1f)] float radius = 3f;
    [SerializeField] LayerMask targetLayers = ~0;
    [SerializeField, Min(.5f)] float fallbackTimeout = 2f;

    internal struct Delivery
    {
        internal GameObjectProperty unit;
        internal CharacterHealth health;
        internal Collider2D body;
        internal int spawn, side;
        internal float duration;
        internal bool received;
        internal bool Alive => unit && unit.isActiveAndEnabled && unit.SpawnVersion == spawn && !unit.isDead && TeamRules.IsSameAlliance(unit.side,side);
        internal Vector3 Center => body && body.enabled ? body.bounds.center : unit.transform.position + Vector3.up*.65f;
    }

    readonly List<Collider2D> hits = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> recipients = new HashSet<GameObjectProperty>();
    readonly List<Delivery> flights = new List<Delivery>(8);
    CheesePressVisual press;
    SpriteRenderer sprite;
    float start, nextDraw;
    int casterSide;
    bool playing, launched;
    void Awake()
    {
        press = GetComponent<CheesePressVisual>();
        sprite = GetComponent<SpriteRenderer>();
        if (!giantBuff) giantBuff = GetComponent<GiantBuff>();
    }

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        if (!caster || !GameObjectPool.Instance || !GameObjectPool.Instance.GetPrefab(gameObject))
        {
            gameObject.SetActive(false);
            return;
        }
        transform.position = target;
        casterSide = caster.Side;
        start = nextDraw = Time.time;
        playing = true;
        press.Begin(sprite);
    }

    void Update()
    {
        if (!playing) return;
        float age = Time.time-start;
        bool impact = false;
        if (!launched && age >= CheesePressVisual.EjectTime)
        {
            launched = true;
            Launch();
            press.Eject();
            nextDraw = Time.time;
        }
        for (int i=0; i<flights.Count; i++)
        {
            var f = flights[i];
            if (f.received || age < CheesePressVisual.EjectTime + f.duration) continue;
            f.received = true;
            flights[i] = f;
            if (f.Alive && f.health && giantBuff) f.health.ApplyBuff(giantBuff);
            impact = true;
        }
        if (age >= Mathf.Min(CheesePressVisual.EndTime, Mathf.Max(.75f,fallbackTimeout)))
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }
        if (impact || Time.time >= nextDraw)
        {
            press.Render(age,flights);
            nextDraw = Time.time + 1f/30f - .0001f;
        }
    }

    internal void QueryRecipients(Vector3 point, List<Collider2D> results)
    {
        var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(targetLayers);
        Physics2D.OverlapCircle(point, radius, filter, results);
    }

    internal static bool Eligible(GameObjectProperty unit, int side) =>
        unit && !unit.isDead && unit.isActiveAndEnabled && TeamRules.IsSameAlliance(unit.side, side) &&
        !unit.TryGetComponent<BuildingBase>(out _);

    void Launch()
    {
        QueryRecipients(transform.position, hits);
        foreach (var hit in hits)
        {
            var unit = hit.GetComponentInParent<GameObjectProperty>();
            if (!Eligible(unit, casterSide) || !recipients.Add(unit) ||
                !unit.TryGetComponent<CharacterHealth>(out var health)) continue;
            unit.TryGetComponent<BoxCollider2D>(out var body);
            var f = new Delivery { unit=unit, health=health, body=body ? (Collider2D)body : hit,
                spawn=unit.SpawnVersion, side=casterSide };
            f.duration = Mathf.Clamp(.25f + Vector2.Distance(press.Nozzle, f.Center)*.057f,.25f,.52f);
            flights.Add(f);
        }
        hits.Clear();
        recipients.Clear();
    }

    void OnDisable()
    {
        playing = launched = false;
        flights.Clear();
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.progress = (Time.time - start) / CheesePressVisual.EjectTime;
        return playing && !launched;
    }
}
