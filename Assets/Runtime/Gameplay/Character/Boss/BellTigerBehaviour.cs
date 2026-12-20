using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 猫族首领寅三。沿用近战角色的寻敌、路径、占格和单体接触帧，
/// 抱钟扑砸与寅时七响复用战斗场景的空间查询、生命结算、减益及复活链。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BossBlackboard), typeof(UnitFreezeLock))]
[RequireComponent(typeof(AngerBuff), typeof(TransientAshBuff), typeof(FalseLifeBuff))]
[RequireComponent(typeof(ThunderstormParalysisDebuff), typeof(PreciseBuff), typeof(FearDebuff))]
public sealed class BellTigerBehaviour : ShadowOrderBehaviour
{
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _palmSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _kickSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _elbowSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _slamSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _chimeSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _breathSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _doomSoundKey;
    [SerializeField] private SpriteRenderer _shock, _warning, _spark, _shadow;
    [SerializeField, Min(.6f)] private float _openingInterval = 1.25f;
    [SerializeField, Min(.6f)] private float _finalInterval = .74f;
    [SerializeField, Min(5f)] private float _leapCooldown = 14f;
    [SerializeField, Min(5f)] private float _chimeCooldown = 15f;
    [SerializeField, Min(10f)] private float _breathCooldown = 24f;
    [SerializeField, Min(1f)] private float _roarCooldown = 20f;
    [SerializeField, Range(0f, 1f)] private float _openingPower = .5f;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _roarSoundKey;
    [SerializeField] private AngerBuff _rageSource;
    [SerializeField] private AngerBuff _roarAnger;
    [SerializeField] private GiantBuff _roarGiant;
    [SerializeField, Min(.1f)] private float _victimStun = 2.4f;
    [SerializeField, Range(.05f, 1f)] private float _impactPower = .65f;

    public const string BossKey = "Bell Tiger";
    private const string Palm = "Palm", Kick = "Kick", Elbow = "Elbow";
    private const string Leap = "Leap", Chime = "Chime", Breath = "Breath", Stun = "Stun";
    private const string Roar = "Roar";
    private const float RoarDuration = 1.6f, RoarContact = 5f / 16f;
    private const float Landing = 10f / 14f, ChimeDuration = 4.2f;
    private static readonly int LeapPose = Animator.StringToHash(Leap);
    private static readonly Vector2 SlamRadii = new Vector2(4.8f, 3.35f);
    private static readonly Vector2 ChimeRadii = new Vector2(7.6f, 5f);

    private readonly HashSet<GameObject> _hits = new HashSet<GameObject>(64);
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(8);
    private BossBlackboard _board;
    private Animator _pose;
    private const float StrikeDuration = .8f / 1.35f;
    private static readonly int StrikeRateParam = Animator.StringToHash("TigerStrikeRate");
    private PreciseBuff _precision;
    private TransientAshBuff _ash;
    private FalseLifeBuff _karma;
    private FearDebuff _karmaFear;
    private GameObjectProperty _executionTarget;
    private ThunderstormParalysisDebuff _stun;
    private BellTigerTenacity _tenacity;
    private Vector3 _takeoff, _landing, _foot;
    private Vector2 _waveCenter, _waveRadii;
    private float _lastBasic, _nextLeap, _nextChime, _nextBreath, _nextRoar, _recoverAt;
    private float _waveAt, _sparkAt;
    private int _pulses;
    private bool _jumping, _encountered;

    /// <summary>以当前最大生命为分母。恰好 65% 仍不能施放寅时已到。</summary>
    public bool ChimeReady => Owner && Health.HP > 0 && 100L * Health.HP < 65L * Owner.maxHp;
    /// <summary>本次出场已跨过三成生命线。回气增加生命不会撤除愤怒。</summary>
    public bool Enraged { get; private set; }
    /// <summary>从扑砸接触地面起强制休整三秒，不受减益时间修正。</summary>
    public bool SelfStunned => Health && !Owner.isDead && Time.time < _recoverAt;
    /// <summary>按当前生命线性缩短出手间隔，同时受游戏原有攻速修正。</summary>
    public float BasicCooldown => _openingInterval / (HealthStrikeRate * Mathf.Max(.01f, BasicRate()));

    private float HealthStrikeRate
    {
        get
        {
            float oldInterval = Mathf.Lerp(_finalInterval, _openingInterval, Health.GetHpPercent());
            return Mathf.Max(.01f, 1f + 2f * (_openingInterval / Mathf.Max(.01f, oldInterval) - 1f));
        }
    }

