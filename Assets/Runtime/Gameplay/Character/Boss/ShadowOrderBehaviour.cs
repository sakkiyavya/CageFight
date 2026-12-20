using UnityEngine;

/// <summary>
/// 队长和护卫共享一次动作的播放、接触帧和收招。决策只从 CharacterAI 进入，
/// 寻敌、寻路和普通行走继续交给 FindEnemy、FindPath 和 Move。
/// </summary>
[RequireComponent(typeof(CharacterBase), typeof(CharacterHealth), typeof(Animator))]
public abstract class ShadowOrderBehaviour : BehaviourBase, IFearMovement
{
    private const string Idle = "Idle";
    private const string Move = "Move";
    private static readonly int IdleHash = Animator.StringToHash(Idle);
    private static readonly int MoveHash = Animator.StringToHash(Move);

    private Animator _animator;
    private GameObjectProperty _aimCache;
    private int _aimGeneration;
    private int _movingFrame;
    private int _motion;
    private float _elapsed, _duration, _contact;
    private bool _resolved;
    private bool _timed;
    private float _startTime;
    private bool _warnedMissingAudio;

    internal GameObjectProperty Owner { get; private set; }
    protected CharacterHealth Health { get; private set; }
    protected CharacterBase Body { get; private set; }
    protected bool Busy => _duration > 0f;
    protected bool MovedThisFrame => _movingFrame == Time.frameCount;

    /// <summary>当前动画名，供战斗审片和诊断读取。</summary>
    public string CurrentAction { get; private set; } = Idle;

    protected virtual void Awake()
    {
        Owner = GetComponent<GameObjectProperty>();
        Health = GetComponent<CharacterHealth>();
        Body = GetComponent<CharacterBase>();
        _animator = GetComponent<Animator>();
    }

    protected virtual void OnEnable()
    {
        _aimCache = null;
        _movingFrame = -2;
        _duration = 0f;
        _motion = 0;
        CurrentAction = Idle;
        Owner.OnMove += OnWalk;
        Health.Died += OnDeath;
    }

    protected virtual void OnDisable()
    {
        Owner.OnMove -= OnWalk;
        Health.Died -= OnDeath;
        _aimCache = null;
        _duration = 0f;
        Owner.isAttack = false;
        CurrentAction = Idle;
    }

    protected virtual void OnDeath(GameObject unit)
    {
        _duration = 0f;
        _aimCache = null;
        Owner.isAttack = false;
        CurrentAction = Idle;
    }

    /// <summary>动画起手时锁定方向，首次跨过接触帧才释放。动作结束前阻断后续行走行为。</summary>
    public sealed override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (!isActiveAndEnabled || prop.isDead) return false;
        if (prop.IsDarkTimeStopped || prop.MinecartCarrier) return true;
        if (Busy)
        {
            float dt = Time.deltaTime * Mathf.Abs(_animator.speed);
            _elapsed = _timed ? Time.time - _startTime : _elapsed + dt;
            float progress = Mathf.Min(1f, _elapsed / _duration);
            if (!_timed && _animator.isActiveAndEnabled && _animator.isInitialized)
            {
                var pose = _animator.GetCurrentAnimatorStateInfo(0);
                if (pose.shortNameHash == _motion) progress = Mathf.Clamp01(pose.normalizedTime);
            }
            Advance(progress);
            if (!_resolved && progress >= _contact)
            {
                _resolved = true;
                Resolve();
            }
            if (progress >= 1f || _elapsed > _duration + .25f)
                Finish();
            return true;
        }

