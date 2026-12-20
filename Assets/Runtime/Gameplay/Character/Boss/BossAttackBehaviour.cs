using System;
using UnityEngine;

/// <summary>
/// BOSS 攻击行为（行为树选择器，单组件）：挂入 CharacterAI.Behaviours 首位（替换普通平砍位置）。
/// 内含一组攻击槽（顺序即优先级）。每帧按“冷却 → 血量窗口 → 黑板标志 → 射程（可选）”
/// 选择第一个满足条件的攻击执行：经动画器 Bool（Is + 攻击名）释放对应动画并接管本帧（返回 true 阻断后续行为）；
/// 攻击按已播放的动画进度或配置时长收尾，受硬控暂停动画时保留攻击槽，结束后清除本槽 Bool，
/// 由下一个满足条件的攻击槽或索敌/移动继续 —— 即 A 冷却中则 B 接、A/B 冷却中则 C 接。
/// 弹幕：根节点模组直接接收 FireBarrage 动画事件；子节点模组由 BossBarrageRelay 转发。使用当前激活槽的
/// 弹幕资源键与伤害百分比（伤害 = 自身 atk × damagePercent%）。
/// </summary>
[DisallowMultipleComponent]
public sealed class BossAttackBehaviour : BehaviourBase, IFearMovement
{
    [Serializable]
    public sealed class AttackSlot
    {
        [Tooltip("攻击动画状态名，Animator 使用 Is<状态名> Bool。")]
        public string attackName = "A";
        [Min(0f), Tooltip("冷却（秒）")]
        public float cooldown = 3f;
        [Range(0, 100), Tooltip("血量严格低于此百分比才启用加速冷却；0 = 不启用。")]
        public int fasterCooldownBelowHpPercent;
        [Min(0f), Tooltip("低血量阶段的冷却秒数。")]
        public float fasterCooldown;
        [Tooltip("从低血量阈值开始线性加速，耗尽生命时达到配置的最短冷却。")]
        public bool rampCooldownBelowHpThreshold;
        [Min(0), Tooltip("本槽额外允许的前方索敌格数；0 = 沿用首领的普遍索敌范围。")]
        public int extraForwardTargetCells;
        [Min(0), Tooltip("伤害 = 自身 atk × percent%")]
        public int damagePercent = 100;
        [Min(0), Tooltip("固定基础伤害；0 = 沿用自身攻击力百分比。")]
        public int fixedBaseDamage;
        [Tooltip("本槽弹幕使用的伤害类型。")]
        public DamageType damageType;
        [Min(0), Tooltip("相对基础击退的额外百分比；0 = 沿用基础击退")]
        public int repelBonusPercent;
        [Min(0), Tooltip("单枚弹幕最多命中的不同目标数，0 = 沿用弹幕预制体")]
        public int maxHitTargets;
        [Range(0, 100), Tooltip("仅当血量低于该百分比时可触发；0 = 不限")]
        public int hpBelowPercent = 0;
        [Tooltip("勾选时，刚好等于血量上限百分比也无法触发。")]
        public bool hpStrictlyBelow;
        [Range(0, 100), Tooltip("仅当血量高于该百分比时可触发；0 = 不限")]
        public int hpAbovePercent = 0;
        [Tooltip("黑板标志名（非空时要求该标志为 true 才能触发）")]
        public string requiresFlag = "";
        [Tooltip("即使没有射程内的目标，也允许通过冷却、血量和黑板条件触发动作。")]
        public bool allowWithoutTarget;
        [Tooltip("触发后清除该标志（一次性触发用）")]
        public bool clearFlagOnFire = false;
        [Min(0f), Tooltip("本攻击动画时长（秒）；0 = 自动按片段实际长度收尾")]
        public float attackDuration = 0f;
        [ResourceKey(typeof(GameObject)), Tooltip("弹幕预制体资源键；为空时回退 GameObjectProperty.atkObj")]
        public string barragePrefabKey = "";
        [NonSerialized] public float lastCastTime = float.NegativeInfinity;
        [NonSerialized] internal int stateHash;
        [NonSerialized] internal int parameterHash;
        [NonSerialized] internal float clipDuration;
        [NonSerialized] internal float? cooldownOverride;
    }

    [Header("攻击槽（顺序即优先级）")]
    [SerializeField] private AttackSlot[] slots = Array.Empty<AttackSlot>();
    [SerializeField, Tooltip("诊断日志开关（仅排查时打开）")]
    private bool debugLog = false;

    private GameObjectProperty _prop;
    private Animator _animator;
    private RuntimeAnimatorController _configuredController;
    private bool _hasMoveParameter;
    private CharacterBase _body;
    private Transform _shootPoint;
    private BossBlackboard _blackboard;
    private AttackSlot _activeSlot;
    private Func<float, bool> _attackContinuation;
    private float _activeAnimationTime;
    private bool _enteredAttackState;
    private string _lastFailReason;
    private BossPaintPresentation _paint;

