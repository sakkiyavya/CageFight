using System.Collections.Generic;
using UnityEngine;

/// <summary>共享出土、爆破图集和引力脉冲的绘制组件。</summary>
[DisallowMultipleComponent]
public sealed class GravityDrillVisual : MonoBehaviour
{
    internal const float EmergeTime = .54f;
    internal const float BlastTime = .78f;
    internal const float BlastContactTime = .105f;
    private const float PulseTime = .50f;
    private const int MaxLinks = 8;
    private static readonly int PullProgress = Shader.PropertyToID("_PullProgress");
    private static readonly Color Violet = new Color(.75f, .34f, 1f);
    private static readonly Color Lilac = new Color(.95f, .76f, 1f);

    [SerializeField] private SpriteRenderer _body;
    [SerializeField] private SpriteRenderer _vortex;
    [SerializeField] private Sprite[] _emergeFrames;
    [SerializeField] private Sprite[] _blastFrames;
    [SerializeField] private Material _lineMaterial;

    private readonly List<(GameObjectProperty unit, int version)> _links = new List<(GameObjectProperty, int)>(MaxLinks);
    private SpellVfxMesh _lines;
    private MaterialPropertyBlock _liquidProperties;
    private Vector3 _bodyRestPosition;
    private Quaternion _bodyRestRotation;
    private float _pulseStarted;

    private void Awake()
    {
        _bodyRestPosition = _body.transform.localPosition;
        _bodyRestRotation = _body.transform.localRotation;
        _liquidProperties = new MaterialPropertyBlock();
        _vortex.GetPropertyBlock(_liquidProperties);
        _lines = new SpellVfxMesh(transform, _lineMaterial, _body, 1, initialCapacity: 1320, indexBudget: 1320);
        Hide();
    }

    internal void Begin()
    {
        _pulseStarted = float.NegativeInfinity;
        _body.enabled = true;
        _body.color = Color.white;
        ResetBodyPose();
        ApplyFrame(_emergeFrames, 0f, EmergeTime, new Vector2(2.40f, 2.40f));
    }

    internal void BeginPulse(float now)
    {
        _pulseStarted = now;
        _links.Clear();
    }

    internal void LinkUnit(GameObjectProperty unit)
    {
        if (_links.Count < MaxLinks) _links.Add((unit, unit.SpawnVersion));
    }

    internal void DrawActive(float age, float now, Vector2 radii, float hp,
        float pullWarning, float blastWarning, Vector2 blastRadii)
    {
        float pulse = Mathf.Clamp01((now - _pulseStarted) / PulseTime);
        float recoil = Mathf.Sin(pulse * 9f) * (1f - pulse) * (1f - pulse);
        ApplyFrame(_emergeFrames, age, EmergeTime, new Vector2(2.40f * (1f + .08f * recoil), 2.40f * (1f - .13f * recoil)));
        _lines.Begin();
        _vortex.enabled = pulse < 1f;
        Vector3 point = transform.position;
        if (pullWarning > 0f)
            _lines.GroundRim(point, radii, SpellVfxMesh.Alpha(Lilac, .88f * pullWarning));
        if (blastWarning > 0f)
            _lines.GroundRim(point, blastRadii, SpellVfxMesh.Alpha(Lilac, .96f * blastWarning));
        if (_vortex.enabled)
        {
            DrawPulse(point, radii, pulse);
            DrawDrillFeedback(pulse, recoil);
        }
        else ResetBodyPose();

        if (age >= EmergeTime)
        {
            DrawBar(point + Vector3.up * 1.92f, 1.12f, .054f, hp, new Color(.72f, .97f, .45f));
            DrawBar(point + Vector3.up * 1.81f, 1.12f, .032f, 1f - age / GravityDrillSpell.Lifetime, Violet);
        }
        _lines.Submit();
    }

