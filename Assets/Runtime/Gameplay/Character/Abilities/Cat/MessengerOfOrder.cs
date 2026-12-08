using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Messenger of order（秩序信使）机制：
/// 在攻击动画的命中帧，于目标脚下随机生成一片惩罚领域，仅外圈有敌人且两阵不重叠时，另一片才会按敌人的位置定点生成：
/// 1. attack punish（默认 5 秒）：领域内敌方每次保持静止满一个扫描周期，受到一次信使攻击力伤害，
///    并获得两层“寒冷”（ColdDebuff，默认 7 秒）；
/// 2. move punish（默认 3 秒）：领域内敌方一旦移动，立即受到一次“麻痹”（ParalysisDebuff）。
///
/// 实现要点（规范内）：
/// - 领域为纯表现预制体（经 ResourceManager 资源键 + GameObjectPool 生成），
///   惩罚判定由本脚本协程驱动，领域预制体无需挂任何运行时组件；
/// - 判定经 Physics2D.OverlapCircleNonAlloc 定时扫描 + 实际位移检测；
/// - 伤害经框架 ICollide.OnCollide 统一入口，状态经 CharacterHealth.ApplyBuff 统一入口；
/// - 单位死亡/回收时统一归还仍在场的领域，防止悬挂视觉。
/// </summary>
[RequireComponent(typeof(GameObjectProperty))]
public class MessengerOfOrder : BehaviourBase
{
    [Header("静止惩罚领域")]
    [SerializeField, ResourceKey(typeof(GameObject))]
    private string attackPunishPrefabKey = AttackWardKey;
    [SerializeField, Min(0.1f)]
    private float attackPunishDuration = 5f;

    [Header("移动惩罚领域")]
    [SerializeField, ResourceKey(typeof(GameObject))]
    private string movePunishPrefabKey = MoveWardKey;
    [SerializeField, Min(0.1f)]
    private float movePunishDuration = 3f;
    [Header("法阵落点")]
    [SerializeField, Min(0.1f)]
    private float zoneGap = 0.25f; // 两个法阵有效区域的最小边缘间距。

    [Header("判定参数")]
    [SerializeField, Min(0.1f)]
    private float punishRadius = 3f;            // 领域判定半径。
    [SerializeField, Min(0.05f)]
    private float punishTickInterval = 0.3f;    // 惩罚判定扫描间隔秒。
    [SerializeField, Min(0.1f)]
    private float coldDuration = 7f;            // 寒冷每层持续秒（7 秒）。
    [SerializeField, Min(0.01f)]
    private float moveThreshold = 0.05f;        // 位移超过该值视为一次移动。

    [Header("呼吸灯")]
    [SerializeField, Min(0.1f)]
    private float breathSpeed = 2f;             // 呼吸频率（每秒周期数）。
    [SerializeField, Range(0f, 1f)]
    private float breathMinAlpha = 0.35f;       // 呼吸透明度下限。
    [SerializeField, Range(0f, 1f)]
    private float breathMaxAlpha = 0.9f;        // 呼吸透明度上限。

    private static readonly Collider2D[] Hits = new Collider2D[64];           // 复用的扫描缓冲区。

