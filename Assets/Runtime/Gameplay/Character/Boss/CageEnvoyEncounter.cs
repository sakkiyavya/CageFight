using System;
using System.Collections.Generic;
using UnityEngine;
using Clip = CageEnvoyMothArt.Clip;

/// <summary>笼使的牵引、屏障、阶段收束与摄魂仪式，由首领攻击槽的动画事件启动。</summary>
[RequireComponent(typeof(BossAttackBehaviour), typeof(BossBlackboard), typeof(CharacterHealth)), DisallowMultipleComponent]
public sealed class CageEnvoyEncounter : MonoBehaviour
{
    internal const string CollapseFlag = "EnvoyCollapseReady";
    internal const string HarvestFlag = "EnvoyHarvestReady";
    internal const string UndertowFlag = "EnvoyUndertowReady";
    private const string BossKey = "Cage Envoy";
    private const float CollapseWindup = 3f;
    private const float PaintedCollapseWindup = 1.05f;
    private const float CollapseDamageFactor = .75f;
    private const float RitualDuration = 4f;
    private const float CollapseAftershock = .62f;
    private static readonly Vector2 CollapseRadii = new Vector2(4.1f, 2.35f);
    private static readonly Vector2 CollapseHitRadii = CollapseRadii * .55f;
    private static readonly Color CollapseWarning = new Color(1f, .43f, .14f);
    private static readonly Vector2 SummonRadii = new Vector2(4.4f, 2.15f);
    private static readonly int PullSpeed = Animator.StringToHash("PullSpeed");

    [SerializeField, ResourceKey(typeof(GameObject))] private string _barrierKey = "Cage Envoy Barrier";
    [SerializeField, ResourceKey(typeof(GameObject))] private string _fusionKey = "Cage Envoy Fusion";
    [SerializeField] private CageEnvoyMothArt _mothArt;
    private CageEnvoyMothPlayer _seal, _cocoon, _portal, _apparition, _wick;
    private float _collapseFacing, _ritualFacing, _wickStart;
    private bool _wasCasting, _showHealthBarOnSpawn;
    [SerializeField] private LineRenderer[] _soulTrails;

    private readonly HashSet<GameObject> _candidates = new HashSet<GameObject>();
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(4);
    private readonly List<(GameObjectProperty donor, CharacterAI ai, float distance)> _donors =
        new List<(GameObjectProperty, CharacterAI, float)>(16);
    private readonly CageEnvoyFusion.Soul[] _soulSamples = new CageEnvoyFusion.Soul[CageEnvoyFusion.MaxSouls];
    private readonly SpriteRenderer[] _soulEchoes = new SpriteRenderer[CageEnvoyFusion.MaxSouls];
    private GameObjectProperty _unit;
    private CharacterHealth _health;
    private BossBlackboard _blackboard;
    private BossAttackBehaviour _attacks;
    private Animator _animator;
    private CageEnvoyBarrier _wall;
    private CageEnvoyFusion _fusion;
    private CageEnvoyVfx _effects;
    private CageEnvoyUndertow _undertow;
    private int _fusionVersion, _soulCount;
    private Vector3 _collapseOrigin, _cagePosition, _summonPosition;
    private float _collapseStart, _sealStart, _ritualStart;
    private float _nextHarvestScan;
    private float _summonFlash;
    private bool _collapseHit, _enraged, _harvestDone;

