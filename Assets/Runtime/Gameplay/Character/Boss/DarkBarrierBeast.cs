using UnityEngine;

/// <summary>在大法师附近浮游、独立索敌及攻击的伴生结界兽。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Animator), typeof(GameObjectProperty), typeof(CharacterHealth))]
public sealed class DarkBarrierBeast : MonoBehaviour
{
    [SerializeField] private Vector2 _hoverOffset = new Vector2(-2.55f, .96f);
    [SerializeField, Min(1f)] private float _guardRadius = 8f;
    [SerializeField, Min(1f)] private float _pursuitRadius = 6.5f;
    [SerializeField, Min(.1f)] private float _moveSpeed = 7f;
    [SerializeField, Min(.1f)] private float _attackCooldown = 1.9f;
    [SerializeField, Min(.1f)] private float _heavyCooldown = 5.8f;
    [SerializeField] private AudioClip _clawSound;
    [SerializeField] private AudioClip _heavySound;

    private const float TargetScanInterval = .20f;
    private const float AttackStartRange = 2f;
    private const float AttackReach = 2.5f;
    private static readonly int Idle = Animator.StringToHash("Idle");
    private static readonly int Attack = Animator.StringToHash("Attack");
    private static readonly int HeavyAttack = Animator.StringToHash("HeavyAttack");
    internal static readonly Vector2 HeavyRadii = new Vector2(3.4f, 1.65f);

    internal SpriteRenderer[] WardBars { get; private set; }

    internal Vector2 EntryPoint(GameObjectProperty owner)
    {
        Vector2 offset = _hoverOffset;
        if (owner.isFacingLeft) offset.x = -offset.x;
        offset.x += .84f;
        var point = (Vector2)owner.transform.position + offset;
        return MapCells.Instance ? (Vector2)MapCells.Instance.ClampToMap(point, GetComponent<GameObjectProperty>().occupySpace) : point;
    }

    private Animator _animator;
    private GameObjectProperty _stats;
    private SpriteRenderer _sprite;
    private DarkMageEncounter _encounter;
    private DarkMageEffects _effects;
    private GameObjectProperty _owner;
    private GameObjectProperty _target;
    private int _targetVersion;
    private float _hoverPhase, _nextScan, _nextAttack, _nextHeavy;
    private int _activeAttack;
    private bool _impactReleased;
    private Vector2 _heavyPoint;

