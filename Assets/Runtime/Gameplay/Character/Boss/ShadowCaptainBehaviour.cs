using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 队长的动作优先级、召唤编队与掩护后撤。生命和走位遵循关卡注入的角色属性，
/// 仅统计本次出场仍归该队长指挥的池化护卫。
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(BossBlackboard))]
[RequireComponent(typeof(ArmorBuff), typeof(CourageBuff), typeof(GiantBuff))]
public sealed class ShadowCaptainBehaviour : ShadowOrderBehaviour
{
    [SerializeField, ResourceKey(typeof(GameObject))] private string _guardKey;
    [SerializeField, ResourceKey(typeof(GameObject))] private string _boltKey;
    [SerializeField] private DarkMageEffects _effects;
    [SerializeField] private Transform _muzzle;
    [SerializeField] private Transform _slashPoint;
    [SerializeField] private SpriteRenderer _beam;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _cannonSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _healSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _slashSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _pulseSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _chargeSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _bindSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _reviveSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _summonSoundKey;
    [SerializeField, Min(1f)] private float _summonCooldown = 24f;
    [SerializeField, Min(1f)] private float _healCooldown = 7.5f;
    [SerializeField, Min(1f)] private float _cannonCooldown = 8f;
    [SerializeField, Min(1f)] private float _basicCooldown = 2.1f;
    [SerializeField, Min(1f)] private float _rushedCooldown = 1.15f;
    [SerializeField, Min(1f)] private float _speedMultiplier = 1.35f;
    [SerializeField, Range(0f, 1f)] private float _healingFraction = .3f;
    [SerializeField, Range(.0001f, 1f)] private float _revivalFraction = .005f;

    public const string BossKey = "Shadow Captain";
    // 只修正本体直伤，月刃的两枚投射物与两种范围技在各自结算时只取整一次。
    private int DirectDamage(float power) => Mathf.RoundToInt(Owner.atk * power * .75f);

    private ShadowGuardBehaviour _guardPrefab;
    private DamageSource _boltPrefab;
    private const string Summon = "Summon", Heal = "Heal", Slash = "Slash", Pulse = "Pulse";
    private const string Cannon = "Cannon", Retreat = "Retreat";
    private const float BeamReach = 14f, BeamHalfWidth = .88f, BeamElevation = .8f;
    private const int MaxGuards = 8, LowHealthGuardCap = 6, LowHealthRefillBatch = 2;
    private const float OpeningSummonCooldown = 8f, FirstRefillDelay = 10f;
    private const float RefillRetryDelay = 5f, LowHealthHealCooldown = 12f, GuardRevivalCooldown = 10f;
    private static readonly Vector2 PulseRadii = new Vector2(2.3f, 1.4f);
    private static readonly int[] Lanes = { 0, -2, 2, -1, 1, -3, 3 };
    private static readonly int[] Ranks = { 2, 4, 3, 1, -2, -3, -4 };

    private readonly ShadowGuardBehaviour[] _guards = new ShadowGuardBehaviour[MaxGuards];
    private readonly Vector3[] _landings = new Vector3[6];
    private readonly HashSet<GameObject> _hits = new HashSet<GameObject>(48);
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(8);
    private BossBlackboard _board;
    private Animator _pose;
    private ArmorBuff _armor;
    private CourageBuff _courage;
    private GiantBuff _permanentGiant;
    private int _crescentCount;
    private int _boundCount;
    private float _nextGuardRevival;
    private float _nextWave, _nextHeal, _nextCannon, _lastBasic, _nextStep;
    private float _normalSpeed;
    private bool _sprinting, _reinforced, _stepRequested, _encountered;
    private Vector2 _strike, _beamDirection;
    private Vector3 _stepStart, _stepEnd, _beamTip;
    private float _beamTime = -1f;

