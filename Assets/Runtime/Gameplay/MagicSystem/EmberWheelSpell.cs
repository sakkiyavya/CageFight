using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(EmberWheelVisual))]
public sealed class EmberWheelSpell : MonoBehaviour, IEngineerAimedSpellInstance
{
    internal const float Radius = 2.20f;
    internal const float DebrisTime = .66f;
    const float FirstHitHold = .085f;
    [SerializeField, Min(1)] int baseDamage = 52;
    [SerializeField, Min(0f)] float repel = 1.6f;

    readonly List<Collider2D> contacts = new List<Collider2D>(24);
    readonly HashSet<GameObjectProperty> hit = new HashSet<GameObjectProperty>();
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    EmberWheelVisual visual;
    EngineerController caster;
    Vector3 origin, position;
    Vector2 direction;
    float distance, length, duration, age, stopRemaining, debrisAge;
    bool running, stopped, broken;

    void Awake() => visual = GetComponent<EmberWheelVisual>();

    public void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        caster = engineer;
        origin = Clamp(engineer.transform.position);
        Vector2 route = (Vector2)target - (Vector2)origin;
        var aim = route.sqrMagnitude < .01f ? engineer.FacingDirection : route.normalized;
        float reach = Mathf.Clamp(route.magnitude, Mathf.Min(1.6f, definition.MaxDistance), definition.MaxDistance);
        Vector3 finish = Clamp(origin + (Vector3)(aim * reach));
        route = finish - origin;
        length = route.magnitude;
        direction = length > .01f ? route / length : aim;
        duration = Mathf.Max(.35f, definition.FlightTime * length / Mathf.Max(.01f, definition.MaxDistance));
        position = origin;
        transform.SetPositionAndRotation(origin, Quaternion.identity);
        running = true;
        visual.Begin(direction, engineer.FacingDirection.x);
        visual.Roll(position, 0f, 0f, false);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (!running || dt <= 0f) return;
        if (!caster || !caster.gameObject.activeInHierarchy)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }
        if (broken)
        {
            debrisAge += dt;
            if (debrisAge >= DebrisTime) GameObjectPool.Instance.Release(gameObject);
            else visual.Shatter(position, debrisAge);
            return;
        }

        float held = Mathf.Min(stopRemaining, dt);
        stopRemaining -= held;
        float advance = dt - held;
        if (advance > 0f)
        {
            float before = distance;
            age += advance;
            float progress = Mathf.Clamp01(age / duration);
            // The wheel gathers speed without an abrupt launch or a late reverse.
            distance = length * progress * (.62f + .38f * progress);
            position = origin + (Vector3)(direction * distance);
            Sweep(before, distance);
            if (progress >= 1f && stopRemaining == 0f)
            {
                broken = true;
                visual.Break();
                visual.Shatter(position, 0f);
                return;
            }
        }
        visual.Roll(position, distance, age, stopRemaining > 0f);
    }

    void Sweep(float from, float to)
    {
        float start = from + Radius * WheelScale(from) * .74f;
        float end = to + Radius * WheelScale(to) * .74f;
        Vector2 center = (Vector2)origin + direction * ((start + end) * .5f);
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        Physics2D.OverlapBox(center, new Vector2(end - start + .42f, 1.45f), angle, filter, contacts);
        int power = EngineerSpellCaster.ScaleDirectSpellDamage(baseDamage);
        foreach (var collider in contacts)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                TeamRules.IsSameAlliance(caster.Side, unit.side) || !hit.Add(unit) ||
                !unit.TryGetComponent<ICollide>(out var receiver)) continue;
            bool push = unit.blockHits == 0 && !unit.MinecartCarrier && unit.troopTag != TroopTag.Tank &&
                unit.antiRepel < 2f && (unit.objectType & GameObjectType.Character) != 0 &&
                (unit.objectType & GameObjectType.Building) == 0 && unit.TryGetComponent<CharacterAI>(out _) &&
                !unit.TryGetComponent<BossBlackboard>(out _);
            var damage = Damage.DefaultDamage;
            damage.side = caster.Side;
            damage.source = caster.gameObject;
            damage.target = unit.gameObject;
            damage.type = DamageType.magic;
            damage.initialDamage = power;
            damage.collideDir = (Mathf.Abs(direction.x) > .08f ? direction.x : caster.FacingDirection.x) < 0f ? -1 : 1;
            damage.repel = push ? repel : 0f;
            var result = receiver.OnCollide(damage);
            if (result.missed || result.finalDamage <= 0) continue;

            Vector3 contact = collider.bounds.center - (Vector3)direction * .24f + Vector3.up * .70f;
            if (!stopped)
            {
                stopped = true;
                stopRemaining = FirstHitHold;
                visual.Clang(contact, age);
            }
            else visual.Spark(contact, age);

            if (!push || unit.isDead || !unit.isRepel) continue;
            unit.repelEnd = Clamp(unit.repelEnd);
            unit.repelControl = (unit.repelStart + unit.repelEnd) * .5f + Vector3.up * .80f;
        }
    }

    internal static float WheelScale(float traveled) => Mathf.Lerp(.44f, 1f, Mathf.SmoothStep(0f, 1f, traveled / 1.45f));
    static Vector3 Clamp(Vector3 p) => MapCells.Instance ? MapCells.Instance.ClampToMap(p) : p;

    void OnDisable()
    {
        running = stopped = broken = false;
        stopRemaining = debrisAge = age = distance = 0f;
        caster = null;
        contacts.Clear();
        hit.Clear();
        if (visual) visual.Hide();
    }
}