    // 三成生命时系统自动重伤会扣 10% 攻速，三式仅抵消这项被动惩罚。
    // 明确施加的重伤、寒冷、时停及攻速环等仍由原倍率公式结算。
    private float BasicRate()
    {
        if (100L * Health.HP > 30L * Owner.maxHp || Owner.WoundAttack <= 0f) return Owner.atkRate;
        foreach (var effect in Owner.currentDebuff)
            if (effect is HeavyWoundDebuff) return Owner.atkRate;
        return Owner.AttackRateWithBonus(Mathf.Min(.1f, Owner.WoundAttack));
    }
    /// <summary>严格低于当前最大生命的六成才解锁。等待行为结束、冷却和有效战斗目标后再起势。</summary>
    public bool RoarReady => Owner && Health && Health.HP > 0 && !Owner.isDead &&
        100L * Health.HP < 60L * Owner.maxHp && Time.time >= _nextRoar;
    /// <summary>本次出场中已经到达发声帧的怒吼次数，独立于寅时七响。</summary>
    public int RoarCount { get; private set; }
    public int PalmCount { get; private set; }
    public int KickCount { get; private set; }
    public int ElbowCount { get; private set; }
    public int LeapCount { get; private set; }
    public int ChimeCount { get; private set; }
    public int WaveCount { get; private set; }
    public int BreathCount { get; private set; }
    public int ExecutionCount { get; private set; }

    protected override void Awake()
    {
        base.Awake();
        _board = GetComponent<BossBlackboard>();
        _pose = GetComponent<Animator>();
        _precision = GetComponent<PreciseBuff>();
        _precision.SetDuration(6f);
        // 精准由框架逐层计时。只在实例创建时预备层管理器，避免第一次出掌时临时挂件。
        if (!TryGetComponent<PreciseState>(out _))
            gameObject.AddComponent<PreciseState>().enabled = false;
        // 两种愤怒分别按源实例结算，保留残血永久层。首次创建时预热层管理器。
        if (!_rageSource || !_roarAnger || _roarAnger == _rageSource || !_roarGiant)
            Debug.LogError("寅三缺少独立的残血愤怒、怒吼愤怒或巨化来源，请检查 Bell Tiger 预制体。", this);
        if (!TryGetComponent<AngerState>(out _))
            gameObject.AddComponent<AngerState>().enabled = false;
        if (!TryGetComponent<GiantState>(out _))
            gameObject.AddComponent<GiantState>().enabled = false;
        _ash = GetComponent<TransientAshBuff>();
        _karma = GetComponent<FalseLifeBuff>();
        _karmaFear = GetComponent<FearDebuff>();
        if (_karmaFear) _karmaFear.SetDuration(4f);
        _stun = GetComponent<ThunderstormParalysisDebuff>();
        _tenacity = new BellTigerTenacity(Owner, Health, GetComponent<UnitFreezeLock>());
        if (_rageSource)
        {
            _rageSource.IsPermanent = true;
            _rageSource.SetDuration(float.PositiveInfinity);
        }
        // 怒吼每次叠加的两种强化保留至退场。愤怒按 Duration 计时，巨化读取永久标记。
        if (_roarAnger)
        {
            _roarAnger.IsPermanent = true;
            _roarAnger.SetDuration(float.PositiveInfinity);
        }
        if (_roarGiant)
            _roarGiant.IsPermanent = true;
        _stun.SetDuration(_victimStun);
        if (!_shock || !_warning || !_spark || !_shadow)
            Debug.LogError("寅三缺少钟波、落点、地影或发力特效，请检查 Bell Tiger 的渲染器引用。", this);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _lastBasic = _recoverAt = _waveAt = _sparkAt = float.NegativeInfinity;
        _nextLeap = Time.time + 5.6f;
        _nextChime = _nextRoar = 0f;
        RoarCount = 0;
        _nextBreath = Time.time + 10f;
        _pulses = PalmCount = KickCount = ElbowCount = 0;
        LeapCount = ChimeCount = WaveCount = BreathCount = ExecutionCount = 0;
        Enraged = _encountered = _jumping = false;
        _board.SetFlag("TigerRage", false);
        _board.SetCounter("TigerWaves", 0f);
        _tenacity.Enable();
        FalseLifeState.Triggered += FearAfterKarma;
        HideEffects();
    }

    protected override void OnDisable()
    {
        ResetEncounter();
        base.OnDisable();
    }

    protected override void OnDeath(GameObject unit)
    {
        ResetEncounter();
        base.OnDeath(unit);
    }

