using System.Collections.Generic;
using UnityEngine;

public sealed class ChainLightningSpell : MonoBehaviour, IEngineerTargetedSpellInstance, ISpellUnitTarget, ISpellRangePreview
{
    public void SetWarningGeometry(EngineerController caster, Vector3 landing, ref SpellRangeGeometry area)
    {
        area.radii = SpellWarningFootprint.GroundRadii(jumpRange);
    }

    const int MaxHits = 4;
    const float JumpDelay = .16f;
    const float AimTolerance = .55f;

    [SerializeField] Material lightningMaterial;
    [SerializeField] AudioClip strikeSound;
    [SerializeField, Min(1)] int baseDamage = 65;
    [SerializeField, Range(.1f, 1f)] float damageRetention = .82f;
    [SerializeField, Min(.1f)] float jumpRange = 3.4f;

    readonly List<Collider2D> contacts = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> hit = new HashSet<GameObjectProperty>();
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    readonly Link[] links = new Link[MaxHits];
    ChainLightningVisual visual;
    SpellWarningRing jumpWarning;
    EngineerController caster;
    int side, count;
    bool canJump;

    struct Contact
    {
        public GameObjectProperty Unit;
        public int Version;
        public Vector3 Position;
        public Vector2 Feet;
        Vector3 offset;

        public void Shift(Vector3 delta)
        {
            Position += delta;
            offset += delta;
        }

        public Contact(GameObjectProperty unit, Vector3 position)
        {
            Unit = unit;
            Version = unit.SpawnVersion;
            Position = position;
            Feet = unit.transform.position;
            offset = position - unit.transform.position;
        }

        public void Follow()
        {
            if (!Unit || !Unit.isActiveAndEnabled || Unit.isDead || Unit.SpawnVersion != Version) return;
            Feet = Unit.transform.position;
            Position = Unit.transform.position + offset;
        }
    }

    struct Link
    {
        public Contact From, To;
        public float Started;
        public int ShieldFacing;
    }

    void Awake() => visual = new ChainLightningVisual(transform, lightningMaterial);

