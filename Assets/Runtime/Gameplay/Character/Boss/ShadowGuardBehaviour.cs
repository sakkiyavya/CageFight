using UnityEngine;

/// <summary>队长衍生物。仅在静止且实际举盾时修正本次最终入伤，攻击和行走都不提供格挡。</summary>
[DisallowMultipleComponent]
public sealed class ShadowGuardBehaviour : ShadowOrderBehaviour
{
    [SerializeField, Range(0f, 1f)] private float _blockReduction = .5f;
    [SerializeField, Min(.8f)] private float _attackCooldown = 1.95f;
    [SerializeField, Range(0f, 1f)] private float _revivalProtection = .6f;
    [SerializeField] private SpriteRenderer _healing;
    [SerializeField] private SpriteRenderer _mist;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _blockSoundKey;
    [SerializeField, ResourceKey(typeof(AudioClip))] private string _slashSoundKey;

    public const string GuardKey = "Shadow Guard";
    private const string Block = "Block";
    private const string Attack = "Attack";

    private CharacterAI _ai;
    private Vector3 _stance, _glowStart, _mistStart;
    private float _glowAt, _mistAt;
    private float _nextAttack, _nextBlock, _requestUntil, _nextSound;
    private float _protectedUntil;

    /// <summary>此次出场绑定的队长。独立测试的护卫没有召唤者。</summary>
    public ShadowCaptainBehaviour Captain { get; private set; }
    /// <summary>仅在低血量六人增援整波成功后开启，失去主人或回池立刻解除。</summary>
    public bool IsBound { get; private set; }
    /// <summary>本次出场的复起次数，可用于区分首次出现与再次现身的魔法反馈。</summary>
    public int RevivalCount { get; private set; }

    /// <summary>格挡生效判定与伤害修正共用同一条件，包含非自主位移检查。</summary>
    public bool IsBlocking => CurrentAction == Block && isActiveAndEnabled && _ai.isActiveAndEnabled &&
        !MovedThisFrame && !Owner.isDead && !Owner.isRepel && !Owner.MinecartCarrier &&
        !Owner.IsDarkTimeStopped && Owner.FearSpeed <= 0f && !Owner.isAttack &&
        (transform.position - _stance).sqrMagnitude < .000001f;

    /// <summary>本次出场的累计实际减伤量。</summary>
    public int AbsorbedDamage { get; private set; }

    internal bool Wounded => !Owner.isDead && Health.HP < Owner.maxHp;

    protected override void Awake()
    {
        base.Awake();
        _ai = GetComponent<CharacterAI>();
        if (_healing) _glowStart = _healing.transform.localPosition;
        if (_mist) _mistStart = _mist.transform.localPosition;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Captain = null;
        IsBound = false;
        RevivalCount = 0;
        _protectedUntil = 0f;
        _nextAttack = _nextBlock = _nextSound = 0f;
        _requestUntil = -1f;
        AbsorbedDamage = 0;
        HideLight();
        Health.RegisterDamageModifier(ResolveBlock);
    }

    protected override void OnDisable()
    {
        Health.UnregisterDamageModifier(ResolveBlock);
        HideLight();
        Detach();
        base.OnDisable();
    }

    protected override void OnDeath(GameObject unit)
    {
        Detach();
        HideLight();
        base.OnDeath(unit);
    }

    /// <summary>池化单位按召唤者的阵营和朝向入场，占地立即生效，防止同一波重叠。</summary>
    internal void Deploy(ShadowCaptainBehaviour captain, Vector3 point, int index)
    {
        Captain = captain;
        Owner.side = captain.Owner.side;
        Owner.isFacingLeft = captain.Owner.isFacingLeft;
        Owner.ApplyFacingToScale();
        transform.position = point;
        Owner.ConfineToBattlefield();
        Body.RefreshOccupancy();
        Body.UpdateAtkRange();
        Health.RestoreFullHp();
        ShowMist();
        _nextAttack = Time.time + .7f + .08f * index;
        Rally();
    }

    /// <summary>护卫只向实际召唤自己的队长请求援救，常态四人波不会登记拦截器。</summary>
    internal void Bind()
    {
        if (!Captain || IsBound) return;
        IsBound = true;
        Captain.ApplyReinforcement(Health);
        Health.RegisterDeathReviver(TryRevive);
    }

    /// <summary>由统一生命系统在致命伤后、普通死亡前回调。复起不重置归属、占格、增益或现有技能冷却。</summary>
    private bool TryRevive(Damage damage)
    {
        // 七响的质量处决交给已叠层的妄业结算，普通致命伤仍可由队长救援。
        if (damage.source && damage.source.TryGetComponent(out BellTigerBehaviour tiger) && tiger.IsChimeExecution(Owner)) return false;
        if (!IsBound || !Captain || !isActiveAndEnabled || Owner.isDead || Owner.maxHp <= 0 ||
            Health.HP > 0 || !Captain.TryPayForRevival(this)) return false;
        Health.Revive();
        Health.SetHpbar();
        _protectedUntil = Time.time + _revivalProtection;
        RevivalCount++;
        ShowMist();
        return true;
    }