    private void Awake()
    {
        _unit = GetComponent<GameObjectProperty>();
        _health = GetComponent<CharacterHealth>();
        _blackboard = GetComponent<BossBlackboard>();
        _attacks = GetComponent<BossAttackBehaviour>();
        _animator = GetComponent<Animator>();

        var body = GetComponent<SpriteRenderer>();
        Material material = _soulTrails.Length > 0 ? _soulTrails[0].sharedMaterial : body.sharedMaterial;
        _effects = new CageEnvoyVfx(transform, material, body.sortingLayerID, 14);
        _undertow = new CageEnvoyUndertow(_unit, body, _mothArt);
        _seal = new CageEnvoyMothPlayer(transform, _mothArt, body.sortingLayerID, -3, "Closing wings");
        _cocoon = new CageEnvoyMothPlayer(transform, _mothArt, body.sortingLayerID, 14, "Silk cocoon");
        _portal = new CageEnvoyMothPlayer(transform, _mothArt, body.sortingLayerID, -5, "Hatching rift");
        _apparition = new CageEnvoyMothPlayer(transform, _mothArt, body.sortingLayerID, -4, "Moth apparition");
        _wick = new CageEnvoyMothPlayer(transform, _mothArt, body.sortingLayerID, 14, "Lantern wick");
        for (int i = 0; i < _soulEchoes.Length; i++)
        {
            var echo = new GameObject("Departing soul").AddComponent<SpriteRenderer>();
            echo.transform.SetParent(transform, false);
            echo.sortingLayerID = body.sortingLayerID;
            echo.sortingOrder = 15;
            echo.sharedMaterial = body.sharedMaterial;
            echo.enabled = false;
            _soulEchoes[i] = echo;
        }
    }

    private void OnEnable()
    {
        _sealStart = _collapseStart = _ritualStart = -1f;
        _summonFlash = float.NegativeInfinity;
        _enraged = false;
        _wasCasting = false;
        _showHealthBarOnSpawn = _health.alwaysShowBar;
        _wickStart = float.NegativeInfinity;
        _harvestDone = false;
        _nextHarvestScan = 0f;
        _attacks.SetCooldownOverride("Pull", null);
        _blackboard.SetFlag(CollapseFlag, true);
        _blackboard.SetFlag(HarvestFlag, false);
        _blackboard.SetFlag(UndertowFlag, true);
        _health.RegisterBuffFilter(BlocksControl);
        _health.Died += OnDied;
        BookProgress.MarkEncountered(BossKey);
    }

    private void OnDisable()
    {
        _health.UnregisterBuffFilter(BlocksControl);
        _health.Died -= OnDied;
        ClearEffects();
    }

    private static bool BlocksControl(BuffBase buff) => buff is ColdDebuff || buff is ParalysisDebuff;

    private void OnDestroy()
    {
        _effects?.Dispose();
        _undertow?.Dispose();
        _seal?.Dispose(); _cocoon?.Dispose(); _portal?.Dispose(); _apparition?.Dispose(); _wick?.Dispose();
    }

    private void OnDied(GameObject _) => ClearEffects();

    private void ClearEffects()
    {
        _effects?.Clear();
        _undertow?.Clear();
        _seal?.Hide(); _cocoon?.Hide(); _portal?.Hide(); _apparition?.Hide(); _wick?.Hide();
        _summonFlash = _wickStart = float.NegativeInfinity;
        ClearRitual();
        if (GameObjectPool.Instance)
        {
            if (_wall && _wall.Owner == _unit) GameObjectPool.Instance.Release(_wall.gameObject);
            if (_fusion && _fusion.gameObject.activeSelf && _fusion.SpawnVersion == _fusionVersion)
                GameObjectPool.Instance.Release(_fusion.gameObject);
        }
        _wall = null;
        _fusion = null;
        _sealStart = _collapseStart = -1f;
        _candidates.Clear();
        _engineers.Clear();
        _donors.Clear();
    }