    /// <summary>恰好半血维持常态。整数比较避免满级血量放大时的精度损失。</summary>
    public bool LowHealth => Owner && Health.HP > 0 && 2L * Health.HP < Owner.maxHp;
    /// <summary>存活且绑定本队的护卫数。</summary>
    public int GuardCount { get; private set; }
    /// <summary>上一波实际出场数量。</summary>
    public int LastWaveSize { get; private set; }
    /// <summary>累计为护卫恢复的有效生命。</summary>
    public int HealingDone { get; private set; }
    /// <summary>累计释放两种普攻的次数。</summary>
    public int BasicCount { get; private set; }
    /// <summary>已释放的贯穿炮次数。</summary>
    public int CannonCount { get; private set; }
    /// <summary>至少一名六人波护卫仍在本队，手掌牵引与队长身上的法术保持有效。</summary>
    public bool IsBound => _boundCount > 0;
    /// <summary>本次出场累计救回的牵引护卫数。标记只在真实复活时增加。</summary>
    public int RevivalCount { get; private set; }
    /// <summary>消耗以当前生命上限计算，零头向上取整，至少一点。</summary>
    public int RevivalCost => Mathf.Max(1, Mathf.CeilToInt(Owner.maxHp * _revivalFraction));
    /// <summary>暗潮起手锁定的实际判定中心，提供给对应特效。</summary>
    public Vector2 StrikePoint => _strike;

    protected override void Awake()
    {
        base.Awake();
        _board = GetComponent<BossBlackboard>();
        _pose = GetComponent<Animator>();
        _armor = GetComponent<ArmorBuff>();
        _courage = GetComponent<CourageBuff>();
        _permanentGiant = GetComponent<GiantBuff>();
        if (!_permanentGiant) _permanentGiant = gameObject.AddComponent<GiantBuff>();
        _permanentGiant.IsPermanent = true;
        if (!_armor || !_courage)
            Debug.LogError("队长缺少六人增援的护甲、勇气组件，请检查 Shadow Captain 预制体。", this);
        if (string.IsNullOrEmpty(_guardKey) || string.IsNullOrEmpty(_boltKey) ||
            !_effects || !_beam || !_slashPoint || !_muzzle)
            Debug.LogError("队长缺少护卫、墨月斩弹体、发射点或法术表现，请检查 Shadow Captain 预制体。", this);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        // 每次出池只取当前关卡的预载结果，预制体生命周期由 ResourceManager 管理。
        var resources = ResourceManager.Instance;
        var guard = resources && !string.IsNullOrEmpty(_guardKey) ? resources.GetGameObject(_guardKey) : null;
        var bolt = resources && !string.IsNullOrEmpty(_boltKey) ? resources.GetGameObject(_boltKey) : null;
        if (!guard || !guard.TryGetComponent(out _guardPrefab))
            Debug.LogWarning($"队长护卫未预载或组件缺失，请检查资源键 {_guardKey}。", this);
        if (!bolt || !bolt.TryGetComponent(out _boltPrefab))
            Debug.LogWarning($"队长弹体未预载或组件缺失，请检查资源键 {_boltKey}。", this);
        GuardCount = LastWaveSize = HealingDone = BasicCount = CannonCount = 0;
        _boundCount = RevivalCount = _crescentCount = 0;
        _nextGuardRevival = 0f;
        _strike = Vector2.zero;
        _lastBasic = float.NegativeInfinity;
        _nextWave = _nextHeal = _nextStep = 0f;
        _nextCannon = Time.time + 5.8f;
        _sprinting = _reinforced = _stepRequested = _encountered = false;
        _board.SetFlag("CaptainLow", false);
        _board.SetCounter("CaptainGuardCount", 0f);
    }

    protected override void OnDisable()
    {
        Disband();
        _guardPrefab = null;
        _boltPrefab = null;
        base.OnDisable();
    }

    protected override void OnDeath(GameObject unit)
    {
        Disband();
        base.OnDeath(unit);
    }

    /// <summary>移除被击败或提前回收的护卫，不保留可能被下一场战斗复用的引用。</summary>
    internal void Forget(ShadowGuardBehaviour guard)
    {
        for (int i = 0; i < GuardCount; i++)
        {
            if (_guards[i] != guard) continue;
            if (guard.IsBound) _boundCount--;
            _guards[i] = _guards[--GuardCount];
            _guards[GuardCount] = null;
            _board.SetCounter("CaptainGuardCount", GuardCount);
            return;
        }
    }

    /// <summary>仅在本队护卫请求接管致命伤时支付生命成本。这个代价不享受护甲减伤，也不能让队长自尽。</summary>
    internal bool TryPayForRevival(ShadowGuardBehaviour guard)
    {
        if (!isActiveAndEnabled || Owner.isDead || Health.IsReforming || !IsBound ||
            Time.time < _nextGuardRevival || !guard || guard.Captain != this || !guard.IsBound ||
            !TeamRules.IsSameAlliance(Owner.side, guard.Owner.side)) return false;
        int cost = RevivalCost;
        if (Health.HP <= cost) return false;
        Health.SetHp(Health.HP - cost);
        Health.SetHpbar();
        RevivalCount++;
        // 全队共享一次救援冷却：被复活的护卫不会立即再被救回，同帧也不会连续扣血。
        _nextGuardRevival = Time.time + GuardRevivalCooldown;
        PlaySound(_reviveSoundKey, .65f);
        return true;
    }