    /// <summary>状态计时不依赖被冻结的 CharacterAI。战斗决策仍只由 CharacterAI 调度。</summary>
    private void LateUpdate()
    {
        if (!Owner || Owner.isDead) return;
        CheckRage();
        _tenacity.Tick();
        RenderEffects();
    }

    /// <summary>统计目标身上所有来源仍持有的妄业层，使用原状态计数，假死消耗层数时立即归零。</summary>
    public int GetKarma(GameObject target)
    {
        if (!target || !target.TryGetComponent(out FalseLifeState state) ||
            !target.TryGetComponent(out GameObjectProperty unit)) return 0;
        int count = 0;
        foreach (var buff in unit.currentBuff)
            if (buff is FalseLifeBuff source && source) count += state.CountLayers(source);
        return count;
    }

    protected override bool Decide(GameObjectProperty target, bool inRange)
    {
        CheckRage();
        float now = Time.time;
        if (SelfStunned)
        {
            Begin(Stun, _recoverAt - now, 0f, false, true);
            return true;
        }
        if (!target || !MapCells.Instance) return false;
        if (!_encountered)
        {
            _encountered = true;
            BookProgress.MarkEncountered(BossKey);
        }
        Vector2 delta = target.transform.position - transform.position;
        if (RoarReady && _roarGiant && _roarAnger && _roarAnger != _rageSource)
        {
            _nextRoar = now + _roarCooldown;
            Begin(Roar, RoarDuration, RoarContact);
            return true;
        }
        if (ChimeReady && now >= _nextChime && (delta / ChimeRadii).sqrMagnitude <= 1f)
        {
            _pulses = 0;
            _nextChime = now + _chimeCooldown;
            ChimeCount++;
            Begin(Chime, ChimeDuration, 0f, false);
            return true;
        }
        if (now >= _nextBreath && Health.HP < Owner.maxHp)
        {
            _nextBreath = now + _breathCooldown;
            Begin(Breath, 1.4f, 9f / 14f);
            return true;
        }
        if (now >= _nextLeap && !Owner.isRepel && !Owner.RootSpell && delta.sqrMagnitude <= 64f)
        {
            _nextLeap = now + _leapCooldown;
            PrepareLanding(target);
            Begin(Leap, 1.4f, Landing);
            return true;
        }

        if (!inRange || BasicRate() <= .001f || now - _lastBasic < BasicCooldown) return false;
        _lastBasic = now;
        int strike = (PalmCount + KickCount + ElbowCount) % 3;
        float strikeRate = HealthStrikeRate;
        if (_pose && _pose.runtimeAnimatorController) _pose.SetFloat(StrikeRateParam, strikeRate);
        Begin(strike == 0 ? Palm : strike == 1 ? Kick : Elbow, StrikeDuration / strikeRate, strike == 1 ? 5f / 8f : .5f);
        return true;
    }

    internal override bool InterruptForMovement(bool moving)
    {
        if (SelfStunned) return false;
        if (_jumping)
        {
            _jumping = false;
            transform.position = _foot;
            Body.RefreshOccupancy();
            if (_warning) _warning.enabled = false;
        }
        return base.InterruptForMovement(moving);
    }

    protected override void Advance(float progress)
    {
        if (CurrentAction == Leap && _jumping)
        {
            float t = Mathf.InverseLerp(3f / 14f, Landing, progress);
            _foot = Vector3.Lerp(_takeoff, _landing, Mathf.SmoothStep(0f, 1f, t));
            Vector3 next = _foot + Vector3.up * (2.35f * (4f * t * (1f - t)));
            if (MapCells.Instance) next = MapCells.Instance.ClampToMap(next, Owner.occupySpace);
            if (next != transform.position)
            {
                transform.position = next;
                Body.RefreshOccupancy();
                Body.UpdateAtkRange();
            }
            if (_warning) Place(_warning, _landing, SlamRadii, .34f + .56f * t);
        }
        else if (CurrentAction == Chime)
        {
            // 42 帧整段动画，从第 3 帧起每 6 帧落槌一次。低帧率时补发跨过的接触点。
            while (_pulses < 7 && progress * ChimeDuration + .0001f >= .3f + .6f * _pulses)
            {
                _pulses++;
                WaveCount++;
                _board.SetCounter("TigerWaves", WaveCount);
                PlaySound(_chimeSoundKey, .72f);
                Pulse(ChimeRadii, false);
                if (!isActiveAndEnabled || Owner.isDead) break;
            }
        }
    }

