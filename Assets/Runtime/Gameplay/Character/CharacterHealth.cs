using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[RequireComponent(typeof(GameObjectProperty))]
public class CharacterHealth : MonoBehaviour, ICollide
{
    private struct HitColorTarget
    {
        public Renderer renderer;                                                                       // 需要参与受击闪色的渲染器。
        public int colorProperty;                                                                       // 材质使用的颜色属性 ID。
        public Color originalColor;                                                                     // 受击前需要恢复的原始颜色。
    }

    public int HP => _prop != null ? _prop.currentHp : 0;                                               // 当前生命值的安全只读访问器。
    internal bool IsReforming { get; set; }
    // IStageComponent removed; data handled by GameObjectProperty
    private CharacterHealth _effectReceiver;

    /// <summary>设置承担本单位入伤与减益的存活守卫，传入空引用即解除。</summary>
    internal void SetEffectReceiver(CharacterHealth receiver) => _effectReceiver = receiver == this ? null : receiver;

    internal CharacterHealth EffectReceiver => _effectReceiver && _effectReceiver.isActiveAndEnabled &&
        _effectReceiver._prop && !_effectReceiver._prop.isDead && !_effectReceiver.IsReforming ? _effectReceiver : null;

    /// <summary>单位死亡时触发，参数为死亡单位；供死亡表现、掉落等扩展订阅。</summary>
    public event Action<GameObject> Died;
    public GameObject HpBarUp;                                                                          // 通过横向缩放显示剩余生命的前景条。
    public GameObject HpBarBottom;                                                                      // 血条背景对象。
    [Tooltip("勾选后血条常显、不自动隐藏（Boss 血条用）")]
    public bool alwaysShowBar = false;                                                                  // 血条是否常显。
    [SerializeField, Tooltip("死亡后由同一物体上的演出组件负责动画与回收。")]
    private bool customDeathPresentation;
    private float hitFlashDuration = 0.3f;                                                              // 受击红色闪烁持续时间。
    private float jellyDuration = 0.6f;                                                                 // 受击果冻形变持续时间。
    private float jellyFrequency = 2f;                                                                  // 受击形变的振荡频率。
    private float jellyAmplitude = 0.1f;                                                                // 受击时向上弹动的最大幅度。
    [SerializeField, Min(0.1f), Tooltip("果冻强度的击退参考值：实际击退值等于该值时果冻为原版基准强度（默认 1 = 1 点击退即基准）")]
    private float jellyRepelReference = 1f;                                                             // 果冻强度与击退值联动的参考击退值。
    [SerializeField, Min(1f), Tooltip("果冻强度的放大上限：击退值远超参考值时，果冻最多放大到基准的该倍数（防止缩放反向）")]
    private float jellyMaxFactor = 3f;                                                                  // 果冻强度放大上限。
    
    [SerializeField, Tooltip("死亡翻滚的基础角速度（度/秒），每个单位会按抛飞节奏变化")]
    private float deathAngularSpeed = 180f;                                                             // 死亡掉落期间的旋转角速度。
    [SerializeField, Tooltip("死亡掉落结束时的透明度（半透明）")]
    private float deathFadeAlpha = 0.5f;                                                                // 死亡掉落结束时的透明度。
    [SerializeField, Tooltip("死亡掉落结束时的变黑系数（0.4 = 亮度降到 40%）")]
    private float deathDarkFactor = 0.4f;                                                               // 死亡掉落结束时的变暗系数。
    // 表现单独取样，群体阵亡的错落节奏不消耗战斗判定使用的随机数。
    private static readonly System.Random DropVariation = new System.Random(1543);
    private Vector3 _deathStartPosition;
    private Quaternion _deathStartRotation;
    private GameObjectProperty _prop;                                                                   // 提供生命、阵营、击退和状态数据的角色属性。
    private float hideTime = -1f;                                                                       // 血条自动隐藏时间，负数表示未计时。
    private Coroutine _hitEffectCoroutine;                                                              // 当前受击闪色与形变协程。
    private Coroutine _deathEffectCoroutine;                                                            // 当前死亡抛飞协程。
    private Vector3 _hitEffectBasePosition;                                                             // 受击形变开始前的世界坐标。
    private int _hitEffectScaleRevision;
    private Vector3 _hitEffectBaseScale;                                                                // 受击形变开始前的局部缩放。
    private bool _hasHitEffectState;                                                                    // 是否保存了需要恢复的受击变换状态。
    private bool _jellyPlayed;                                                                          // 本次受击是否播放了果冻形变（无击退命中不播，也不做变换恢复）。
    private readonly System.Collections.Generic.List<HitColorTarget> _hitColorTargets =
        new System.Collections.Generic.List<HitColorTarget>();                                          // 可参与受击闪色的渲染目标。
    private MaterialPropertyBlock _hitPropertyBlock;                                                    // 不实例化材质即可修改颜色的属性块。
    private HeavyWoundState _heavyWound;                                                                // 缓存的“重伤”状态组件（低血量时挂载一次，避免每帧 GetComponent）。
    private Quaternion _launchBaseRotation;
    private float _launchTilt;
    private Vector3 _barUpBaseScale = Vector3.one;                                                      // 前景血条在预制体里的设计缩放。
    private Vector3 _barBottomBaseScale = Vector3.one;                                                  // 背景血条在预制体里的设计缩放。
    private Vector3 _bossBarOffset, _barParentScale;
    private UnitFreezeLock _impactLock;