    protected override bool Decide(GameObjectProperty target, bool inRange)
    {
        RefreshPhase();
        if (!target || !MapCells.Instance) return false;
        if (!_encountered)
        {
            _encountered = true;
            BookProgress.MarkEncountered(BossKey);
        }
        float now = Time.time;
        if (_guardPrefab && now >= _nextWave && PlannedGuardCount() > 0)
        {
            Begin(Summon, 1.2f, 7f / 12f);
            if (_effects)
            {
                _effects.ShowRitual(.78f);
                PlaySound(_summonSoundKey, .68f, priority: 36u, origin: _effects.transform);
            }
            return true;
        }

        if (GuardCount > 0 && now >= _nextStep && !Owner.isRepel && !Owner.RootSpell &&
            (_stepRequested || (target.transform.position - transform.position).sqrMagnitude < 16f))
        {
            _stepRequested = false;
            _nextStep = now + .6f;
            if (TryRetreat(target))
            {
                _nextStep = now + 5.6f;
                for (int i = 0; i < GuardCount; i++) _guards[i].Rally();
                Begin(Retreat, .6f, 0f, false);
                return true;
            }
        }
        if (now >= _nextHeal && NeedsHeal())
        {
            _nextHeal = now + (_reinforced ? LowHealthHealCooldown : _healCooldown);
            Begin(Heal, 1.2f, 7f / 12f);
            return true;
        }
        if (!inRange || Owner.atkRate <= .001f) return false;

        _strike = target.transform.position;
        if (now >= _nextCannon)
        {
            _nextCannon = now + _cannonCooldown;
            Begin(Cannon, 1.4f, 8f / 14f);
            PlaySound(_chargeSoundKey, .57f);
            if (_effects) _effects.ShowImpactCharge(_strike, Vector2.one * BeamHalfWidth, _pose);
            return true;
        }
        float cooldown = LowHealth ? _rushedCooldown : _basicCooldown;
        if (now - _lastBasic < cooldown / Owner.atkRate) return false;
        _lastBasic = now;
        if (BasicCount % 2 == 0)
        {
            _crescentCount = 0;
            Begin(Slash, .8f, .5f);
        }
        else
        {
            Begin(Pulse, 1f, .6f);
            if (_effects) _effects.ShowImpactCharge(_strike, PulseRadii, _pose);
        }
        return true;
    }

    internal override bool InterruptForMovement(bool moving)
    {
        if (_effects) _effects.ClearImpactCharge();
        return base.InterruptForMovement(moving);
    }

    protected override void Advance(float progress)
    {
        RefreshPhase();
        if (CurrentAction == Slash)
        {
            while (_crescentCount < 2 && progress >= (_crescentCount == 0 ? .5f : .75f))
            {
                _crescentCount++;
                FireCrescent();
            }
            return;
        }
        if (CurrentAction != Retreat) return;
        if (Owner.isRepel || Owner.RootSpell || !MapCells.Instance)
        {
            Finish();
            return;
        }
        Vector3 next = Vector3.Lerp(_stepStart, _stepEnd, Mathf.SmoothStep(0f, 1f, progress));
        if (!CanStand(next))
        {
            Finish();
            return;
        }
        if (next == transform.position) return;
        transform.position = next;
        Body.RefreshOccupancy();
        Body.UpdateAtkRange();
        Owner.OnMove?.Invoke();
    }

    protected override void Resolve()
    {
        switch (CurrentAction)
        {
            case Summon:
                CallGuards();
                return;
            case Heal:
                PlaySound(_healSoundKey, .78f);
                for (int i = 0; i < GuardCount; i++)
                {
                    HealingDone += _guards[i].Restore(_healingFraction);
                    if (_reinforced) _guards[i].GrowPermanently(_permanentGiant);
                }
                return;
            case Slash:
                BasicCount++;
                break;
            case Pulse:
                BasicCount++;
                PlaySound(_pulseSoundKey, .8f);
                if (_effects) _effects.ClearImpactCharge();
                ResolveArea(false);
                break;
            case Cannon:
                CannonCount++;
                if (_effects) _effects.ClearImpactCharge();
                FireCannon();
                ResolveArea(true);
                break;
        }
        Owner.OnAtt?.Invoke();
    }

