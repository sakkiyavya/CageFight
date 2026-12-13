using System.Collections.Generic;
using UnityEngine;

/// <summary>巴巴博伊的驻场引力钻。装置参加常规索敌、受击与死亡判定。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(GravityDrillVisual), typeof(CharacterHealth), typeof(CharacterBase))]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class GravityDrillSpell : MonoBehaviour, IEngineerDirectSpellInstance, ISpellLandingPoint, ISpellWarningArea, IActiveSpellWarning
{
    internal const float Lifetime = 16f;
    internal const float PulseInterval = 1.5f;
    internal const float MaxPull = 1.25f;
    internal const int HitPoints = 380;
    internal const int BlastDamage = 320;
    private const float PullTime = .28f;
    private static readonly Vector2 PullRadii = new Vector2(4.6f, 2f);
    internal static readonly Vector2 BlastRadii = new Vector2(1.55f, .74f);

    [SerializeField] private AudioClip _emergeSound;
    [SerializeField] private AudioClip _pulseSound;
    [SerializeField] private AudioClip _blastSound;

    private enum State { Idle, Active, Bursting }

    private readonly List<Collider2D> _contacts = new List<Collider2D>(32);
    private readonly HashSet<GameObjectProperty> _seen = new HashSet<GameObjectProperty>();
    private readonly ContactFilter2D _filter = new ContactFilter2D { useTriggers = true };
    private CharacterHealth _health;
    private CharacterBase _occupancy;
    private GameObjectProperty _stats;
    private BoxCollider2D _hitbox;
    private GravityDrillVisual _visual;
    private EngineerController _caster;
    private int _casterVersion, _side, _power;
    private float _started, _burstStarted;
    private int _nextPulse;
    private bool _blastApplied;
    private State _state;

    public Vector2 WarningRadii => PullRadii;

    private void Awake()
    {
        _health = GetComponent<CharacterHealth>();
        _occupancy = GetComponent<CharacterBase>();
        _stats = GetComponent<GameObjectProperty>();
        _hitbox = GetComponent<BoxCollider2D>();
        _visual = GetComponent<GravityDrillVisual>();
    }

    private void OnEnable() => _health.Died += OnDestroyedByDamage;

    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim) =>
        SpellWarningFootprint.MapPoint(SpellWarningFootprint.LimitAim(caster.transform.position, aim,
            caster.FacingDirection, spell.CastRangeFor(caster)));

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 aim)
    {
        Vector3 landing = EngineerSpellCaster.UsesLockedAim(caster) ? aim : GetLandingPoint(caster, definition, aim);
        transform.SetPositionAndRotation(landing, Quaternion.identity);
        _caster = caster;
        _casterVersion = caster.GetComponent<GameObjectProperty>().SpawnVersion;
        _side = caster.Side;
        _power = EngineerSpellCaster.ScaleDirectSpellDamage(_side, BlastDamage);
        _stats.side = _side;
        _stats.maxHp = HitPoints;
        _stats.isUntargetable = false;
        _health.RestoreFullHp();
        _hitbox.enabled = true;
        _occupancy.RefreshOccupancy();
        _started = Time.time;
        _nextPulse = 1;
        _blastApplied = false;
        _state = State.Active;
        _visual.Begin();
        Play(_emergeSound, 37u, .65f, .91f);
    }

    private void Update()
    {
        if (_state == State.Active)
        {
            float age = Time.time - _started;
            if (age >= Lifetime)
            {
                BeginBurst();
                return;
            }

            if (age >= _nextPulse * PulseInterval)
            {
                _nextPulse = Mathf.FloorToInt(age / PulseInterval) + 1;
                Pulse();
            }

            float untilPulse = _nextPulse * PulseInterval - age;
            _visual.DrawActive(age, Time.time, PullRadii, _health.GetHpPercent(),
                Mathf.InverseLerp(.30f, 0f, untilPulse), Mathf.InverseLerp(.40f, 0f, Lifetime - age), BlastRadii);
        }
        else if (_state == State.Bursting)
        {
            float age = Time.time - _burstStarted;
            _visual.DrawBurst(age, BlastRadii);
            if (!_blastApplied && age >= GravityDrillVisual.BlastContactTime)
            {
                _blastApplied = true;
                Play(_blastSound, 9u, .94f, 1f);
                Blast();
            }

            if (age >= GravityDrillVisual.BlastTime)
            {
                if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
                else Destroy(gameObject);
            }
        }
    }

    private void Pulse()
    {
        _visual.BeginPulse(Time.time);
        Play(_pulseSound, 49u, .42f, .83f);
        Search(PullRadii);
        foreach (Collider2D collider in _contacts)
        {
            if (!TryHostile(collider, out var unit) || (unit.objectType & GameObjectType.Building) != 0 ||
                unit.TryGetComponent<GravityDrillSpell>(out _) || unit.MinecartCarrier || unit.RootSpell ||
                unit.blockHits > 0 || !InArea(unit.transform.position, PullRadii) || !_seen.Add(unit)) continue;

            Vector3 offset = transform.position - unit.transform.position;
            offset.z = 0f;
            float distance = offset.magnitude;
            if (distance <= .46f) continue;
            float strength = Mathf.Clamp01(unit.repelTakenMultiplier / Mathf.Max(1f, unit.antiRepel));
            float reach = Mathf.Min(distance - .46f, MaxPull * strength);
            Vector3 destination = unit.transform.position + offset * (reach / distance);
            bool moved = unit.TryGetComponent<EngineerController>(out var engineer)
                ? engineer.TryStartGroundPull(destination, PullTime)
                : unit.TryGetComponent<CharacterAI>(out var ai) && ai.isActiveAndEnabled && !ai.CollapseWinch &&
                  unit.TryStartGroundPull(destination, PullTime);
            if (moved) _visual.LinkUnit(unit);
        }
    }

    private void OnDestroyedByDamage(GameObject _) => BeginBurst();

    private void BeginBurst()
    {
        if (_state != State.Active) return;
        _state = State.Bursting;
        _burstStarted = Time.time;
        _stats.isUntargetable = true;
        _stats.isDead = true;
        _stats.currentHp = 0;
        _hitbox.enabled = false;
        _occupancy.ClearOccupancy();
        _visual.DrawBurst(0f, BlastRadii);
    }

    private void Blast()
    {
        Search(BlastRadii);
        var ownerStats = _caster ? _caster.GetComponent<GameObjectProperty>() : null;
        GameObject source = ownerStats && ownerStats.SpawnVersion == _casterVersion ? _caster.gameObject : gameObject;
        foreach (Collider2D collider in _contacts)
        {
            if (!TryHostile(collider, out var unit)) continue;
            Vector2 point = (unit.objectType & GameObjectType.Building) != 0
                ? collider.ClosestPoint(transform.position) : (Vector2)unit.transform.position;
            if (!InArea(point, BlastRadii) || !_seen.Add(unit) || !unit.TryGetComponent<ICollide>(out var receiver)) continue;

            Damage damage = Damage.DefaultDamage;
            damage.side = _side;
            damage.source = source;
            damage.target = unit.gameObject;
            damage.initialDamage = _power;
            damage.type = DamageType.magic;
            damage.collideDir = point.x < transform.position.x ? -1 : 1;
            if (!receiver.IsFriendly(damage)) receiver.OnCollide(damage);
        }
    }

    private void Search(Vector2 radii)
    {
        _seen.Clear();
        Physics2D.SyncTransforms();
        Physics2D.OverlapBox(transform.position, radii * 2f + new Vector2(.12f, 1f), 0f, _filter, _contacts);
    }

    private bool TryHostile(Collider2D collider, out GameObjectProperty unit)
    {
        unit = collider ? collider.GetComponentInParent<GameObjectProperty>() : null;
        return unit && unit.isActiveAndEnabled && !unit.isDead && !unit.isUntargetable && !TeamRules.IsSameAlliance(_side, unit.side);
    }

    private bool InArea(Vector2 point, Vector2 radii)
    {
        Vector2 offset = point - (Vector2)transform.position;
        offset = new Vector2(offset.x / radii.x, offset.y / radii.y);
        return offset.sqrMagnitude <= 1f;
    }

    private void Play(AudioClip clip, uint priority, float volume, float pitch)
    {
        if (AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, priority, transform, volume, pitch);
    }

    private void OnDisable()
    {
        _health.Died -= OnDestroyedByDamage;
        _state = State.Idle;
        _hitbox.enabled = false;
        _caster = null;
        _contacts.Clear();
        _seen.Clear();
        _visual.Hide();
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.bursting = _state == State.Bursting;
        f.pulse = Mathf.Repeat((Time.time - _started) / PulseInterval, 1f);
        if (f.bursting) f.progress = (Time.time - _burstStarted) / GravityDrillVisual.BlastContactTime;
        return _state == State.Active || (f.bursting && !_blastApplied);
    }
}
