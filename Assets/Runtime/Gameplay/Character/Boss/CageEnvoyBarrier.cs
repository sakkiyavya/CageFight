using System.Collections.Generic;
using UnityEngine;
using Clip = CageEnvoyMothArt.Clip;

/// <summary>用移动矩形同时扫过战场上的弹幕和敌兵，脚下区域与屏障碰撞体保持一致。</summary>
[RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D)), DisallowMultipleComponent]
public sealed class CageEnvoyBarrier : MonoBehaviour
{
    private const float Duration = 2.65f;
    private const float Speed = 6.2f;
    private const float PushDistance = 3.8f;
    internal static readonly Vector2 HalfSize = new Vector2(.54f, 2.4f);
    private static readonly Vector2 DamageHalfSize = new Vector2(1.3f, 4f);

    private struct Track
    {
        internal Vector2 Position;
        internal int Version;
    }

    private readonly List<InterceptableFlight> _flights = new List<InterceptableFlight>(64);
    private readonly Dictionary<InterceptableFlight, Track> _tracks = new Dictionary<InterceptableFlight, Track>(64);
    private readonly HashSet<GameObject> _candidates = new HashSet<GameObject>();
    private readonly Dictionary<GameObjectProperty, int> _pushed = new Dictionary<GameObjectProperty, int>();
    private readonly Dictionary<GameObjectProperty, int> _damaged = new Dictionary<GameObjectProperty, int>();
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(4);
    private BoxCollider2D _trigger;
    private SpriteRenderer _sprite;
    [SerializeField] private CageEnvoyMothArt _mothArt;
    private CageEnvoyMothPlayer _wing;
    private readonly CageEnvoyMothPlayer[] _sparks = new CageEnvoyMothPlayer[5];
    private readonly Vector2[] _impactCenters = new Vector2[5];
    private readonly float[] _impactTimes = new float[5];
    private int _impactIndex;
    private Vector2 _previous;
    private int _direction;
    private float _start;
    internal GameObjectProperty Owner { get; private set; }
    internal CageEnvoyMothArt PresentationArt => _mothArt;

    private void Awake()
    {
        _trigger = GetComponent<BoxCollider2D>();
        _trigger.size = HalfSize * 2f;
        _sprite = GetComponentInChildren<SpriteRenderer>();
        _sprite.enabled = false;
        _wing = new CageEnvoyMothPlayer(transform, _mothArt, _sprite.sortingLayerID, -2, "Lantern wing shield");
        for (int i = 0; i < _sparks.Length; i++)
            _sparks[i] = new CageEnvoyMothPlayer(transform, _mothArt, _sprite.sortingLayerID, 16, "Deflection sparks");
    }

    private void OnDestroy()
    {
        _wing?.Dispose();
        foreach (var spark in _sparks) spark?.Dispose();
    }

    private void OnDisable()
    {
        Owner = null;
        _wing?.Hide();
        foreach (var spark in _sparks) spark?.Hide();
        _tracks.Clear();
        _flights.Clear();
        _pushed.Clear();
        _damaged.Clear();
        _candidates.Clear();
        _engineers.Clear();
    }

    internal void AdvanceFrom(GameObjectProperty owner, Vector3 start, int direction)
    {
        Owner = owner;
        _start = Time.time;
        _direction = direction;
        _previous = start;
        _impactIndex = 0;
        for (int i = 0; i < _impactTimes.Length; i++) _impactTimes[i] = float.NegativeInfinity;
        transform.SetPositionAndRotation(start, Quaternion.identity);
        InterceptFlights(start, start);
        SweepDeparture();
    }

    private void LateUpdate()
    {
        if (!Owner) return;
        float age = Time.time - _start;
        var map = MapCells.Instance;
        Vector3 next = transform.position + Vector3.right * (_direction * Speed * Time.deltaTime);
        if (map) next = map.ClampToMap(next);
        bool reachedEdge = (Vector2)next == _previous && age > .06f && Time.deltaTime > 0f;
        transform.position = next;
        InterceptFlights(_previous, next);
        SweepUnits(_previous, next);
        _previous = next;
        _wing.Show(Clip.Guard, age, next, _direction);
        for (int i = 0; i < _sparks.Length; i++)
            if (!float.IsNegativeInfinity(_impactTimes[i]))
                _sparks[i].Show(Clip.Deflect, Time.time - _impactTimes[i], _impactCenters[i], _direction);
        if (reachedEdge || age >= Duration) GameObjectPool.Instance.Release(gameObject);
    }