    /// <summary>只切换基础移速，保留框架叠加的全局、增益及减速倍率。每次出场只进入一次限量补员阶段，保留现有冷却。</summary>
    private void RefreshPhase()
    {
        bool low = LowHealth;
        if (_sprinting == low) return;
        _sprinting = low;
        _board.SetFlag("CaptainLow", low);
        if (low)
        {
            _normalSpeed = ((GameObjectPropertyData)Owner.ExtractData()).moveSpeed;
            Owner.moveSpeed = _normalSpeed * _speedMultiplier;
            if (!_reinforced)
            {
                _reinforced = true;
                _nextWave = Mathf.Max(_nextWave, Time.time + FirstRefillDelay);
                _nextGuardRevival = Time.time + GuardRevivalCooldown;
                while (GuardCount > LowHealthGuardCap)
                {
                    var excess = _guards[GuardCount - 1];
                    Forget(excess);
                    if (GameObjectPool.Instance) GameObjectPool.Instance.Release(excess.gameObject);
                }
                if (GuardCount > 0)
                {
                    ApplyReinforcement(Health);
                    for (int i = 0; i < GuardCount; i++)
                    {
                        _guards[i].Bind();
                        _boundCount++;
                    }
                    PlaySound(_bindSoundKey, .6f);
                }
            }
        }
        else Owner.moveSpeed = _normalSpeed;
    }

    private bool NeedsHeal()
    {
        for (int i = 0; i < GuardCount; i++) if (_guards[i].Wounded) return true;
        return false;
    }

    private int PlannedGuardCount() => _reinforced
        ? Mathf.Clamp(LowHealthGuardCap - GuardCount, 0, LowHealthRefillBatch)
        : GuardCount <= MaxGuards - 4 ? 4 : 0;

    private void CallGuards()
    {
        // 掉进半血可能发生在旧召唤动作的前摇，接触帧也须重新遵守阶段冷却。
        if (Time.time < _nextWave) return;
        int count = PlannedGuardCount();
        LastWaveSize = 0;
        if (count == 0) return;
        _nextWave = Time.time + (_reinforced ? RefillRetryDelay : 1f);
        if (!_guardPrefab || !GameObjectPool.Instance || !MapCells.Instance || !PlanWave(count)) return;

        int initial = GuardCount;
        for (int i = 0; i < count; i++)
        {
            var obj = GameObjectPool.Instance.Get(_guardPrefab.gameObject);
            if (!obj) break;
            var guard = obj.GetComponent<ShadowGuardBehaviour>();
            guard.Deploy(this, _landings[i], i);
            _guards[GuardCount++] = guard;
        }
        LastWaveSize = GuardCount - initial;
        _board.SetCounter("CaptainGuardCount", GuardCount);
        if (LastWaveSize == 0) return;
        if (_reinforced)
        {
            if (_boundCount == 0) ApplyReinforcement(Health);
            for (int i = initial; i < GuardCount; i++)
            {
                _guards[i].Bind();
                _boundCount++;
            }
            PlaySound(_bindSoundKey, .6f);
        }
        BookProgress.MarkEncountered(ShadowGuardBehaviour.GuardKey);
        _nextWave = Time.time + (_reinforced ? _summonCooldown : OpeningSummonCooldown);
        _stepRequested = true;
        _nextStep = 0f;
    }

    /// <summary>队长是整波的状态来源。护甲与勇气沿用原状态的层数、数值和独立到期时间。</summary>
    internal void ApplyReinforcement(CharacterHealth recipient)
    {
        Damage source = Damage.DefaultDamage;
        source.source = gameObject;
        source.side = Owner.side;
        source.target = recipient.gameObject;
        for (int i = 0; i < 2; i++) recipient.ApplyBuff(_armor, source);
        for (int i = 0; i < 3; i++) recipient.ApplyBuff(_courage, source);
    }

