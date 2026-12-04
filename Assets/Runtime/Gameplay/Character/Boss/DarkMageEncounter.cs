using System.Collections.Generic;
using UnityEngine;

/// <summary>大法师的召唤仪式、黑闪、三连弹幕和钟表停时。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(BossBlackboard), typeof(CharacterHealth), typeof(GameObjectProperty))]
public sealed class DarkMageEncounter : MonoBehaviour
{
    public const string BossKey = "Great Dark Mage";
    public const string CompanionKey = "Dark Magic Beast";
    public const string SummonFlag = "DarkMageSummon";
    public const string ClockFlag = "DarkMageClockInRange";

    [SerializeField] private DarkBarrierBeast _companionPrefab;
    [SerializeField] private DarkMageEffects _effects;
    [SerializeField] private Transform _muzzle;
    [SerializeField, ResourceKey(typeof(GameObject))] private string _boltKey = "Dark Mage Bolt";
    [SerializeField] private DarkMageDebuff _flashSlow;
    [SerializeField] private DarkMageDebuff _clockStop;
    [SerializeField, Min(1)] private float _ritualSeconds = 10f;
    [SerializeField, Min(1)] private float _flashLength = 18f;
    [SerializeField, Min(.1f)] private float _flashHalfWidth = .56f;
    [SerializeField, Min(0)] private float _flashDamage = .84f;
    [SerializeField, Min(0)] private float _boltDamage = .24f;
    [SerializeField, Min(0)] private float _clawDamage = .26f;
    [SerializeField, Min(0)] private float _heavyDamage = .46f;
    [SerializeField] private Vector2 _clockRadii = new Vector2(11.5f, 5f);
    [SerializeField, Min(0)] private float _clockPreparation = .95f;

    private static readonly int Summon = Animator.StringToHash("Summon");
    private readonly HashSet<GameObject> _candidates = new HashSet<GameObject>();
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(8);
    private readonly Dictionary<GameObjectProperty, int> _clockMembers = new Dictionary<GameObjectProperty, int>();
    private readonly HashSet<GameObjectProperty> _clockInside = new HashSet<GameObjectProperty>();
    private readonly List<GameObjectProperty> _clockDepartures = new List<GameObjectProperty>();
    private BossBlackboard _blackboard;
    private CharacterHealth _health;
    private GameObjectProperty _owner;
    private Animator _animator;
    private DarkMageVisuals _visuals;
    private CharacterAI _ai;
    private CharacterBase _body;
    internal DarkMageRetreat Retreat { get; private set; }
    [SerializeField, Min(0f)] private float _wardBreakWindow = 2.5f;

    private DarkBarrierBeast _companion;
    private CharacterHealth _companionHealth;
    private float _resummonAt;
    private bool _defeated, _clockAvailable, _hadUntargetable, _wardActive;
    private bool _clockBurstPending;
    private float _ritualStart, _clockStart, _nextClockScan;
    private Vector2 _clockOrigin;

    private bool CanAct => !_defeated && !_owner.IsDarkTimeStopped && Retreat == null;

    private void Awake()
    {
        _blackboard = GetComponent<BossBlackboard>();
        _health = GetComponent<CharacterHealth>();
        _owner = GetComponent<GameObjectProperty>();
        _animator = GetComponent<Animator>();
        _ai = GetComponent<CharacterAI>();
        _body = GetComponent<CharacterBase>();
        _visuals = GetComponent<DarkMageVisuals>();
        if (_visuals) _visuals.SetMuzzle(_muzzle);
    }

    private void OnEnable()
    {
        _defeated = _clockAvailable = false;
        _resummonAt = -1f;
        _ritualStart = _clockStart = _nextClockScan = -1f;
        _blackboard.SetFlag(SummonFlag, true);
        _blackboard.SetFlag(ClockFlag, false);
        ClearCompanion(true);
        _health.Died += OnBossDied;
        _health.RegisterBuffFilter(BlocksDebuff);
        BookProgress.MarkEncountered(BossKey);
    }

    private void OnDisable()
    {
        EndRetreat();
        _health.Died -= OnBossDied;
        _health.UnregisterBuffFilter(BlocksDebuff);
        ClearCompanion(true);
        ClearClock();
        if (_effects) _effects.Clear();
        _candidates.Clear();
        _engineers.Clear();
    }

    private bool BlocksDebuff(BuffBase buff) =>
        buff.isDeBuff && !_defeated && (_ritualStart >= 0f || (!_companion && _animator.isInitialized &&
            _animator.GetCurrentAnimatorStateInfo(0).shortNameHash == Summon));