    protected override void Resolve()
    {
        if (CurrentAction == Roar)
        {
            ResolveRoar();
            return;
        }
        if (CurrentAction == Breath)
        {
            if (Health.ApplyBuff(_ash))
            {
                BreathCount++;
                PlaySound(_breathSoundKey, .8f);
            }
            return;
        }
        if (CurrentAction == Leap)
        {
            _jumping = false;
            if (_warning) _warning.enabled = false;
            LeapCount++;
            _recoverAt = Time.time + 3f;
            PlaySound(_slamSoundKey, .93f);
            Pulse(SlamRadii, true);
            return;
        }
        string soundKey;
        switch (CurrentAction)
        {
            case Palm: PalmCount++; soundKey = _palmSoundKey; break;
            case Kick: KickCount++; soundKey = _kickSoundKey; break;
            case Elbow: ElbowCount++; soundKey = _elbowSoundKey; break;
            default: return;
        }
        // 三式只在出手帧获得一层；即使目标刚离开，已完成的出招仍计入精准。
        // 未出手就死亡、取消或被回收时不走此处，其他技能也不触发。
        Health.ApplyBuff(_precision);
        PlaySound(soundKey, .78f);
        if (!TryImpactTarget(out var enemy)) return;
        _sparkAt = Time.time;
        if (_spark) Place(_spark, enemy.transform.position + Vector3.up * .86f, Vector2.one * .64f, 1f);
        int power = Mathf.RoundToInt(Owner.atk * _openingPower);
        CageEnvoyEncounter.Hit(Owner, enemy, power, DamageType.normal, repel: 1.5f);
        if (Owner && !Owner.isDead) Owner.OnAtt?.Invoke();
    }

    /// <summary>发声帧只结算一次自我强化。借用钟波渲染器，独立于七响的伤害和妄业判定。</summary>
    private void ResolveRoar()
    {
        RoarCount++;
        Health.ApplyBuff(_roarAnger);
        Health.ApplyBuff(_roarGiant);
        PlaySound(_roarSoundKey, .94f);
        _waveCenter = transform.TransformPoint(-1.17f, 1.94f, 0f);
        _waveRadii = new Vector2(3.85f, 2.75f);
        _waveAt = Time.time;
    }

    /// <summary>以目标的近侧为空降点。按完整占地沿来路寻找可落脚的最近位置，施法后不再追踪。</summary>
    private void PrepareLanding(GameObjectProperty target)
    {
        _foot = _takeoff = _landing = transform.position;
        _jumping = true;
        var map = MapCells.Instance;
        Vector3 destination = target.transform.position;
        destination.x += (Owner.isFacingLeft ? 1f : -1f) * .5f * (Owner.occupySpace.x + target.occupySpace.x);
        destination = map.ClampToMap(destination, Owner.occupySpace);
        for (int i = 0; i <= 16; i++)
        {
            Vector3 candidate = Vector3.Lerp(destination, _takeoff, i / 16f);
            bool blocked = false;
            foreach (var cell in CharacterBase.OccupiedCells(Owner.occupySpace, candidate).allPositionsWithin)
                if (!map.IsInRange(cell.x, cell.y) || map.IsPathBlocked(cell, gameObject))
                {
                    blocked = true;
                    break;
                }
            if (blocked) continue;
            _landing = candidate;
            break;
        }
    }

    /// <summary>按实际落脚点和每次敲响时的位置，分别结算一次椭圆内的敌方单位。</summary>
    private void Pulse(Vector2 radii, bool impact)
    {
        _waveCenter = transform.position;
        _waveRadii = radii;
        // 跃砸保留落地点冲击环，七响的魔法声纹由独立表现层按实际响数播放。
        _waveAt = impact ? Time.time : float.NegativeInfinity;
        CageEnvoyEncounter.CollectUnits(Owner.side, _waveCenter - radii, _waveCenter + radii, _hits, _engineers);
        if (Owner.target) _hits.Add(Owner.target);
        int priorExecutions = ExecutionCount;
        foreach (var obj in _hits)
        {
            if (!CageEnvoyEncounter.TryGetHostile(Owner.side, obj, out var target) ||
                (((Vector2)target.transform.position - _waveCenter) / radii).sqrMagnitude > 1f ||
                !obj.TryGetComponent(out CharacterHealth health)) continue;
            if (impact)
            {
                bool stunned = health.ApplyBuff(_stun);
                CageEnvoyEncounter.Hit(Owner, target, Mathf.RoundToInt(Owner.atk * _impactPower), DamageType.magic,
                    repel: 2.25f, advanceRepelDuringStun: stunned);
            }
            else Mark(target, health);
            if (!isActiveAndEnabled || Owner.isDead) return;
        }
        _hits.Clear();
        _engineers.Clear();
        if (ExecutionCount != priorExecutions) PlaySound(_doomSoundKey, .88f);
    }