    /// <summary>先尝试敌方方向的错列阵线，再向两侧和后侧寻找空位。没有足够空格时整波延后。</summary>
    private bool PlanWave(int count)
    {
        var grid = MapCells.Instance;
        Vector2Int cell = Vector2Int.FloorToInt(transform.position);
        int sign = Owner.isFacingLeft ? -1 : 1;
        int placed = 0;
        for (int i = 0; i < Ranks.Length; i++)
        {
            for (int j = 0; j < Lanes.Length; j++)
            {
                // 先在前两排各预留三人，避免全部挡在同一纵线上。
                if (i < 2 && j >= 3) break;
                int lane = Lanes[j];
                int rank = i < 2 && j > 0 ? Ranks[1 - i] : Ranks[i];
                int x = cell.x + sign * rank;
                var at = new Vector2Int(x, cell.y + lane);
                if (!grid.IsInRange(at.x, at.y) || grid.IsUse(at)) continue;
                _landings[placed++] = new Vector3(at.x + .5f, at.y + .5f, transform.position.z);
                if (placed == count) return true;
            }
        }
        return false;
    }

    /// <summary>最近的前排队员提供掩护。在其背后寻找后撤线路，逐段检查地图边界和通行代价。</summary>
    private bool TryRetreat(GameObjectProperty enemy)
    {
        _stepStart = transform.position;
        float sign = Owner.isFacingLeft ? -1f : 1f;
        float nearest = float.MaxValue;
        float y = _stepStart.y;
        for (int i = 0; i < GuardCount; i++)
        {
            Vector3 guard = _guards[i].transform.position;
            float front = (guard.x - _stepStart.x) * sign;
            if (front < -.8f || front > (enemy.transform.position.x - _stepStart.x) * sign + 2f) continue;
            float delta = Mathf.Abs(guard.y - _stepStart.y);
            if (delta >= nearest) continue;
            y = guard.y;
            nearest = delta;
        }
        float stride = Mathf.Clamp(Owner.moveSpeed * .8f, 0f, 2.55f);
        if (stride < .2f) return false;
        float offset = Mathf.Clamp(y - _stepStart.y, -1f, 1f);
        for (int side = 0; side < 3; side++)
        {
            var move = new Vector3(-sign * stride, side == 0 ? offset : side == 1 ? 1f : -1f, 0f);
            for (int n = 1; n <= 6; n++)
            {
                var next = _stepStart + move * (n / 6f);
                if (!CanStand(next)) break;
                if (n != 6) continue;
                _stepEnd = next;
                return true;
            }
        }
        return false;
    }

    private bool CanStand(Vector3 point)
    {
        var map = MapCells.Instance;
        if (!map || map.ClampToMap(point, Owner.occupySpace) != point) return false;
        RectInt footprint = CharacterBase.OccupiedCells(Owner.occupySpace, point);
        foreach (var cell in footprint.allPositionsWithin)
            if (!map.IsInRange(cell.x, cell.y) || map.IsPathBlocked(cell, gameObject)) return false;
        return true;
    }

    private Vector3 Muzzle() => _muzzle ? _muzzle.position : transform.TransformPoint(1.755f, 3.135f, 0f);

    private Vector2 BeamOrigin() => (Vector2)Muzzle() - Vector2.up * BeamElevation;

    /// <summary>以释放时的手掌和起手锁定的地面点定向，允许击退打断站位，不追踪已闪开的目标。</summary>
    private void FireCannon()
    {
        _beamDirection = (_strike - BeamOrigin()).normalized;
        if (_beamDirection.sqrMagnitude < .1f)
            _beamDirection = Owner.isFacingLeft ? Vector2.left : Vector2.right;
        _beamTip = Muzzle() + (Vector3)_beamDirection * BeamReach;
        _beamTime = Time.time;
        PlaySound(_cannonSoundKey, .86f);
    }