    // ── 统一生命扩展点（有序登记，登记顺序即执行顺序；登记方须在 OnDisable 对称注销）──────────
    private readonly List<Func<Damage, int>> _damageModifiers = new List<Func<Damage, int>>(4);         // 入伤修正器：护盾吸收/减伤/反击，正式扣血前依序修正最终伤害。
    private readonly List<Func<BuffBase, bool>> _buffFilters = new List<Func<BuffBase, bool>>(4);       // 状态过滤器：免疫/转化，返回 true 表示已接管、不再施加。
    private GiantBuff _trainingGiant;
    private RageBuff _trainingRage;
    private ConcentratedBuff _trainingConcentration;
    private FalseLifeBuff _trainingFalseLife;
    private readonly List<Func<Damage, bool>> _deathRevivers = new List<Func<Damage, bool>>(4);         // 死亡复活器：假死/晶化复活，返回 true 表示已接管、跳过常规死亡。

    #region 生命周期与碰撞回调
    /// <summary>
    /// 对象从池中启用时清除旧协程和受击状态，并重置血条隐藏计时与显示状态。
    /// </summary>
    private void OnEnable()
    {
        _hitEffectCoroutine = null;
        _deathEffectCoroutine = null;
        _hasHitEffectState = false;
        hideTime = -1f;
        ApplyBarVisual();
        SetBarActive(false);
    }

    /// <summary>
    /// 缓存角色属性组件，创建材质属性块，并收集支持颜色修改的子级渲染器。
    /// </summary>
    private void Awake()
    {
        _prop = GetComponent<GameObjectProperty>();
        _hitPropertyBlock = new MaterialPropertyBlock();
        if (GlobalRuleManager.IronVanguardActive) PrepareTrainedResolute();
        CacheHitColorTargets();

        // 缓存血条在预制体里的设计缩放：运行时刷新只在设计缩放基础上叠加血量比例与补偿，
        // 不覆盖设计师对血条的整体缩放（与建筑血条同一规则）。
        if (HpBarUp != null)
            _barUpBaseScale = HpBarUp.transform.localScale;
        if (HpBarBottom != null)
            _barBottomBaseScale = HpBarBottom.transform.localScale;
        if (HpBarUp && HpBarBottom && HpBarUp.transform.parent == HpBarBottom.transform.parent &&
            HpBarUp.TryGetComponent(out SpriteRenderer fill) && HpBarBottom.TryGetComponent(out SpriteRenderer frame) &&
            frame.sprite && fill.sprite && frame.sprite.name == "Boss blood_0" && fill.sprite.name == "Boss blood_1")
        {
            // 原画的透明槽中心与填色中心相对各自左中轴点分别为 (720,6.5)、(516,-1) 像素。
            // 框压在填色之上，每边向框内多铺约 3 个源像素，盖住圆角和缩放取样边缘。
            _barUpBaseScale = Vector3.Scale(_barBottomBaseScale, new Vector3(1.006f, 1.072f, 1f));
            _bossBarOffset = new Vector3(720f - 516f * 1.006f, 6.5f + 1.072f, 0f) / frame.sprite.pixelsPerUnit;
            frame.sortingOrder = fill.sortingOrder + 1;
        }
    }

    /// <summary>
    /// 对象停用时停止受击和死亡协程，并恢复所有被特效修改的颜色与变换。
    /// </summary>
    private void OnDisable()
    {
        _impactLock = null;
        if (_hitEffectCoroutine != null)
        {
            StopCoroutine(_hitEffectCoroutine);
            _hitEffectCoroutine = null;
        }
        if (_deathEffectCoroutine != null)
        {
            StopCoroutine(_deathEffectCoroutine);
            _deathEffectCoroutine = null;
            transform.SetPositionAndRotation(_deathStartPosition, _deathStartRotation);
        }
        RestoreOriginalColors();
        RestoreHitTransform();
    }

    /// <summary>
    /// 比较伤害来源阵营与角色阵营，判断是否应忽略友方碰撞。
    /// 队伍规则：奇数队 = 友方、偶数队 = 敌方，同奇偶视为同一阵线。
    /// </summary>
    /// <param name="damage">包含伤害来源阵营的数据。</param>
    /// <returns>来源队伍与角色队伍同属一个阵线时返回 <see langword="true"/>。</returns>
    public bool IsFriendly(Damage damage)
    {
        // 队伍规则：同奇偶 = 友军（奇数↔奇数、偶数↔偶数），奇偶互敌。
        return TeamRules.IsSameAlliance(damage.side, _prop.side);
    }

    /// <summary>
    /// 处理敌方伤害碰撞：向角色挂载伤害携带的 Buff，再进入统一结算
    /// （受击事件、扣血、击退、跳字和死亡处理）。
    /// </summary>
    /// <param name="damage">碰撞源携带的伤害、阵营、击退和 Buff 数据。</param>
    /// <returns>经过伤害计算器处理后的伤害结果；角色已死亡时原样返回。</returns>
    public Damage OnCollide(Damage damage)
    {
        if (_prop.isDead || IsReforming) return damage;
        if (EffectReceiver is CharacterHealth receiver)
        {
            damage.target = receiver.gameObject;
            return receiver.OnCollide(damage);
        }
        damage.target = gameObject;
        if (!DamageComputor.HasBuildingTrait(_prop) && DamageComputor.IsEngineeringOnly(damage))
            return DamageComputor.ImmuneResult(damage);
        if (ShieldSpell.TryBlock(_prop, ref damage))
            return damage;

        if(damage.buffs != null && damage.buffs.Length > 0)
        {
            foreach(var buff in damage.buffs)
            {
                ApplyBuff(buff, damage);
            }
        }

        return ResolveDamage(damage);
    }

