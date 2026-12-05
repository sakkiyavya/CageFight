using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Sprites;

/// <summary>六秒内发出三道向施法者回卷的窄浪，伤害与位移由浪头穿过目标时结算。</summary>
internal sealed class CageEnvoyUndertow
{
    internal const float Duration = 6f;
    private const float Interval = 2f;
    private const float Length = 10.5f;
    private const float HalfWidth = 1.05f;
    private const float TravelTime = 1.66f;
    private static readonly Color DeepWater = new Color(.18f, .36f, .83f);
    private static readonly int SoulBounds = Shader.PropertyToID("_SoulBounds");
    private static readonly int SoulState = Shader.PropertyToID("_SoulState");
    private static readonly int WaveWarp = Shader.PropertyToID("_WaveWarp");
    private readonly GameObjectProperty _owner;
    private readonly SpriteRenderer _surface;
    private readonly CageEnvoyVfx _matrix;
    private readonly HashSet<GameObject> _candidates = new HashSet<GameObject>();
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(4);
    private readonly Dictionary<GameObjectProperty, int> _hit = new Dictionary<GameObjectProperty, int>();
    private Vector2 _origin, _axis, _normal;
    private float _start, _previousDepth;
    private int _wave;
    internal bool Active { get; private set; }

    internal CageEnvoyUndertow(GameObjectProperty owner, Sprite water, SpriteRenderer body,
        Material warpMaterial, Material ink)
    {
        _owner = owner;
        _surface = new GameObject("Undertow wavefront").AddComponent<SpriteRenderer>();
        _surface.transform.SetParent(owner.transform, false);
        _surface.sprite = water;
        _surface.sharedMaterial = warpMaterial ? warpMaterial : body.sharedMaterial;
        _surface.sortingLayerID = body.sortingLayerID;
        _surface.sortingOrder = 4;
        _surface.enabled = false;
        if (water && warpMaterial)
        {
            var properties = new MaterialPropertyBlock();
            properties.SetVector(SoulBounds, DataUtility.GetOuterUV(water));
            properties.SetVector(SoulState, new Vector4(1.6f, .92f, .16f, 0f));
            properties.SetFloat(WaveWarp, 1f);
            _surface.SetPropertyBlock(properties);
        }
        _matrix = new CageEnvoyVfx(owner.transform, ink, SortingLayer.NameToID("Map"), 36, "Undertow magic matrix");
    }

    internal void Begin()
    {
        if (Active) return;
        Active = true;
        _start = Time.time;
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
        _surface.enabled = false;
        _matrix.Clear();
        _hit.Clear();
        _candidates.Clear();
        _engineers.Clear();
    }

    internal void Dispose() => _matrix.Dispose();

