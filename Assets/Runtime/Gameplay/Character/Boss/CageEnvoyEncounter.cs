using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>笼使的牵引、屏障、阶段收束与摄魂仪式，由首领攻击槽的动画事件启动。</summary>
[RequireComponent(typeof(BossAttackBehaviour), typeof(BossBlackboard), typeof(CharacterHealth)), DisallowMultipleComponent]
public sealed class CageEnvoyEncounter : MonoBehaviour
{
    internal const string CollapseFlag = "EnvoyCollapseReady";
    internal const string HarvestFlag = "EnvoyHarvestReady";
    private const string BossKey = "Cage Envoy";
    private const float PullLength = 10.5f;
    private const float PullHalfWidth = 1.05f;
    private const float PullDuration = 2.35f;
    private const float CollapseWindup = 1.05f;
    private const float RitualDuration = 4f;
    private const float CollapseAftershock = .62f;
    private static readonly Vector2 CollapseRadii = new Vector2(4.1f, 2.35f);
    private static readonly int PullSpeed = Animator.StringToHash("PullSpeed");

    [SerializeField, ResourceKey(typeof(GameObject))] private string _barrierKey = "Cage Envoy Barrier";
    [SerializeField, ResourceKey(typeof(GameObject))] private string _fusionKey = "Cage Envoy Fusion";
    [SerializeField] private SpriteRenderer _pullArt;
    [SerializeField] private SpriteRenderer _collapseArt;
    [SerializeField] private SpriteRenderer _cageArt;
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
    private SpriteRenderer _hpFill;
    private SpriteRenderer _hpFrame;
    private CageEnvoyBarrier _wall;
    private CageEnvoyFusion _fusion;
    private CageEnvoyVfx _effects;
    private int _fusionVersion, _soulCount, _pullDirection;
    private Vector3 _pullOrigin, _collapseOrigin, _cagePosition, _summonPosition;
    private float _pullStart, _nextPull, _collapseStart, _ritualStart;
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
        if (_health.HpBarUp) _hpFill = _health.HpBarUp.GetComponent<SpriteRenderer>();
        if (_health.HpBarBottom) _hpFrame = _health.HpBarBottom.GetComponent<SpriteRenderer>();
        var body = GetComponent<SpriteRenderer>();
        Material material = _soulTrails.Length > 0 ? _soulTrails[0].sharedMaterial : body.sharedMaterial;
        _effects = new CageEnvoyVfx(transform, material, body.sortingLayerID, 14);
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
        _pullStart = _collapseStart = _ritualStart = -1f;
        _summonFlash = float.NegativeInfinity;
        _enraged = false;
        _harvestDone = false;
        _nextHarvestScan = 0f;
        _attacks.SetCooldownOverride("Pull", null);
        _blackboard.SetFlag(CollapseFlag, true);
        _blackboard.SetFlag(HarvestFlag, false);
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

    private void OnDestroy() => _effects?.Dispose();

    private void OnDied(GameObject _) => ClearEffects();

    private void ClearEffects()
    {
        _effects?.Clear();
        if (_pullArt) _pullArt.enabled = false;
        if (_collapseArt) _collapseArt.enabled = false;
        ClearRitual();
        if (GameObjectPool.Instance)
        {
            if (_wall && _wall.Owner == _unit) GameObjectPool.Instance.Release(_wall.gameObject);
            if (_fusion && _fusion.gameObject.activeSelf && _fusion.SpawnVersion == _fusionVersion)
                GameObjectPool.Instance.Release(_fusion.gameObject);
        }
        _wall = null;
        _fusion = null;
        _pullStart = _collapseStart = -1f;
        _candidates.Clear();
        _engineers.Clear();
        _donors.Clear();
    }