    /// <summary>
    /// 统一状态入口（生命框架）：执行 BuffBase.ApplyBuff、写入施加时间，并按 Buff/Debuff
    /// 类型登记到 GameObjectProperty.currentBuff/currentDebuff（同实例重复施放只保留一条登记，
    /// 层数/刷新策略由各状态组件自行管理）。
    /// 兵种/能力脚本只通过本入口施加状态，不得直接增删 currentBuff/currentDebuff。
    /// </summary>
    /// <param name="buff">需要施加的状态实例。</param>
    /// <param name="damage">来源伤害数据（含施法者与阵营，可传 DefaultDamage）。</param>
    /// <returns>目标存活且施加成功时返回 <see langword="true"/>。</returns>
    public bool ApplyBuff(BuffBase buff, Damage damage)
    {
        if (buff == null || _prop == null || _prop.isDead || IsReforming)
            return false;

        if (buff.isDeBuff && EffectReceiver is CharacterHealth receiver)
        {
            damage.target = receiver.gameObject;
            return receiver.ApplyBuff(buff, damage);
        }

        // 免疫可针对任意状态；减益转化器自行判断 isDeBuff。
        for (int i = 0; i < _buffFilters.Count; i++)
        {
            if (_buffFilters[i](buff))
                return false;
        }

        if (!buff.ApplyAccepted(_prop, damage))
            return false;

        _prop.RecordStatus(buff);
        return true;
    }

    /// <summary>
    /// 不带来源信息的统一状态入口（等价于 ApplyBuff(buff, Damage.DefaultDamage)）。
    /// </summary>
    public bool ApplyBuff(BuffBase buff)
    {
        return ApplyBuff(buff, Damage.DefaultDamage);
    }

    internal void ApplyTrainedFalseLifeLayers(int layers)
    {
        if (!_trainingFalseLife)
        {
            _trainingFalseLife = gameObject.AddComponent<FalseLifeBuff>();
            _trainingFalseLife.IsPermanent = true;
        }
        for (int i = 0; i < layers; i++)
            ApplyBuff(_trainingFalseLife);
    }

    private ResoluteBuff trainingResolute;

    // Only called while setting up a match or initializing a newly created actor.
    internal void PrepareTrainedResolute()
    {
        if (trainingResolute || !TryGetComponent<CharacterBase>(out _)) return;
        trainingResolute = gameObject.AddComponent<ResoluteBuff>();
        trainingResolute.SetDuration(0f);
        if (!TryGetComponent<ResoluteState>(out _))
            gameObject.AddComponent<ResoluteState>().enabled = false;
    }

    internal void ApplyTrainedResolute()
    {
        if (trainingResolute) ApplyBuff(trainingResolute);
    }

    internal void ApplyTrainedRage()
    {
        if (!_trainingRage)
        {
            _trainingRage = gameObject.AddComponent<RageBuff>();
            _trainingRage.IsPermanent = true;
        }
        ApplyBuff(_trainingRage);
    }

    internal void ApplyTrainedSizeBuff(int stacks)
    {
        if (stacks == 0) return;

        BuffBase buff;
        if (stacks > 0)
        {
            if (!_trainingGiant) _trainingGiant = gameObject.AddComponent<GiantBuff>();
            buff = _trainingGiant;
        }
        else
        {
            if (!_trainingConcentration) _trainingConcentration = gameObject.AddComponent<ConcentratedBuff>();
            buff = _trainingConcentration;
        }

        buff.IsPermanent = true;
        for (int i = 0; i < Mathf.Abs(stacks); i++)
            ApplyBuff(buff);
    }

    /// <summary>
    /// 统一状态注销入口：从 currentBuff/currentDebuff 移除该状态实例的登记。
    /// 多层状态仅在所有剩余层结束后调用（重复调用幂等）；业务脚本不得直接 Remove 状态列表。
    /// </summary>
    /// <param name="buff">需要注销的状态实例。</param>
    public void RemoveBuff(BuffBase buff)
    {
        if (buff == null || _prop == null)
            return;

        _prop.ForgetStatus(buff);
    }

    #region 统一生命扩展点（有序登记，登记方须在 OnDisable 对称注销）
    /// <summary>登记入伤修正器（护盾吸收/减伤/反击），登记顺序即修正顺序；重复登记同一委托只保留一条。</summary>
    public void RegisterDamageModifier(Func<Damage, int> modifier)
    {
        if (modifier != null && !_damageModifiers.Contains(modifier))
            _damageModifiers.Add(modifier);
    }

    /// <summary>注销入伤修正器。</summary>
    public void UnregisterDamageModifier(Func<Damage, int> modifier)
    {
        _damageModifiers.Remove(modifier);
    }

    /// <summary>登记状态过滤器（免疫/转化，返回 true 表示已接管、不再施加）；登记顺序即询问顺序。</summary>
    public void RegisterBuffFilter(Func<BuffBase, bool> filter)
    {
        if (filter != null && !_buffFilters.Contains(filter))
            _buffFilters.Add(filter);
    }

    /// <summary>注销状态过滤器。</summary>
    public void UnregisterBuffFilter(Func<BuffBase, bool> filter)
    {
        _buffFilters.Remove(filter);
    }

    /// <summary>登记死亡复活器（返回 true 表示已接管死亡、跳过常规死亡流程）；登记顺序即询问顺序。</summary>
    public void RegisterDeathReviver(Func<Damage, bool> reviver)
    {
        if (reviver != null && !_deathRevivers.Contains(reviver))
            _deathRevivers.Add(reviver);
    }

    /// <summary>注销死亡复活器。</summary>
    public void UnregisterDeathReviver(Func<Damage, bool> reviver)
    {
        _deathRevivers.Remove(reviver);
    }
    #endregion

    /// <summary>
    /// 初始化血条填充比例，并在角色开始时隐藏血条。
    /// 勾选 alwaysShowBar（Boss 血条用）时保持常显。
    /// </summary>
    private void Start()
    {
        ApplyBarVisual();
        if (!alwaysShowBar)
            SetBarActive(false);
    }