    internal const string AttackWardKey = "attack punish";
    internal const string MoveWardKey = "move punish";
    private const int SecondaryCapacity = 256;
    private static readonly Collider2D[] SecondaryHits = new Collider2D[SecondaryCapacity];
    private readonly int[] _secondaryNextHit = new int[SecondaryCapacity];
    private readonly Bounds[] _secondaryBounds = new Bounds[SecondaryCapacity];
    private readonly Dictionary<GameObjectProperty, int> _secondarySlots = new Dictionary<GameObjectProperty, int>();
    private readonly List<SecondaryCandidate> _secondaryCandidates = new List<SecondaryCandidate>();
    private readonly HashSet<GameObjectProperty> _seenScan = new HashSet<GameObjectProperty>();
    private readonly Dictionary<GameObjectProperty, Vector2> _punishedWhileStill = new Dictionary<GameObjectProperty, Vector2>();
    private readonly List<GameObjectProperty> _resetStationary = new List<GameObjectProperty>();
    private GameObjectProperty _prop;
    private GameObject _attackPunishPrefab;     // 经 ResourceManager 解析的领域预制体缓存。
    private GameObject _movePunishPrefab;
    private ColdDebuff _cold;                   // 寒冷实例（层管理器按层独立计时）。
    private ParalysisDebuff _paralysis;         // 麻痹实例。
    private readonly List<GameObject> _activeZones = new List<GameObject>();   // 在场领域（回收时统一归还）。
    private readonly List<GameObjectProperty> _scanResults = new List<GameObjectProperty>(); // 扫描结果复用缓存。

    private void Awake()
    {
        _prop = GetComponent<GameObjectProperty>();
        _cold = gameObject.AddComponent<ColdDebuff>();
        _cold.duration = coldDuration;
        _paralysis = gameObject.AddComponent<ParalysisDebuff>();
    }

    private void OnDisable()
    {
        // 单位死亡/回收：停止移动和判定后，再归还仍在场的领域。
        StopAllCoroutines();
        for (int i = _activeZones.Count - 1; i >= 0; i--)
        {
            if (_activeZones[i] != null)
                GameObjectPool.Instance.Release(_activeZones[i]);
        }
        _activeZones.Clear();
        _seenScan.Clear();
        _punishedWhileStill.Clear();
        _resetStationary.Clear();
    }

    private void LateUpdate()
    {
        if (_punishedWhileStill.Count == 0) return;

        // 同一信使的所有伤害阵共享标记，只有敌人实际移动才重置。
        float thresholdSquared = moveThreshold * moveThreshold;
        _resetStationary.Clear();
        foreach (var entry in _punishedWhileStill)
        {
            GameObjectProperty enemy = entry.Key;
            if (!enemy || enemy.isDead || !enemy.isActiveAndEnabled ||
                ((Vector2)enemy.transform.position - entry.Value).sqrMagnitude >= thresholdSquared)
                _resetStationary.Add(enemy);
        }
        for (int i = 0; i < _resetStationary.Count; i++)
            _punishedWhileStill.Remove(_resetStationary[i]);
    }

    /// <summary>在攻击动画的命中帧结算定点施法；目标失效或已离开攻击范围时不落阵。</summary>
    public void OnPunishZonesImpact()
    {
        if (!isActiveAndEnabled || !_prop || _prop.isDead || !_prop.isAttack ||
            _prop.MinecartCarrier ||
            (TryGetComponent(out CharacterHealth casterHealth) && casterHealth.IsReforming) ||
            !_prop.target || !_prop.target.TryGetComponent(out GameObjectProperty target) ||
            !target.isActiveAndEnabled || target.isDead || target.isUntargetable ||
            TeamRules.IsSameAlliance(_prop.side, target.side))
            return;

        var targetHealth = target.GetComponent<CharacterHealth>();
        var buildingHealth = target.GetComponent<BuildingHealth>();
        if ((!targetHealth && !buildingHealth && !target.GetComponent<EngineerController>()) ||
            (targetHealth && (targetHealth.IsDead() || targetHealth.IsReforming)) ||
            (buildingHealth && buildingHealth.IsDead()))
            return;

        RectInt ownCells = CharacterBase.OccupiedCells(_prop);
        RectInt targetCells = CharacterBase.OccupiedCells(target);
        bool faceLeft = targetCells.xMin == ownCells.xMin ? _prop.isFacingLeft : targetCells.xMin < ownCells.xMin;
        RectInt range = CharacterBase.AttackCells(ownCells.min, _prop.occupySpace, _prop.atkRange, faceLeft);
        if (range.Overlaps(targetCells))
            TrySpawnPunishZones(target.transform.position);
    }