    /// <summary>先经生命入口叠妄业，再按真实浮点质量严格比较。处决沿用锦标赛的致命伤害和假死接管，
    /// 不强改生命，也不在假死持续期间重复处决同一单位。</summary>
    private void Mark(GameObjectProperty target, CharacterHealth health)
    {
        if (!health.ApplyBuff(_karma) || !target.TryGetComponent(out Rigidbody2D body) ||
            !target.TryGetComponent(out FalseLifeState state) || state.HasRevivedOnce ||
            GetKarma(target.gameObject) <= body.mass * 3f) return;
        int lethal = (int)System.Math.Min(int.MaxValue / 4, 10L * target.maxHp);
        _executionTarget = target;
        try { CageEnvoyEncounter.Hit(Owner, target, lethal, DamageType.normal); }
        finally { _executionTarget = null; }
        if (state && state.HasRevivedOnce) ExecutionCount++;
    }

    internal bool IsChimeExecution(GameObjectProperty target) => _executionTarget && _executionTarget == target;

    private void FearAfterKarma(CharacterHealth recipient, GameObjectProperty target)
    {
        if (!_karmaFear || !isActiveAndEnabled || !Owner || Owner.isDead ||
            !recipient || !target || target.isDead || TeamRules.IsSameAlliance(Owner.side, target.side)) return;
        Damage status = Damage.DefaultDamage;
        status.source = gameObject;
        status.side = Owner.side;
        status.target = target.gameObject;
        recipient.ApplyBuff(_karmaFear, status);
    }

    private void CheckRage()
    {
        if (Enraged || Health.HP <= 0 || 100L * Health.HP >= 30L * Owner.maxHp) return;
        if (!Health.ApplyBuff(_rageSource)) return;
        Enraged = true;
        _board.SetFlag("TigerRage", true);
        _tenacity.Enrage();
    }

    /// <summary>仅腾空的第 3 至 9 帧没有烘焙墨影。按实际显示帧切换，地面轨迹不跟随腾空高度。</summary>
    private void RenderShadow()
    {
        if (!_shadow) return;
        if (_jumping)
        {
            var pose = _pose.GetCurrentAnimatorStateInfo(0);
            if (pose.shortNameHash == LeapPose && pose.normalizedTime >= 3f / 14f && pose.normalizedTime < Landing)
            {
                float rise = Mathf.Clamp01((transform.position.y - _foot.y) / 2.35f);
                var radii = new Vector2(1.24f, .235f) * Mathf.Lerp(1f, .74f, rise);
                Place(_shadow, _foot, radii, 1f - .36f * rise);
                return;
            }
        }
        if (_shadow.enabled) _shadow.enabled = false;
    }

    private void RenderEffects()
    {
        RenderShadow();
        float t = (Time.time - _waveAt) / .52f;
        if (_shock && t < 1f)
        {
            float size = Mathf.Lerp(.16f, 1f, 1f - (1f - t) * (1f - t));
            Place(_shock, _waveCenter, _waveRadii * size, 1f - t * t);
        }
        else if (_shock && _shock.enabled) _shock.enabled = false;
        float flash = (Time.time - _sparkAt) / .16f;
        if (_spark && _spark.enabled)
        {
            if (flash >= 1f) _spark.enabled = false;
            else _spark.color = new Color(1f, 1f, 1f, 1f - flash * flash);
        }
    }

    private static void Place(SpriteRenderer renderer, Vector2 center, Vector2 radii, float alpha)
    {
        if (!renderer.sprite) return;
        var anchor = renderer.transform;
        var scale = anchor.parent.lossyScale;
        var size = renderer.sprite.bounds.size;
        anchor.position = center;
        anchor.localScale = new Vector3(2f * radii.x / (size.x * scale.x), 2f * radii.y / (size.y * scale.y), 1f);
        renderer.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        if (!renderer.enabled) renderer.enabled = true;
    }

    private void HideEffects()
    {
        if (_warning) _warning.enabled = false;
        if (_shadow) _shadow.enabled = false;
        if (_shock) _shock.enabled = false;
        if (_spark) _spark.enabled = false;
    }

    private void ResetEncounter()
    {
        _tenacity.Disable();
        FalseLifeState.Triggered -= FearAfterKarma;
        _hits.Clear();
        _engineers.Clear();
        _jumping = false;
        _nextRoar = 0f;
        RoarCount = 0;
        _waveAt = _sparkAt = _recoverAt = float.NegativeInfinity;
        HideEffects();
    }
}