    /// <summary>
    /// 到达预定隐藏时间时关闭血条并清除计时状态；
    /// 生物单位血量降到 30% 以下时自动获得“重伤”状态（状态组件不存在时挂载一次，
    /// 之后缓存复用，不在每帧重复 GetComponent/AddComponent；
    /// 效果与解除由重伤状态自身管理；阈值与 HeavyWoundState 的 lowHpPercent 默认一致）。
    /// </summary>
    private void Update()
    {
        if (_impactLock && !_impactLock.AdvanceImpact()) _impactLock = null;
        if (!alwaysShowBar && hideTime >= 0f && Time.time >= hideTime)
        {
            SetBarActive(false);
            hideTime = -1f;
        }

        if (_deathEffectCoroutine == null && _prop != null && !_prop.isDead && _prop.maxHp > 0 &&
            _prop.currentHp <= _prop.maxHp * 0.3f)
        {
            // 只查一次：重伤状态随单位生命周期常驻，缓存引用即可。
            if (_heavyWound == null)
                _heavyWound = GetComponent<HeavyWoundState>();
            if (_heavyWound == null)
                _heavyWound = gameObject.AddComponent<HeavyWoundState>();
            _heavyWound.enabled = true;
        }
    }
    #endregion

    #region 生命值与游戏逻辑
    /// <summary>
    /// 将百分比限制在 0 到 1 后换算为当前生命，更新死亡标记并刷新血条。
    /// </summary>
    /// <param name="percent">相对于最大生命值的目标比例。</param>
    public void SetPercentHp(float percent)
    {
        _prop.currentHp = Mathf.RoundToInt(_prop.maxHp * Mathf.Clamp01(percent));
        _prop.isDead = _prop.currentHp <= 0;
        ApplyBarVisual();
        ShowBarTemporarily();
    }

    /// <summary>
    /// 按当前生命值刷新血条，并重新开始自动隐藏计时。
    /// </summary>
    public void SetHpbar()
    {
        ApplyBarVisual();
        ShowBarTemporarily();
    }

    /// <summary>
    /// 计算并扣除最终伤害，启动受击效果和血条显示，写入击退状态；
    /// 生命归零时进入死亡流程，并显示伤害跳字。
    /// </summary>
    /// <param name="damage">需要应用到角色的原始伤害数据。</param>
    /// <returns>写入最终伤害值后的计算结果。</returns>
    public Damage TakeDamage(Damage damage)
    {
        if (IsReforming) return damage;
        if (!_prop.isDead && EffectReceiver is CharacterHealth receiver)
        {
            damage.target = receiver.gameObject;
            return receiver.TakeDamage(damage);
        }
        damage.target = gameObject;
        if (!DamageComputor.HasBuildingTrait(_prop) && DamageComputor.IsEngineeringOnly(damage))
            return DamageComputor.ImmuneResult(damage);
        if (ShieldSpell.TryBlock(_prop, ref damage)) return damage;
        return ResolveDamage(damage);
    }

    private Damage ResolveDamage(Damage damage)
    {
        Damage d = DamageComputor.DamageCompute(damage, _prop, DamageComputor.HasBuildingTrait(_prop));
        if (_prop.isDead)
            return d;

        // 统一入伤修正（护盾吸收/减伤/反击等）：按登记顺序在正式扣血前修正本次已结算伤害，
        // 保证同一次攻击只结算一遍伤害，不允许实现方预先回血抵消。
        for (int i = 0; i < _damageModifiers.Count; i++)
            d.finalDamage = _damageModifiers[i](d);

        // 受击事件：在正式扣血前发布，携带唯一一次结算后的伤害数据
        // （订阅方不得重复结算伤害或直接改血）。
        _prop.OnHitted?.Invoke(d);

        _prop.currentHp = Mathf.Max(_prop.currentHp - d.finalDamage, 0);

        // 先写入击退（特效按实际击退值缩放果冻强度，需在特效启动前就绪）。
        float tilt = 0f;
        if (_prop.blockHits > 0)
        {
            // 坚毅格挡：本次伤害已被降为 1 点，免疫击退，并消耗一层格挡。
            _prop.blockHits--;
            // 本次格挡也要终止刚才由眩晕锁推进的弧线，避免解控后补走旧轨迹。
            if (_impactLock && _prop.isRepel && !_prop.IsGroundPulled)
                _prop.StartRepel(transform.position, 0f);
            _impactLock = null;
            _prop.repelDistance = 0f;
        }
        else
        {
            // 重伤等倍率修正：受击退倍率（默认 1，重伤时 1.3）在最终击退位移上乘算。
            float distance = d.repel / _prop.antiRepel * d.collideDir * _prop.repelTakenMultiplier;
            if (damage.advanceRepelDuringStun && (d.finalDamage <= 0 || d.missed)) distance = 0f;
            _prop.StartRepel(transform.position, distance);
            _impactLock = damage.advanceRepelDuringStun && _prop.isRepel ? GetComponent<UnitFreezeLock>() : null;
            GroundLaunch launch = damage.groundLaunch;
            if (launch.duration > 0f && _prop.isRepel && d.finalDamage > 0 && !d.missed)
            {
                if (MapCells.Instance) _prop.repelEnd = MapCells.Instance.ClampToMap(_prop.repelEnd, _prop.occupySpace);
                _prop.repelControl = (_prop.repelStart + _prop.repelEnd) * .5f + Vector3.up * launch.height;
                if (MapCells.Instance) _prop.repelControl = MapCells.Instance.ClampToMap(_prop.repelControl, _prop.occupySpace);
                _prop.repelDuration = launch.duration;
                tilt = launch.tilt;
            }
        }

        if (!damage.hasCustomHitVisual) RestartHitEffect(tilt);
        ShowBarTemporarily();
        if(_prop.currentHp <= 0)
        {
            // 死亡前依次询问死亡复活器：任一接管（假死/晶化复活）则跳过常规死亡流程。
            bool revived = false;
            for (int i = 0; i < _deathRevivers.Count && !revived; i++)
                revived = _deathRevivers[i](d);
            if (!revived)
                Die(d, damage.useRepelPathOnDeath);
        }
        if (d.missed)
            DamageTextPool.Instance?.ShowMiss(transform.position + Vector3.up);
        else
            DamageTextPool.Instance?.ShowDamage(d, transform.position + Vector3.up);
        return d;
    }