    internal bool IsExecutingAttack => _activeSlot != null;

    internal bool IsExecutingAttackNamed(string attackName) => _activeSlot?.attackName == attackName;

    // The active attack owns follow-up frames; returning true keeps the slot and animation claimed.
    internal bool TryContinueAttack(string attackName, Func<float, bool> advance)
    {
        if (!IsExecutingAttackNamed(attackName) || _attackContinuation != null || advance == null) return false;
        _attackContinuation = advance;
        return true;
    }

    private void OnDisable() => _attackContinuation = null;

    internal void SetCooldownOverride(string attackName, float? seconds)
    {
        foreach (var slot in slots)
            if (slot != null && slot.attackName == attackName)
                slot.cooldownOverride = seconds;
    }

    private void OnEnable()
    {
        // 池化复用：清除激活攻击槽与全部冷却记录。
        if (_activeSlot != null && _animator && _animator.isInitialized && _configuredController == _animator.runtimeAnimatorController &&
            _activeSlot.parameterHash != 0)
            _animator.SetBool(_activeSlot.parameterHash, false);
        _activeSlot = null;
        _attackContinuation = null;
        _lastFailReason = null;
        if (slots != null)
        {
            foreach (AttackSlot slot in slots)
            {
                if (slot != null)
                    slot.lastCastTime = float.NegativeInfinity;
            }
        }
    }

    public override void Init(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        _prop = prop;
        _paint = self.GetComponent<BossPaintPresentation>();
        _animator = self.GetComponent<Animator>();
        _body = self.GetComponent<CharacterBase>();
        _blackboard = self.GetComponent<BossBlackboard>();
        _shootPoint = self.transform.Find("ShootPoint");
        if (!_shootPoint)
            _shootPoint = self.transform.Find("Shoot Point");
        if (!_shootPoint)
            _shootPoint = self.transform;

        ConfigureAnimations(self);
    }

    private void ConfigureAnimations(GameObject self)
    {
        _configuredController = _animator ? _animator.runtimeAnimatorController : null;
        var parameters = _configuredController ? _animator.parameters : Array.Empty<AnimatorControllerParameter>();
        _hasMoveParameter = HasBool(parameters, "IsMoving");
        if (slots == null) return;

        string unitName = self.name.Replace("(Clone)", "");
        foreach (AttackSlot slot in slots)
        {
            if (slot == null) continue;
            string parameter = "Is" + slot.attackName;
            slot.parameterHash = !string.IsNullOrEmpty(slot.attackName) && HasBool(parameters, parameter)
                ? Animator.StringToHash(parameter)
                : 0;
            ConfigureAnimation(slot, unitName);
        }
    }

    /// <summary>被迫逃跑时收回当前攻击槽，交还单位自身的移动动画。</summary>
    bool IFearMovement.SetFleeing(bool moving)
    {
        if (_activeSlot != null) EndAttack();
        if (_hasMoveParameter && _animator && _animator.isActiveAndEnabled)
            _animator.SetBool("IsMoving", moving);
        return true;
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (_animator && _configuredController != _animator.runtimeAnimatorController)
        {
            _activeSlot = null;
            _attackContinuation = null;
            prop.isAttack = false;
            ConfigureAnimations(self);
        }
        if (slots == null || slots.Length == 0)
        {
            if (_hasMoveParameter)
                _animator.SetBool("IsMoving", prop.target && prop.path?.Count > 0 && !prop.RootSpell);
            return false;
        }

        // 攻击进行中：到时长收尾前一直接管（无打断规则）。
        if (_activeSlot != null)
        {
            bool finished = HasFinishedAttack(_activeSlot);
            if (_attackContinuation != null)
            {
                if (_prop.IsDarkTimeStopped || _attackContinuation(Time.deltaTime)) return true;
                _attackContinuation = null;
            }
            if (finished)
                EndAttack();
            return true;
        }

        bool inRange = TryAimAtTarget();
        if (_hasMoveParameter)
            _animator.SetBool("IsMoving", !inRange && prop.target && prop.path?.Count > 0 && !prop.RootSpell);

        AttackSlot slot = SelectSlot(inRange);
        if (!inRange && slot == null)
        {
            if (debugLog) LogFailReason();
            return false;
        }

        // 动作期间或等候射程内的下一次攻击时，停下旧路径。
        prop.path?.Clear();
        prop.currentPathSession = null;

        if (slot != null) StartAttack(slot, prop);
        else if (debugLog) LogFailReason();
        return true;
    }

