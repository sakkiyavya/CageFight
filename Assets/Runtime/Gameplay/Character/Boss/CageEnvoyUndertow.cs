using System.Collections.Generic;
using UnityEngine;
using Clip = CageEnvoyMothArt.Clip;

/// <summary>六秒内发出三道向施法者回卷的窄浪，伤害与位移由浪头穿过目标时结算。</summary>
internal sealed class CageEnvoyUndertow
{
    internal const float Duration = 6f;
    private const float Interval = 2f;
    private const float Length = 14f;
    private const float PullDistanceMultiplier = 4f / 3f;
    private const float HalfWidth = 1.05f;
    private const float TravelTime = 1.66f;
    private readonly GameObjectProperty _owner;
    private readonly CageEnvoyMothArt _art;
    private readonly CageEnvoyMothPlayer _crest, _finisher;
    private float _cutAt;
    private bool _cutHit;
    private Vector2 _cutPosition;
    private readonly HashSet<GameObject> _candidates = new HashSet<GameObject>();
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(4);
    private readonly Dictionary<GameObjectProperty, int> _hit = new Dictionary<GameObjectProperty, int>();
    private Vector2 _origin, _axis, _normal;
    private float _start, _previousDepth;
    private int _wave;
    internal bool Active { get; private set; }

    internal CageEnvoyUndertow(GameObjectProperty owner, SpriteRenderer body, CageEnvoyMothArt art)
    {
        _owner = owner;
        _art = art;
        _crest = new CageEnvoyMothPlayer(owner.transform, art, body.sortingLayerID, -3, "Returning moth tide");
        _finisher = new CageEnvoyMothPlayer(owner.transform, art, body.sortingLayerID, 16, "Last return");
    }

    internal void Begin()
    {
        if (Active) return;
        Active = true;
        _start = Time.time;
        _cutAt = float.NegativeInfinity;
        _cutHit = false;
        _wave = -1;
        float angle = Random.Range(-23f, 23f) * Mathf.Deg2Rad;
        float forward = _owner.isFacingLeft ? -1f : 1f;
        _axis = new Vector2(Mathf.Cos(angle) * forward, Mathf.Sin(angle));
        _normal = Vector2.Perpendicular(_axis);
        _origin = (Vector2)_owner.transform.position + _axis * 1.05f;
    }

    internal void Clear()
    {
        Active = false;
        _crest.Hide();
        _finisher.Hide();
        _hit.Clear();
        _candidates.Clear();
        _engineers.Clear();
    }

    internal void Dispose() { _crest.Dispose(); _finisher.Dispose(); }

    internal void Tick(bool enraged)
    {
        if (!Active) return;
        float elapsed = Time.time - _start;
        if (elapsed >= Duration)
        {
            Clear();
            return;
        }

        int nextWave = Mathf.FloorToInt(elapsed / Interval);
        if (nextWave != _wave) StartWave(nextWave);
        float age = elapsed - _wave * Interval;
        float progress = Mathf.Clamp01(age / TravelTime);
        float depth = Length * (1f - progress);
        if (enraged && _wave == 2 && !_cutHit && _owner.target)
        {
            Vector2 target = _owner.target.transform.position;
            Vector2 delta = target - _origin;
            float along = Vector2.Dot(delta, _axis);
            float untilContact = (depth - .65f - along) * TravelTime / Length;
            if (along >= 0 && Mathf.Abs(Vector2.Dot(delta,_normal)) <= HalfWidth && untilContact >= 0 && untilContact <= .32f)
            {
                _cutAt = Time.time + untilContact;
                _cutPosition = target;
            }
        }
        if (_previousDepth > depth || age < TravelTime)
            Sweep(_previousDepth, depth, enraged);
        _previousDepth = depth;
        float facing = Mathf.Sign(_axis.x);
        float tilt = Mathf.Atan2(_axis.y * facing, Mathf.Abs(_axis.x)) * Mathf.Rad2Deg;
        _crest.Show(enraged ? Clip.FuryWave : Clip.Wave, age, _origin + _axis * depth, facing, 1f + .10f * _wave, tilt);
        if (!float.IsNegativeInfinity(_cutAt))
            _finisher.Show(Clip.FinalCut, Time.time - _cutAt + .32f, _cutPosition, facing);
    }

    private void StartWave(int wave)
    {
        _wave = wave;
        if (_art) _art.Play(Clip.Wave, _owner.transform);
        _previousDepth = Length;
        _hit.Clear();
    }

    private void Sweep(float previous, float depth, bool enraged)
    {
        Vector2 start = _origin + _axis * Mathf.Max(0f, depth - .65f);
        Vector2 end = _origin + _axis * (previous + .45f);
        Vector2 padding = new Vector2(Mathf.Abs(_normal.x), Mathf.Abs(_normal.y)) * HalfWidth + Vector2.one * .10f;
        CageEnvoyEncounter.CollectUnits(_owner.side, Vector2.Min(start, end) - padding,
            Vector2.Max(start, end) + padding, _candidates, _engineers);
        foreach (var candidate in _candidates)
        {
            if (!CageEnvoyEncounter.TryGetHostile(_owner.side, candidate, out var unit)) continue;
            if (_hit.TryGetValue(unit, out int spawn) && spawn == unit.SpawnVersion) continue;
            Vector2 offset = (Vector2)unit.transform.position - _origin;
            float along = Vector2.Dot(offset, _axis);
            float across = Mathf.Abs(Vector2.Dot(offset, _normal));
            if (along < Mathf.Max(0f, depth - .65f) || along > Mathf.Min(Length, previous + .45f) ||
                across > HalfWidth) continue;
            _hit[unit] = unit.SpawnVersion;
            if (enraged && _wave == 2 && !_cutHit)
            {
                _cutHit = true;
                _cutPosition = unit.transform.position;
                _cutAt = Time.time;
            }
            CageEnvoyEncounter.Hit(_owner, unit, Mathf.Max(1, Mathf.RoundToInt(_owner.atk * .42f)), DamageType.magic);
            Vector3 stop = _owner.transform.position + (Vector3)_axis * 1.35f;
            if (!unit.isDead)
                CageEnvoyEncounter.TryMove(unit, Vector3.MoveTowards(unit.transform.position, stop, (enraged ? 3.25f : 2.75f) * PullDistanceMultiplier), .42f);
        }
    }
}