    internal static void WarmDefaultFields(ResourceManager resources, int perType)
    {
        var pool = GameObjectPool.Instance;
        if (!pool || !resources) return;
        pool.WarmIdle(resources.GetGameObject(AttackWardKey), perType, PrepareFieldVisual);
        pool.WarmIdle(resources.GetGameObject(MoveWardKey), perType, PrepareFieldVisual);
    }

    private static void PrepareFieldVisual(GameObject instance)
    {
        instance.GetComponent<CatCombatFieldVisual>()?.PrepareMesh();
    }

    private void TrySpawnPunishZones(Vector3 center)
    {
        if (!ResourceManager.Instance || !GameObjectPool.Instance)
            return;

        // 两种法阵均可随机成为第一阵，先解析共用预载资源。
        if (_attackPunishPrefab == null && !string.IsNullOrEmpty(attackPunishPrefabKey))
            _attackPunishPrefab = ResourceManager.Instance.GetGameObject(attackPunishPrefabKey);
        if (_movePunishPrefab == null && !string.IsNullOrEmpty(movePunishPrefabKey))
            _movePunishPrefab = ResourceManager.Instance.GetGameObject(movePunishPrefabKey);
        if (!_attackPunishPrefab || !_movePunishPrefab)
            return;

        bool attackAtCenter = Random.value < .5f;
        if (!SpawnPunishZone(attackAtCenter ? _attackPunishPrefab : _movePunishPrefab, center, attackAtCenter))
            return;

        if (!TryFindSecondaryPoint(center, out Vector3 point))
            return;

        SpawnPunishZone(attackAtCenter ? _movePunishPrefab : _attackPunishPrefab, point, !attackAtCenter);
    }

    private struct SecondaryCandidate
    {
        public Vector3 Feet;
        public int FirstHit;
    }

    private bool TryFindSecondaryPoint(Vector3 center, out Vector3 result)
    {
        result = default;
        var map = MapCells.Instance;
        float radiusSquared = punishRadius * punishRadius;
        float minSpacing = punishRadius * 2f + zoneGap;
        float minSpacingSquared = minSpacing * minSpacing;
        float bestEnemyDistance = float.PositiveInfinity;
        float bestOffset = float.PositiveInfinity;

        _secondarySlots.Clear();
        _secondaryCandidates.Clear();
        int count = Physics2D.OverlapCircleNonAlloc(center, minSpacing + punishRadius, SecondaryHits);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = SecondaryHits[i];
            if (!hit) continue;
            var enemy = hit.GetComponentInParent<GameObjectProperty>();
            if (!enemy) continue;

            if (!_secondarySlots.TryGetValue(enemy, out int slot))
            {
                Vector3 feet = enemy.transform.position;
                bool eligible = ((Vector2)(feet - center)).sqrMagnitude > radiusSquared && IsEligibleEnemy(enemy);
                slot = eligible ? _secondaryCandidates.Count : -1;
                _secondarySlots.Add(enemy, slot);
                if (eligible)
                    _secondaryCandidates.Add(new SecondaryCandidate { Feet = feet, FirstHit = -1 });
            }
            if (slot < 0) continue;

            SecondaryCandidate candidate = _secondaryCandidates[slot];
            _secondaryNextHit[i] = candidate.FirstHit;
            _secondaryBounds[i] = hit.bounds;
            candidate.FirstHit = i;
            _secondaryCandidates[slot] = candidate;
        }