    private void Update()
    {
        UpdateClock();
        if (Retreat != null)
        {
            Retreat.Advance(_owner.IsDarkTimeStopped);
            Vector2 point = Retreat.GroundPosition;
            if ((Vector2)transform.position != point)
            {
                transform.position = new Vector3(point.x, point.y, transform.position.z);
                _body.RefreshOccupancy();
                _body.UpdateAtkRange();
            }
            if (Retreat.Age < DarkMageRetreat.Duration) return;
            EndRetreat();
        }
        if (!CanAct) return;
        if (_wardActive && (!_companion || !_companion.isActiveAndEnabled))
            OnCompanionDied(null);
        bool clockAvailable = _owner.target && InEllipse(_owner.target.transform.position, transform.position, _clockRadii);
        if (_clockAvailable != clockAvailable)
        {
            _clockAvailable = clockAvailable;
            _blackboard.SetFlag(ClockFlag, clockAvailable);
        }
        if (_resummonAt >= 0f && Time.time >= _resummonAt)
        {
            _resummonAt = -1f;
            _blackboard.SetFlag(SummonFlag, true);
        }
        if (_ritualStart >= 0f && Time.time >= _ritualStart + _ritualSeconds)
        {
            _ritualStart = -1f;
            SpawnCompanion();
        }
    }

    /// <summary>仪式循环的首帧，只启动一次十秒计时。</summary>
    public void BeginRitual()
    {
        if (!CanAct || _companion || _ritualStart >= 0f) return;
        _ritualStart = Time.time;
        if (_effects) _effects.ShowRitual(_ritualSeconds);
        if (_visuals && _companionPrefab) _visuals.StartRitual(_ritualSeconds, _companionPrefab);
    }

    /// <summary>法杖完全伸出时释放穿透式黑闪。</summary>
    public void OnStaffBlastFrame()
    {
        if (!CanAct) return;
        Vector2 feet = transform.position;
        Vector2 origin = _muzzle ? (Vector2)_muzzle.position : feet + Vector2.up * 1.2f;
        Vector2 direction = Aim(feet);
        Vector2 end = feet + direction * _flashLength;
        if (_effects) _effects.ShowFlash(origin, direction, _flashLength);
        if (_visuals) _visuals.Flash(origin, direction, _flashLength);
        Collect(Vector2.Min(feet, end) - Vector2.one, Vector2.Max(feet, end) + Vector2.one);
        foreach (var candidate in _candidates)
        {
            if (!Hostile(candidate, out var unit)) continue;
            Vector2 offset = (Vector2)unit.transform.position - feet;
            float distance = Vector2.Dot(offset, direction);
            if (distance < 0 || distance > _flashLength ||
                (offset - direction * distance).sqrMagnitude > _flashHalfWidth * _flashHalfWidth) continue;
            Hit(unit, _flashDamage, _flashSlow);
        }
    }

    /// <summary>挥手动作内的三处连续发射帧各发射一枚单体弹幕。</summary>
    public void OnDarkBoltFrame(int volleyIndex)
    {
        if (!CanAct || !GameObjectPool.Instance || !ResourceManager.Instance) return;
        var prefab = ResourceManager.Instance.GetGameObject(_boltKey);
        if (!prefab) return;
        var bullet = GameObjectPool.Instance.Get(prefab);
        if (!bullet) return;

        var source = bullet.GetComponent<DamageSource>();
        source.damage = MakeDamage(_boltDamage);
        source.target = _owner.target;
        bullet.transform.position = _muzzle ? _muzzle.position : transform.position;
        bullet.transform.right = Aim(transform.position);
        if (_effects) _effects.PlayBoltSound(volleyIndex);
        if (_visuals)
        {
            if (!bullet.TryGetComponent(out DarkMageBoltTrail trail)) trail = bullet.AddComponent<DarkMageBoltTrail>();
            trail.Launch(_visuals, source);
        }
    }

    /// <summary>开启先扩张爆发、再收缩与脉动的停时钟表阵。</summary>
    public void BeginClockSeal()
    {
        if (!CanAct || !_clockStop || _clockStart >= 0f) return;
        _clockBurstPending = true;
        _clockStart = Time.time;
        _nextClockScan = _clockStart + _clockPreparation;
        _clockOrigin = transform.position;
        if (_visuals) _visuals.Clock(_clockOrigin);
        if (_effects && _clockStop)
            _effects.ShowClock(_clockOrigin, _clockRadii, _clockPreparation, _clockStop.buffSustainTime);
    }