    private void LateUpdate()
    {
        if (_unit.isDead) return;
        PositionHealthBar();
        _effects.Clear();
        bool enraged = _health.GetHpPercent() < .35f;
        if (_enraged != enraged)
        {
            _enraged = enraged;
            _attacks.SetCooldownOverride("Pull", enraged ? 3.25f : (float?)null);
        }
        if (_animator && _animator.GetFloat(PullSpeed) != (enraged ? 1.55f : 1f))
            _animator.SetFloat(PullSpeed, enraged ? 1.55f : 1f);
        UpdatePull();
        UpdateCollapse();
        UpdateRitual();
        _effects.Burst(_summonPosition + Vector3.up * 1.2f, Time.time - _summonFlash, .62f,
            new Vector2(3.2f, 2.6f), CageEnvoyVfx.Violet, 26);
        _effects.Draw();
        if (!_harvestDone && _ritualStart < 0f && _health.GetHpPercent() <= .50f && Time.time >= _nextHarvestScan)
        {
            _nextHarvestScan = Time.time + .23f;
            ScanDonors();
            _blackboard.SetFlag(HarvestFlag, _donors.Count > 0);
            _donors.Clear();
        }
    }

    /// <summary>在杖端前方固定矩形，连续将范围内兵种向笼使拖动。</summary>
    public void BeginPull()
    {
        if (_unit.isDead) return;
        _pullDirection = _unit.isFacingLeft ? -1 : 1;
        _pullOrigin = transform.position + Vector3.right * (_pullDirection * .85f);
        _pullStart = _nextPull = Time.time;
        PlaceArt(_pullArt, _pullOrigin + Vector3.right * (_pullDirection * PullLength * .5f),
            new Vector2(PullLength, PullHalfWidth * 2f), _pullDirection < 0, 1f);
    }