    private void LateUpdate()
    {
        if (_unit.isDead) return;
        if (_showHealthBarOnSpawn)
        {
            _showHealthBarOnSpawn = false;
            _health.SetHpbar();
        }
        bool casting = _attacks.IsExecutingAttack;
        if (casting && !_wasCasting)
        {
            _wickStart = Time.time;
            if (_mothArt) _mothArt.Play(Clip.Wick, transform);
        }
        _wasCasting = casting;
        float wickAge = Time.time - _wickStart;
        if (casting && wickAge < .65f)
            _wick.Show(Clip.Wick, Mathf.Repeat(wickAge, .50f), transform.position - Facing() * .98f + Vector3.up * 1.6f, Facing().x);
        else _wick.Hide();
        _effects.Clear();
        bool enraged = _health.GetHpPercent() < .35f;
        if (_enraged != enraged)
        {
            _enraged = enraged;
            _attacks.SetCooldownOverride("Pull", enraged ? 6f : (float?)null);
        }
        if (_animator && _animator.GetFloat(PullSpeed) != (enraged ? 1.55f : 1f))
            _animator.SetFloat(PullSpeed, enraged ? 1.55f : 1f);
        if (_undertow.Active)
        {
            _undertow.Tick(_enraged);
            if (!_undertow.Active) _blackboard.SetFlag(UndertowFlag, true);
        }
        UpdateCollapse();
        if (_sealStart >= 0f)
        {
            float age = Time.time - _sealStart;
            float paintAge = age < CollapseWindup ? age * (PaintedCollapseWindup / CollapseWindup) :
                PaintedCollapseWindup + age - CollapseWindup;
            _seal.Show(Clip.Collapse, paintAge, _collapseOrigin, _collapseFacing);
            if (age >= CollapseWindup + CollapseAftershock + .25f)
            {
                _seal.Hide();
                _sealStart = -1f;
            }
        }
        UpdateRitual();
        DrawRitualPaint();
        _effects.Draw();
        if (!_harvestDone && _ritualStart < 0f && _health.GetHpPercent() <= .50f && Time.time >= _nextHarvestScan)
        {
            _nextHarvestScan = Time.time + .23f;
            ScanDonors();
            _blackboard.SetFlag(HarvestFlag, _donors.Count > 0);
            _donors.Clear();
        }
    }

    /// <summary>动画释放点启动六秒的连续浪潮。</summary>
    public void BeginPull()
    {
        if (_unit.isDead || _undertow.Active) return;
        _wickStart = float.NegativeInfinity;
        _undertow.Begin();
        _blackboard.SetFlag(UndertowFlag, false);
    }

    /// <summary>从面前放出移动魔法屏障，拦截弹幕并推开敌人。</summary>
    public void SendBarrier()
    {
        if (_unit.isDead || !ResourceManager.Instance || !GameObjectPool.Instance) return;
        var prefab = ResourceManager.Instance.GetGameObject(_barrierKey);
        if (!prefab) return;
        if (_wall && _wall.Owner == _unit) GameObjectPool.Instance.Release(_wall.gameObject);
        _wall = GameObjectPool.Instance.Get(prefab).GetComponent<CageEnvoyBarrier>();
        int facing = _unit.isFacingLeft ? -1 : 1;
        Vector3 start = transform.position + Vector3.right * (facing * 2.05f);
        if (MapCells.Instance) start = MapCells.Instance.ClampToMap(start);
        _wickStart = float.NegativeInfinity;
        _wall.AdvanceFrom(_unit, start, facing);
    }

    /// <summary>75% 生命以下，先收拢附近单位并标记落点，三秒后结算爆发。</summary>
    public void BeginCollapse()
    {
        if (_unit.isDead || _collapseStart >= 0f) return;
        _blackboard.SetFlag(CollapseFlag, false);
        Vector3 origin = transform.position;
        Vector3 desired = _unit.target ? _unit.target.transform.position : origin + Facing() * 3.3f;
        _collapseOrigin = Vector3.MoveTowards(origin, desired, 6.25f);
        if (MapCells.Instance) _collapseOrigin = MapCells.Instance.ClampToMap(_collapseOrigin);
        _sealStart = _collapseStart = Time.time;
        _collapseHit = false;
        _collapseFacing = Facing().x;
        _wickStart = float.NegativeInfinity;
        GatherCollapse(false);
    }