    private void UpdateClock()
    {
        if (_clockStart < 0f || !_clockStop) return;

        float now = Time.time;
        float activeStart = _clockStart + _clockPreparation;
        float end = activeStart + _clockStop.buffSustainTime;
        if (now >= end)
        {
            ClearClock();
            return;
        }
        if (now < _nextClockScan) return;

        if (_clockBurstPending)
        {
            _clockBurstPending = false;
            if (_effects) _effects.PlayClockBurst();
        }

        _nextClockScan = now + .075f;
        _clockStop.AbsoluteEnd = end;
        Vector2 radii = _clockRadii * DarkMageClockFootprint.ActiveScale((now - activeStart) / _clockStop.buffSustainTime);
        Collect(_clockOrigin - radii, _clockOrigin + radii);
        _clockInside.Clear();
        foreach (var candidate in _candidates)
        {
            if (!Hostile(candidate, out var unit) || !InEllipse(unit.transform.position, _clockOrigin, radii)) continue;

            _clockInside.Add(unit);
            if (_clockMembers.TryGetValue(unit, out int version) && version == unit.SpawnVersion &&
                unit.TryGetComponent(out DarkMageControlState control) && control.Contains(_clockStop)) continue;
            _clockMembers.Remove(unit);
            if (ApplyStatus(unit, _clockStop))
                _clockMembers[unit] = unit.SpawnVersion;
        }

        _clockDepartures.Clear();
        foreach (var member in _clockMembers)
        {
            if (_clockInside.Contains(member.Key)) continue;
            ReleaseClockUnit(member.Key, member.Value);
            _clockDepartures.Add(member.Key);
        }
        foreach (var unit in _clockDepartures) _clockMembers.Remove(unit);
    }

    private void ClearClock()
    {
        _clockStart = _nextClockScan = -1f;
        foreach (var member in _clockMembers) ReleaseClockUnit(member.Key, member.Value);
        _clockMembers.Clear();
        _clockInside.Clear();
        _clockDepartures.Clear();
    }

    private void ReleaseClockUnit(GameObjectProperty unit, int spawnVersion)
    {
        if (!unit || unit.SpawnVersion != spawnVersion || !_clockStop || !_clockStop.CancelBuff(unit)) return;
        if (unit.TryGetComponent<CharacterHealth>(out var health))
            health.RemoveBuff(_clockStop);
    }

    internal GameObjectProperty FindBeastTarget(Vector2 origin, float guardRadius)
    {
        Vector2 center = transform.position;
        Vector2 bounds = Vector2.one * guardRadius;
        Collect(center - bounds, center + bounds);
        GameObjectProperty nearest = null;
        float distance = float.PositiveInfinity;
        foreach (var candidate in _candidates)
        {
            if (!candidate || !candidate.TryGetComponent(out GameObjectProperty unit) ||
                !IsBeastTarget(unit, guardRadius)) continue;

            float current = ((Vector2)unit.transform.position - origin).sqrMagnitude;
            if (current >= distance) continue;
            nearest = unit;
            distance = current;
        }
        return nearest;
    }

    internal bool IsBeastTarget(GameObjectProperty unit, float guardRadius) =>
        IsHostile(unit) && (unit.transform.position - transform.position).sqrMagnitude <= guardRadius * guardRadius;

    internal void OnBeastClaw(GameObjectProperty beast, GameObjectProperty unit) =>
        Hit(unit, MakeDamage(_clawDamage, beast), null);

    internal void OnBeastHeavy(GameObjectProperty beast, Vector2 center)
    {
        var radii = DarkBarrierBeast.HeavyRadii;
        Collect(center - radii, center + radii);
        Damage damage = MakeDamage(_heavyDamage, beast);
        foreach (var candidate in _candidates)
            if (Hostile(candidate, out var unit) && InEllipse(unit.transform.position, center, radii))
                Hit(unit, damage, null, heavy: true);
    }

    private Vector2 Aim(Vector2 origin)
    {
        if (_owner.target)
        {
            Vector2 delta = (Vector2)_owner.target.transform.position - origin;
            if (delta.sqrMagnitude > .01f) return delta.normalized;
        }
        return _owner.isFacingLeft ? Vector2.left : Vector2.right;
    }

    private void Collect(Vector2 min, Vector2 max)
    {
        _candidates.Clear();
        if (MapCells.Instance)
            MapCells.Instance.CollectOccupiersInBounds(Vector2Int.FloorToInt(min), Vector2Int.CeilToInt(max), _candidates);
        _engineers.Clear();
        TeamCommander.CollectHostileEngineers(_owner.side, _engineers);
        foreach (var engineer in _engineers)
            if (engineer) _candidates.Add(engineer.gameObject);
        if (_owner.target) _candidates.Add(_owner.target);
    }

    private bool Hostile(GameObject candidate, out GameObjectProperty unit)
    {
        unit = null;
        return candidate && candidate.TryGetComponent(out unit) && IsHostile(unit);
    }