    /// <summary>
    /// 为存活角色恢复生命，限制为最大生命值，并显示血条和治疗跳字。
    /// 受到治疗倍率（重伤时 0.5）作用于本次治疗量。
    /// </summary>
    /// <param name="value">计划恢复的生命值。</param>
    public void Heal(int value) => Heal(value, true);

    // Area spells with their own feedback can display it only when health actually increases.
    internal int Heal(int value, bool showStandardFeedback)
    {
        if (_prop.isDead || IsReforming)
            return 0;

        int previousHp = _prop.currentHp;
        int healValue = Mathf.Max(0, Mathf.RoundToInt(value * _prop.healTakenMultiplier));
        _prop.currentHp = Mathf.Min(_prop.currentHp + healValue, _prop.maxHp);
        if (showStandardFeedback)
        {
            ShowBarTemporarily();
            DamageTextPool.Instance?.ShowHeal(healValue, transform.position + Vector3.up * 1.5f);
        }
        else ApplyBarVisual();
        return _prop.currentHp - previousHp;
    }

    /// <summary>
    /// 将角色恢复到最大生命值、清除死亡标记并刷新血条。
    /// </summary>
    public void RestoreFullHp()
    {
        _prop.currentHp = _prop.maxHp;
        _prop.isDead = false;
        ApplyBarVisual();
    }

    /// <summary>
    /// 将当前生命直接设为零，并使用默认伤害数据进入死亡流程。
    /// </summary>
    public void ReduceToZero()
    {
        _prop.currentHp = 0;
        Die();
    }

    /// <summary>
    /// 使用默认伤害方向触发角色死亡流程。
    /// </summary>
    public void Die()
    {
        Die(Damage.DefaultDamage);
    }

    /// <summary>
    /// 将角色标记为死亡，清除攻击和目标状态，停止受击效果，
    /// 并根据致死伤害启动死亡抛飞协程。
    /// </summary>
    /// <param name="damage">用于确定死亡抛飞方向的致死伤害数据。</param>
    private void Die(Damage damage, bool useRepelPath = false)
    {
        if (_prop.isDead && _deathEffectCoroutine != null)
            return;

        GlobalRuleManager.OnHostileDefeated(damage, _prop);
        Died?.Invoke(gameObject);

        _prop.currentHp = 0;
        _prop.isDead = true;
        hideTime = -1f;
        SetBarActive(false);
        _prop.isAttack = false;
        _prop.target = null;
        if (_hitEffectCoroutine != null)
        {
            StopCoroutine(_hitEffectCoroutine);
            _hitEffectCoroutine = null;
            RestoreOriginalColors();
            RestoreHitTransform();
        }
        if (!customDeathPresentation) StartDeathDrop(damage, useRepelPath);
    }

    /// <summary>
    /// 将角色恢复到最大生命值、清除死亡标记并刷新血条。
    /// </summary>
    public void Revive()
    {
        _prop.currentHp = _prop.maxHp;
        _prop.isDead = false;
        ApplyBarVisual();
    }

    /// <summary>
    /// 查询角色属性是否缺失或已经标记为死亡。
    /// </summary>
    /// <returns>角色无法提供有效生命状态或已经死亡时返回 <see langword="true"/>。</returns>
    public bool IsDead() => _prop == null || _prop.isDead;
    /// <summary>
    /// 计算当前生命值占最大生命值的比例。
    /// </summary>
    /// <returns>0 到 1 之间的生命比例；最大生命值无效时返回 0。</returns>
    public float GetHpPercent() => _prop.maxHp > 0 ? (float)_prop.currentHp / _prop.maxHp : 0f;

    /// <summary>
    /// 将生命值限制在有效范围内，更新死亡标记并刷新血条。
    /// </summary>
    /// <param name="value">计划设置的当前生命值。</param>
    public void SetHp(int value)
    {
        _prop.currentHp = Mathf.Clamp(value, 0, _prop.maxHp);
        _prop.isDead = _prop.currentHp <= 0;
        ApplyBarVisual();
    }

    /// <summary>
    /// 设置最大生命值并保持当前生命不超过新上限（成长、巨大化、灰烬等受控系统专用；
    /// 业务脚本不得直接写 maxHp）。允许设为 0 以支持“上限归零彻底离场”类机制。
    /// </summary>
    /// <param name="value">新的最大生命值。</param>
    public void SetMaxHp(int value)
    {
        if (_prop == null)
            return;

        _prop.maxHp = Mathf.Max(0, value);
        _prop.currentHp = Mathf.Clamp(_prop.currentHp, 0, _prop.maxHp);
        ApplyBarVisual();
    }

    /// <summary>召唤瞬间按已结算的最大生命快照出生，避免重复套用阵营等生命倍率。</summary>
    internal void RestoreFullHpWithSummonSnapshot(int maxHp)
    {
        if (!_prop) return;

        maxHp = Mathf.Max(1, maxHp);
        _prop.MaxHpTransfer = 0;
        _prop.maxHp = maxHp;
        _prop.MaxHpTransfer = (long)maxHp - _prop.maxHp;
        RestoreFullHp();
    }

    internal void TransferMaxHpTo(CharacterHealth recipient, int amount)
    {
        if (!recipient || recipient == this || recipient.IsReforming || recipient._prop.isDead)
            return;

        int available = Mathf.Min(_prop.MaxHpWithoutAsh - 1, int.MaxValue - recipient._prop.maxHp);
        int transferred = Mathf.Min(amount, available);
        if (transferred <= 0) return;

        _prop.MaxHpTransfer -= transferred;
        recipient._prop.MaxHpTransfer += transferred;
        SetHpKeepDeadState(HP);
        recipient.SetHpKeepDeadState(recipient.HP);
        SetHpbar();
        recipient.SetHpbar();
    }

