using UnityEngine;

/// <summary>
/// 单位控制锁（冻结/麻痹等硬控共用）：引用计数管理 CharacterAI 与 Animator 的冻结状态。
/// 多个控制来源叠加时只在首个来源记录"原始状态"，全部来源解除后才恢复，
/// 避免两个 Debuff 各自保存/恢复 AI.enabled 与 animator.speed 互相覆盖
/// （表现：冻结在寒冷层数下降后不结束、动画永远停在 0 帧）。
/// 生成方式：Buff 层管理器 AddComponent（与 22 个 Buff 状态组件同模式），
/// 不自行维护战斗数值，只统一管理控制开关。
/// </summary>
[DisallowMultipleComponent]
public class UnitFreezeLock : MonoBehaviour
{
    private int _lockCount;
    private CharacterAI _ai;
    private Animator _animator;
    private Rigidbody2D _body;
    private bool _aiWasEnabled;
    private float _originalAnimatorSpeed = 1f;

    /// <summary>当前是否有任意控制来源持有锁定。</summary>
    public bool IsLocked => _locked;

    private bool _locked;
    private GameObjectProperty _owner;
    private bool _actUnderIce;

    /// <summary>仅抵消寒冷十层对应的一把锁。麻痹和时停仍按各自来源持有、释放。</summary>
    internal void AllowActionUnderIce(bool allow)
    {
        if (_actUnderIce == allow) return;
        _actUnderIce = allow;
        RefreshControl();
    }

    private void Awake()
    {
        _owner = GetComponent<GameObjectProperty>();
        _ai = GetComponent<CharacterAI>();
        _animator = GetComponent<Animator>();
        _body = GetComponent<Rigidbody2D>();
    }

    /// <summary>加锁：首个来源时记录原始状态并冻结 AI/动画。</summary>
    public void Lock()
    {
        _lockCount++;
        RefreshControl();
    }

    /// <summary>寒冷组件先写入逐层减速再加解锁，十层时移速为 1 - 10 × 7%。</summary>
    private void RefreshControl()
    {
        bool cold = _actUnderIce && _owner && _owner.ColdSpeed <= .30001f;
        bool locked = _lockCount > (cold ? 1 : 0);
        if (_locked == locked) return;
        _locked = locked;
        if (_locked)
        {
            if (_ai != null)
            {
                _aiWasEnabled = _ai.enabled;
                _ai.enabled = false;
            }
            if (_animator != null)
            {
                _originalAnimatorSpeed = _animator.speed;
                _animator.speed = 0f;
            }
            return;
        }

        if (_ai != null && _aiWasEnabled)
            _ai.enabled = true;

        if (_animator != null)
            _animator.speed = _originalAnimatorSpeed;
    }

    /// <summary>解锁：全部有效来源解除后才恢复 AI 与动画。</summary>
    public void Unlock()
    {
        _lockCount = Mathf.Max(0, _lockCount - 1);
        RefreshControl();
    }

    /// <summary>仅推进本次撞击已经结算的弧线。AI 和动画仍保持锁定，不接管后续击退。</summary>
    internal bool AdvanceImpact()
    {
        if (!_locked || !_owner || _owner.isDead || !_owner.isRepel || _owner.IsGroundPulled)
            return false;
        if (!_ai || !_aiWasEnabled || _lockCount > 1 || _owner.RootSpell || _owner.IsDarkTimeStopped || _owner.MinecartCarrier)
        {
            _owner.StartRepel(transform.position, 0f);
            return false;
        }
        _ai.Repel();
        return _owner.isRepel;
    }

    private void Update()
    {
        // 任一控制锁生效期间持续压住物理速度，防止冻结单位被残余速度滑走。
        if (_locked && _body != null)
        {
            _body.velocity = Vector2.zero;
            _body.angularVelocity = 0f;
        }
    }

    private void OnDisable()
    {
        // 宿主回收/失效时复位，避免池化复用后残留上一任单位的锁状态。
        _lockCount = 0;
        _actUnderIce = false;
        RefreshControl();
    }
}
