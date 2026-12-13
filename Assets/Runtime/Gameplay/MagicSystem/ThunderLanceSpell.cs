using System.Collections.Generic;
using UnityEngine;

/// <summary>在指定位置降下一颗雷钉，第三颗落地时汇聚为中心雷暴。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(ThunderLanceVisual))]
public sealed class ThunderLanceSpell : MonoBehaviour, IEngineerAimedSpellInstance, ISpellLandingPoint, ISpellWarningArea, IActiveSpellWarning
{
    [SerializeField] private ParalysisDebuff _paralysis;
    [SerializeField] private AudioClip _plantSound;
    [SerializeField] private AudioClip _stormSound;
    [SerializeField] private AudioClip _stormArcSound;
    [SerializeField] private Transform _stormAudioAnchor;
    [SerializeField, Min(.05f)] private float _stormSoundLead = .28f;
    [SerializeField, Min(.1f)] private float _pinRadius = .65f;
    [SerializeField, Min(.1f)] private float _minimumStormRadius = 1.25f;
    [SerializeField, Min(.1f)] private float _wideStormRadius = 6f;
    [SerializeField, Min(1)] private int _minimumStormDamage = 20;
    [SerializeField, Min(1)] private int _maximumStormDamage = 300;

    private const int PinDamage = 10;
    private const float FallTime = .22f;
    private const float GatherTime = .42f;

    private enum Phase { Idle, Falling, Planted, Gathering, Approaching, Burst }

    private readonly List<Collider2D> _contacts = new List<Collider2D>(48);
    private readonly HashSet<GameObjectProperty> _struck = new HashSet<GameObjectProperty>();
    private readonly ContactFilter2D _query = new ContactFilter2D { useTriggers = true };
    private ThunderLanceVisual _visual;
    private ThunderLanceField _field;
    private EngineerController _caster;
    private GameObjectProperty _casterStats;
    private ThunderLanceSpell _first, _second, _stormLeader;
    private Vector3 _landing, _stormCenter;
    private Vector2 _stormRadii;
    private float _stormSpread, _started;
    private int _side, _casterVersion;
    private Phase _phase;
    private bool _pinFlash;

    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(_pinRadius);

    private void Awake() => _visual = GetComponent<ThunderLanceVisual>();