    /// <summary>只负责光束表现。受击会挤压父节点，先将整段世界坐标投回局部再定向，
    /// 保证斜射时近端贴掌、远端固定，伤害仍仅在接触帧结算一次。</summary>
    private void LateUpdate()
    {
        if (Owner && !Owner.isDead) RefreshPhase();
        if (_beamTime < 0f || !_beam || !_beam.sprite) return;
        float t = (Time.time - _beamTime) / .39f;
        if (t >= 1f)
        {
            _beam.enabled = false;
            _beamTime = -1f;
            return;
        }

        Transform bar = _beam.transform, parent = bar.parent;
        Vector3 origin = Muzzle();
        Vector3 line = parent.InverseTransformVector(_beamTip - origin);
        float length = line.magnitude;
        if (length < .001f) return;
        Vector3 localAxis = line / length;
        Vector3 normal = new Vector3(-localAxis.y, localAxis.x, 0f);
        float widthScale = Mathf.Max(.001f, parent.TransformVector(normal).magnitude);
        float stretch = Mathf.Lerp(.68f, 1f, t * 12f);
        Vector3 size = _beam.sprite.bounds.size;
        // 原图近端有约 1% 透明留白，沿光束方向反向补齐。
        bar.localPosition = parent.InverseTransformPoint(origin) + line * (.49f * stretch);
        bar.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(localAxis.y, localAxis.x) * Mathf.Rad2Deg);
        bar.localScale = new Vector3(length * stretch / size.x, Mathf.Lerp(2.3f, .62f, t) / (size.y * widthScale), 1f);
        _beam.color = new Color(1f, 1f, 1f, 1f - t * t);
        if (!_beam.enabled) _beam.enabled = true;
    }

    private void FireCrescent()
    {
        PlaySound(_slashSoundKey, .75f);
        if (!_boltPrefab || !GameObjectPool.Instance || !TryImpactTarget(out var enemy)) return;
        var obj = GameObjectPool.Instance.Get(_boltPrefab.gameObject);
        if (!obj) return;
        Damage hit = Damage.DefaultDamage;
        hit.source = gameObject;
        hit.side = Owner.side;
        hit.initialDamage = DirectDamage(1f);
        hit.engineeringDamage = Owner.EngineeringDamage;
        hit.collideDir = Owner.isFacingLeft ? -1 : 1;
        var source = obj.GetComponent<DamageSource>();
        source.damage = hit;
        source.target = enemy.gameObject;
        obj.transform.position = _slashPoint ? _slashPoint.position : transform.TransformPoint(2.205f, 3.315f, 0f);
        obj.transform.right = (enemy.transform.position - obj.transform.position).normalized;
        if (obj.TryGetComponent(out DarkMageSpiralBolt flight)) flight.Launch(source.target, 0);
    }

    /// <summary>暗潮按锁定落点的椭圆结算，黑掌按起手时锁定的直线贯穿。
    /// 同一对象即使占据多个格也只会进入一次候选集。</summary>
    private void ResolveArea(bool beam)
    {
        Vector2 start = beam ? BeamOrigin() : (Vector2)transform.position;
        Vector2 end = start + _beamDirection * BeamReach;
        Vector2 min = beam ? Vector2.Min(start, end) - Vector2.one : _strike - PulseRadii;
        Vector2 max = beam ? Vector2.Max(start, end) + Vector2.one : _strike + PulseRadii;
        CageEnvoyEncounter.CollectUnits(Owner.side, min, max, _hits, _engineers);
        if (Owner.target) _hits.Add(Owner.target);
        int damage = DirectDamage(beam ? 1.65f : .74f);
        foreach (var go in _hits)
        {
            if (!CageEnvoyEncounter.TryGetHostile(Owner.side, go, out var victim, true)) continue;
            Vector2 feet = victim.transform.position;
            if (beam)
            {
                float along = Vector2.Dot(feet - start, _beamDirection);
                if (along < 0f || along > BeamReach ||
                    (feet - start - _beamDirection * along).sqrMagnitude > BeamHalfWidth * BeamHalfWidth) continue;
            }
            else if (((feet - _strike) / PulseRadii).sqrMagnitude > 1f) continue;
            CageEnvoyEncounter.Hit(Owner, victim, damage, DamageType.magic);
            // 反击可能同步结束本轮生命，提前退出已由归池流程清空的候选集。
            if (!isActiveAndEnabled || Owner.isDead) return;
        }
        _hits.Clear();
        _engineers.Clear();
    }

    private void Disband()
    {
        _boundCount = 0;
        if (_sprinting) Owner.moveSpeed = _normalSpeed;
        _sprinting = false;
        _beamTime = -1f;
        if (_beam) _beam.enabled = false;
        if (_effects) _effects.Clear();
        while (GuardCount > 0)
        {
            var guard = _guards[--GuardCount];
            _guards[GuardCount] = null;
            if (guard && guard.Captain == this && GameObjectPool.Instance)
                GameObjectPool.Instance.Release(guard.gameObject);
        }
        _board.SetCounter("CaptainGuardCount", 0);
        _board.SetFlag("CaptainLow", false);
        _hits.Clear();
        _engineers.Clear();
    }
}