    private void UpdateCollapse()
    {
        if (_collapseStart < 0f) return;
        float age = Time.time - _collapseStart;
        if (!_collapseHit && age >= CollapseWindup)
        {
            _collapseHit = true;
            GatherCollapse(true);
            if (_mothArt) _mothArt.Play(Clip.Collapse, transform);
        }
        if (age < CollapseWindup + .16f)
        {
            Vector2 p = transform.position - Vector3.right * _collapseFacing * .98f + Vector3.up * 1.6f;
            Vector2 target = _collapseOrigin + Vector3.up * .65f;
            for (int i = 1; i <= 12; i++)
            {
                float u = i / 12f;
                Vector2 next = Vector2.Lerp(transform.position - Vector3.right * _collapseFacing * .98f + Vector3.up * 1.6f,
                    target, u) + Vector2.up * (.48f * Mathf.Sin(u * 6.28f) * (1f-u));
                _effects.Beam(p, next, .13f * Mathf.Sin(u * 2.7f), new Color(1,.43f,.14f), .86f, .9f);
                p = next;
            }
        }
        if (!_collapseHit)
            _effects.Orbit(_collapseOrigin, CollapseHitRadii, 0f, 24, CollapseWarning,
                Mathf.Lerp(.38f, .96f, Mathf.Clamp01(age / CollapseWindup)), .065f);
        else
            _effects.Burst(_collapseOrigin, age - CollapseWindup, CollapseAftershock,
                CollapseHitRadii, CollapseWarning, 16);
        if (age >= CollapseWindup + CollapseAftershock)
        {
            _collapseStart = -1f;
            _blackboard.SetFlag(CollapseFlag, true);
        }
    }