    private bool CanFight => _owner && !_owner.isDead && !_stats.isDead && !_stats.IsDarkTimeStopped &&
        !_stats.isRepel && _stats.FearSpeed <= 0f;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _stats = GetComponent<GameObjectProperty>();
        _sprite = GetComponent<SpriteRenderer>();
        WardBars = System.Array.FindAll(GetComponentsInChildren<SpriteRenderer>(true),
            renderer => renderer.name.StartsWith("Ward Bar", System.StringComparison.Ordinal));
    }

    private void OnDisable()
    {
        CancelPendingAttack();
        _owner = _target = null;
        _encounter = null;
        _effects = null;
    }

    /// <summary>重置池化个体并部署到召唤者身旁。</summary>
    internal void Bind(GameObjectProperty owner, DarkMageEncounter encounter, DarkMageEffects effects)
    {
        _owner = owner;
        _encounter = encounter;
        _effects = effects;
        _target = null;
        _hoverPhase = 0f;
        _nextScan = _nextAttack = Time.time;
        _nextHeavy = Time.time + 2.5f;
        _stats.side = owner.side;
        _animator.speed = 1f;
        _animator.Play(Idle, 0, 0f);
        Face(owner.isFacingLeft);
        transform.position = ClampToField(HoverPoint());
    }

    private void LateUpdate()
    {
        if (!CanFight) return;
        float rate = _stats.DarkActionRate;
        if (!Mathf.Approximately(_animator.speed, rate)) _animator.speed = rate;
        _hoverPhase += Time.deltaTime * rate * 3.2f;

        if (!_animator.isInitialized || _animator.IsInTransition(0)) return;
        if (_animator.GetCurrentAnimatorStateInfo(0).shortNameHash != Idle)
        {
            if (_activeAttack == Attack && !_impactReleased && HasTarget())
                ApproachTarget();
            else
                MoveToward(KeepNearOwner(transform.position));
            return;
        }

        if (_activeAttack != 0) CancelPendingAttack();
        bool hasTarget = HasTarget();
        if (!hasTarget && Time.time >= _nextScan)
        {
            _nextScan = Time.time + TargetScanInterval;
            _target = _encounter.FindBeastTarget(transform.position, _guardRadius);
            hasTarget = _target;
            if (hasTarget) _targetVersion = _target.SpawnVersion;
        }

        if (!hasTarget)
        {
            Face(_owner.isFacingLeft);
            MoveToward(HoverPoint());
            return;
        }

        ApproachTarget();
        if (Time.time < _nextAttack || !CanReach(_target.transform.position, AttackStartRange)) return;
        StartAttack(Time.time >= _nextHeavy);
    }

    /// <summary>普通挥爪的生效帧，只命中仍在爪击距离内的锁定敌人。</summary>
    public void OnClawImpactFrame()
    {
        if (!ConsumeImpact(Attack)) return;
        if (_clawSound && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(_clawSound, 32u, transform, .92f);
        var primary = HasTarget() && CanReach(_target.transform.position, AttackReach) ? _target : null;
        _encounter.OnBeastClaw(_stats, primary);
    }

    /// <summary>重击动画的释放帧，以蓄力符文标记的位置为爆点。</summary>
    public void OnHeavyImpactFrame()
    {
        if (!ConsumeImpact(HeavyAttack)) return;
        if (_effects) _effects.ClearImpactCharge();
        if (!CanReach(_heavyPoint, AttackReach)) return;

        if (_effects) _effects.ShowImpact(_heavyPoint, HeavyRadii, _stats.isFacingLeft);
        if (_heavySound && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(_heavySound, 24u, transform, 1f);
        _encounter.OnBeastHeavy(_stats, _heavyPoint);
    }

    /// <summary>中止未释放的蓄力，解除召唤绑定时及时清理阵面。</summary>
    internal void CancelPendingAttack()
    {
        if (_activeAttack == HeavyAttack && !_impactReleased && _effects) _effects.ClearImpactCharge();
        _activeAttack = 0;
        _impactReleased = false;
    }

    private void StartAttack(bool heavy)
    {
        _activeAttack = heavy ? HeavyAttack : Attack;
        _impactReleased = false;
        _nextAttack = Time.time + _attackCooldown;
        if (heavy)
        {
            _nextHeavy = Time.time + _heavyCooldown;
            _heavyPoint = _target.transform.position;
            if (_effects) _effects.ShowImpactCharge(_heavyPoint, HeavyRadii, _animator);
        }
        _animator.Play(_activeAttack, 0, 0f);
    }

    private bool ConsumeImpact(int attack)
    {
        if (_activeAttack != attack || _impactReleased) return false;
        if (!CanFight) return false;
        _impactReleased = true;
        return true;
    }

    private bool HasTarget() => _target && _target.SpawnVersion == _targetVersion &&
        _encounter.IsBeastTarget(_target, _guardRadius);

    private bool CanReach(Vector2 point, float range) =>
        (point - (Vector2)transform.position).sqrMagnitude <= range * range;

    private void ApproachTarget()
    {
        Vector2 target = _target.transform.position;
        float offsetX = target.x - transform.position.x;
        if (Mathf.Abs(offsetX) > .06f) Face(offsetX < 0f);
        Vector2 standOff = new Vector2(_stats.isFacingLeft ? 1.25f : -1.25f, .28f + .13f * Mathf.Sin(_hoverPhase));
        MoveToward(KeepNearOwner(target + standOff));
    }

    private Vector2 HoverPoint()
    {
        Vector2 offset = _hoverOffset;
        if (_owner.isFacingLeft) offset.x = -offset.x;
        offset.x += .84f * Mathf.Cos(_hoverPhase);
        offset.y += .45f * Mathf.Sin(_hoverPhase);
        return (Vector2)_owner.transform.position + offset;
    }

    private Vector2 KeepNearOwner(Vector2 position)
    {
        Vector2 anchor = _owner.transform.position;
        return anchor + Vector2.ClampMagnitude(position - anchor, _pursuitRadius);
    }

    private Vector3 ClampToField(Vector2 point)
    {
        Vector3 position = new Vector3(point.x, point.y, transform.position.z);
        return MapCells.Instance ? MapCells.Instance.ClampToMap(position, _stats.occupySpace) : position;
    }

    private void MoveToward(Vector2 point)
    {
        if (_stats.RootSpell) return;
        Vector3 destination = ClampToField(point);
        Vector3 position = Vector3.MoveTowards(transform.position, destination,
            _moveSpeed * _stats.DarkActionRate * Time.deltaTime);
        if (position != transform.position) transform.position = position;
    }

    private void Face(bool left)
    {
        _stats.isFacingLeft = left;
        if (_sprite && _sprite.flipX != left) _sprite.flipX = left;
    }
}