    internal void Tick(CageEnvoyVfx effects, bool enraged)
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
        DrawMatrix(elapsed, age);
        float progress = Mathf.Clamp01(age / TravelTime);
        float depth = Length * (1f - progress);
        if (_previousDepth > depth || age < TravelTime)
            Sweep(_previousDepth, depth, enraged);
        _previousDepth = depth;
        if (progress < 1f) DrawWave(effects, depth, age, progress);
        else _surface.enabled = false;
        effects.Orbit(_origin, new Vector2(.66f, .42f), age * 7f, 9, CageEnvoyVfx.Ice, .63f, .08f);
    }

    private void StartWave(int wave)
    {
        _wave = wave;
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
            CageEnvoyEncounter.Hit(_owner, unit, Mathf.Max(1, Mathf.RoundToInt(_owner.atk * .42f)), DamageType.magic);
            Vector3 stop = _owner.transform.position + (Vector3)_axis * 1.35f;
            if (!unit.isDead)
                CageEnvoyEncounter.TryMove(unit, Vector3.MoveTowards(unit.transform.position, stop, enraged ? 3.25f : 2.75f), .42f);
        }
    }

    private Vector2 OnMatrix(float depth, float across) => _origin + _axis * depth + _normal * across;

    private void DrawMatrix(float elapsed, float pulseAge)
    {
        _matrix.Clear();
        float fade = Mathf.Clamp01(elapsed * 9f) * Mathf.Clamp01((Duration - elapsed) * 3.7f);
        float pulse = 1f - Mathf.Clamp01(pulseAge * 2f);
        float alpha = fade * (.61f + pulse * .24f);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float edge = sign * HalfWidth;
            _matrix.Beam(OnMatrix(0, edge), OnMatrix(Length, edge), .34f, CageEnvoyVfx.Violet, alpha * .43f, 1f);
            _matrix.Stroke(OnMatrix(0, edge), OnMatrix(Length, edge), .058f, CageEnvoyVfx.Ice, alpha, 1f);
            _matrix.Stroke(OnMatrix(.28f, edge * .83f), OnMatrix(Length - .28f, edge * .83f),
                .034f, CageEnvoyVfx.Violet, .61f * alpha, 1f);
        }
        for (int i = 0; i <= 5; i++)
        {
            float depth = i * (Length / 5f);
            _matrix.Stroke(OnMatrix(depth, -HalfWidth), OnMatrix(depth, HalfWidth),
                i == 0 || i == 5 ? .085f : .044f, CageEnvoyVfx.Ice, alpha * .76f, 1f);
            if (i == 5) continue;
            float center = depth + Length / 10f;
            float glow = .54f + .35f * Mathf.Sin(elapsed * 5f - i * .94f);
            Vector2 top = OnMatrix(center, .60f);
            Vector2 bottom = OnMatrix(center, -.60f);
            Vector2 left = OnMatrix(center - .51f, 0);
            Vector2 right = OnMatrix(center + .51f, 0);
            _matrix.Stroke(left, top, .048f, CageEnvoyVfx.Ice, alpha * glow, 1f);
            _matrix.Stroke(top, right, .048f, CageEnvoyVfx.Violet, alpha * glow, 1f);
            _matrix.Stroke(right, bottom, .048f, CageEnvoyVfx.Ice, alpha * glow, 1f);
            _matrix.Stroke(bottom, left, .048f, CageEnvoyVfx.Violet, alpha * glow, 1f);
            _matrix.Stroke(OnMatrix(center - .20f, 0), OnMatrix(center + .20f, 0),
                .080f, CageEnvoyVfx.White, alpha * glow, 1f);
        }
        _matrix.Draw();
    }

    private Vector2 Crest(float depth, float cross, float phase)
    {
        float curl = cross * cross * .48f + Mathf.Sin(cross * 5.3f + phase) * .12f;
        return _origin + _axis * (depth + curl) + _normal * (cross * HalfWidth);
    }

    private void DrawWave(CageEnvoyVfx effects, float depth, float age, float progress)
    {
        float alpha = Mathf.Clamp01(age * 9f) * Mathf.Clamp01((1f - progress) * 8f);
        float phase = age * 10f;
        if (_surface.sprite)
        {
            Vector2 widthHeight = new Vector2(2.85f + .13f * Mathf.Sin(phase), 1.68f);
            Vector3 artSize = _surface.sprite.bounds.size;
            Vector3 ownerScale = _owner.transform.lossyScale;
            Vector2 center = _origin + _axis * (depth + .19f) + Vector2.up * .36f;
            _surface.transform.position = center;
            float tilt = Mathf.Atan2(_axis.y, _axis.x) * Mathf.Rad2Deg;
            if (_axis.x < 0f) tilt = Mathf.DeltaAngle(180f, tilt);
            _surface.transform.rotation = Quaternion.Euler(0f, 0f, tilt * .66f);
            _surface.transform.localScale = new Vector3(widthHeight.x / (artSize.x * Mathf.Abs(ownerScale.x)),
                widthHeight.y / (artSize.y * Mathf.Abs(ownerScale.y)), 1f);
            _surface.flipX = (_axis.x < 0f) != (ownerScale.x < 0f);
            _surface.color = new Color(.76f, .93f, 1f, alpha * .93f);
            _surface.enabled = true;
        }
        for (int i = 0; i < 15; i++)
        {
            float a = -1f + i * (2f / 15f);
            float b = a + 2f / 15f;
            Vector2 crestA = Crest(depth, a, phase);
            Vector2 crestB = Crest(depth, b, phase);
            float crown = 1f - Mathf.Abs(a) * .55f;
            Vector2 lipA = crestA - _axis * .18f + Vector2.up * (WaveLip(a, phase) * alpha);
            Vector2 lipB = crestB - _axis * .18f + Vector2.up * (WaveLip(b, phase) * alpha);
            effects.Stroke(crestA + _axis * .23f, crestB + _axis * .23f, .48f * crown, DeepWater, .36f * alpha, .91f);
            effects.Stroke(crestA, crestB, .17f * crown, CageEnvoyVfx.Ice, .43f * alpha, .94f);
            effects.Stroke(lipA, Vector2.Lerp(lipB, crestB, .76f), .14f * crown, DeepWater, .26f * alpha, .24f);
            effects.Stroke(lipA, lipB, .059f, CageEnvoyVfx.White, .43f * alpha, .86f);
        }
        for (int i = 0; i < 18; i++)
        {
            float foam = Mathf.Repeat(i * .618f + age * .46f, 1f);
            float cross = Mathf.Repeat(i * .271f, 1f) * 2f - 1f;
            Vector2 head = Crest(depth + foam * 1.34f, cross * (1f - foam * .2f), phase);
            effects.Stroke(head, head + _axis * (.13f + foam * .31f) + _normal * .08f,
                .047f + .045f * (1f - foam), i % 3 == 0 ? CageEnvoyVfx.White : CageEnvoyVfx.Ice, alpha * (1f - foam));
        }
    }

    private static float WaveLip(float cross, float phase) =>
        (.26f + .12f * Mathf.Sin(phase + cross * 7f)) * (1f - cross * cross) + .07f;
}