    private void ShowMist()
    {
        if (_mist)
        {
            _mistAt = Time.time;
            _mist.transform.localPosition = _mistStart;
            _mist.color = Color.white;
            _mist.enabled = true;
        }
    }

    /// <summary>护阵指令不会打断挥击。下次决策时停步举盾，不会边走边挡。</summary>
    internal void Rally()
    {
        if (CurrentAction != Block) _requestUntil = Time.time + .95f;
    }

    /// <summary>只汇总生命组件确认的实际治疗量，保留重伤等状态的影响。</summary>
    internal int Restore(float fraction)
    {
        if (!Wounded) return 0;
        int amount = Mathf.Min(Owner.maxHp - Health.HP, Mathf.RoundToInt(Owner.maxHp * fraction));
        int restored = Health.Heal(amount, true);
        if (restored > 0 && _healing)
        {
            _glowAt = Time.time;
            _healing.enabled = true;
        }
        return restored;
    }

    internal void GrowPermanently(GiantBuff giant)
    {
        if (!giant || !Captain || Owner.isDead) return;
        Damage source = Damage.DefaultDamage;
        source.source = Captain.gameObject;
        source.side = Captain.Owner.side;
        source.target = gameObject;
        Health.ApplyBuff(giant, source);
    }

    private void HideLight()
    {
        if (_mist)
        {
            _mist.enabled = false;
            _mist.transform.localPosition = _mistStart;
        }
        if (!_healing) return;
        _healing.enabled = false;
        _healing.transform.localPosition = _glowStart;
    }

    private void ShowLight()
    {
        if (_mist && _mist.enabled)
        {
            float age = Mathf.Clamp01((Time.time - _mistAt) / .56f);
            _mist.transform.localPosition = _mistStart + Vector3.up * (age * .24f);
            _mist.color = new Color(1f, 1f, 1f, 1f - age * age);
            if (age >= 1f) _mist.enabled = false;
        }
        if (!_healing || !_healing.enabled) return;
        float t = (Time.time - _glowAt) / .86f;
        if (t >= 1f)
        {
            _healing.enabled = false;
            return;
        }
        _healing.transform.localPosition = _glowStart + Vector3.up * (t * .8f);
        _healing.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - t) * 2f));
    }

    protected override bool Decide(GameObjectProperty target, bool inRange)
    {
        ShowLight();
        float now = Time.time;
        if (Owner.isRepel || MovedThisFrame) return true;
        bool commanded = _requestUntil > now;
        if (!commanded && !inRange) return false;
        if (commanded || (now >= _nextBlock && now < _nextAttack))
        {
            _requestUntil = -1f;
            _nextBlock = now + 1.6f;
            _stance = transform.position;
            Begin(Block, .8f, 0f, false);
            return true;
        }

        if (now < _nextAttack || Owner.atkRate <= .001f) return false;
        _nextAttack = now + _attackCooldown / Owner.atkRate;
        Begin(Attack, .8f, .55f);
        return true;
    }

    protected override void Advance(float progress)
    {
        ShowLight();
        if (CurrentAction == Block && !IsBlocking) Finish();
    }

    protected override void Resolve()
    {
        PlaySound(_slashSoundKey, .36f, 1.18f);
        if (!TryImpactTarget(out var enemy)) return;
        CageEnvoyEncounter.Hit(Owner, enemy, Owner.atk, DamageType.normal);
        Owner.OnAtt?.Invoke();
    }

    private int ResolveBlock(Damage incoming)
    {
        if (incoming.finalDamage <= 0 || incoming.missed) return incoming.finalDamage;
        // 现身期间可正常受伤，但同一段持续攻击不能在一帧内反复支付复活费用。
        int applied = Time.time < _protectedUntil
            ? Mathf.Min(incoming.finalDamage, Mathf.Max(0, Health.HP - 1)) : incoming.finalDamage;
        if (!IsBlocking) return applied;
        int reduced = Mathf.CeilToInt(applied * (1f - _blockReduction));
        AbsorbedDamage += applied - reduced;
        if (Time.time >= _nextSound)
        {
            _nextSound = Time.time + .2f;
            PlaySound(_blockSoundKey, .52f);
        }
        return reduced;
    }

    private void Detach()
    {
        if (Captain) Captain.Forget(this);
        if (IsBound) Health.UnregisterDeathReviver(TryRevive);
        IsBound = false;
        _protectedUntil = 0f;
        Captain = null;
    }
}