    private bool IsHostile(GameObjectProperty unit) =>
        unit.isActiveAndEnabled && !unit.isDead && !unit.isUntargetable && !TeamRules.IsSameAlliance(_owner.side, unit.side);

    private static bool InEllipse(Vector2 point, Vector2 center, Vector2 radii)
    {
        Vector2 d = point - center;
        return new Vector2(d.x / radii.x, d.y / radii.y).sqrMagnitude <= 1f;
    }

    private Damage MakeDamage(float scale, GameObjectProperty attacker = null)
    {
        if (!attacker) attacker = _owner;
        Damage damage = Damage.DefaultDamage;
        damage.source = attacker.gameObject;
        damage.side = attacker.side;
        damage.type = DamageType.magic;
        damage.repel = 0f;
        damage.collideDir = attacker.isFacingLeft ? -1 : 1;
        damage.initialDamage = Mathf.Max(1, Mathf.RoundToInt(attacker.atk * scale));
        return damage;
    }

    private void Hit(GameObjectProperty unit, float scale, DarkMageDebuff status) =>
        Hit(unit, MakeDamage(scale), status);

    private void Hit(GameObjectProperty unit, Damage damage, DarkMageDebuff status, bool heavy = false)
    {
        if (!unit.TryGetComponent<ICollide>(out var receiver)) return;
        damage.target = unit.gameObject;
        var point = (Vector2)unit.transform.position + Vector2.up * (heavy ? .16f : .90f);
        var result = receiver.OnCollide(damage);
        if (_visuals && !result.missed && result.finalDamage > 0)
            _visuals.Impact(point, heavy, status && status == _flashSlow);
        if (!result.missed && !unit.isDead && status) ApplyStatus(unit, status);
    }

    private static bool ApplyStatus(GameObjectProperty unit, DarkMageDebuff status)
    {
        if (!status) return false;
        if (unit.TryGetComponent<CharacterHealth>(out var health)) return health.ApplyBuff(status);
        return unit.TryGetComponent<EngineerController>(out _) && status.ApplyBuff(unit);
    }

    private void OnBossDied(GameObject boss)
    {
        _defeated = true;
        EndRetreat();
        if (_visuals) _visuals.StopEffects();
        ClearCompanion(true);
        ClearClock();
        if (_effects) _effects.Clear();
    }

    private void SpawnCompanion()
    {
        var instance = _companionPrefab && GameObjectPool.Instance ? GameObjectPool.Instance.Get(_companionPrefab.gameObject) : null;
        if (!instance)
        {
            if (_visuals) _visuals.WardEnded();
            _resummonAt = Time.time + _wardBreakWindow;
            return;
        }

        _companion = instance.GetComponent<DarkBarrierBeast>();
        _companionHealth = instance.GetComponent<CharacterHealth>();
        _companion.Bind(_owner, this, _effects);
        if (_visuals) _visuals.Summoned(_companion);
        _companionHealth.SetPercentHp(1f);
        _companionHealth.Died += OnCompanionDied;
        _wardActive = true;
        _health.SetEffectReceiver(_companionHealth);
        _hadUntargetable = _owner.isUntargetable;
        _owner.isUntargetable = true;
        BookProgress.MarkEncountered(CompanionKey);
    }

    private void OnCompanionDied(GameObject companion)
    {
        bool killed = _wardActive && companion && _companion && companion == _companion.gameObject;
        ClearCompanion(false);
        if (killed && !_defeated && !_owner.isDead)
        {
            Retreat = new DarkMageRetreat(_owner);
            _ai.IsInPortalPassage = true;
        }
        if (!_defeated)
            _resummonAt = Time.time + _wardBreakWindow;
    }

    private void EndRetreat()
    {
        if (Retreat == null) return;
        Retreat = null;
        _ai.IsInPortalPassage = false;
        // A knockback registered on the entry side must not pull the mage back after landing.
        _owner.isRepel = _owner.repelInitialized = false;
        if (_visuals) _visuals.ClosePassage();
    }

    private void ClearCompanion(bool release)
    {
        if (!_wardActive) return;
        if (_visuals) _visuals.WardEnded();
        _wardActive = false;
        var companion = _companion;
        _companion = null;
        if (companion) companion.CancelPendingAttack();
        if (_companionHealth) _companionHealth.Died -= OnCompanionDied;
        _companionHealth = null;
        _health.SetEffectReceiver(null);
        _owner.isUntargetable = _hadUntargetable;
        if (release && companion && companion.isActiveAndEnabled && GameObjectPool.Instance) GameObjectPool.Instance.Release(companion.gameObject);
    }
}