        foreach (SecondaryCandidate candidate in _secondaryCandidates)
        {
            Vector2 offset = candidate.Feet - center;
            float enemyDistance = offset.sqrMagnitude;
            if (enemyDistance > bestEnemyDistance) continue;

            // 每名敌人只生成一组候选点；仍可用该敌人的任意一个有效碰撞体作覆盖判定。
            Vector3 point = center + (Vector3)(offset.normalized * Mathf.Max(offset.magnitude, minSpacing));
            if (!CanPlaceSecondary(point, center, minSpacingSquared, radiusSquared, candidate.FirstHit, map))
            {
                float facing = Mathf.Atan2(offset.y, offset.x);
                bool found = false;
                for (int step = 1; step <= 18; step++)
                {
                    float turn = ((step + 1) / 2) * (step % 2 == 1 ? 1f : -1f) * Mathf.PI / 36f;
                    float angle = facing + turn;
                    point = center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * minSpacing;
                    if (!CanPlaceSecondary(point, center, minSpacingSquared, radiusSquared, candidate.FirstHit, map)) continue;
                    found = true;
                    break;
                }
                if (!found) continue;
            }

            float placementOffset = ((Vector2)(point - candidate.Feet)).sqrMagnitude;
            if (enemyDistance < bestEnemyDistance || (enemyDistance == bestEnemyDistance && placementOffset < bestOffset))
            {
                bestEnemyDistance = enemyDistance;
                bestOffset = placementOffset;
                result = point;
            }
        }

