using System.Collections.Generic;
using UnityEngine;

// Each signature has its own radius, strike sequence and per-hit force. All hits
// follow the same damage pipeline as the existing aimed spells.
[RequireComponent(typeof(PaintedSpellVisual))]
public sealed class EngineerSignatureSpell : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea
{
    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);

    [SerializeField, Min(.1f)] float radius;
    [SerializeField, Min(1)] int damagePerStrike;
    [SerializeField, Min(0f)] float knockback;
    [SerializeField] float[] strikeTimes;

    readonly List<Collider2D> overlaps = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    PaintedSpellVisual artwork;
    EngineerController caster;
    float started;
    int next, side, power;
    bool active, fading;

    void Awake() => artwork = GetComponent<PaintedSpellVisual>();

    public void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        caster = engineer;
        side = engineer.Side;
        power = EngineerSpellCaster.ScaleDirectSpellDamage(side, damagePerStrike);
        transform.SetPositionAndRotation(target, Quaternion.identity);
        next = 0;
        active = true;
        fading = false;
        started = Time.time;
        artwork.Begin(radius);
    }

    void Update()
    {
        if (!active) return;
        if (!caster)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }
        float age = Time.time - started;
        while (next < strikeTimes.Length && age >= strikeTimes[next])
        {
            next++;
            Strike();
        }
        float tail = age - strikeTimes[strikeTimes.Length - 1];
        if (!fading && tail >= .20f)
        {
            fading = true;
            artwork.Fade();
        }
        if (tail >= .60f) GameObjectPool.Instance.Release(gameObject);
    }

    void Strike()
    {
        artwork.Strike();
        struck.Clear();
        Physics2D.OverlapCircle(transform.position, radius, filter, overlaps);
        foreach (var collider in overlaps)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || unit.isDead || unit.isUntargetable || TeamRules.IsSameAlliance(unit.side, side) ||
                !struck.Add(unit) || !unit.TryGetComponent<ICollide>(out var receiver)) continue;
            Damage damage = Damage.DefaultDamage;
            damage.side = side;
            damage.source = caster.gameObject;
            damage.target = unit.gameObject;
            damage.initialDamage = power;
            damage.type = DamageType.magic;
            damage.collideDir = unit.transform.position.x < transform.position.x ? -1 : 1;
            damage.repel = knockback;
            receiver.OnCollide(damage);
        }
    }

    void OnDisable()
    {
        active = false;
        caster = null;
        overlaps.Clear();
        struck.Clear();
    }
}
