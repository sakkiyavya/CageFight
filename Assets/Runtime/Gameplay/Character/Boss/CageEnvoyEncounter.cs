using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>笼使的牵引、屏障、阶段收束与摄魂仪式，由首领攻击槽的动画事件启动。</summary>
[RequireComponent(typeof(BossAttackBehaviour), typeof(BossBlackboard), typeof(CharacterHealth)), DisallowMultipleComponent]
public sealed class CageEnvoyEncounter : MonoBehaviour
{
    internal const string CollapseFlag = "EnvoyCollapseReady";
    internal const string HarvestFlag = "EnvoyHarvestReady";
    internal const string UndertowFlag = "EnvoyUndertowReady";
    private const string BossKey = "Cage Envoy";
    private const float CollapseWindup = 1.05f;
    private const float RitualDuration = 4f;
    private const float CollapseAftershock = .62f;
    private const float SummonAftershock = 1.15f;
    private static readonly Vector2 CollapseRadii = new Vector2(4.1f, 2.35f);
    private static readonly Vector2 SummonRadii = new Vector2(4.4f, 2.15f);
    private static readonly int PullSpeed = Animator.StringToHash("PullSpeed");

    [SerializeField, ResourceKey(typeof(GameObject))] private string _barrierKey = "Cage Envoy Barrier";
    [SerializeField, ResourceKey(typeof(GameObject))] private string _fusionKey = "Cage Envoy Fusion";
    [SerializeField] private Sprite _riftSprite;
    [SerializeField] private Sprite _waveSprite;
    [SerializeField] private Material _waveDistortion;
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
    private SpriteRenderer _rift;
    private CageEnvoyBarrier _wall;
    private CageEnvoyFusion _fusion;
    private CageEnvoyVfx _effects;
    private CageEnvoyUndertow _undertow;
    private int _fusionVersion, _soulCount;
    private Vector3 _collapseOrigin, _cagePosition, _summonPosition;
    private float _collapseStart, _ritualStart;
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
        _undertow = new CageEnvoyUndertow(_unit, _waveSprite, body, _waveDistortion, material);
        _rift = new GameObject("Soul mirror rift").AddComponent<SpriteRenderer>();
        _rift.transform.SetParent(transform, false);
        _rift.sortingLayerID = body.sortingLayerID;
        _rift.sortingOrder = 1;
        _rift.sharedMaterial = body.sharedMaterial;
        _rift.sprite = _riftSprite;
        _rift.enabled = false;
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
        _collapseStart = _ritualStart = -1f;
        _summonFlash = float.NegativeInfinity;
        _enraged = false;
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
    }

    private void OnDied(GameObject _) => ClearEffects();

    private void ClearEffects()
    {
        _effects?.Clear();
        _undertow?.Clear();
        if (_rift) _rift.enabled = false;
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
        _collapseStart = -1f;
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
            _attacks.SetCooldownOverride("Pull", enraged ? 6f : (float?)null);
        }
        if (_animator && _animator.GetFloat(PullSpeed) != (enraged ? 1.55f : 1f))
            _animator.SetFloat(PullSpeed, enraged ? 1.55f : 1f);
        if (_undertow.Active)
        {
            _undertow.Tick(_effects, _enraged);
            if (!_undertow.Active) _blackboard.SetFlag(UndertowFlag, true);
        }
        UpdateCollapse();
        UpdateRitual();
        UpdateSummonAftershock();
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
                EruptFromRift();
            }
            ClearRitual();
            return;
        }

        float progress = age / RitualDuration;
        float open = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.22f, .83f, progress));
        float charge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.37f, 1f, progress));
        float pulse = .89f + .115f * Mathf.Sin(age * (8f + progress * 6f));
        PlaceArt(_cageArt, _cagePosition, new Vector2(1.62f, 3.08f) * (pulse + .21f * progress), false, .94f);
        float flare = .54f + .32f * progress;
        _effects.Orbit(_cagePosition, new Vector2(1.12f, 1.64f) * pulse, age * 5.3f, 12,
            CageEnvoyVfx.Violet, flare, .083f);
        _effects.Orbit(_cagePosition, new Vector2(.62f, 1.10f) / pulse, -age * 7.5f, 10,
            CageEnvoyVfx.Ice, flare, .059f);
        _effects.Orbit(_summonPosition, new Vector2(2f, .88f) * (pulse + progress * .2f), age * 3.6f, 16,
            CageEnvoyVfx.Ice, .35f + progress * .44f, .071f);
        if (open > 0f)
        {
            ShowRift(open, .30f + .56f * open, age);
            DrawRiftCharge(age, charge, open);
        }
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

    private void ShowRift(float scale, float alpha, float time)
    {
        PlaceArt(_rift, _summonPosition + Vector3.up * 2.1f, new Vector2(4.1f, 5.15f) * scale, false, alpha);
        _rift.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(time * 4f) * 6f);
    }

    private void DrawRiftCharge(float age, float charge, float opening)
    {
        Vector2 center = (Vector2)_summonPosition + Vector2.up * 2.1f;
        _effects.Orbit(center, new Vector2(1.7f, 2.38f) * opening, age * 6f, 20,
            CageEnvoyVfx.Violet, .68f * opening, .11f);
        _effects.Orbit(_summonPosition, new Vector2(3.9f, 1.65f) * (.56f + .44f * charge), -age * 2.8f, 21,
            CageEnvoyVfx.Ice, .81f * opening, .091f);
        for (int i = 0; i < 16; i++)
        {
            float travel = Mathf.Repeat(age * (.42f + charge * .64f) + i * .618f, 1f);
            Vector2 direction = Vector2.Scale(CageEnvoyVfx.Unit(i * 2.4f - age * 1.27f), new Vector2(2.7f, 2.8f));
            Vector2 head = center + direction * ((1f - travel) * opening);
            _effects.Stroke(head, head + direction * .22f, .073f + charge * .077f,
                i % 3 == 0 ? CageEnvoyVfx.White : CageEnvoyVfx.Ice, Mathf.Sin(travel * Mathf.PI) * opening);
        }
        for (int beam = 0; beam < 3; beam++)
        {
            Vector2 start = _cagePosition;
            for (int link = 1; link <= 7; link++)
            {
                float t = link / 7f;
                Vector2 end = Vector2.Lerp(_cagePosition, center, t) + Vector2.up *
                    (Mathf.Sin(t * 29f - age * 26f + beam * 2.1f) * Mathf.Sin(Mathf.PI * t) * (.28f + charge * .30f));
                Color tint = beam == 1 ? CageEnvoyVfx.White : CageEnvoyVfx.Violet;
                float light = (.66f + charge * .26f) * opening;
                _effects.Beam(start, end, .14f + .15f * charge, tint, light * .73f, .85f);
                _effects.Stroke(start, end, .035f + .023f * charge, tint, light, .86f);
                start = end;
            }
        }
    }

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

    private void UpdateSummonAftershock()
    {
        float age = Time.time - _summonFlash;
        if (age >= SummonAftershock)
        {
            if (_ritualStart < 0f) _rift.enabled = false;
            return;
        }
        float decay = 1f - age / SummonAftershock;
        ShowRift(1f + age * .21f, decay * .93f, age);
        _effects.Burst(_summonPosition, age, SummonAftershock, SummonRadii, CageEnvoyVfx.Ice, 31);
        _effects.Burst(_summonPosition + Vector3.up * 2.05f, age - .07f, .82f,
            new Vector2(3.12f, 2.85f), CageEnvoyVfx.Violet, 24);
        for (int i = 0; i < 13; i++)
        {
            float x = ((i * .618f) % 1f - .5f) * (1.3f + age * 3f);
            Vector2 stem = (Vector2)_summonPosition + new Vector2(x, 0f);
            float reach = (2.9f + i % 4 * .57f) * Mathf.Sqrt(decay);
            _effects.Beam(stem, stem + new Vector2(.32f * Mathf.Sign(x), reach), .12f + .21f * decay,
                i % 3 == 0 ? CageEnvoyVfx.White : CageEnvoyVfx.Ice, decay * .94f, .04f);
        }
    }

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