    private void DrawPulse(Vector3 point, Vector2 radii, float pulse)
    {
        float collapse = Mathf.SmoothStep(0f, 1f, pulse);
        float scale = Mathf.Lerp(2.32f, .58f, collapse);
        float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .19f, pulse));
        float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.40f, 1f, pulse));
        float light = fadeIn * fadeOut;

        Scale(_vortex, radii * scale);
        _liquidProperties.SetFloat(PullProgress, pulse);
        _vortex.SetPropertyBlock(_liquidProperties);
        Color tint = Color.Lerp(Lilac, Color.white, fadeIn * fadeOut);
        _vortex.color = SpellVfxMesh.Alpha(tint, light * .97f);

        float aspect = radii.y / radii.x;
        _lines.Ring(point, radii.x, .032f, aspect, SpellVfxMesh.Alpha(Violet, .34f * fadeOut), steps: 30);
        DrawLiquidRibbon(point, radii, pulse, collapse, 0f, light);
        DrawLiquidRibbon(point, radii, pulse, collapse, Mathf.PI, light);

        foreach (var link in _links)
        {
            if (!link.unit || !link.unit.isActiveAndEnabled || link.unit.isDead || link.unit.SpawnVersion != link.version) continue;
            Vector3 from = link.unit.transform.position + Vector3.up * .32f;
            Vector3 to = point + Vector3.up * .55f;
            float seed = link.unit.GetInstanceID() * .013f;
            _lines.Lightning(from, to, .12f, .038f, seed + collapse * 7f, SpellVfxMesh.Alpha(Violet, .58f * light), 6);
            Vector3 spark = Vector3.Lerp(from, to, collapse);
            _lines.Glow(spark, .13f, .085f, SpellVfxMesh.Alpha(Lilac, .84f * light));
        }
    }

    private void DrawLiquidRibbon(Vector3 point, Vector2 radii, float pulse, float collapse, float phase, float light)
    {
        const int segments = 6;
        float angle = phase - pulse * (1.7f + 1.4f * pulse);
        float reach = Mathf.Lerp(.96f, .24f, collapse);
        Vector3 last = point + new Vector3(Mathf.Cos(angle) * radii.x, Mathf.Sin(angle) * radii.y, 0f) * reach;
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            float turn = angle - t * (1.14f + collapse * 1.22f);
            float stream = reach * (1f - .62f * t) * (1f + .10f * t * Mathf.Sin(t * 14f - pulse * 20f + phase));
            Vector3 next = point + new Vector3(Mathf.Cos(turn) * radii.x, Mathf.Sin(turn) * radii.y, 0f) * stream;
            float width = Mathf.Lerp(.11f, .025f, t) * (1f - collapse * .54f);
            Color glow = SpellVfxMesh.Alpha(Color.Lerp(Violet, Lilac, t), light * (1f - .54f * t));
            _lines.FeatheredStrip(last, next, width * 1.12f, width, glow);
            last = next;
        }
    }

    private void DrawDrillFeedback(float pulse, float recoil)
    {
        float release = (1f - pulse) * (1f - pulse);
        float shake = Mathf.Sin(pulse * 26f) * release;
        var body = _body.transform;
        body.SetLocalPositionAndRotation(_bodyRestPosition + new Vector3(.115f * shake, -.095f * recoil, 0f),
            _bodyRestRotation * Quaternion.Euler(0f, 0f, 6f * shake));

        float charge = Mathf.Clamp01(recoil * 1.25f + Mathf.Abs(shake) * .53f);
        Vector3 core = body.position + Vector3.up * 1.25f;
        _lines.Glow(core, .49f, .36f, SpellVfxMesh.Alpha(Violet, charge * .86f));
        _lines.Glow(core, .25f, .18f, SpellVfxMesh.Alpha(Lilac, charge * .69f));
    }

    internal void DrawBurst(float age, Vector2 radii)
    {
        _vortex.enabled = false;
        _body.enabled = true;
        _body.color = Color.white;
        ResetBodyPose();
        ApplyFrame(_blastFrames, age, BlastTime, new Vector2(radii.x * 2.38f, radii.x * 1.85f));
        float light = 1f - Mathf.InverseLerp(BlastContactTime, .54f, age);
        _lines.Begin();
        if (light > 0f)
        {
            _lines.Ring(transform.position, radii.x, .09f, radii.y / radii.x, SpellVfxMesh.Alpha(Lilac, light), steps: 30);
            _lines.Glow(transform.position, radii.x * .64f, radii.y * .83f, SpellVfxMesh.Alpha(Violet, light * .56f));
        }
        _lines.Submit();
    }

    private void DrawBar(Vector3 center, float length, float halfWidth, float fraction, Color fill)
    {
        Vector3 start = center - Vector3.right * (length * .5f);
        Vector3 end = start + Vector3.right * length;
        Color edge = new Color(.08f, .041f, .105f, .93f);
        _lines.Strip(start, end, halfWidth, halfWidth, edge, edge);
        _lines.Strip(start, Vector3.Lerp(start, end, fraction), halfWidth * .61f, halfWidth * .61f, fill, fill);
    }

    private void ApplyFrame(Sprite[] frames, float age, float duration, Vector2 size)
    {
        int frame = Mathf.Min(Mathf.FloorToInt(age * frames.Length / duration), frames.Length - 1);
        if (_body.sprite != frames[frame]) _body.sprite = frames[frame];
        Scale(_body, size);
    }

    private static void Scale(SpriteRenderer sprite, Vector2 size)
    {
        Vector3 bounds = sprite.sprite.bounds.size;
        sprite.transform.localScale = new Vector3(size.x / bounds.x, size.y / bounds.y, 1f);
    }

    private void ResetBodyPose() => _body.transform.SetLocalPositionAndRotation(_bodyRestPosition, _bodyRestRotation);

    internal void Hide()
    {
        _links.Clear();
        _body.enabled = false;
        _vortex.enabled = false;
        ResetBodyPose();
        _lines?.Hide();
    }

    private void OnDestroy() => _lines?.Dispose();
}
