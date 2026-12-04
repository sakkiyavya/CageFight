using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100)]
public sealed class EntanglingRootsSpell : MonoBehaviour, IEngineerAimedSpellInstance, ISpellLandingPoint, ISpellWarningArea
{
    public Vector2 WarningRadii => new Vector2(radius, depth);

    public Vector3 GetLandingPoint(EngineerController engineer, SpellDefinition spell, Vector3 aim)
    {
        Vector3 origin = spell.AimFromGround ? engineer.transform.position : engineer.SpellPosition;
        Vector3 point = SpellWarningFootprint.LimitAim(origin, aim, engineer.FacingDirection, spell.CastRangeFor(engineer));
        return SpellWarningFootprint.MapPoint(point);
    }

    const int Duration = 10;
    [SerializeField, Min(.1f)] float radius = 2.4f;
    [SerializeField, Min(.1f)] float depth = .85f;
    [SerializeField, Min(1)] int damagePerTick = 12;
    [SerializeField] Sprite snareSprite, moundSprite;
    [SerializeField] Material effectMaterial;

    struct Binding
    {
        public GameObjectProperty Unit;
        public CharacterHealth Health;
        public Vector3 Feet;
        public int Version;
        public float Width;
    }

    readonly List<Binding> bindings = new List<Binding>();
    readonly List<Collider2D> contacts = new List<Collider2D>(32);
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    EntanglingRootsVisual visual;
    EngineerController caster;
    int side, tick, damage;
    float started;
    bool active;

    void Awake() => visual = new EntanglingRootsVisual(transform, snareSprite, moundSprite, effectMaterial);

    public void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 point)
    {
        caster = engineer;
        side = engineer.Side;
        Vector3 landing = EngineerSpellCaster.UsesLockedAim(engineer) ? point : GetLandingPoint(engineer, definition, point);
        transform.SetPositionAndRotation(landing, Quaternion.identity);
        started = Time.time;
        tick = 0;
        damage = EngineerSpellCaster.ScaleDirectSpellDamage(side, damagePerTick);
        active = true;
        Physics2D.OverlapCircle(transform.position, Mathf.Max(radius, depth), filter, contacts);
        foreach (var collider in contacts)
        {
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable || unit.RootSpell == this ||
                (unit.objectType & GameObjectType.Character) == 0 || (unit.objectType & GameObjectType.Building) != 0 ||
                TeamRules.IsSameAlliance(side, unit.side) || !unit.TryGetComponent<CharacterHealth>(out var health)) continue;
            Vector3 feet = unit.transform.position;
            Vector2 offset = feet - transform.position;
            if (offset.x * offset.x / (radius * radius) + offset.y * offset.y / (depth * depth) > 1f) continue;
            var body = unit.GetComponent<BoxCollider2D>();
            float width = body ? Mathf.Max(body.bounds.size.x * 1.45f, body.bounds.size.y * .94f) : 1.6f;
            unit.RootSpell = this;
            unit.isRepel = unit.repelInitialized = false;
            unit.repelDistance = 0;
            bindings.Add(new Binding { Unit = unit, Health = health, Version = unit.SpawnVersion,
                Feet = feet, Width = Mathf.Max(.55f, width) });
        }
        contacts.Clear();
        Draw(0f);
    }

    bool Bound(Binding b) => b.Unit && b.Unit.isActiveAndEnabled && !b.Unit.isDead &&
        b.Unit.RootSpell == this && b.Version == b.Unit.SpawnVersion && !TeamRules.IsSameAlliance(side, b.Unit.side);

    void LateUpdate()
    {
        if (!active) return;
        float age = Time.time - started;
        bool occupied = false;
        foreach (var b in bindings)
        {
            if (Bound(b))
            {
                b.Unit.transform.position = b.Feet;
                occupied = true;
            }
            else if (b.Unit && b.Unit.RootSpell == this) b.Unit.RootSpell = null;
        }
        while (tick < Duration && age >= tick + 1)
        {
            tick++;
            foreach (var b in bindings)
            {
                if (!Bound(b)) continue;
                Damage hit = Damage.DefaultDamage;
                hit.side = side;
                hit.source = caster ? caster.gameObject : null;
                hit.target = b.Unit.gameObject;
                hit.type = DamageType.magic;
                hit.initialDamage = damage;
                hit.hasCustomHitVisual = true;
                b.Health.OnCollide(hit);
            }
        }
        if (age >= Duration || (!occupied && age >= .35f))
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }
        Draw(age);
    }

    void Draw(float age)
    {
        visual.DrawMound(age);
        for (int i = 0; i < bindings.Count; i++)
        {
            var b = bindings[i];
            visual.DrawSnare(i, b.Feet - transform.position, b.Width, age, Bound(b));
        }
    }

    void OnDisable()
    {
        foreach (var b in bindings)
            if (b.Unit && b.Unit.RootSpell == this) b.Unit.RootSpell = null;
        bindings.Clear();
        active = false;
        caster = null;
        visual?.Hide();
    }
}