    private void InterceptFlights(Vector2 fromWall, Vector2 toWall)
    {
        InterceptableFlight.CollectAirborne(_flights);
        // Rebuild stale entries periodically. Only this shield's live flight segment needs history.
        if (_tracks.Count > _flights.Count + 128) _tracks.Clear();
        foreach (var flight in _flights)
        {
            if (!flight || !flight.isActiveAndEnabled) continue;
            Vector2 current = flight.transform.position;
            Vector2 previous = _tracks.TryGetValue(flight, out Track track) && track.Version == flight.FlightVersion
                ? track.Position : current;
            if (Crosses(previous - fromWall, current - toWall))
            {
                _tracks.Remove(flight);
                MarkImpact(new Vector2(toWall.x, Mathf.Clamp(current.y, toWall.y - HalfSize.y, toWall.y + HalfSize.y)));
                HoverWorkshopWeapon.ConsumeProjectile(flight.gameObject);
            }
            else _tracks[flight] = new Track { Position = current, Version = flight.FlightVersion };
        }
    }

    private static bool Crosses(Vector2 from, Vector2 to)
    {
        Vector2 delta = to - from;
        float enter = 0f, exit = 1f;
        return ClipAxis(from.x, delta.x, HalfSize.x, ref enter, ref exit) &&
               ClipAxis(from.y, delta.y, HalfSize.y, ref enter, ref exit);
    }

    private static bool ClipAxis(float point, float step, float limit, ref float enter, ref float exit)
    {
        if (Mathf.Abs(step) < .00001f) return Mathf.Abs(point) <= limit;
        float a = (-limit - point) / step;
        float b = (limit - point) / step;
        enter = Mathf.Max(enter, Mathf.Min(a, b));
        exit = Mathf.Min(exit, Mathf.Max(a, b));
        return enter <= exit;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!Owner) return;
        var projectile = collision.GetComponentInParent<InterceptableFlight>();
        if (projectile && projectile.isActiveAndEnabled && projectile.IsInFlight)
        {
            MarkImpact(collision.transform.position);
            HoverWorkshopWeapon.ConsumeProjectile(projectile.gameObject);
            return;
        }

        // Legacy moving shots with a Rigidbody2D can predate the flight registry.
        var body = collision.attachedRigidbody;
        if (body && body.gameObject.activeInHierarchy && body.velocity.sqrMagnitude > .04f &&
            body.TryGetComponent(out DamageSource _))
        {
            MarkImpact(body.position);
            HoverWorkshopWeapon.ConsumeProjectile(body.gameObject);
        }
    }

    private void SweepDeparture()
    {
        // The moving shield starts beyond the boss's feet. Catch units already
        // overlapping the boss or in either adjacent column at release time.
        RectInt cells = CharacterBase.OccupiedCells(Owner);
        cells.xMin--;
        cells.xMax++;
        CageEnvoyEncounter.CollectUnits(Owner.side, cells.min, cells.max - Vector2Int.one, _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!CageEnvoyEncounter.TryGetHostile(Owner.side, candidate, out var victim) ||
                !cells.Overlaps(CharacterBase.OccupiedCells(victim))) continue;
            float offset = (victim.transform.position.x - Owner.transform.position.x) * _direction;
            StrikeUnit(victim, true, true, offset < -.05f ? -_direction : _direction);
        }
    }

    private void SweepUnits(Vector2 start, Vector2 end)
    {
        Vector2 frontMin = Vector2.Min(start, end);
        Vector2 frontMax = Vector2.Max(start, end);
        CageEnvoyEncounter.CollectUnits(Owner.side, frontMin - DamageHalfSize, frontMax + DamageHalfSize,
            _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!CageEnvoyEncounter.TryGetHostile(Owner.side, candidate, out var victim)) continue;
            Vector2 position = victim.transform.position;
            StrikeUnit(victim, Inside(position, frontMin, frontMax, DamageHalfSize),
                Inside(position, frontMin, frontMax, HalfSize), _direction);
        }
    }

    private void StrikeUnit(GameObjectProperty victim, bool damage, bool push, int direction)
    {
        int spawn = victim.SpawnVersion;
        if (damage && (!_damaged.TryGetValue(victim, out int damagedSpawn) || damagedSpawn != spawn))
        {
            _damaged[victim] = spawn;
            CageEnvoyEncounter.Hit(Owner, victim, Mathf.Max(1, Mathf.RoundToInt(Owner.atk * .11f)), DamageType.magic);
        }
        if (!push || !victim || !victim.isActiveAndEnabled || victim.isDead || victim.SpawnVersion != spawn ||
            (_pushed.TryGetValue(victim, out int pushedSpawn) && pushedSpawn == spawn)) return;

        Vector3 contact = victim.transform.position;
        _pushed[victim] = spawn;
        MarkImpact(contact);
        CageEnvoyEncounter.TryMove(victim, contact + Vector3.right * (direction * PushDistance), .33f);
    }

    private static bool Inside(Vector2 position, Vector2 min, Vector2 max, Vector2 radius) =>
        position.x >= min.x - radius.x && position.x <= max.x + radius.x &&
        position.y >= min.y - radius.y && position.y <= max.y + radius.y;

    private void MarkImpact(Vector2 position)
    {
        if (_mothArt) _mothArt.Play(Clip.Deflect, transform);
        _impactCenters[_impactIndex] = position;
        _impactTimes[_impactIndex] = Time.time;
        _impactIndex = (_impactIndex + 1) % _impactTimes.Length;
    }
}
