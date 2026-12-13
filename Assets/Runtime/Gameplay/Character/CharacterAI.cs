using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(GameObjectProperty))]
public class CharacterAI : MonoBehaviour
{
    internal bool IsInPortalPassage { get; set; }
    public List<BehaviourBase> Behaviours = new List<BehaviourBase>();                  // 按优先顺序执行的 AI 行为组件。
    [SerializeField] private Transform shootPoint;                                       // 投射物生成位置；未配置时自动查找 ShootPoint 子节点。
    [SerializeField] private GameObject attackPrefabOverride;                            // 和召唤物一起加载的专属攻击预制体。
    private GameObjectProperty _prop;                                                   // 角色运行时属性和 AI 状态。
    private CharacterHealth _health;                                                    // 角色生命组件。
    private BossAttackBehaviour _bossAttack;
    private Animator _animator;                                                         // 同步攻击状态的动画组件。
    private EnemyTroopMarker _enemyMarker;
    private bool _wasAttacking;
    private float _ringUntil;
    private float _attackLatchStamp = -1f;                                              // isAttack 进入 true 的时间戳（安全钳用）。
    private const float AttackLatchLimit = 3f;                                          // isAttack 允许连续锁定的最长时间（秒）。
    #region 生命周期与回调
    /// <summary>
    /// 缓存角色依赖组件，并在未配置时查找投射物发射点。
    /// </summary>
    private void Awake()
    {
        _prop = GetComponent<GameObjectProperty>();
        _health = GetComponent<CharacterHealth>();
        _animator = GetComponent<Animator>();
        _bossAttack = Behaviours?.Find(behaviour => behaviour is BossAttackBehaviour) as BossAttackBehaviour;
        if(!shootPoint)
            shootPoint = transform.Find("ShootPoint");
    }

    /// <summary>
    /// 按配置顺序初始化所有有效 AI 行为组件。
    /// </summary>
    void Start()
    {
        foreach(var behaviour in Behaviours)
        {
            if (behaviour != null)
            {
                behaviour.Init(gameObject, _prop, _health);
            }
        }
    }

    /// <summary>池化复用时复位攻击安全钳时间戳。</summary>
    private void OnEnable()
    {
        _attackLatchStamp = -1f;
        CollapseWinch = null;
        _wasAttacking = false;
        _ringUntil = Time.time + .85f;
    }

    private void OnDisable() => _enemyMarker?.Hide();

    private void LateUpdate()
    {
        if (_prop.isDead || _prop.isUntargetable || _prop.MinecartCarrier || IsInPortalPassage)
        {
            _enemyMarker?.Hide();
            _wasAttacking = false;
            return;
        }

        bool enemy = TeamRules.IsEnemySide(_prop.side);
        if (_prop.isAttack && !_wasAttacking && !_prop.isRemoteAtk && _prop.target &&
            _prop.target.TryGetComponent(out GameObjectProperty target) &&
            !TeamRules.IsSameAlliance(_prop.side, target.side) && IsInContact(target))
        {
            if (enemy)
                _ringUntil = Time.time + .45f;
            else if (_prop.target.TryGetComponent(out CharacterAI defender) &&
                     TeamRules.IsEnemySide(defender._prop.side))
                defender._ringUntil = Time.time + .45f;
        }
        _wasAttacking = _prop.isAttack;

        if (!enemy)
        {
            _enemyMarker?.Hide();
            return;
        }

        if (_enemyMarker == null)
            _enemyMarker = new EnemyTroopMarker(this, _health);
        _enemyMarker.Refresh(_ringUntil - Time.time);
    }

    private bool IsInContact(GameObjectProperty target)
    {
        Vector3 delta = transform.position - target.transform.position;
        Vector2 reach = ((Vector2)_prop.occupySpace + target.occupySpace) * .5f + Vector2.one;
        return Mathf.Abs(delta.x) <= reach.x && Mathf.Abs(delta.y) <= reach.y;
    }
    #endregion

    public float MoveSpeed => _prop.moveSpeed;                                          // 当前角色的移动速度。
    internal HoverCollapseWinchWeapon CollapseWinch { get; set; }