    private bool TryAimAtTarget()
    {
        if (_prop == null || !_prop.target) return false;
        if (!_prop.target.TryGetComponent(out GameObjectProperty target) || !target.isActiveAndEnabled ||
            target.isDead || target.isUntargetable || TeamRules.IsSameAlliance(_prop.side, target.side))
        {
            _prop.target = null;
            _prop.path?.Clear();
            _prop.currentPathSession = null;
            return false;
        }

        float offsetX = target.transform.position.x - _prop.transform.position.x;
        if (Mathf.Abs(offsetX) > .05f && _prop.isFacingLeft != (offsetX < 0f))
        {
            _prop.isFacingLeft = offsetX < 0f;
            _prop.ApplyFacingToScale();
        }

        if (_body) _body.UpdateAtkRange();
        return InAttackCells(_prop, target);
    }

    internal static bool InAttackCells(GameObjectProperty owner, GameObjectProperty target)
        => InAttackCells(owner, target, 0);

    private static bool InAttackCells(GameObjectProperty owner, GameObjectProperty target, int extraForward)
    {
        Vector2Int min = owner.atkRangeMin;
        Vector2Int max = owner.atkRangeMax;
        if (owner.isFacingLeft) min.x -= extraForward;
        else max.x += extraForward;
        RectInt cells = CharacterBase.OccupiedCells(target);
        return cells.xMin <= max.x && cells.xMax > min.x && cells.yMin <= max.y && cells.yMax > min.y;
    }

    private bool CanTarget(AttackSlot slot, bool inRange)
    {
        if (inRange || slot.allowWithoutTarget) return true;
        return slot.extraForwardTargetCells > 0 && _prop.target &&
            _prop.target.TryGetComponent(out GameObjectProperty target) &&
            InAttackCells(_prop, target, slot.extraForwardTargetCells);
    }

    /// <summary>按优先级选择第一个条件满足的攻击槽；无满足返回 null。</summary>
    private AttackSlot SelectSlot(bool inRange)
    {
        if (_prop == null || slots == null)
            return null;

        foreach (AttackSlot slot in slots)
        {
            if (slot == null || slot.parameterHash == 0 || (!CanTarget(slot, inRange)))
                continue;
            if (Time.time < slot.lastCastTime + ResolveCooldown(slot, _prop.currentHp, _prop.maxHp))
                continue;
            if (slot.hpBelowPercent > 0)
            {
                long difference = (long)_prop.currentHp * 100 - (long)_prop.maxHp * slot.hpBelowPercent;
                if (difference > 0 || (slot.hpStrictlyBelow && difference == 0)) continue;
            }
            if (slot.hpAbovePercent > 0 && _prop.currentHp * 100f < _prop.maxHp * slot.hpAbovePercent)
                continue;
            if (!string.IsNullOrEmpty(slot.requiresFlag) &&
                (_blackboard == null || !_blackboard.GetFlag(slot.requiresFlag)))
                continue;

            return slot;
        }
        return null;
    }

    private static float ResolveCooldown(AttackSlot slot, int hp, int maxHp)
    {
        if (slot.cooldownOverride.HasValue) return slot.cooldownOverride.Value;
        long threshold = (long)maxHp * slot.fasterCooldownBelowHpPercent;
        long current = (long)hp * 100;
        if (threshold <= 0 || current >= threshold) return slot.cooldown;

        float fastest = Mathf.Min(slot.cooldown, slot.fasterCooldown);
        return slot.rampCooldownBelowHpThreshold
            ? Mathf.Lerp(slot.cooldown, fastest, (threshold - current) / (float)threshold)
            : fastest;
    }

    /// <summary>开始指定槽位的攻击：置位对应动画 Bool、关闭移动参数并记录开火时间。</summary>
    private void StartAttack(AttackSlot slot, GameObjectProperty prop)
    {
        _activeSlot = slot;
        if (_paint) _paint.Begin(slot.attackName, slot.stateHash, slot.clipDuration);
        _activeAnimationTime = 0f;
        _enteredAttackState = false;
        slot.lastCastTime = Time.time;
        if (slot.clearFlagOnFire && _blackboard != null && !string.IsNullOrEmpty(slot.requiresFlag))
            _blackboard.SetFlag(slot.requiresFlag, false);

        if (prop != null)
            prop.isAttack = true;

        if (_hasMoveParameter)
            _animator.SetBool("IsMoving", false);
        if (_animator && slot.parameterHash != 0)
            _animator.SetBool(slot.parameterHash, true);

        if (debugLog)
            Debug.Log($"[BossAttack:{slot.attackName}] 攻击开始 t={Time.time:F2}", this);
    }

    /// <summary>结束当前攻击：清除对应动画 Bool 与攻击标记，放行下一行为。</summary>
    private void EndAttack()
    {
        AttackSlot slot = _activeSlot;
        _activeSlot = null;
        _attackContinuation = null;
        if (_paint) _paint.Finish();
        if (slot == null)
            return;

        if (_prop != null)
            _prop.isAttack = false;
        if (_animator && slot.parameterHash != 0)
            _animator.SetBool(slot.parameterHash, false);

        if (debugLog)
            Debug.Log($"[BossAttack:{slot.attackName}] 攻击结束 t={Time.time:F2}", this);
    }

