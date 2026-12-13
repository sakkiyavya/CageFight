using System.Collections.Generic;
using UnityEngine;

public sealed class HealingCircleSpell : MonoBehaviour, IEngineerAimedSpellInstance, ISpellLandingPoint, ISpellWarningArea, IActiveSpellWarning
{
    public Vector2 WarningRadii => new Vector2(radius, radius * Flatten);

    public Vector3 GetLandingPoint(EngineerController engineer, SpellDefinition spell, Vector3 aim)
    {
        Vector3 origin = spell.AimFromGround ? engineer.transform.position : engineer.SpellPosition;
        Vector3 point = SpellWarningFootprint.LimitAim(origin, aim, engineer.FacingDirection, spell.CastRangeFor(engineer));
        return SpellWarningFootprint.MapPoint(point);
    }

    const int Duration = 3;
    const float Flatten = .18f;

    [SerializeField] Material effectMaterial;
    [SerializeField, Min(.1f)] float radius = 6.12f;
    [SerializeField, Min(1)] int healingPerPulse = 20;

    readonly List<Collider2D> contacts = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> treated = new HashSet<GameObjectProperty>();
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    HealingCircleVisual visual;
    bool casting;
    int side, nextPulse;
    float elapsed;

    void Awake() => visual = new HealingCircleVisual(transform, effectMaterial);

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        Vector3 landing = EngineerSpellCaster.UsesLockedAim(caster) ? target : GetLandingPoint(caster, definition, target);
        transform.SetPositionAndRotation(landing, Quaternion.identity);
        side = caster.Side;
        nextPulse = 1;
        casting = true;
        visual.Draw(landing, radius, Flatten, 0f, Duration, false);
    }

    void Update()
    {
        if (!casting || Time.deltaTime <= 0f) return;
        elapsed += Time.deltaTime;
        while (nextPulse <= Duration && elapsed >= nextPulse)
        {
            ApplyPulse();
            nextPulse++;
        }

        if (elapsed >= Duration + HealingCircleVisual.FeedbackDuration)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }

        visual.Draw(transform.position, radius, Flatten, elapsed, Duration, nextPulse > 1);
    }

    void ApplyPulse()
    {
        Vector2 center = transform.position;
        Physics2D.OverlapCircle(center, radius, filter, contacts);
        treated.Clear();
        foreach (var collider in contacts)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead ||
                (unit.objectType & GameObjectType.Character) == 0 ||
                (unit.objectType & GameObjectType.Building) != 0 ||
                !TeamRules.IsSameAlliance(side, unit.side) ||
                unit.currentHp >= unit.maxHp || !treated.Add(unit) ||
                !unit.TryGetComponent<CharacterHealth>(out var health)) continue;

            Vector2 offset = (Vector2)unit.transform.position - center;
            offset.y /= Flatten;
            if (offset.sqrMagnitude > radius * radius || health.Heal(healingPerPulse, false) <= 0) continue;
            visual.Healed(unit, nextPulse);
        }
    }

    void OnDisable()
    {
        casting = false;
        elapsed = 0f;
        contacts.Clear();
        treated.Clear();
        visual?.Reset();
    }

    void OnDestroy() => visual?.Dispose();

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.pulse = Mathf.Repeat(elapsed, 1f);
        return casting && elapsed < Duration;
    }
}