    private void GatherCollapse(bool hit)
    {
        Vector2 center = _collapseOrigin;
        CollectUnits(_unit.side, center - CollapseRadii, center + CollapseRadii, _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!TryGetHostile(_unit.side, candidate, out var target)) continue;
            Vector2 offset = (Vector2)target.transform.position - center;
            if (hit)
            {
                if ((offset / CollapseHitRadii).sqrMagnitude <= 1f)
                    Hit(_unit, target, Mathf.Max(1, Mathf.RoundToInt(_unit.atk * CollapseDamageFactor)), DamageType.magic);
            }
            else if ((offset / CollapseRadii).sqrMagnitude <= 1f)
                TryMove(target, Vector3.MoveTowards(target.transform.position, _collapseOrigin, 3.65f), .70f);
        }
    }

    /// <summary>50% 阶段从面前采样三种不同兵种的灵魂，在笼中蓄力四秒后生成融合怪。</summary>
    public void BeginHarvest()
    {
        if (_unit.isDead || _ritualStart >= 0f || _harvestDone) return;
        _ritualStart = Time.time;
        _ritualFacing = Facing().x;
        _wickStart = float.NegativeInfinity;
        Vector3 face = Facing();
        Vector3 front = transform.position;
        _summonPosition = front + face * 3.8f;
        if (MapCells.Instance) _summonPosition = MapCells.Instance.ClampToMap(_summonPosition);
        _cagePosition = front + face * .90f + Vector3.up * 3.45f;
        ScanDonors();
        _donors.Sort((a, b) => a.distance.CompareTo(b.distance));
        foreach (var donor in _donors)
        {
            var soul = CageEnvoyFusion.Sample(donor.donor, donor.ai);
            if (!soul.Portrait) continue;
            bool duplicate = false;
            for (int i = 0; i < _soulCount; i++)
                if (_soulSamples[i].Kind == soul.Kind) duplicate = true;
            if (duplicate) continue;
            _soulSamples[_soulCount++] = soul;
            Hit(_unit, donor.donor, Mathf.Clamp(Mathf.RoundToInt(donor.donor.maxHp * .13f), 1, _unit.atk), DamageType.magic);
            if (_soulCount == _soulSamples.Length) break;
        }
        _donors.Clear();
        _harvestDone = _soulCount > 0;
        _blackboard.SetFlag(HarvestFlag, false);
        if (!_harvestDone) ClearRitual();
    }

    private void ScanDonors()
    {
        _donors.Clear();
        Vector3 front = transform.position;
        Vector3 face = Facing();
        Vector2 edge = front + face * 12f;
        CollectUnits(_unit.side, Vector2.Min(front, edge) - Vector2.up * 3.75f,
            Vector2.Max(front, edge) + Vector2.up * 3.75f, _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!TryGetHostile(_unit.side, candidate, out var target) ||
                !candidate.TryGetComponent(out CharacterAI ai) || candidate.TryGetComponent(out BossBlackboard _) ||
                candidate.TryGetComponent(out CageEnvoyFusion _)) continue;
            Vector3 delta = candidate.transform.position - front;
            float depth = delta.x * face.x;
            if (depth <= 0f || depth > 12f || Mathf.Abs(delta.y) > 3.75f) continue;
            _donors.Add((target, ai, delta.sqrMagnitude));
        }
    }

    private void UpdateRitual()
    {
        if (_ritualStart < 0f) return;
        float age = Time.time - _ritualStart;
        if (age >= RitualDuration)
        {
            var prefab = ResourceManager.Instance ? ResourceManager.Instance.GetGameObject(_fusionKey) : null;
            if (prefab && GameObjectPool.Instance)
            {
                _fusion = GameObjectPool.Instance.Get(prefab).GetComponent<CageEnvoyFusion>();
                _fusion.Assemble(_unit, _summonPosition, _soulSamples, _soulCount);
                _fusionVersion = _fusion.SpawnVersion;
                _summonFlash = Time.time;
                if (_mothArt) _mothArt.Play(Clip.Apparition, _fusion.transform);
                EruptFromRift();
            }
            ClearRitual();
            return;
        }

        for (int i = 0; i < _soulTrails.Length; i++)
        {
            var trail = _soulTrails[i];
            if (!trail) continue;
            float progressIn = Mathf.Clamp01((age - i * .13f) / 1.4f);
            bool drawing = i < _soulCount && progressIn > 0f && progressIn < 1f;
            trail.startColor = new Color(1f,.79f,.47f,.82f);
            trail.endColor = new Color(.83f,.16f,.22f,.04f);
            trail.enabled = drawing;
            var echo = _soulEchoes[i];
            echo.enabled = drawing && _soulSamples[i].Portrait;
            if (!drawing) continue;
            Vector3 a = _soulSamples[i].Origin;
            for (int j = 0; j < trail.positionCount; j++)
            {
                float t = Mathf.Lerp(progressIn * .85f, Mathf.Min(1f, progressIn + .29f), j / (float)(trail.positionCount - 1));
                trail.SetPosition(j, SoulRoute(a, i, t, age));
            }
            if (!echo.enabled) continue;
            echo.sprite = _soulSamples[i].Portrait;
            float height = Mathf.Lerp(1.95f, .36f, progressIn);
            PlaceArt(echo, SoulRoute(a, i, progressIn, age),
                new Vector2(height * echo.sprite.bounds.size.x / echo.sprite.bounds.size.y, height), _unit.isFacingLeft,
                .60f * Mathf.SmoothStep(0f, 1f, (1f - progressIn) * 2f));
            echo.color = new Color(1f, .67f, .46f, echo.color.a);
        }
    }

    private Vector3 SoulRoute(Vector3 origin, int lane, float progress, float age) =>
        Vector3.Lerp(origin, _cagePosition, progress) + Vector3.up *
        (Mathf.Sin(progress * Mathf.PI) * (.46f + lane * .27f + Mathf.Sin(progress * 27f - age * 19f) * .25f));

    private void EruptFromRift()
    {
        Vector2 center = _summonPosition;
        CollectUnits(_unit.side, center - SummonRadii, center + SummonRadii, _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!TryGetHostile(_unit.side, candidate, out var target)) continue;
            Vector2 offset = (Vector2)target.transform.position - center;
            if ((offset / SummonRadii).sqrMagnitude > 1f) continue;
            Hit(_unit, target, Mathf.RoundToInt(_unit.atk * 2.55f), DamageType.magic);
            if (!target.isDead)
            {
                Vector2 outward = offset.sqrMagnitude > .01f ? offset.normalized : (Vector2)Facing();
                TryMove(target, target.transform.position + (Vector3)outward * 2.3f, .35f);
            }
        }
    }

    private void DrawRitualPaint()
    {
        float age = _ritualStart >= 0f ? Time.time - _ritualStart : RitualDuration + Time.time - _summonFlash;
        if (age > RitualDuration + 1.9f)
        {
            _cocoon.Hide(); _portal.Hide(); _apparition.Hide();
            return;
        }
        _cocoon.Show(Clip.Cocoon, age, _cagePosition, _ritualFacing);
        _portal.Show(Clip.Rift, age - 1.45f, _summonPosition, _ritualFacing);
        _apparition.Show(Clip.Apparition, age - (RitualDuration - .54f), _summonPosition, _ritualFacing);
        if (age < .72f || age >= RitualDuration) return;
        Vector2 a = _cagePosition + Vector3.up * .5f, b = _summonPosition + Vector3.up * 1.9f;
        for (int strand = 0; strand < 2; strand++)
        {
            Color color = strand == 0 ? new Color(.22f,.62f,1f) : new Color(1f,.18f,.28f);
            for (int i = 0; i < 16; i++)
            {
                float u = Mathf.Repeat(age * .69f + i / 16f, 1f), phase = u * 7.2f + age * 4.1f + strand * Mathf.PI;
                Vector2 p = Vector2.Lerp(a,b,u) + new Vector2(Mathf.Cos(phase)*.58f,Mathf.Sin(phase)*.32f) * Mathf.Sin(u*Mathf.PI);
                _effects.Stroke(p, p + (b-a)*.035f, .047f, color, Mathf.Sin(u*Mathf.PI));
            }
        }
    }

    private void ClearRitual()
    {
        _ritualStart = -1f;
        _soulCount = 0;
        Array.Clear(_soulSamples, 0, _soulSamples.Length);
        foreach (var trail in _soulTrails)
            if (trail) trail.enabled = false;
        foreach (var echo in _soulEchoes)
        {
            echo.enabled = false;
            echo.sprite = null;
        }
    }

    private Vector3 Facing() => _unit.isFacingLeft ? Vector3.left : Vector3.right;

    private static void PlaceArt(SpriteRenderer art, Vector3 position, Vector2 worldSize, bool flip, float alpha)
    {
        if (!art || !art.sprite) return;
        Vector3 size = art.sprite.bounds.size;
        // Attack art is a child of the boss, but the footprint is fixed in world space.
        Vector3 parentScale = art.transform.parent.lossyScale;
        art.transform.position = position;
        art.transform.localScale = new Vector3(worldSize.x / (size.x * Mathf.Abs(parentScale.x)),
            worldSize.y / (size.y * Mathf.Abs(parentScale.y)), 1f);
        art.flipX = flip != (art.transform.parent.localScale.x < 0f);
        art.color = new Color(1f, 1f, 1f, alpha);
        art.enabled = true;
    }

    internal static void CollectUnits(int side, Vector2 min, Vector2 max, HashSet<GameObject> candidates, List<GameObjectProperty> engineers)
    {
        candidates.Clear();
        if (MapCells.Instance)
            MapCells.Instance.CollectOccupiersInBounds(Vector2Int.FloorToInt(min), Vector2Int.CeilToInt(max), candidates);
        engineers.Clear();
        TeamCommander.CollectHostileEngineers(side, engineers);
        foreach (var engineer in engineers)
            if (engineer) candidates.Add(engineer.gameObject);
    }

    internal static bool TryGetHostile(int side, GameObject candidate, out GameObjectProperty unit, bool includeBuildings = false)
    {
        unit = null;
        return candidate && candidate.TryGetComponent(out unit) && unit.isActiveAndEnabled &&
            !unit.isDead && !unit.isUntargetable && !TeamRules.IsSameAlliance(side, unit.side) &&
            (includeBuildings || (unit.objectType & GameObjectType.Building) == 0);
    }

    internal static bool TryMove(GameObjectProperty target, Vector3 destination, float duration)
    {
        if (!target || target.isDead) return false;
        return target.TryGetComponent(out EngineerController engineer) ? engineer.TryStartGroundPull(destination, duration) :
            target.TryGetComponent(out CharacterAI _) && target.TryStartGroundPull(destination, duration);
    }

    internal static void Hit(GameObjectProperty owner, GameObjectProperty target, int amount, DamageType type,
        float repel = 0f, bool advanceRepelDuringStun = false)
    {
        if (!target.TryGetComponent<ICollide>(out var receiver)) return;
        var hit = Damage.DefaultDamage;
        hit.source = owner.gameObject;
        hit.side = owner.side;
        hit.target = target.gameObject;
        hit.initialDamage = amount;
        hit.type = type;
        hit.repel = repel;
        hit.advanceRepelDuringStun = advanceRepelDuringStun;
        hit.collideDir = target.transform.position.x < owner.transform.position.x ? -1 : 1;
        receiver.OnCollide(hit);
    }
}