    /// <summary>诊断：未就绪原因变化时打印一次（避免逐帧刷屏）。</summary>
    private void LogFailReason()
    {
        string reason;
        if (_prop == null || _prop.target == null)
        {
            reason = "无目标";
        }
        else
        {
            reason = "冷却/条件/目标在攻击范围外";
        }

        if (reason == _lastFailReason)
            return;
        _lastFailReason = reason;
        Debug.Log($"[BossAttack] 未就绪 - {reason}", this);
    }

    private bool HasFinishedAttack(AttackSlot slot)
    {
        // 硬控会同时暂停 Animator 和 CharacterAI。用播放进度收招，避免解控后跳过发射帧。
        _activeAnimationTime += Time.deltaTime * (_animator ? Mathf.Abs(_animator.speed) : 1f);
        if (slot.attackDuration > 0f)
            return _activeAnimationTime >= slot.attackDuration;

        if (_animator && _animator.isActiveAndEnabled && slot.stateHash != 0)
        {
            AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash == slot.stateHash)
            {
                if (state.normalizedTime < 1f) _enteredAttackState = true;
                if (_enteredAttackState) return state.normalizedTime >= 1f;
            }
        }

        return _activeAnimationTime >= slot.clipDuration + .1f;
    }

    private static bool HasBool(AnimatorControllerParameter[] parameters, string name)
    {
        foreach (var parameter in parameters)
            if (parameter.type == AnimatorControllerParameterType.Bool && parameter.name == name) return true;
        return false;
    }

    private void ConfigureAnimation(AttackSlot slot, string unitName)
    {
        slot.stateHash = 0;
        slot.clipDuration = 1f;
        if (!_animator || !_animator.runtimeAnimatorController || string.IsNullOrEmpty(slot.attackName)) return;

        AnimationClip attackClip = null;
        foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
        {
            if (!clip || (clip.name != slot.attackName && !clip.name.EndsWith("-" + slot.attackName, StringComparison.Ordinal)))
                continue;
            attackClip = clip;
            slot.clipDuration = clip.length;
            break;
        }

        string layer = _animator.GetLayerName(0) + ".";
        foreach (string name in new[] { slot.attackName, unitName + "-" + slot.attackName, attackClip ? attackClip.name : null })
        {
            if (string.IsNullOrEmpty(name) || !_animator.HasState(0, Animator.StringToHash(layer + name))) continue;
            slot.stateHash = Animator.StringToHash(name);
            break;
        }
    }

    /// <summary>每个动画事件从当前激活的槽发射一枚弹幕，连发由片段上的多个事件驱动。</summary>
    public void FireBarrage()
    {
        AttackSlot slot = _activeSlot;
        if (_prop == null || slot == null)
            return;

        string key = string.IsNullOrEmpty(slot.barragePrefabKey) ? _prop.atkObj : slot.barragePrefabKey;
        GameObject prefab = ResourceManager.Instance != null
            ? ResourceManager.Instance.GetGameObject(key)
            : null;
        if (!prefab || GameObjectPool.Instance == null)
            return;

        GameObject projectile = GameObjectPool.Instance.Get(prefab);
        if (!projectile)
            return;

        projectile.transform.position = _shootPoint != null ? _shootPoint.position : transform.position;
        projectile.transform.right = _prop.isFacingLeft ? Vector3.left : Vector3.right;

        if (projectile.TryGetComponent(out BossAttackArea attackArea))
        {
            if (_body) _body.UpdateAtkRange();
            attackArea.FitToAttackCells(_prop.atkRangeMin, _prop.atkRangeMax);
        }

        DamageSource ds = projectile.GetComponent<DamageSource>();
        if (ds != null)
        {
            ds.damage.initialDamage = slot.fixedBaseDamage > 0
                ? slot.fixedBaseDamage
                : Mathf.RoundToInt(_prop.atk * slot.damagePercent / 100f);
            ds.damage.source = gameObject;
            ds.damage.side = _prop.side;
            ds.damage.repel = _prop.repel * (1f + slot.repelBonusPercent / 100f);
            ds.target = _prop.target;
            ds.damage.type = slot.damageType;
            if (slot.maxHitTargets > 0)
                ds.Init(slot.maxHitTargets);
        }

        ISummonedUnit summoned = projectile.GetComponent<ISummonedUnit>();
        if (summoned != null)
            summoned.SetCreator(gameObject);

        if (_paint) _paint.Fired(slot.attackName, ds);
        _prop.OnAtt?.Invoke();
    }
}