    /// <summary>
    /// 仅设置当前生命值、不联动死亡标记（复活接管类系统专用，如晶化复活与妄业假死期间
    /// 逐帧回血/扣血；业务脚本不得直接写 currentHp）。
    /// </summary>
    /// <param name="value">目标生命值，自动限制在 0 到最大生命之间。</param>
    public void SetHpKeepDeadState(int value)
    {
        if (_prop == null)
            return;

        _prop.currentHp = Mathf.Clamp(value, 0, _prop.maxHp);
        ApplyBarVisual();
    }
    #endregion

    #region 特效与协程
    /// <summary>
    /// 扫描所有子级渲染器，记录支持 _BaseColor 或 _Color 属性的材质及其原始颜色。
    /// </summary>
    private void CacheHitColorTargets()
    {
        _hitColorTargets.Clear();
        var renderers = GetComponentsInChildren<Renderer>(true);
        foreach (var renderer in renderers)
        {
            if (renderer.sharedMaterial == null)
                continue;

            int colorProperty = renderer.sharedMaterial.HasProperty("_BaseColor")
                ? Shader.PropertyToID("_BaseColor")
                : renderer.sharedMaterial.HasProperty("_Color")
                    ? Shader.PropertyToID("_Color")
                    : -1;
            if (colorProperty == -1)
                continue;

            _hitColorTargets.Add(new HitColorTarget
            {
                renderer = renderer,
                colorProperty = colorProperty,
                originalColor = renderer.sharedMaterial.GetColor(colorProperty)
            });
        }
    }

    /// <summary>
    /// 停止并恢复旧受击效果，保存当前变换状态，然后重新启动闪色与果冻形变协程。
    /// </summary>
    private void RestartHitEffect(float tilt)
    {
        if (_hitEffectCoroutine != null)
        {
            StopCoroutine(_hitEffectCoroutine);
            RestoreOriginalColors();
            RestoreHitTransform();
        }

        _jellyPlayed = false;
        _launchTilt = tilt;
        if (tilt != 0f) _launchBaseRotation = transform.localRotation;
        _hitEffectBasePosition = transform.position;
        _hitEffectBaseScale = transform.localScale;
        _hitEffectScaleRevision = _prop.ScaleRevision;
        _hasHitEffectState = true;
        _hitEffectCoroutine = StartCoroutine(HitEffectCoroutine());
    }

