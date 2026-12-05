using System.Collections.Generic;
using UnityEngine;

/// <summary>用移动矩形同时扫过战场上的弹幕和敌兵，脚下区域与屏障碰撞体保持一致。</summary>
[RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D)), DisallowMultipleComponent]
public sealed class CageEnvoyBarrier : MonoBehaviour
{
    private const float Duration = 2.65f;
    private const float Speed = 6.2f;
    private const float PushDistance = 3.8f;
    internal static readonly Vector2 HalfSize = new Vector2(.54f, 2.4f);

    private struct Track
    {
        internal Vector2 Position;
        internal int Version;
    }

    private readonly List<InterceptableFlight> _flights = new List<InterceptableFlight>(64);
    private readonly Dictionary<InterceptableFlight, Track> _tracks = new Dictionary<InterceptableFlight, Track>(64);
    private readonly HashSet<GameObject> _candidates = new HashSet<GameObject>();
    private readonly Dictionary<GameObjectProperty, int> _pushed = new Dictionary<GameObjectProperty, int>();
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(4);
    private BoxCollider2D _trigger;
    private SpriteRenderer _sprite;
    private CageEnvoyVfx _effects;
    private readonly Vector2[] _impactCenters = new Vector2[5];
    private readonly float[] _impactTimes = new float[5];
    private int _impactIndex;
    private Vector2 _previous;
    private int _direction;
    private float _start;
    internal GameObjectProperty Owner { get; private set; }

    private void Awake()
    {
        _trigger = GetComponent<BoxCollider2D>();
        _trigger.size = HalfSize * 2f;
        _sprite = GetComponentInChildren<SpriteRenderer>();
        Vector3 size = _sprite.sprite.bounds.size;
        _sprite.transform.localScale = new Vector3(5.2f / size.x, 3.04f / size.y, 1f);
        _sprite.transform.localPosition = Vector3.up * .75f;
        _effects = new CageEnvoyVfx(transform, _sprite.sharedMaterial, _sprite.sortingLayerID, _sprite.sortingOrder + 1);
    }

    private void OnDestroy() => _effects?.Dispose();

    private void OnDisable()
    {
        Owner = null;
        _effects?.Clear();
        _tracks.Clear();
        _flights.Clear();
        _pushed.Clear();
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
        if (_sprite)
        {
            _sprite.flipX = direction < 0;
            _sprite.color = Color.white;
        }
        InterceptFlights(start, start);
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
        PushUnits(_previous, next);
        _previous = next;
        float fade = Mathf.Clamp01((Duration - age) / .32f);
        if (_sprite) _sprite.color = new Color(1f, 1f, 1f, fade * Mathf.Lerp(.55f, 1f, age / .15f));
        DrawEffect(next, age, fade);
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
        return Clip(from.x, delta.x, HalfSize.x, ref enter, ref exit) &&
               Clip(from.y, delta.y, HalfSize.y, ref enter, ref exit);
    }

    private static bool Clip(float point, float step, float limit, ref float enter, ref float exit)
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

    private void PushUnits(Vector2 start, Vector2 end)
    {
        Vector2 min = Vector2.Min(start, end) - HalfSize;
        Vector2 max = Vector2.Max(start, end) + HalfSize;
        CageEnvoyEncounter.CollectUnits(Owner.side, min, max, _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!CageEnvoyEncounter.TryGetHostile(Owner.side, candidate, out var victim)) continue;
            Vector2 position = victim.transform.position;
            if (position.x < min.x || position.x > max.x || position.y < min.y || position.y > max.y) continue;
            if (_pushed.TryGetValue(victim, out int spawn) && spawn == victim.SpawnVersion) continue;
            Vector3 destination = victim.transform.position + Vector3.right * (_direction * PushDistance);
            _pushed[victim] = victim.SpawnVersion;
            MarkImpact(victim.transform.position);
            CageEnvoyEncounter.Hit(Owner, victim, Mathf.RoundToInt(Owner.atk * .72f), DamageType.normal);
            if (!victim.isDead) CageEnvoyEncounter.TryMove(victim, destination, .33f);
        }
    }

    private void MarkImpact(Vector2 position)
    {
        _impactCenters[_impactIndex] = position;
        _impactTimes[_impactIndex] = Time.time;
        _impactIndex = (_impactIndex + 1) % _impactTimes.Length;
    }

    private void DrawEffect(Vector2 position, float age, float fade)
    {
        _effects.Clear();
        for (int i = 0; i < 18; i++)
        {
            float drift = Mathf.Repeat(age * (1.18f + i % 3 * .43f) + i * .629f, 1f);
            float lane = Mathf.Repeat(i * .483f, 1f) * 2f - 1f;
            var head = position + new Vector2(_direction * (.52f - drift * 3.05f), lane * 1.8f + .55f * drift);
            var trail = head + new Vector2(-_direction * (.30f + drift * .79f), -.10f * drift);
            _effects.Stroke(head, trail, .065f + drift * .15f, CageEnvoyVfx.Dust, fade * (1f - drift) * .84f);
            if (i % 3 == 0)
                _effects.Stroke(head, head - new Vector2(_direction * .53f, -.12f), .055f,
                    CageEnvoyVfx.Ice, fade * (1f - drift) * .73f);
        }
        for (int i = 0; i < _impactTimes.Length; i++)
            _effects.Burst(_impactCenters[i], Time.time - _impactTimes[i], .38f, new Vector2(1.24f, .91f),
                CageEnvoyVfx.Ice, 8);
        _effects.Draw();
    }
}