    public bool TryInitialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        var first = FindAimTarget(engineer, definition, target);
        return first && BeginOnUnit(engineer, first, first.SpawnVersion);
    }

    public GameObjectProperty FindAimTarget(EngineerController engineer, SpellDefinition definition, Vector3 point)
    {
        Vector3 origin = definition.AimFromGround ? engineer.transform.position : engineer.SpellPosition;
        return FindTarget(point, AimTolerance, engineer.Side, true, origin, definition.CastRangeFor(engineer));
    }

    public bool BeginOnUnit(EngineerController engineer, GameObjectProperty first, int spawnVersion)
    {
        if (!CanStrike(engineer.Side, first) || first.SpawnVersion != spawnVersion) return false;
        caster = engineer;
        side = engineer.Side;
        canJump = true;
        Strike(first);
        Draw();
        return true;
    }

    void Update()
    {
        if (count == 0 || Time.deltaTime <= 0f) return;
        for (int i = 0; i < count; i++)
        {
            links[i].From.Follow();
            links[i].To.Follow();
        }

        float age = Time.time - links[count - 1].Started;
        if (canJump && age >= JumpDelay)
        {
            var next = FindTarget(links[count - 1].To.Feet, jumpRange, side);
            if (next) Strike(next);
            else canJump = false;
        }

        if (!canJump && Time.time - links[count - 1].Started >= ChainLightningVisual.Afterglow)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }
        Draw();
    }

    static bool CanStrike(int attackerSide, GameObjectProperty unit)
    {
        return unit && unit.isActiveAndEnabled && !unit.isDead && !unit.isUntargetable &&
               (unit.objectType & GameObjectType.Character) != 0 &&
               (unit.objectType & GameObjectType.Building) == 0 &&
               !TeamRules.IsSameAlliance(attackerSide, unit.side) && unit.TryGetComponent<ICollide>(out _);
    }

    GameObjectProperty FindTarget(Vector2 point, float radius, int attackerSide, bool aimed = false,
        Vector2 castOrigin = default, float castRange = 0f)
    {
        Physics2D.OverlapCircle(point, radius, filter, contacts);
        GameObjectProperty closest = null;
        float best = radius * radius;
        float bestCenter = float.PositiveInfinity;
        foreach (var collider in contacts)
        {
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!CanStrike(attackerSide, unit) || (!aimed && hit.Contains(unit))) continue;

            Vector2 feet = unit.transform.position;
            if (aimed && (feet - castOrigin).sqrMagnitude > castRange * castRange) continue;
            float center = ((Vector2)collider.bounds.center - point).sqrMagnitude;
            float distance = ((aimed ? collider.ClosestPoint(point) : feet) - point).sqrMagnitude;
            if (distance > best || (distance == best && center >= bestCenter)) continue;
            closest = unit;
            best = distance;
            bestCenter = center;
        }
        contacts.Clear();
        return closest;
    }

    void Strike(GameObjectProperty unit)
    {
        bool first = count == 0;
        Contact from = first ? default : links[count - 1].To;
        Vector3 position = unit.transform.position;
        Vector3 source = first ? caster.transform.position : from.Position;
        int direction = position.x < source.x ? -1 : 1;
        int shieldFacing = first && unit.troopTag == TroopTag.Tank ? -direction : 0;
        if (count == 1)
            from.Shift(Vector3.right * (from.Feet.x - from.Position.x + direction * .22f));

        var body = unit.GetComponentInChildren<SpriteRenderer>();
        if (body)
        {
            Bounds bounds = body.bounds;
            position.y = bounds.min.y + bounds.size.y * .56f;
        }
        else position.y += .6f;
        if (shieldFacing != 0 && unit.TryGetComponent<BoxCollider2D>(out var hitbox))
        {
            Bounds bounds = hitbox.bounds;
            // The guard's combat hitbox follows its facing and excludes transparent sprite margins.
            float facingOffset = bounds.center.x - unit.transform.position.x;
            if (Mathf.Abs(facingOffset) > .1f) shieldFacing = facingOffset < 0f ? -1 : 1;
            position.x = bounds.center.x + shieldFacing * bounds.extents.x * .86f;
        }

        hit.Add(unit);
        var contact = new Contact(unit, position);
        links[count] = new Link { From = from, To = contact, Started = Time.time, ShieldFacing = shieldFacing };
        int damage = EngineerSpellCaster.ScaleDirectSpellDamage(side,
            Mathf.RoundToInt(baseDamage * Mathf.Pow(damageRetention, count)));
        count++;
        canJump = count < MaxHits;

        var payload = Damage.DefaultDamage;
        payload.side = side;
        payload.source = caster ? caster.gameObject : null;
        payload.target = unit.gameObject;
        payload.type = DamageType.magic;
        payload.initialDamage = damage;
        payload.collideDir = direction;
        payload.hasCustomHitVisual = true;
        unit.GetComponent<ICollide>().OnCollide(payload);

        if (strikeSound && AudioManager.Instance)
        {
            transform.position = position;
            AudioManager.Instance.PlayEffectClip(strikeSound, 32, transform,
                first ? .55f : .20f, first ? 1.22f : 1.54f);
        }
    }

    void Draw()
    {
        if (canJump)
        {
            if (!jumpWarning) jumpWarning = SpellWarningRing.CreateGround(transform);
            Link last = links[count - 1];
            jumpWarning.Draw(last.To.Feet, SpellWarningFootprint.GroundRadii(jumpRange),
                Mathf.InverseLerp(0f, JumpDelay, Time.time - last.Started));
        }
        else if (jumpWarning) jumpWarning.Hide();

        visual.Begin();
        for (int i = 0; i < count; i++)
        {
            var link = links[i];
            visual.Draw(link.From.Position, link.To.Position, i, Time.time - link.Started, link.ShieldFacing);
        }
        visual.Submit();
    }

    void OnDisable()
    {
        caster = null;
        count = 0;
        canJump = false;
        contacts.Clear();
        hit.Clear();
        System.Array.Clear(links, 0, links.Length);
        if (jumpWarning) jumpWarning.Hide();
        visual?.Hide();
    }

    void OnDestroy() => visual?.Dispose();
}