    /// <summary>使用工程师的地面位置计算距离，并把落点限制在战场内。</summary>
    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim) =>
        SpellWarningFootprint.MapPoint(SpellWarningFootprint.LimitAim(caster.transform.position, aim,
            caster.FacingDirection, spell.CastRangeFor(caster)));

    /// <summary>在对象池实例上启动一次落钉。</summary>
    public void Initialize(EngineerController caster, SpellDefinition spell, Vector3 aim)
    {
        _caster = caster;
        _casterStats = caster.GetComponent<GameObjectProperty>();
        _casterVersion = _casterStats.SpawnVersion;
        _side = caster.Side;
        _landing = EngineerSpellCaster.UsesLockedAim(caster) ? aim : GetLandingPoint(caster, spell, aim);
        transform.position = _landing;
        _phase = Phase.Falling;
        _started = Time.time;
        _visual.Fall(_landing, 0f);
    }

    private void Update()
    {
        if (_phase == Phase.Idle) return;
        if (!_caster || !_caster.isActiveAndEnabled || _casterStats.isDead ||
            _casterStats.SpawnVersion != _casterVersion)
        {
            Recycle();
            return;
        }

        float age = Time.time - _started;
        switch (_phase)
        {
            case Phase.Falling:
                if (age >= FallTime) Plant();
                else _visual.Fall(_landing, age / FallTime);
                break;
            case Phase.Planted:
                if (_pinFlash) _pinFlash = _visual.FadeImpact(_landing, age);
                break;
            case Phase.Gathering:
            case Phase.Approaching:
                AdvanceFormation(age);
                break;
            case Phase.Burst:
                if (age >= ThunderLanceVisual.StormLifetime) Recycle();
                else _visual.Storm(_stormCenter, _stormRadii, _stormSpread, age);
                break;
        }
    }

    private void Plant()
    {
        _phase = Phase.Planted;
        _started = Time.time;
        _pinFlash = true;
        _visual.Plant(_landing);
        HitArea(_landing, WarningRadii, PinDamage, _paralysis);
        if (!isActiveAndEnabled || !_caster || !_caster.isActiveAndEnabled) return;

        PlayAt(_plantSound, _landing, .45f, 1.22f);
        if (!_caster.TryGetComponent(out _field))
            _field = _caster.gameObject.AddComponent<ThunderLanceField>();
        _field.Plant(this);
    }

    internal void Gather(ThunderLanceSpell first, ThunderLanceSpell second)
    {
        _first = first;
        _second = second;
        _first._stormLeader = _second._stormLeader = this;
        StormGeometry(first._landing, second._landing, _landing, out _stormCenter, out _stormRadii);
        _stormSpread = Mathf.InverseLerp(_minimumStormRadius,
            Mathf.Max(_wideStormRadius, _minimumStormRadius + .01f), _stormRadii.x);
        _phase = Phase.Gathering;
        _visual.Gather(first._landing, second._landing, _landing, _stormCenter, _stormRadii, _stormSpread, 0f);
    }

    internal void PreviewFormation(EngineerController caster, Vector3 point, ref SpellWarningFrame f)
    {
        if (!caster || !caster.TryGetComponent<ThunderLanceField>(out var field) ||
            !field.TryPair(out var first, out var second)) return;
        f.storm = true;
        f.pinA = first._landing;
        f.pinB = second._landing;
        f.pinC = point;
        StormGeometry(f.pinA, f.pinB, point, out f.area.center, out f.area.radii);
    }

    void StormGeometry(Vector3 a, Vector3 b, Vector3 c, out Vector3 center, out Vector2 radii)
    {
        center = (a + b + c) / 3f;
        // 在地面投影下测量间距，让生成的椭圆覆盖三个落点。
        float depthScale = SpellWarningFootprint.GroundRadii(1f).y;
        float reach = Mathf.Max(ProjectedDistanceSquared(a, center, depthScale),
            Mathf.Max(ProjectedDistanceSquared(b, center, depthScale), ProjectedDistanceSquared(c, center, depthScale)));
        radii = SpellWarningFootprint.GroundRadii(Mathf.Max(_minimumStormRadius, Mathf.Sqrt(reach)));
    }

    static float ProjectedDistanceSquared(Vector3 point, Vector3 center, float depthScale)
    {
        Vector2 delta = point - center;
        delta.y /= depthScale;
        return delta.sqrMagnitude;
    }

    private void AdvanceFormation(float age)
    {
        if (!_first || _first._stormLeader != this || !_second || _second._stormLeader != this)
        {
            Recycle();
            return;
        }

        if (_phase == Phase.Gathering)
        {
            if (_pinFlash) _pinFlash = _visual.FadeImpact(_landing, age);
            if (age < GatherTime)
            {
                DrawFormation(.72f * age / GatherTime);
                return;
            }

            _phase = Phase.Approaching;
            _started = Time.time;
            PlayStormAudio();
            age = 0f;
        }

        float delay = Mathf.Max(.05f, _stormSoundLead);
        if (age >= delay)
        {
            StrikeStorm();
            return;
        }

        float progress = age / delay;
        DrawFormation(Mathf.Lerp(.72f, 1f, progress));
        _visual.ApproachStorm(_stormCenter, _stormRadii, _stormSpread, progress);
    }

    private void DrawFormation(float progress) =>
        _visual.Gather(_first._landing, _second._landing, _landing, _stormCenter, _stormRadii, _stormSpread, progress);

    private void StrikeStorm()
    {
        _phase = Phase.Burst;
        _started = Time.time;
        ConsumePins();
        _visual.Storm(_stormCenter, _stormRadii, _stormSpread, 0f);
        int damage = Mathf.RoundToInt(Mathf.Lerp(_maximumStormDamage, _minimumStormDamage, _stormSpread));
        HitArea(_stormCenter, _stormRadii, damage, null);
    }

    private void HitArea(Vector3 center, Vector2 radii, int damage, ParalysisDebuff paralysis)
    {
        Physics2D.OverlapBox(center, radii * 2f, 0f, _query, _contacts);
        for (int i = 0; i < _contacts.Count && _caster && _caster.isActiveAndEnabled; i++)
        {
            var contact = _contacts[i];
            if (!contact) continue;
            Vector2 offset = contact.ClosestPoint(center) - (Vector2)center;
            if (new Vector2(offset.x / radii.x, offset.y / radii.y).sqrMagnitude > 1f) continue;
            var unit = contact.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                TeamRules.IsSameAlliance(_side, unit.side) || !_struck.Add(unit) ||
                !unit.TryGetComponent<ICollide>(out var target)) continue;

            int version = unit.SpawnVersion;
            var hit = Damage.DefaultDamage;
            hit.source = _caster.gameObject;
            hit.target = unit.gameObject;
            hit.side = _side;
            hit.type = DamageType.magic;
            hit.initialDamage = damage;
            hit.collideDir = unit.transform.position.x < center.x ? -1 : 1;
            hit.repel = 0f;
            hit.hasCustomHitVisual = true;
            var result = target.OnCollide(hit);
            if (!paralysis || result.missed || result.finalDamage <= 0 ||
                !unit || !unit.isActiveAndEnabled || unit.isDead || unit.SpawnVersion != version) continue;

            if (target is CharacterHealth health)
                health.ApplyBuff(paralysis, hit);
            else if (target is EngineerController engineer && paralysis.ApplyBuff(unit, hit) &&
                     unit.TryGetComponent<UnitFreezeLock>(out var control))
                engineer.TrackParalysis(control);
        }
        _contacts.Clear();
        _struck.Clear();
    }

    private void PlayAt(AudioClip sound, Vector3 point, float volume, float pitch)
    {
        if (!sound || !AudioManager.Instance) return;
        transform.position = point;
        AudioManager.Instance.PlayEffectClip(sound, 32u, transform, volume, pitch);
    }

    internal static Vector2 StormMix(float spread)
    {
        float t = Mathf.Clamp01(spread);
        return new Vector2(Mathf.Lerp(.94f, .29f, t), Mathf.Lerp(.22f, .90f, t));
    }

    private void PlayStormAudio()
    {
        var audio = AudioManager.Instance;
        if (!audio || !_stormAudioAnchor) return;

        _stormAudioAnchor.position = _stormCenter;
        Vector2 mix = StormMix(_stormSpread);
        // Request the dominant layer first so a crowded channel pool still conveys the storm's range.
        bool thunderFirst = mix.x >= mix.y;
        audio.PlayEffectClip(thunderFirst ? _stormSound : _stormArcSound, 30u, _stormAudioAnchor, Mathf.Max(mix.x, mix.y));
        audio.PlayEffectClip(thunderFirst ? _stormArcSound : _stormSound, 34u, _stormAudioAnchor, Mathf.Min(mix.x, mix.y));
    }

    private void ConsumePins()
    {
        ReturnSupport(_first);
        ReturnSupport(_second);
        _first = _second = null;
    }

    private void ReturnSupport(ThunderLanceSpell pin)
    {
        if (pin && pin._stormLeader == this) pin.Recycle();
    }

    internal void Recycle()
    {
        if (gameObject.activeSelf && GameObjectPool.Instance)
            GameObjectPool.Instance.Release(gameObject);
    }

    private void OnDisable()
    {
        if (_field) _field.Forget(this);
        ConsumePins();
        _stormLeader = null;
        _field = null;
        _caster = null;
        _casterStats = null;
        _phase = Phase.Idle;
        _pinFlash = false;
        _contacts.Clear();
        _struck.Clear();
        if (_visual) _visual.Hide();
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        float age = Time.time - _started;
        if (_phase == Phase.Falling || _phase == Phase.Planted)
        {
            f.storm = false;
            f.area.center = _landing;
            f.area.radii = WarningRadii;
            f.progress = -1f;
            if (_phase == Phase.Planted) return !_stormLeader;
            f.progress = age / FallTime;
            PreviewFormation(_caster, _landing, ref f);
            return true;
        }
        if ((_phase != Phase.Gathering && _phase != Phase.Approaching) || !_first || !_second) return false;
        f.storm = true;
        f.pinA = _first._landing;
        f.pinB = _second._landing;
        f.pinC = _landing;
        f.area.center = _stormCenter;
        f.area.radii = _stormRadii;
        f.progress = _phase == Phase.Gathering ? .72f * age / GatherTime :
            Mathf.Lerp(.72f, 1f, age / Mathf.Max(.05f, _stormSoundLead));
        return true;
    }
}