        // 不跨帧保存战场单位或碰撞体的引用。
        _secondarySlots.Clear();
        System.Array.Clear(SecondaryHits, 0, count);
        return !float.IsPositiveInfinity(bestEnemyDistance);
    }

    private bool CanPlaceSecondary(Vector3 point, Vector3 center, float minSpacingSquared,
        float radiusSquared, int firstHit, MapCells map)
    {
        if (((Vector2)(point - center)).sqrMagnitude + .0001f < minSpacingSquared ||
            (map && (map.ClampToMap(point) - point).sqrMagnitude > .000001f))
            return false;

        for (int i = firstHit; i >= 0; i = _secondaryNextHit[i])
        {
            Bounds bounds = _secondaryBounds[i];
            float dx = Mathf.Max(0f, Mathf.Max(bounds.min.x - point.x, point.x - bounds.max.x));
            float dy = Mathf.Max(0f, Mathf.Max(bounds.min.y - point.y, point.y - bounds.max.y));
            if (dx * dx + dy * dy <= radiusSquared + .0001f &&
                ((Vector2)point - SecondaryHits[i].ClosestPoint(point)).sqrMagnitude <= radiusSquared)
                return true;
        }
        return false;
    }

    private bool SpawnPunishZone(GameObject prefab, Vector3 center, bool punishesAttacks)
    {
        GameObject zone = GameObjectPool.Instance.Get(prefab);
        if (!zone)
            return false;

        zone.transform.position = center;
        SetupZoneRender(zone, punishesAttacks ? attackPunishDuration : movePunishDuration);
        _activeZones.Add(zone);
        StartCoroutine(punishesAttacks ? StationaryPunishRoutine(zone) : MovePunishRoutine(zone));
        return true;
    }

    /// <summary>
    /// 把领域渲染补正到 Map 层（地表层）：置于兵种与建筑之下不遮挡，
    /// 并以呼吸灯透明度上限初始化颜色。
    /// </summary>
    private void SetupZoneRender(GameObject zone, float duration)
    {
        SpriteRenderer renderer = zone.GetComponentInChildren<SpriteRenderer>();
        if (renderer != null)
        {
            renderer.sortingLayerID = 1748779293;    // Map 层（地表层）。
            renderer.sortingOrder = 0;

            Color color = renderer.color;
            color.a = breathMaxAlpha;
            renderer.color = color;
        }
        zone.GetComponent<CatCombatFieldVisual>()?.Begin(punishRadius, breathMaxAlpha, duration);
    }

    /// <summary>呼吸灯：每帧按正弦曲线驱动领域透明度。</summary>
    private void UpdateBreath(SpriteRenderer renderer)
    {
        if (renderer == null)
            return;

        float t = 0.5f + 0.5f * Mathf.Sin(Time.time * breathSpeed * Mathf.PI * 2f);
        Color color = renderer.color;
        color.a = Mathf.Lerp(breathMinAlpha, breathMaxAlpha, t);
        renderer.color = color;
    }

    /// <summary>扫描领域内的敌方单位（有生命组件、敌对阵营、存活）。</summary>
    private void ScanEnemies(Vector3 center, List<GameObjectProperty> results)
    {
        results.Clear();
        _seenScan.Clear();
        int count = Physics2D.OverlapCircleNonAlloc(center, punishRadius, Hits);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = Hits[i];
            if (hit == null)
                continue;

            GameObjectProperty candidate = hit.GetComponentInParent<GameObjectProperty>();
            if (IsEligibleEnemy(candidate) && _seenScan.Add(candidate))
                results.Add(candidate);
        }
    }

    private bool IsEligibleEnemy(GameObjectProperty candidate)
    {
        return candidate && candidate != _prop && candidate.isActiveAndEnabled &&
            !candidate.isDead && !candidate.isUntargetable && !TeamRules.IsSameAlliance(candidate.side, _prop.side) &&
            candidate.TryGetComponent(out CharacterHealth health) && !health.IsReforming;
    }

    private sealed class StationarySample
    {
        public Vector2 Anchor;
        public float Since;

        public StationarySample(Vector2 position, float time)
        {
            Anchor = position;
            Since = time;
        }
    }

    /// <summary>在阵内保持静止满一个扫描周期后，造成伤害并施加寒冷。</summary>
    private IEnumerator StationaryPunishRoutine(GameObject zone)
    {
        float deadline = Time.time + attackPunishDuration;
        var samples = new Dictionary<GameObjectProperty, StationarySample>();
        var inside = new HashSet<GameObjectProperty>();
        var stale = new List<GameObjectProperty>();
        SpriteRenderer renderer = zone.GetComponentInChildren<SpriteRenderer>();
        CatCombatFieldVisual visual = zone.GetComponent<CatCombatFieldVisual>();
        float nextScan = Time.time;
        float thresholdSquared = moveThreshold * moveThreshold;

        while (zone != null && Time.time < deadline)
        {
            UpdateBreath(renderer);
            float now = Time.time;

            // 每帧核对已记录敌人的实际位移；只在范围扫描时结算，避免命中已离阵的敌人。
            foreach (var entry in samples)
            {
                if (!entry.Key) continue;
                Vector2 position = entry.Key.transform.position;
                if ((position - entry.Value.Anchor).sqrMagnitude >= thresholdSquared)
                {
                    entry.Value.Anchor = position;
                    entry.Value.Since = now;
                }
            }

            if (now + .0001f >= nextScan)
            {
                nextScan = now + punishTickInterval;
                ScanEnemies(zone.transform.position, _scanResults);
                inside.Clear();
                for (int i = 0; i < _scanResults.Count; i++)
                {
                    GameObjectProperty enemy = _scanResults[i];
                    inside.Add(enemy);
                    if (!samples.TryGetValue(enemy, out StationarySample sample))
                    {
                        samples.Add(enemy, new StationarySample(enemy.transform.position, now));
                        continue;
                    }

                    if (now - sample.Since + .0001f >= punishTickInterval && !_punishedWhileStill.ContainsKey(enemy))
                    {
                        _punishedWhileStill.Add(enemy, sample.Anchor);
                        PunishStationaryEnemy(enemy, visual);
                    }
                }

                stale.Clear();
                foreach (var entry in samples)
                    if (!inside.Contains(entry.Key))
                        stale.Add(entry.Key);
                for (int i = 0; i < stale.Count; i++)
                    samples.Remove(stale[i]);
            }

            yield return null;
        }

        ReleaseZone(zone);
    }

    /// <summary>
    /// 移动惩罚领域：领域内敌方一旦发生位移，立即受到一次麻痹（每个单位只麻痹一次）。
    /// 每帧驱动呼吸灯，惩罚判定按 tick 间隔执行。
    /// </summary>
    private IEnumerator MovePunishRoutine(GameObject zone)
    {
        float started = Time.time;
        float deadline = started + movePunishDuration;
        var lastPositions = new Dictionary<GameObject, Vector3>();
        var paralyzed = new HashSet<GameObject>();
        SpriteRenderer renderer = zone.GetComponentInChildren<SpriteRenderer>();
        CatCombatFieldVisual visual = zone.GetComponent<CatCombatFieldVisual>();
        float tickTimer = 0f;

        while (zone != null && Time.time < deadline)
        {
            UpdateBreath(renderer);

            tickTimer += Time.deltaTime;
            if (tickTimer < punishTickInterval)
            {
                yield return null;
                continue;
            }
            tickTimer = 0f;

            ScanEnemies(zone.transform.position, _scanResults);

            var inside = new HashSet<GameObject>();
            for (int i = 0; i < _scanResults.Count; i++)
            {
                GameObjectProperty enemy = _scanResults[i];
                GameObject go = enemy.gameObject;
                inside.Add(go);

                Vector3 pos = enemy.transform.position;
                Vector3 last;
                bool known = lastPositions.TryGetValue(go, out last);
                lastPositions[go] = pos;

                if (!known)
                    continue;

                if (!paralyzed.Contains(go) &&
                    Vector3.Distance(pos, last) >= moveThreshold)
                {
                    paralyzed.Add(go);
                    CharacterHealth enemyHealth = enemy.GetComponent<CharacterHealth>();
                    if (enemyHealth != null && enemyHealth.ApplyBuff(_paralysis))
                        visual?.Flash(PunishPoint(enemy));
                }
            }

            RemoveStaleEntries(lastPositions, inside);
            yield return null;
        }

        ReleaseZone(zone);
    }

    /// <summary>清理已离开领域的记录，避免字典随战斗无限增长。</summary>
    private static void RemoveStaleEntries<T>(Dictionary<GameObject, T> records, HashSet<GameObject> inside)
    {
        var stale = new List<GameObject>();
        foreach (var key in records.Keys)
        {
            if (!inside.Contains(key))
                stale.Add(key);
        }
        for (int i = 0; i < stale.Count; i++)
            records.Remove(stale[i]);
    }

    /// <summary>
    /// 惩罚静止的敌人：经框架 ICollide 统一入口结算一次信使攻击力伤害，
    /// 并经生命框架统一入口施加两层寒冷。
    /// </summary>
    private void PunishStationaryEnemy(GameObjectProperty enemy, CatCombatFieldVisual visual)
    {
        CharacterHealth enemyHealth = enemy.GetComponent<CharacterHealth>();
        if (enemyHealth == null)
            return;

        Damage damage = Damage.DefaultDamage;
        damage.side = _prop.side;
        damage.source = gameObject;
        damage.target = enemy.gameObject;
        damage.initialDamage = _prop.atk;
        damage.repel = 0f;
        damage.type = DamageType.normal;

        Vector3 point = PunishPoint(enemy);
        Damage dealt = enemyHealth.OnCollide(damage);
        bool chilled = enemyHealth.ApplyBuff(_cold);
        chilled |= enemyHealth.ApplyBuff(_cold);
        if (dealt.finalDamage > 0 || chilled) visual?.Flash(point);
    }

    /// <summary>归还一片领域并从在途列表移除。</summary>
    private static Vector3 PunishPoint(GameObjectProperty enemy)
    {
        var hitbox = enemy.GetComponent<BoxCollider2D>();
        return hitbox && hitbox.enabled ? hitbox.bounds.center : enemy.transform.position + Vector3.up * .5f;
    }

    private void ReleaseZone(GameObject zone)
    {
        _activeZones.Remove(zone);
        if (zone != null)
            GameObjectPool.Instance.Release(zone);
    }
}
