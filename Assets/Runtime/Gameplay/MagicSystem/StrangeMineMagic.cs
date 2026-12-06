using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Strange mine Magic 释放型法术执行器（原地生成，控制类）：
/// - 与冰冻法术同款拖动瞄准释放（DirectSpawn，带施法前动画）；
/// - 三阶段动画：入场播放 "Strange mine"，释放阶段循环 "Strange mine2"，
///   退场播放 "Strange mine3" 后回收；
/// - 释放阶段每 tickInterval（默认 0.5 秒）对范围内敌方施加一层“创伤”
///   （TraumaDebuff，经 CharacterHealth.ApplyBuff 统一入口施加并登记）；
/// - 兜底超时防动画卡死。
/// 实现 IEngineerDirectSpellInstance，由 EngineerSpellCaster 以对象池方式生成。
/// </summary>
[RequireComponent(typeof(Animator))]
public sealed class StrangeMineMagic : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea
{
    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);

    [SerializeField] private TraumaDebuff traumaBuff;       // 施加的创伤实例（预制体上预配置）。
    [SerializeField, Min(0.1f)] private float radius = 4.5f; // 创伤范围。
    [SerializeField, Min(0.1f)] private float duration = 5f; // 释放阶段持续秒（入场/退场不计入）。
    [SerializeField, Min(0.05f)] private float tickInterval = 0.5f; // 每 0.5 秒施加一层创伤。
    [SerializeField] private LayerMask targetLayers = ~0;
    [SerializeField, Min(0.5f)] private float fallbackTimeout = 10f; // 动画卡死兜底回收秒。

    private readonly List<Collider2D> hitBuffer = new List<Collider2D>(32);
    private readonly HashSet<GameObjectProperty> affected = new HashSet<GameObjectProperty>();

    private enum Phase { Idle, Enter, Active, Exit }

    private Animator animator;
    private int side;
    private Phase phase;
    private float phaseEndsAt;
    private float nextTick;
    private float startedAt;

    private StoneMawVisual visual;
    private SpriteRenderer body;

    private void Awake()
    {
        TryGetComponent(out visual);
        animator = GetComponent<Animator>();
        body = GetComponent<SpriteRenderer>();
        if (traumaBuff == null)
            traumaBuff = GetComponent<TraumaDebuff>();
    }

    private void OnEnable()
    {
        // 池化复用入口：重置阶段与表现。
        phase = Phase.Idle;
        if (animator != null)
            animator.enabled = false;
    }

    /// <summary>
    /// 由 EngineerSpellCaster 调用：落点原地生成，进入入场动画。
    /// </summary>
    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        if (!caster || !traumaBuff || !IsPooled())
        {
            gameObject.SetActive(false);
            return;
        }

        transform.position = target;
        if (visual) visual.Begin(target, body, WarningRadii);
        side = caster.Side;
        startedAt = Time.time;

        EnterPhase();
    }

    /// <summary>入场阶段：播放 "Strange mine"（时长按片段实际长度）。</summary>
    private void EnterPhase()
    {
        phase = Phase.Enter;
        float clipLength = 0.68f;
        if (animator != null)
        {
            animator.enabled = true;
            animator.Rebind();
            animator.Play("Strange mine", 0, 0f);
            clipLength = Mathf.Max(0.05f, animator.GetCurrentAnimatorStateInfo(0).length);
        }
        phaseEndsAt = Time.time + clipLength;
    }

    /// <summary>释放阶段：控制器入场过渡已进入 "Strange mine2"（循环播放），开始按间隔施加创伤。</summary>
    private void StartActivePhase()
    {
        phase = Phase.Active;
        // 不再重新 Play：mine → mine2 的控制器过渡自动完成，mine2 状态循环播放。
        phaseEndsAt = Time.time + duration;
        nextTick = Time.time + tickInterval;
        if (visual) visual.Anticipate(nextTick);
    }

    /// <summary>退场阶段：生效结束，播放 "Strange mine3"（时长按片段实际长度）。</summary>
    private void StartExitPhase()
    {
        phase = Phase.Exit;
        if (visual) visual.Retreat();

        float clipLength = 1.02f;
        if (animator != null)
        {
            animator.Rebind();
            animator.Play("Strange mine3", 0, 0f);
            clipLength = Mathf.Max(0.05f, animator.GetCurrentAnimatorStateInfo(0).length);
        }
        phaseEndsAt = Time.time + clipLength;
    }

    private void Update()
    {
        if (phase == Phase.Idle)
            return;

        // 兜底：动画卡死时安全回收。
        if (Time.time - startedAt >= fallbackTimeout)
        {
            Release();
            return;
        }

        if (Time.time < phaseEndsAt)
        {
            if (phase == Phase.Active && Time.time >= nextTick)
            {
                nextTick += tickInterval;
                ApplyTrauma();
            }
            return;
        }

        switch (phase)
        {
            case Phase.Enter:
                StartActivePhase();
                break;
            case Phase.Active:
                StartExitPhase();
                break;
            case Phase.Exit:
                Release();
                break;
        }
    }

    /// <summary>
    /// 对范围内敌方施加一层创伤（经生命框架统一入口 ApplyBuff + 登记 currentDebuff）。
    /// </summary>
    private void ApplyTrauma()
    {
        affected.Clear();
        if (visual) visual.BeginBite();
        var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(targetLayers);
        int count = Physics2D.OverlapCircle(transform.position, radius, filter, hitBuffer);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = hitBuffer[i];
            if (!hit) continue;
            var target = hit.GetComponentInParent<GameObjectProperty>();
            if (!target || target.isDead || TeamRules.IsSameAlliance(target.side, side) || !affected.Add(target))
                continue;
            if (target.TryGetComponent<CharacterHealth>(out var health) && health.ApplyBuff(traumaBuff) && visual)
                visual.AddTarget(target.transform.position);
        }
        if (visual) visual.Bite(nextTick < phaseEndsAt ? nextTick : float.PositiveInfinity);
    }

    private void Release()
    {
        phase = Phase.Idle;
        hitBuffer.Clear();
        affected.Clear();
        GameObjectPool pool = GameObjectPool.Instance;
        if (pool != null)
            pool.Release(gameObject);
        else
            gameObject.SetActive(false);
    }

    private bool IsPooled()
    {
        GameObjectPool pool = GameObjectPool.Instance;
        return pool != null && pool.GetPrefab(gameObject) != null;
    }
}
