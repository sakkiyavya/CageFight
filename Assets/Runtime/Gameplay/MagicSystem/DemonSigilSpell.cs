using System.Collections.Generic;
using UnityEngine;

/// <summary>在地面刻画仪式法阵，并施加对应的区域效果。</summary>
[RequireComponent(typeof(SpriteRenderer), typeof(DemonFieldBuff))]
public sealed class DemonSigilSpell : MonoBehaviour, IEngineerDirectSpellInstance, ISpellLandingPoint, ISpellWarningArea, IActiveSpellWarning
{
    private const float Duration = 9f;
    private const float DrawDuration = 2.5f;
    private const float ScanInterval = .125f;
    private const uint CastSoundPriority = 8;
    private static readonly int Drawing = Shader.PropertyToID("_DemonDrawing");
    private static readonly int Footprint = Shader.PropertyToID("_DemonFootprint");
    private static readonly int InkTexture = Shader.PropertyToID("_DemonInkTex");
    private static readonly int SpriteBounds = Shader.PropertyToID("_DemonSpriteBounds");

    [SerializeField, Min(.25f)] private float _radius = 5f;
    [SerializeField, Range(.1f, 1f)] private float _flatten = .31f;
    [SerializeField] private Vector2 _artFootprint = new Vector2(.9f, .84f);
    [SerializeField] private Color _ink = Color.white;
    [SerializeField] private float _rotationDegrees = 20f;
    [SerializeField] private AngerBuff _anger;
    [SerializeField] private AudioClip _castSound;
    [SerializeField, Range(0f, 1f)] private float _castSoundVolume = .9f;

    private struct Member
    {
        internal CharacterHealth Health;
        internal int SpawnVersion;
    }

    private readonly HashSet<GameObject> _occupiers = new HashSet<GameObject>();
    private readonly HashSet<GameObjectProperty> _inside = new HashSet<GameObjectProperty>();
    private readonly Dictionary<GameObjectProperty, Member> _affected =
        new Dictionary<GameObjectProperty, Member>();
    private readonly List<GameObjectProperty> _departing = new List<GameObjectProperty>();
    private SpriteRenderer _renderer;
    private MaterialPropertyBlock _properties;
    private DemonFieldBuff _field;
    private int _casterSide;
    private float _started;
    private float _nextScan;
    private int _nextPulse;
    private bool _running;

    public Vector2 WarningRadii => new Vector2(_radius, _radius * _flatten);

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
        _field = GetComponent<DemonFieldBuff>();
        _properties = new MaterialPropertyBlock();
        _renderer.sortingLayerID = SortingLayer.NameToID("Map");
        _renderer.sortingOrder = short.MaxValue;
        _renderer.enabled = false;
    }

    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim)
    {
        return SpellWarningFootprint.MapPoint(SpellWarningFootprint.LimitAim(
            caster.transform.position, aim, caster.FacingDirection, spell.CastRangeFor(caster)));
    }

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        _casterSide = caster.Side;
        var center = EngineerSpellCaster.UsesLockedAim(caster) ? target : GetLandingPoint(caster, definition, target);
        transform.SetPositionAndRotation(center, Quaternion.identity);
        if (_renderer.sprite)
        {
            var sprite = _renderer.sprite;
            Bounds bounds = sprite.bounds;
            Vector3 size = bounds.size;
            Vector2 radii = WarningRadii;
            transform.localScale = new Vector3(2f * radii.x / (size.x * _artFootprint.x),
                2f * radii.y / (size.y * _artFootprint.y), 1f);
            _properties.SetTexture(InkTexture, sprite.texture);
            _properties.SetVector(SpriteBounds, new Vector4(bounds.min.x, bounds.min.y, 1f / size.x, 1f / size.y));
        }
        _renderer.color = _ink;
        _properties.SetVector(Footprint, new Vector4(_artFootprint.x, _artFootprint.y, 0f, 0f));
        _started = Time.time;
        _running = true;
        _nextScan = ScanInterval;
        _nextPulse = 1;
        Draw(0f);
        _renderer.enabled = true;
        if (_castSound && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(_castSound, CastSoundPriority, transform, _castSoundVolume);
        Scan();
        ApplyAnger();
    }

    private void Update()
    {
        if (!_running || Time.deltaTime <= 0f) return;

        float age = Time.time - _started;
        if (age >= Duration)
        {
            if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
            else gameObject.SetActive(false);
            return;
        }

        Draw(age);
        if (age >= _nextScan || (_anger && age >= _nextPulse))
        {
            _nextScan = age + ScanInterval;
            Scan();
        }
        while (_anger && age >= _nextPulse)
        {
            ApplyAnger();
            _nextPulse++;
        }
    }

    private void Draw(float age)
    {
        float reveal = Mathf.Clamp01(age / DrawDuration);
        float opacity = Mathf.Min(1f, (Duration - age) / .25f);
        _properties.SetVector(Drawing, new Vector4(reveal, age * _rotationDegrees * Mathf.Deg2Rad,
            opacity, age));
        _renderer.SetPropertyBlock(_properties);
    }

    private void Scan()
    {
        _occupiers.Clear();
        _inside.Clear();
        Vector2 center = transform.position;
        Vector2 radii = WarningRadii;
        if (MapCells.Instance)
            MapCells.Instance.CollectOccupiersInBounds(Vector2Int.FloorToInt(center - radii),
                Vector2Int.CeilToInt(center + radii), _occupiers);

        foreach (GameObject candidate in _occupiers)
        {
            if (!candidate || !candidate.activeInHierarchy ||
                !candidate.TryGetComponent(out GameObjectProperty unit) || unit.isDead ||
                (_field.Chaos && TeamRules.IsSameAlliance(_casterSide, unit.side)) ||
                !candidate.TryGetComponent(out CharacterHealth health)) continue;

            Vector2 offset = (Vector2)candidate.transform.position - center;
            offset.x /= radii.x;
            offset.y /= radii.y;
            if (offset.sqrMagnitude > 1f) continue;

            _inside.Add(unit);
            if (_affected.TryGetValue(unit, out Member member))
            {
                if (member.SpawnVersion == unit.SpawnVersion) continue;
                _affected.Remove(unit);
            }
            if (health.ApplyBuff(_field))
                _affected.Add(unit, new Member { Health = health, SpawnVersion = unit.SpawnVersion });
        }

        _departing.Clear();
        foreach (var member in _affected)
            if (!_inside.Contains(member.Key)) _departing.Add(member.Key);
        foreach (var unit in _departing)
        {
            Leave(unit, _affected[unit]);
            _affected.Remove(unit);
        }
    }

    private void ApplyAnger()
    {
        if (!_anger) return;
        foreach (var member in _affected)
            if (member.Value.Health) member.Value.Health.ApplyBuff(_anger);
    }

    private void Leave(GameObjectProperty unit, Member member)
    {
        if (!unit || unit.SpawnVersion != member.SpawnVersion) return;
        _field.CancelBuff(unit);
        if (member.Health) member.Health.RemoveBuff(_field);
    }

    private void OnDisable()
    {
        _running = false;
        if (_renderer) _renderer.enabled = false;
        foreach (var member in _affected) Leave(member.Key, member.Value);
        _affected.Clear();
        _occupiers.Clear();
        _inside.Clear();
        _departing.Clear();
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.pulse = Mathf.Repeat(Time.time - _started, 1f);
        return _running;
    }
}
