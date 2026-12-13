using UnityEngine;

/// <summary>余音绕梁。每名受击者只保留一枚可驱散的钟印，重复施加刷新持续时间。</summary>
[DisallowMultipleComponent, DefaultExecutionOrder(80)]
public sealed class BellCatEchoDebuff : BuffBase
{
    private const float Rate = .65f;
    public override bool isDeBuff => true;
    public override float buffSustainTime => 6f;

    private GameObjectProperty _unit;
    private CharacterHealth _health;
    private BellCatEncounter _source;
    private Animator _animator;
    private float _previousSpeed;
    private bool _slowed;

    private void Awake()
    {
        _unit = GetComponent<GameObjectProperty>();
        _health = GetComponent<CharacterHealth>();
        // 猫子的控制器自行逐帧读取 atkRate。普通兵种的出手由固定速度片段的动画事件驱动。
        if (!TryGetComponent<CatSon>(out _)) _animator = GetComponent<Animator>();
        enabled = false;
    }

    internal bool ApplyFrom(BellCatEncounter source, Damage hit)
    {
        if (!_health || !_health.ApplyBuff(this, hit)) return false;
        if (_source && _source != source) _source.ForgetCurse(_unit);
        _source = source;
        return true;
    }

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop != _unit || prop.isDead) return false;
        prop.BellAttackRate = Rate;
        enabled = true;
        SyncAttackSpeed(prop.isAttack);
        return true;
    }

    private void Update()
    {
        if (!_source || _unit.isDead || Time.time >= buffApplyTime + buffSustainTime)
            enabled = false;
        else
            SyncAttackSpeed(_unit.isAttack);
    }

    private void SyncAttackSpeed(bool attacking)
    {
        if (!_animator || attacking == _slowed) return;
        var freeze = GetComponent<UnitFreezeLock>();
        if (attacking) _previousSpeed = freeze ? freeze.ThawedAnimatorSpeed : _animator.speed;
        float speed = attacking ? _previousSpeed * Rate : _previousSpeed;
        if (freeze) freeze.ThawedAnimatorSpeed = speed;
        else _animator.speed = speed;
        _slowed = attacking;
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop != _unit || !enabled) return false;
        enabled = false;
        return true;
    }

    private void OnDisable()
    {
        enabled = false;
        SyncAttackSpeed(false);
        if (_unit) _unit.BellAttackRate = 1f;
        if (_health) _health.RemoveBuff(this);
        if (_source) _source.ForgetCurse(_unit);
        _source = null;
    }
}