    #region 受击与 AI 行为
    /// <summary>
    /// 沿二次贝塞尔曲线完成击退，落点仍使用原有击退距离。
    /// </summary>
    protected virtual void Repel()
    {
        if (!_prop.repelInitialized)
            _prop.StartRepel(transform.position, _prop.repelDistance);

        _prop.repelElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_prop.repelElapsed / _prop.repelDuration);
        float inv = 1f - t;
        transform.position = inv * inv * _prop.repelStart +
            2f * inv * t * _prop.repelControl + t * t * _prop.repelEnd;
        _prop.repelDistance = (_prop.repelEnd.x - _prop.repelStart.x) * (1f - t);
        if (t >= 1f)
        {
            _prop.isRepel = false;
            _prop.repelInitialized = false;
            _prop.IsGroundPulled = false;
        }
    }

    /// <summary>
    /// 按顺序执行 AI 行为，首个返回成功的行为会阻止后续行为；
    /// 畏惧（FearState 激活）时跳过全部索敌/寻路/攻击行为，改为随机乱跑；
    /// 完成后将攻击状态同步到 Animator。
    /// </summary>
    protected virtual void AIBehaviour()
    {
        FearState fear = GetComponent<FearState>();
        if (fear != null && fear.IsActive)
        {
            // 畏惧：停止索敌与攻击，随机乱跑直到状态结束。
            fear.DoFearMove(gameObject, _prop, _health);
        }
        else
        {
            foreach (var behaviour in Behaviours)
            {
                if(!behaviour)
                    continue;
                if(behaviour.AIBehaviour(gameObject, _prop, _health))
                    break;
            }
        }
        if(_animator)
            _animator.SetBool("IsAtt", _prop.isAttack);
    }
    #endregion

    #region 帧更新回调
    /// <summary>
    /// 活着时每帧先处理击退位移，再执行一轮 AI 行为决策，最后把位置钳回地图内
    /// （单位禁锢：移动、击退或任何行为位移都不能把单位送出地图格之外）。
    /// </summary>
    void Update()
    {
        if (_prop.isDead || IsInPortalPassage || (_health && _health.IsReforming) || MainBaseHeroSummoning.IsSelectionPending)
            return;

        if (_prop.MinecartCarrier || (CollapseWinch && !_prop.isRepel))
        {
            _prop.isAttack = false;
            if (_animator) _animator.SetBool("IsAtt", false);
            ConfineToMap();
            return;
        }

        if (_prop.isRepel)
        {
            bool pulling = _prop.IsGroundPulled;
            Repel();
            if (pulling)
            {
                ConfineToMap();
                return;
            }
        }
        AIBehaviour();
        UpdateAttackLatch();
        ConfineToMap();
    }

    /// <summary>把角色位置钳回地图网格内（经 MapCells 统一入口）。</summary>
    private void ConfineToMap() => _prop.ConfineToBattlefield();
    #endregion

    #region 攻击安全钳
    /// <summary>
    /// 安全钳：攻击动画事件未回调 StopShoot（预制体动画事件缺配）时强制收招。
    /// 否则 isAttack 永久为 true，Attack 行为每帧返回 true 阻塞其余行为，
    /// 单位会永久站在原地不寻敌、不移动（“生产了却不作为”的根因之一）。
    /// </summary>
    private void UpdateAttackLatch()
    {
        if (!_prop.isAttack || (_bossAttack && _bossAttack.IsExecutingAttack))
        {
            _attackLatchStamp = -1f;
            return;
        }

        if (_attackLatchStamp < 0f)
        {
            _attackLatchStamp = Time.time;
            return;
        }

        // 余音绕梁会减慢出手事件，安全钳也应只计入这一帧实际推进的攻击时间。
        if (_prop.BellAttackRate < 1f)
            _attackLatchStamp += Time.deltaTime * (1f - _prop.BellAttackRate);

        if (Time.time - _attackLatchStamp > AttackLatchLimit)
        {
            StopShoot();
            _attackLatchStamp = -1f;
        }
    }
    #endregion

    #region 投射物攻击
    /// <summary>
    /// 从资源缓存和对象池取得攻击预制体，在发射点生成投射物，
    /// 写入攻击力、阵营、击退、来源和目标后发布攻击事件。
    /// </summary>
    public void ShootProjectile() => ShootProjectileScaled(1f);

    internal void ShootProjectileScaled(float attackMultiplier, int strikeMultiplier = 1, ThreeHandAbility lifeStealOwner = null)
    {
        if (_prop == null || (_health && _health.IsReforming) || _prop.MinecartCarrier || CollapseWinch ||
            (!attackPrefabOverride && string.IsNullOrEmpty(_prop.atkObj))) return;

        GameObject atkPrefab = ResolveAttackPrefab();
        if (atkPrefab == null)
        {
            // 弹幕未缓存（如运行时召唤单位的弹幕不在关卡预载清单内）：补发预载，
            // 下一轮攻击即可使用——避免"动画播放了但没有弹幕、无伤害"的静默失败。
            ResourceManager.Instance.LoadExtraResourceAsync<GameObject>(_prop.atkObj);
            return;
        }

        int attack = attackMultiplier == 1f ? _prop.atk : Mathf.RoundToInt(_prop.atk * attackMultiplier);
        if (strikeMultiplier > 1) attack = (int)System.Math.Min(int.MaxValue, (long)attack * strikeMultiplier);
        int engineering = attackMultiplier == 1f ? _prop.EngineeringDamage :
            Mathf.RoundToInt(_prop.EngineeringDamage * attackMultiplier);
        if (strikeMultiplier > 1) engineering = (int)System.Math.Min(int.MaxValue, (long)engineering * strikeMultiplier);
        if (atkPrefab.TryGetComponent(out FollowerProjectile follower) && follower.ContactMelee)
        {
            if (!TryGetFollowerContact(out GameObject target, out Vector3 impact)) return;
            LaunchAttack(atkPrefab, target, attack, _prop.repel, borrowedAim: impact, contactStrike: true, engineeringDamage: engineering);
        }
        else
            LaunchAttack(atkPrefab, _prop.target, attack, _prop.repel, lifeStealOwner: lifeStealOwner, engineeringDamage: engineering);
        _prop.OnAtt?.Invoke();
    }

    private HashSet<GameObject> _followerContactCandidates;
    private List<GameObjectProperty> _followerHostileEngineers;

    private bool TryGetFollowerContact(out GameObject target, out Vector3 impact)
    {
        target = null;
        impact = default;
        if (_prop.isDead) return false;

        RectInt ownCells = CharacterBase.OccupiedCells(_prop);
        GameObject locked = _prop.target;
        if (locked && locked.TryGetComponent(out GameObjectProperty enemy) && IsFollowerContactTarget(enemy))
        {
            RectInt enemyCells = CharacterBase.OccupiedCells(enemy);
            bool faceLeft = enemyCells.xMin == ownCells.xMin ? _prop.isFacingLeft : enemyCells.xMin < ownCells.xMin;
            if (CharacterBase.AttackCells(ownCells.min, _prop.occupySpace, _prop.atkRange, faceLeft).Overlaps(enemyCells))
                target = locked;
        }

        // If the locked target left during the wind-up, finish the same swing against
        // one enemy in the current facing's melee cells. Do not retarget the AI itself.
        if (!target)
            target = FindFollowerContactFallback(ownCells);

        if (!target) return false;
        impact = target.TryGetComponent(out Collider2D hitbox) && hitbox.enabled
            ? hitbox.bounds.center : target.transform.position;
        return true;
    }

    private GameObject FindFollowerContactFallback(RectInt ownCells)
    {
        if (_prop.atkRange.x <= 0 || _prop.atkRange.y <= 0) return null;

        RectInt range = CharacterBase.AttackCells(ownCells.min, _prop.occupySpace, _prop.atkRange, _prop.isFacingLeft);
        GameObjectProperty nearest = null;
        float bestDistance = float.PositiveInfinity;
        var map = MapCells.Instance;
        if (map)
        {
            _followerContactCandidates ??= new HashSet<GameObject>();
            map.CollectOccupiersInBounds(range.min, range.max - Vector2Int.one, _followerContactCandidates);
            foreach (GameObject candidate in _followerContactCandidates)
                if (candidate && candidate.TryGetComponent(out GameObjectProperty unit)) Consider(unit);
            _followerContactCandidates.Clear();
        }

        // Engineers can be targetable without registering grid occupancy.
        _followerHostileEngineers ??= new List<GameObjectProperty>();
        TeamCommander.CollectHostileEngineers(_prop.side, _followerHostileEngineers);
        foreach (GameObjectProperty engineer in _followerHostileEngineers)
            Consider(engineer);
        _followerHostileEngineers.Clear();
        return nearest ? nearest.gameObject : null;

        void Consider(GameObjectProperty candidate)
        {
            if (!IsFollowerContactTarget(candidate) || !range.Overlaps(CharacterBase.OccupiedCells(candidate)))
                return;

            float distance = ((Vector2)(candidate.transform.position - transform.position)).sqrMagnitude;
            if (!nearest || distance < bestDistance ||
                (distance == bestDistance && candidate.GetInstanceID() < nearest.GetInstanceID()))
            {
                nearest = candidate;
                bestDistance = distance;
            }
        }
    }

    private bool IsFollowerContactTarget(GameObjectProperty candidate)
    {
        if (!candidate || !candidate.isActiveAndEnabled || candidate.isDead || candidate.isUntargetable ||
            TeamRules.IsSameAlliance(_prop.side, candidate.side))
            return false;

        if (candidate.TryGetComponent(out CharacterHealth health))
            return !health.IsDead() && !health.IsReforming;
        if (candidate.TryGetComponent(out BuildingHealth building))
            return !building.IsDead();
        return candidate.TryGetComponent<EngineerController>(out _);
    }

    internal GameObject ResolveAttackPrefab() => attackPrefabOverride ? attackPrefabOverride :
        ResourceManager.Instance && !string.IsNullOrEmpty(_prop.atkObj) ? ResourceManager.Instance.GetGameObject(_prop.atkObj) : null;

    /// <summary>通过同一个发射入口创建攻击物，供具有多个攻击通道的角色重用。</summary>
    internal void LaunchAttack(GameObject atkPrefab, GameObject target, int attack, float repel,
        float muzzleOffset = 0f, Vector3? borrowedAim = null, bool contactStrike = false,
        ThreeHandAbility lifeStealOwner = null, int engineeringDamage = 0)
    {
        if (!atkPrefab || !GameObjectPool.Instance) return;
        GameObject projectile = GameObjectPool.Instance.Get(atkPrefab);                 // 从对象池取得的投射物实例。
        if (projectile != null)
        {
            // print(name + "  ShootProjectile");
            if(shootPoint)
                projectile.transform.position = shootPoint.transform.position;
            else
                projectile.transform.position = transform.position;
            projectile.transform.position += Vector3.up * muzzleOffset;

            projectile.transform.right = _prop.isFacingLeft ? Vector3.left : Vector3.right;
            DamageSource ds = projectile.GetComponent<DamageSource>();                  // 接收本次攻击数据的伤害源组件。
            if (ds != null)
            {
                ds.damage.initialDamage = attack;
                ds.damage.engineeringDamage = Mathf.Max(0, engineeringDamage);
                ds.damage.source = gameObject;
                ds.damage.side = _prop.side;
                ds.damage.repel = repel;
                // ds.damage.target = _prop.target;
                ds.target = target;
                ds.damage.type = DamageType.normal;
                if (ds is FollowerProjectile follower) follower.BindShooter(_prop);
                if (ds is ForkApprenticeProjectile forkStrike) forkStrike.BindShooter(_prop);
                if (ds is ThreeHandProjectile handStrike) handStrike.BindStrike(_prop, lifeStealOwner);
            }

            // 近战类攻击物（无追踪组件、无刚体自驱、非召唤单位）：直接放到目标身上并转向朝敌，
            // 保证命中判定成立且视觉上正面命中——否则“攻击范围判定通过但攻击物够不到目标”
            // 会表现为互相背身空 A。
            ProjectileDirector director = projectile.GetComponent<ProjectileDirector>();
            if (director && !borrowedAim.HasValue && ds is BuildingPierceProjectile && target &&
                target.TryGetComponent(out Collider2D buildingHitbox) && buildingHitbox.enabled)
                borrowedAim = buildingHitbox.bounds.center;
            if (contactStrike && borrowedAim.HasValue)
            {
                Vector3 offset = projectile.TryGetComponent(out Collider2D hitbox)
                    ? hitbox.transform.TransformVector(hitbox.offset) : Vector3.zero;
                projectile.transform.position = borrowedAim.Value - offset;
            }
            else if (director && borrowedAim.HasValue)
                director.AimFirstStepAt(borrowedAim.Value);
            else if (director == null && ds != null && ds.target != null &&
                projectile.GetComponent<DerivativeProjectile>() == null &&
                projectile.GetComponent<Rigidbody2D>() == null &&
                projectile.GetComponent<ISummonedUnit>() == null)
            {
                projectile.transform.position = ds.target.transform.position;
                projectile.transform.right =
                    ds.target.transform.position.x >= transform.position.x
                        ? Vector3.right
                        : Vector3.left;
            }

            // 若生成的对象是召唤单位（实现 ISummonedUnit），把攻击者注入为创造者。
            ISummonedUnit summoned = projectile.GetComponent<ISummonedUnit>();
            if (summoned != null)
            {
                summoned.SetCreator(gameObject);

                // 召唤单位自身还会发射弹幕（如 Ruifa M 的 Bullet-Ruifa M）：
                // 它的弹幕不在关卡预载清单内，召唤时补发预载，保证镜像开火时弹幕已缓存。
                GameObjectProperty mirrorProp = projectile.GetComponent<GameObjectProperty>();
                if (mirrorProp != null && !string.IsNullOrEmpty(mirrorProp.atkObj) &&
                    ResourceManager.Instance.GetGameObject(mirrorProp.atkObj) == null)
                {
                    ResourceManager.Instance.LoadExtraResourceAsync<GameObject>(mirrorProp.atkObj);
                }
            }
        }
    }

    /// <summary>
    /// 清除角色攻击状态，通常由攻击动画事件在一次攻击结束时调用。
    /// </summary>
    public void StopShoot() => _prop.isAttack = false;
    #endregion
    
}