    /// <summary>
    /// 在受击期间将可用材质短暂变红，并用衰减正弦波驱动角色上弹和果冻形变；
    /// 效果结束后恢复原始颜色、位置和缩放。
    /// </summary>
    /// <returns>逐帧更新受击视觉效果直到结束的协程。</returns>
    private IEnumerator HitEffectCoroutine()
    {
        float elapsed = 0f;
        bool colorRestored = false;

        // 果冻强度与实际击退值联动：击退值 = 参考值时果冻为原版基准强度，
        // 击退值越大果冻越夸张（上限 jellyMaxFactor 倍）；
        // 无击退（击退值 ≈ 0）时只做闪红反馈，不播果冻（避免"卡顿"）。
        float jellyFactor = Mathf.Clamp(
            Mathf.Abs(_prop.repelDistance) / Mathf.Max(0.001f, jellyRepelReference),
            0f,
            jellyMaxFactor);
        _jellyPlayed = _launchTilt == 0f && jellyFactor > 0.001f;
        float effectDuration = _jellyPlayed
            ? Mathf.Max(hitFlashDuration, jellyDuration)
            : hitFlashDuration;
        float flashDuration = hitFlashDuration;
        if (_launchTilt != 0f)
        {
            effectDuration = _prop.repelDuration;
            flashDuration = Mathf.Min(flashDuration, .075f);
        }

        // 受击闪色：略微偏白的红（纯红过于刺眼）。
        SetHitColor(new Color(1f, 0.4f, 0.4f, 1f));
        while (elapsed < effectDuration)
        {
            if (_launchTilt != 0f)
            {
                float progress = Mathf.Clamp01(_prop.repelElapsed / effectDuration);
                transform.localRotation = _launchBaseRotation * Quaternion.Euler(0f, 0f, _launchTilt * Mathf.Sin(progress * Mathf.PI));
            }
            if (_jellyPlayed && elapsed < jellyDuration)
            {
                float jellyTime = elapsed / jellyDuration;
                float damping = 1f - jellyTime;
                float pulse = Mathf.Abs(Mathf.Sin(Mathf.PI * jellyFrequency * jellyTime)) * damping;
                float jelly = Mathf.Sin(Mathf.PI * 2f * jellyFrequency * jellyTime) * damping * jellyFactor;
                // 果冻只改变纵向视觉偏移，保留当前 X 坐标，让 CharacterAI.Repel 的位移生效。
                if (!_prop.isRepel)
                    transform.position = new Vector3(
                        transform.position.x,
                        _hitEffectBasePosition.y + pulse * jellyAmplitude * jellyFactor,
                        transform.position.z);
                transform.localScale = new Vector3(
                    Mathf.Abs(_hitEffectBaseScale.x) * (_prop.isFacingLeft ? -1f : 1f) * (1f - jelly * 0.14f),
                    _hitEffectBaseScale.y * (1f + jelly * 0.22f),
                    _hitEffectBaseScale.z);
            }
            if (!colorRestored && elapsed >= flashDuration)
            {
                RestoreOriginalColors();
                colorRestored = true;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        RestoreOriginalColors();
        RestoreHitTransform();
        _hitEffectCoroutine = null;
    }

    /// <summary>胜利冲击帧复用角色掉落动作，保留本局的死亡与击杀统计。</summary>
    internal float PlayVictoryDrop(int direction)
    {
        if (!isActiveAndEnabled || IsDead() || _deathEffectCoroutine != null)
            return 0f;

        SetBarActive(false);
        if (_hitEffectCoroutine != null)
        {
            StopCoroutine(_hitEffectCoroutine);
            _hitEffectCoroutine = null;
            RestoreOriginalColors();
            RestoreHitTransform();
        }

        Damage presentation = Damage.DefaultDamage;
        presentation.collideDir = direction;
        return StartDeathDrop(presentation, false, true);
    }

    internal static Vector3 DeathDropOffset(float horizontalSpeed, float verticalSpeed, float acceleration, float time)
    {
        return new Vector3(horizontalSpeed * time, verticalSpeed * time + .5f * acceleration * time * time, 0f);
    }

    private float StartDeathDrop(Damage damage, bool useRepelPath, bool victoryPresentation = false)
    {
        _deathStartPosition = transform.position;
        _deathStartRotation = transform.rotation;
        if (!victoryPresentation && TryGetComponent<BossPaintPresentation>(out var paint))
        {
            paint.BeginDeath();
            _deathEffectCoroutine = StartCoroutine(PaintedBossDeath(paint.DeathTime));
            return paint.DeathTime;
        }
        bool knockedBack = useRepelPath && _prop.isRepel && _prop.repelInitialized && Mathf.Abs(_prop.repelDistance) > .001f;
        float repelDuration = knockedBack ? _prop.repelDuration : 0f;
        float flightDuration = victoryPresentation ? 1f : Mathf.Lerp(.86f, 1.22f, (float)DropVariation.NextDouble());
        int direction = knockedBack ? (int)Mathf.Sign(_prop.repelDistance) : GetDeathDirection(damage);
        _deathEffectCoroutine = StartCoroutine(DeathEffectCoroutine(direction, repelDuration, flightDuration, victoryPresentation));
        return repelDuration + flightDuration;
    }

    private IEnumerator PaintedBossDeath(float duration)
    {
        yield return new WaitForSeconds(duration);
        ReleaseAfterDeath();
    }

    private IEnumerator DeathEffectCoroutine(int direction, float repelDuration, float flightDuration, bool victoryPresentation)
    {
        Vector3 startPosition = _deathStartPosition;
        Vector3 repelControl = _prop.repelControl;
        Vector3 launchPosition = repelDuration > 0f ? _prop.repelEnd : startPosition;
        float apexTime = flightDuration * .39f;
        float height = Mathf.Lerp(3.6f, 6.3f, (float)DropVariation.NextDouble());
        float acceleration = -2f * height / (apexTime * apexTime);
        float verticalSpeed = -acceleration * apexTime;
        float horizontalSpeed = direction * Mathf.Lerp(2.5f, 5.8f, (float)DropVariation.NextDouble());
        float spin = -direction * deathAngularSpeed * Mathf.Lerp(2.1f, 3.2f, (float)DropVariation.NextDouble());
        float duration = repelDuration + flightDuration;

        for (float elapsed = 0f; elapsed < duration;)
        {
            float flightTime = elapsed - repelDuration;
            Vector3 position;
            if (flightTime < 0f)
            {
                // 保留武器实际击退轨迹，气压拳在这段路径上仍能撞到后排。
                float progress = elapsed / repelDuration;
                Vector3 startToControl = Vector3.Lerp(startPosition, repelControl, progress);
                Vector3 controlToEnd = Vector3.Lerp(repelControl, launchPosition, progress);
                position = Vector3.Lerp(startToControl, controlToEnd, progress);
                if (MapCells.Instance) position = MapCells.Instance.ClampToMap(position, _prop.occupySpace);
            }
            else
            {
                if (repelDuration > 0f) _prop.isRepel = false;
                position = launchPosition + DeathDropOffset(horizontalSpeed, verticalSpeed, acceleration, flightTime);
            }
            transform.SetPositionAndRotation(position, _deathStartRotation * Quaternion.Euler(0f, 0f, spin * elapsed));
            if (flightTime > apexTime)
                SetDeathColor(Mathf.InverseLerp(apexTime, flightDuration, flightTime));
            yield return null;
            elapsed += victoryPresentation ? Time.unscaledDeltaTime : Time.deltaTime;
        }

        ReleaseAfterDeath();
    }

    /// <summary>
    /// 击退和工程师武器沿实际命中方向抛飞（包括回程弹和爆心背面）。
    /// 其他伤害优先使用来源与角色的相对位置。
    /// </summary>
    /// <param name="damage">包含来源对象和碰撞方向的伤害数据。</param>
    /// <returns>-1 表示向左抛飞，1 表示向右抛飞。</returns>
    private int GetDeathDirection(Damage damage)
    {
        if (damage.collideDir != 0 && (damage.repel != 0f || (damage.source && damage.source.TryGetComponent<EngineerController>(out _))))
            return damage.collideDir > 0 ? 1 : -1;
        if (damage.source != null)
        {
            float sourceToCharacter = transform.position.x - damage.source.transform.position.x;
            if (Mathf.Abs(sourceToCharacter) > 0.001f)
                return sourceToCharacter > 0f ? 1 : -1;
        }

        return damage.collideDir == 0 ? 1 : (damage.collideDir > 0 ? 1 : -1);
    }

    /// <summary>
    /// 死亡后不再自动重生：仅将当前死亡实例回收进对象池
    /// （池化实例停用回收；非池化实例由对象池销毁）。
    /// </summary>
    private void ReleaseAfterDeath()
    {
        GameObjectPool pool = GameObjectPool.Instance;
        if (pool != null) pool.Release(gameObject);
        else Destroy(gameObject);
    }

    /// <summary>
    /// 通过材质属性块将所有受击渲染目标临时设置为指定颜色。
    /// </summary>
    /// <param name="color">受击期间需要显示的颜色。</param>
    private void SetHitColor(Color color)
    {
        foreach (var target in _hitColorTargets)
        {
            if (target.renderer == null)
                continue;
            target.renderer.GetPropertyBlock(_hitPropertyBlock);
            _hitPropertyBlock.SetColor(target.colorProperty, color);
            target.renderer.SetPropertyBlock(_hitPropertyBlock);
        }
    }

    /// <summary>
    /// 死亡掉落期间按进度把渲染目标渐变为“半透明 + 变黑”的离场外观
    /// （t=0 为原色，t=1 为最终暗淡状态；经材质属性块实现，不实例化材质）。
    /// </summary>
    /// <param name="t">死亡效果进度（0-1）。</param>
    private void SetDeathColor(float t)
    {
        foreach (var target in _hitColorTargets)
        {
            if (target.renderer == null)
                continue;

            Color original = target.originalColor;
            Color dark = new Color(
                original.r * deathDarkFactor,
                original.g * deathDarkFactor,
                original.b * deathDarkFactor,
                deathFadeAlpha);
            target.renderer.GetPropertyBlock(_hitPropertyBlock);
            _hitPropertyBlock.SetColor(target.colorProperty, Color.Lerp(original, dark, t));
            target.renderer.SetPropertyBlock(_hitPropertyBlock);
        }
    }

    /// <summary>
    /// 将所有受击渲染目标恢复为缓存的原始材质颜色。
    /// </summary>
    private void RestoreOriginalColors()
    {
        if (_hitPropertyBlock == null)
            return;

        foreach (var target in _hitColorTargets)
        {
            if (target.renderer == null)
                continue;
            target.renderer.GetPropertyBlock(_hitPropertyBlock);
            _hitPropertyBlock.SetColor(target.colorProperty, target.originalColor);
            target.renderer.SetPropertyBlock(_hitPropertyBlock);
        }
    }

    /// <summary>
    /// 在保存过受击状态时恢复角色位置和缩放，并清除恢复标记。
    /// 无击退的命中没有播放果冻形变，不做任何变换恢复——避免用命中瞬间捕获的
    /// 旧缩放覆盖移动系统当前写入的朝向翻转（表现为卡顿/闪跳）。
    /// </summary>
    private void RestoreHitTransform()
    {
        if (!_hasHitEffectState)
            return;
        if (_launchTilt != 0f)
        {
            transform.localRotation = _launchBaseRotation;
            _launchTilt = 0f;
        }
        if (!_jellyPlayed)
        {
            _hasHitEffectState = false;
            return;
        }
        // 不回滚 X 坐标，避免覆盖受击期间 CharacterAI.Repel 已产生的位移。
        if (!_prop.isRepel)
            transform.position = new Vector3(
                transform.position.x,
                _hitEffectBasePosition.y,
                transform.position.z);
        _prop.RestoreHitScale(_hitEffectBaseScale, _hitEffectScaleRevision);
        _hasHitEffectState = false;
    }

    private void LateUpdate()
    {
        // 受击形变和巨化也会在生命值不变时改变父级比例。
        if (_bossBarOffset.x != 0f && HpBarBottom.activeSelf &&
            HpBarBottom.transform.parent.lossyScale != _barParentScale)
            ApplyBarVisual();
    }

    /// <summary>
    /// 根据当前生命比例更新前景血条的横向缩放。
    /// 以预制体设计缩放为基准，在其上叠加血量比例与父级累计缩放补偿。
    /// </summary>
    private void ApplyBarVisual()
    {
        if (HpBarUp != null)
        {
            // 原尺寸规则：血条贴图重心在左中间，前景条 X 轴直接取血量比例（满血 = 1 = 贴图原尺寸）。
            // 血条常挂在单位节点下，而该节点会因朝向翻转 / 巨化 / 预制体整体缩放（如 Huge monster
            // 的 0.7 根缩放）改变缩放：按父级累计缩放取绝对值补偿，让血条始终以贴图原尺寸渲染，
            // 不随单位缩放被压短，也不会随朝向翻转被镜像。
            Vector3 parentLossy = HpBarUp.transform.parent != null
                ? HpBarUp.transform.parent.lossyScale
                : Vector3.one;
            float invX = Mathf.Abs(parentLossy.x) > 0.0001f ? 1f / Mathf.Abs(parentLossy.x) : 1f;
            float invY = Mathf.Abs(parentLossy.y) > 0.0001f ? 1f / Mathf.Abs(parentLossy.y) : 1f;

            float scaleX = _prop.maxHp > 0 ? (float)_prop.currentHp / _prop.maxHp : 0f;
            HpBarUp.transform.localScale = new Vector3(
                _barUpBaseScale.x * scaleX * invX,
                _barUpBaseScale.y * invY,
                1f);

            if (HpBarBottom != null)
            {
                HpBarBottom.transform.localScale = new Vector3(
                    _barBottomBaseScale.x * invX,
                    _barBottomBaseScale.y * invY,
                    1f);
                if (_bossBarOffset.x != 0f)
                {
                    _barParentScale = parentLossy;
                    HpBarUp.transform.localPosition = HpBarBottom.transform.localPosition +
                        Vector3.Scale(_bossBarOffset, HpBarBottom.transform.localScale);
                }
            }
        }
    }

    /// <summary>
    /// 显示并刷新血条，然后按角色配置设置自动隐藏时间。
    /// </summary>
    private void ShowBarTemporarily()
    {
        SetBarActive(true);
        ApplyBarVisual();
        hideTime = Time.time + _prop.barSustainTime;
    }

    /// <summary>
    /// 同时设置血条前景和背景对象的激活状态。
    /// </summary>
    /// <param name="active">是否显示整组血条对象。</param>
    private void SetBarActive(bool active)
    {
        active = active && _prop != null && !_prop.isDead && _deathEffectCoroutine == null;
        if (HpBarUp != null) HpBarUp.SetActive(active);
        if (HpBarBottom != null) HpBarBottom.SetActive(active);
    }
    #endregion


}