        if (_movingFrame < Time.frameCount - 1) Play(Idle, IdleHash);
        bool hasTarget = RefreshAim();
        bool inRange = hasTarget && BossAttackBehaviour.InAttackCells(Owner, _aimCache);
        if (Decide(hasTarget ? _aimCache : null, inRange)) return true;
        if (!inRange) return false;
        ClearPath();
        Play(Idle, IdleHash);
        return true;
    }

    /// <summary>返回 false 时继续沿用框架的普通移动，仅在射程内等待下一次行动。</summary>
    protected abstract bool Decide(GameObjectProperty target, bool inRange);
    protected abstract void Resolve();
    protected virtual void Advance(float progress) { }

    /// <summary>普通动作读取动画进度，硬控暂停时不补发。循环休整按游戏时钟计时。</summary>
    protected void Begin(string action, float seconds, float contact, bool offensive = true, bool timed = false)
    {
        ClearPath();
        Owner.isAttack = offensive;
        _timed = timed;
        _startTime = Time.time;
        _duration = seconds;
        _elapsed = 0f;
        _contact = contact;
        _resolved = !offensive;
        _aimGeneration = _aimCache ? _aimCache.SpawnVersion : -1;
        Play(action, Animator.StringToHash(action));
    }

    protected void Finish()
    {
        Owner.isAttack = false;
        _duration = 0f;
        Play(Idle, IdleHash);
    }

    /// <summary>单体技能不追踪死亡后由对象池复用的旧目标，也不在收招中切目标。</summary>
    protected bool TryImpactTarget(out GameObjectProperty unit)
    {
        unit = _aimCache;
        if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
            unit.SpawnVersion != _aimGeneration || Owner.target != unit.gameObject ||
            TeamRules.IsSameAlliance(Owner.side, unit.side)) return false;
        Body.UpdateAtkRange();
        return BossAttackBehaviour.InAttackCells(Owner, unit);
    }

    /// <summary>只读取关卡预载音效，仍由统一音频通道决定优先级与声源位置。</summary>
    protected void PlaySound(string key, float volume, float pitch = 1f, uint priority = 32u, Transform origin = null)
    {
        var audio = AudioManager.Instance;
        var resources = ResourceManager.Instance;
        if (!audio || !resources || string.IsNullOrEmpty(key)) return;
        var clip = resources.GetAudio(key);
        if (clip)
            audio.PlayEffectClip(clip, priority, origin ? origin : transform, volume, pitch);
        else if (!_warnedMissingAudio)
        {
            _warnedMissingAudio = true;
            Debug.LogWarning($"战斗音效未预载，请检查资源键 {key}。", this);
        }
    }

    private bool RefreshAim()
    {
        if (!Owner.target)
        {
            _aimCache = null;
            return false;
        }
        if (!_aimCache || _aimCache.gameObject != Owner.target)
            Owner.target.TryGetComponent(out _aimCache);
        if (!_aimCache || !_aimCache.isActiveAndEnabled || _aimCache.isDead ||
            _aimCache.isUntargetable || TeamRules.IsSameAlliance(Owner.side, _aimCache.side))
        {
            Owner.target = null;
            _aimCache = null;
            ClearPath();
            return false;
        }

        float delta = _aimCache.transform.position.x - transform.position.x;
        if (Mathf.Abs(delta) > .01f && Owner.isFacingLeft != (delta < 0f))
        {
            Owner.isFacingLeft = delta < 0f;
            Owner.ApplyFacingToScale();
        }
        Body.UpdateAtkRange();
        return true;
    }

    private void ClearPath()
    {
        Owner.path?.Clear();
        Owner.currentPathSession = null;
    }

    /// <summary>被迫移动时撤销未结算的接触帧。移动结束后允许下一帧重新决策。</summary>
    bool IFearMovement.SetFleeing(bool moving) => InterruptForMovement(moving);

    internal virtual bool InterruptForMovement(bool moving)
    {
        _aimCache = null;
        _movingFrame = -2;
        Finish();
        return true;
    }

    private void OnWalk()
    {
        _movingFrame = Time.frameCount;
        if (!Busy) Play(Move, MoveHash);
    }

    private void Play(string action, int hash)
    {
        if (_motion == hash) return;
        _motion = hash;
        CurrentAction = action;
        if (_animator.isActiveAndEnabled && _animator.runtimeAnimatorController)
            _animator.Play(hash, 0, 0f);
    }
}