    private void UpdatePull()
    {
        if (_pullStart < 0f) return;
        float age = Time.time - _pullStart;
        if (age >= PullDuration)
        {
            _pullStart = -1f;
            if (_pullArt) _pullArt.enabled = false;
            return;
        }
        float fade = Mathf.Clamp01((PullDuration - age) * 4f);
        PlaceArt(_pullArt, _pullOrigin + Vector3.right * (_pullDirection * PullLength * .5f),
            new Vector2(PullLength, PullHalfWidth * 2f), _pullDirection < 0, .36f * fade);
        for (int i = 0; i < 23; i++)
        {
            float speed = _enraged ? .96f : .72f;
            float lane = Mathf.Repeat(i * .618f, 1f) * 2f - 1f;
            float depth = 1f - Mathf.Repeat(i * .271f + age * speed, 1f);
            Vector2 head = (Vector2)_pullOrigin + new Vector2(_pullDirection * depth * PullLength,
                lane * PullHalfWidth * (.58f + depth * .40f));
            Vector2 tail = head + new Vector2(_pullDirection * Mathf.Min(.4f + depth, (1f - depth) * PullLength), lane * .13f);
            _effects.Stroke(head, tail, i % 4 == 0 ? .095f : .042f,
                i % 4 == 0 ? CageEnvoyVfx.White : CageEnvoyVfx.Ice, fade * (.4f + .4f * Mathf.Sin(Mathf.PI * depth)));
        }
        _effects.Orbit((Vector2)_pullOrigin + Vector2.up * 1.55f, new Vector2(.31f, .59f), age * 9f, 7,
            CageEnvoyVfx.Ice, .8f * fade, .08f);
        if (Time.time < _nextPull) return;
        _nextPull += _enraged ? .235f : .34f;
        if (_nextPull <= Time.time) _nextPull = Time.time + .1f;
        Vector2 start = _pullOrigin;
        Vector2 end = start + Vector2.right * (_pullDirection * PullLength);
        var lateral = Vector2.up * PullHalfWidth;
        CollectUnits(_unit.side, Vector2.Min(start, end) - lateral, Vector2.Max(start, end) + lateral, _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!TryGetHostile(_unit.side, candidate, out var target)) continue;
            Vector3 offset = target.transform.position - _pullOrigin;
            float along = offset.x * _pullDirection;
            if (along < 0f || along > PullLength || Mathf.Abs(offset.y) > PullHalfWidth) continue;
            Hit(_unit, target, Mathf.Max(1, Mathf.RoundToInt(_unit.atk * .20f)), DamageType.magic);
            Vector3 stop = transform.position + Vector3.right * (_pullDirection * 1.2f);
            if (!target.isDead && along > .65f)
                TryMove(target, Vector3.MoveTowards(target.transform.position, stop, _enraged ? 1.35f : 1.05f), .20f);
        }
    }

    /// <summary>从面前释放一面独立移动的囚门，飞行期间拦截弹幕并推开敌人。</summary>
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
        _wall.AdvanceFrom(_unit, start, facing);
    }

    /// <summary>75% 生命阶段只施放一次，先把附近单位收拢，再结算中心爆发。</summary>
    public void BeginCollapse()
    {
        if (_unit.isDead) return;
        Vector3 origin = transform.position;
        Vector3 desired = _unit.target ? _unit.target.transform.position : origin + Facing() * 3.3f;
        _collapseOrigin = Vector3.MoveTowards(origin, desired, 6.25f);
        if (MapCells.Instance) _collapseOrigin = MapCells.Instance.ClampToMap(_collapseOrigin);
        _collapseStart = Time.time;
        _collapseHit = false;
        PlaceArt(_collapseArt, _collapseOrigin, CollapseRadii * 2f, false, 1f);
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
        }
        if (age >= CollapseWindup + CollapseAftershock)
        {
            if (_collapseArt) _collapseArt.enabled = false;
            _collapseStart = -1f;
            return;
        }
        float after = (age - CollapseWindup) / CollapseAftershock;
        float size = _collapseHit ? Mathf.Lerp(.37f, .94f, after) :
            Mathf.Lerp(1f, .34f, Mathf.SmoothStep(0f, 1f, age / CollapseWindup));
        float alpha = _collapseHit ? .65f * (1f - after) : .54f;
        PlaceArt(_collapseArt, _collapseOrigin, CollapseRadii * (2f * size), false, alpha);
        if (_collapseHit)
            _effects.Burst(_collapseOrigin, age - CollapseWindup, CollapseAftershock, CollapseRadii,
                CageEnvoyVfx.Ice, 24);
        else
        {
            _effects.Orbit(_collapseOrigin, CollapseRadii * size, age * 4f, 17,
                CageEnvoyVfx.Ice, .89f, .075f);
            _effects.Orbit(_collapseOrigin, CollapseRadii * (size * .72f), -age * 6f, 11,
                CageEnvoyVfx.Violet, .85f, .065f);
            for (int i = 0; i < 14; i++)
            {
                Vector2 line = Vector2.Scale(CageEnvoyVfx.Unit(i * 2.399963f + age * .6f), CollapseRadii);
                float p = size * (.38f + .55f * Mathf.Repeat(age * 2.55f + i * .217f, 1f));
                _effects.Stroke((Vector2)_collapseOrigin + line * p, (Vector2)_collapseOrigin + line * (p + .20f),
                    .064f, CageEnvoyVfx.White, .66f);
            }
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
                if ((offset / (CollapseRadii * .38f)).sqrMagnitude <= 1f)
                    Hit(_unit, target, Mathf.RoundToInt(_unit.atk * 2.20f), DamageType.magic);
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
            }
            ClearRitual();
            return;
        }

        float progress = age / RitualDuration;
        float pulse = .89f + .115f * Mathf.Sin(age * (8f + progress * 6f));
        PlaceArt(_cageArt, _cagePosition, new Vector2(1.62f, 3.08f) * (pulse + .21f * progress), false, .94f);
        float flare = .54f + .32f * progress;
        _effects.Orbit(_cagePosition, new Vector2(1.12f, 1.64f) * pulse, age * 5.3f, 12,
            CageEnvoyVfx.Violet, flare, .083f);
        _effects.Orbit(_cagePosition, new Vector2(.62f, 1.10f) / pulse, -age * 7.5f, 10,
            CageEnvoyVfx.Ice, flare, .059f);
        _effects.Orbit(_summonPosition, new Vector2(2f, .88f) * (pulse + progress * .2f), age * 3.6f, 16,
            CageEnvoyVfx.Ice, .35f + progress * .44f, .071f);
        for (int i = 0; i < _soulTrails.Length; i++)
        {
            var trail = _soulTrails[i];
            if (!trail) continue;
            float progressIn = Mathf.Clamp01((age - i * .13f) / 1.4f);
            bool drawing = i < _soulCount && progressIn > 0f && progressIn < 1f;
            trail.enabled = drawing;
            _soulEchoes[i].enabled = drawing;
            if (!drawing) continue;
            Vector3 a = _soulSamples[i].Origin;
            for (int j = 0; j < trail.positionCount; j++)
            {
                float t = Mathf.Lerp(progressIn * .85f, Mathf.Min(1f, progressIn + .29f), j / (float)(trail.positionCount - 1));
                trail.SetPosition(j, SoulRoute(a, i, t, age));
            }
            var echo = _soulEchoes[i];
            echo.sprite = _soulSamples[i].Portrait;
            float height = Mathf.Lerp(1.95f, .36f, progressIn);
            PlaceArt(echo, SoulRoute(a, i, progressIn, age),
                new Vector2(height * echo.sprite.bounds.size.x / echo.sprite.bounds.size.y, height), _unit.isFacingLeft,
                .60f * Mathf.SmoothStep(0f, 1f, (1f - progressIn) * 2f));
            echo.color = new Color(.61f, .83f, 1f, echo.color.a);
        }
    }

    private Vector3 SoulRoute(Vector3 origin, int lane, float progress, float age) =>
        Vector3.Lerp(origin, _cagePosition, progress) + Vector3.up *
        (Mathf.Sin(progress * Mathf.PI) * (.46f + lane * .27f + Mathf.Sin(progress * 27f - age * 19f) * .25f));

    private void ClearRitual()
    {
        _ritualStart = -1f;
        _soulCount = 0;
        Array.Clear(_soulSamples, 0, _soulSamples.Length);
        if (_cageArt) _cageArt.enabled = false;
        foreach (var trail in _soulTrails)
            if (trail) trail.enabled = false;
        foreach (var echo in _soulEchoes)
        {
            echo.enabled = false;
            echo.sprite = null;
        }
    }

    private Vector3 Facing() => _unit.isFacingLeft ? Vector3.left : Vector3.right;

    private void PositionHealthBar()
    {
        if (!_hpFill || !_hpFrame) return;
        if (!_hpFill.gameObject.activeSelf || !_hpFrame.gameObject.activeSelf) _health.SetHpbar();
        Vector3 center = transform.position + Vector3.up * 4.95f;
        bool flip = transform.lossyScale.x < 0f;
        _hpFrame.flipX = flip;
        _hpFill.flipX = flip;
        Bounds frame = _hpFrame.sprite.bounds;
        Bounds fill = _hpFill.sprite.bounds;
        float frameScale = Mathf.Abs(_hpFrame.transform.lossyScale.x);
        float fillScale = Mathf.Abs(_hpFill.transform.lossyScale.x);
        _hpFrame.transform.position = center - Vector3.right * (frame.center.x * frameScale);
        _hpFill.transform.position = center - Vector3.right * (.5f * fill.size.x * .54f + fill.min.x * fillScale);
    }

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

    internal static void Hit(GameObjectProperty owner, GameObjectProperty target, int amount, DamageType type)
    {
        if (!target.TryGetComponent<ICollide>(out var receiver)) return;
        var hit = Damage.DefaultDamage;
        hit.source = owner.gameObject;
        hit.side = owner.side;
        hit.target = target.gameObject;
        hit.initialDamage = amount;
        hit.type = type;
        hit.collideDir = target.transform.position.x < owner.transform.position.x ? -1 : 1;
        receiver.OnCollide(hit);
    }
}
