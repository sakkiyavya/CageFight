using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 动画事件 CastLightning 对主目标和最近的第二个敌人各结算一次电击。
/// </summary>
[RequireComponent(typeof(GameObjectProperty))]
[RequireComponent(typeof(ParalysisDebuff))]
public class LightningCatScript : BehaviourBase
{
    [Header("闪电表现")]
    [SerializeField, ResourceKey(typeof(GameObject))]
    private string lightningPrefabKey = "LightningBeam";

    [SerializeField, Min(0.01f)]
    private float lightningDuration = .56f;

    [Header("第二目标")]
    [SerializeField, Min(0f)]
    private float secondTargetRange = 10f;

    [SerializeField] private Transform shootPoint;

    private GameObjectProperty prop;
    private BuffBase[] _paralysisBuffs;
    private GameObject _lightningPrefab;
    private Action<LightningBeamRuntime> _onBeamDisabled;
    private readonly HashSet<GameObject> nearbyUnits = new HashSet<GameObject>();
    private readonly List<LightningBeamRuntime> _activeBeams = new List<LightningBeamRuntime>(2);

    /// <summary>经 CharacterAI 调度初始化：依赖已在 Awake 缓存，此处仅兜底补齐。</summary>
    public override void Init(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (this.prop == null)
            this.prop = prop;
    }

    /// <summary>闪电由攻击动画事件驱动，无每帧行为；返回 false 放行后续 AI。</summary>
    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        return false;
    }

    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        var paralysisBuff = GetComponent<ParalysisDebuff>();
        _onBeamDisabled = ForgetBeam;

        if (paralysisBuff != null)
            _paralysisBuffs = new BuffBase[] { paralysisBuff };

        if (shootPoint == null)
            shootPoint = transform.Find("ShootPoint");
    }

    private void OnDisable()
    {
        var pool = GameObjectPool.Instance;
        while (_activeBeams.Count > 0)
        {
            int last = _activeBeams.Count - 1;
            var beam = _activeBeams[last];
            _activeBeams.RemoveAt(last);
            if (!beam) continue;

            if (pool) pool.Release(beam.gameObject);
            else beam.gameObject.SetActive(false);
        }
    }

    private void ForgetBeam(LightningBeamRuntime beam) => _activeBeams.Remove(beam);

    /// <summary>
    /// 攻击动画事件入口：对主目标与范围内第二目标各结算一次电击，
    /// 并各展示一条电柱；结束后发布攻击事件（供被动技能响应）。
    /// </summary>
    public void CastLightning()
    {
        if (prop == null || prop.isDead || prop.target == null)
            return;

        GameObjectProperty firstTarget =
            prop.target.GetComponent<GameObjectProperty>();

        if (!IsValidEnemy(firstTarget))
            return;

        AttackTarget(firstTarget, true);
        AttackTarget(FindSecondTarget(firstTarget), false);

        prop.OnAtt?.Invoke();
    }

    /// <summary>
    /// 对单个目标结算电击伤害（经框架 ICollide 统一入口）并展示电柱视觉。
    /// </summary>
    private void AttackTarget(GameObjectProperty target, bool showMuzzle)
    {
        if (!IsValidEnemy(target))
            return;

        CharacterHealth targetHealth =
            target.GetComponent<CharacterHealth>();

        if (targetHealth == null)
            return;

        Damage damage = Damage.DefaultDamage;

        damage.side = prop.side;
        damage.source = gameObject;
        damage.target = target.gameObject;
        damage.initialDamage = prop.atk;
        damage.repel = prop.repel;
        damage.type = DamageType.normal;
        damage.buffs = _paralysisBuffs;

        Vector3 origin = shootPoint ? shootPoint.position : transform.position;
        Vector3 hitPoint = GetHitPoint(target);
        Vector3 hitOffset = hitPoint - target.transform.position;
        int hitVersion = target.SpawnVersion;
        targetHealth.OnCollide(damage);

        if (isActiveAndEnabled && !prop.isDead)
            ShowLightningBeam(origin, target, hitVersion, hitPoint, hitOffset, showMuzzle);
    }

    private static Vector3 GetHitPoint(GameObjectProperty target)
    {
        var hitbox = target.GetComponent<BoxCollider2D>();
        if (hitbox && hitbox.enabled)
            return hitbox.bounds.center;

        var sprite = target.GetComponentInChildren<SpriteRenderer>();
        return sprite ? sprite.bounds.center : target.transform.position + Vector3.up * .6f;
    }

    /// <summary>
    /// 在范围内查找除主目标外最近的合法敌方单位作为第二目标。
    /// </summary>
    private GameObjectProperty FindSecondTarget(
        GameObjectProperty firstTarget)
    {
        GameObjectProperty closest = null;

        float closestDistance =
            secondTargetRange * secondTargetRange;

        MapCells map = MapCells.Instance;
        if (map == null)
            return null;

        int minX = Mathf.FloorToInt(
            transform.position.x - secondTargetRange);
        int minY = Mathf.FloorToInt(
            transform.position.y - secondTargetRange);
        int maxX = Mathf.CeilToInt(
            transform.position.x + secondTargetRange);
        int maxY = Mathf.CeilToInt(
            transform.position.y + secondTargetRange);

        nearbyUnits.Clear();
        map.CollectOccupiersInBounds(
            new Vector2Int(minX, minY),
            new Vector2Int(maxX, maxY),
            nearbyUnits);

        foreach (GameObject unit in nearbyUnits)
        {
            GameObjectProperty candidate =
                unit.GetComponent<GameObjectProperty>();
            if (candidate == null ||
                candidate == prop ||
                candidate == firstTarget)
            {
                continue;
            }

            if (!IsValidEnemy(candidate))
                continue;

            // 只选择具有角色生命组件的单位。
            if (candidate.GetComponent<CharacterHealth>() == null)
                continue;

            float distance =
                (candidate.transform.position -
                 transform.position).sqrMagnitude;

            if (distance > closestDistance)
                continue;

            closestDistance = distance;
            closest = candidate;
        }

        return closest;
    }

    private bool IsValidEnemy(
        GameObjectProperty target)
    {
        if (target == null)
            return false;

        if (target.side == prop.side)
            return false;

        CharacterHealth health =
            target.GetComponent<CharacterHealth>();

        return health != null && !health.IsDead();
    }

    private void ShowLightningBeam(Vector3 start, GameObjectProperty target, int targetVersion,
        Vector3 hitPoint, Vector3 hitOffset, bool showMuzzle)
    {
        var resources = ResourceManager.Instance;
        var pool = GameObjectPool.Instance;
        if (!resources || !pool) return;

        if (!_lightningPrefab && !string.IsNullOrEmpty(lightningPrefabKey))
            _lightningPrefab = resources.GetGameObject(lightningPrefabKey);

        var instance = pool.Get(_lightningPrefab);
        if (!instance) return;

        if (instance.TryGetComponent(out LightningBeamRuntime beam) &&
            beam.Show(start, target, targetVersion, hitPoint, hitOffset, lightningDuration, showMuzzle, _onBeamDisabled))
        {
            _activeBeams.Add(beam);
            return;
        }
        pool.Release(instance);
    }
}
