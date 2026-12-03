using UnityEngine;

/// <summary>绘制雷钉入土、八帧中心雷击和渐显渐隐的焦痕。</summary>
[DisallowMultipleComponent]
public sealed class ThunderLanceVisual : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _pin;
    [SerializeField] private SpriteRenderer _bolt;
    [SerializeField] private SpriteRenderer _echo;
    [SerializeField] private SpriteRenderer _scar;
    [SerializeField] private Sprite[] _stormFrames;
    [SerializeField] private Material _lineMaterial;

    internal const float StormLifetime = 1.48f;
    private const float PinHeight = 1.05f;
    private const int ContactFrame = 4;
    private static readonly float[] LeaderLift = { 2.0f, 1.22f, .65f, .30f };
    private static readonly Color Blue = new Color(.21f, .68f, 1f);
    private static readonly Color Violet = new Color(.72f, .30f, 1f);
    private static readonly Color Burn = new Color(.44f, .40f, .52f);
    private SpellVfxMesh _lines;
    private Sprite _fullPin, _enteringPin, _buriedPin, _pinSpark;

    private void Awake()
    {
        _fullPin = _pin.sprite;
        _pinSpark = _bolt.sprite;
        _enteringPin = ExposedPin(.19f);
        _buriedPin = ExposedPin(.41f);
        _lines = new SpellVfxMesh(transform, _lineMaterial, _pin, -1, initialCapacity: 600, indexBudget: 600);
        Hide();
    }

    // Both cropped frames share the original picture and keep their new lower edge at the contact point.
    private Sprite ExposedPin(float depth)
    {
        Rect rect = _fullPin.rect;
        float inset = Mathf.Round(rect.height * depth);
        rect.yMin += inset;
        Vector2 pivot = new Vector2(_fullPin.pivot.x / _fullPin.rect.width, 0f);
        return Sprite.Create(_fullPin.texture, rect, pivot, _fullPin.pixelsPerUnit, 0,
            SpriteMeshType.FullRect, Vector4.zero, false);
    }

    internal void Fall(Vector3 point, float progress)
    {
        float drop = 4.3f * (1f - progress * progress);
        DrawSprite(_pin, _fullPin, point + Vector3.up * drop, .70f, Mathf.Lerp(1.86f, PinHeight, progress), .94f);
    }

    internal void Plant(Vector3 point) => FadeImpact(point, 0f);

    internal bool FadeImpact(Vector3 point, float age)
    {
        const float duration = .19f;
        float t = Mathf.Clamp01(age / duration);
        Sprite nail = age < .055f ? _enteringPin : _buriedPin;
        float visibleHeight = PinHeight * nail.rect.height / _fullPin.rect.height;
        DrawSprite(_pin, nail, point, .70f, visibleHeight, 1f);

        Vector2 disturbedSoil = Vector2.Lerp(new Vector2(.55f, .20f), new Vector2(1.02f, .32f), t);
        DrawSprite(_scar, _scar.sprite, point + Vector3.down * .035f, disturbedSoil.x, disturbedSoil.y,
            Mathf.Lerp(.47f, .69f, t), Burn);
        DrawSprite(_bolt, _pinSpark, point, Mathf.Lerp(.64f, 1.17f, t), Mathf.Lerp(2.01f, .86f, t), 1f - t);
        return age < duration;
    }

    internal void Gather(Vector3 first, Vector3 second, Vector3 last, Vector3 center, Vector2 radii,
        float spread, float progress)
    {
        Color tone = Color.Lerp(Violet, Blue, spread);
        Color spark = Color.Lerp(tone, Color.white, .49f);
        float flicker = .75f + .25f * Mathf.Sin(progress * 44f);
        _lines.Begin();
        DrawBoundary(center, radii, .052f + .021f * progress, tone, .33f + .60f * progress);
        Link(first, second, progress, 0, tone, spark);
        Link(second, last, progress, 2, tone, spark);
        Link(last, first, progress, 4, tone, spark);
        _lines.Glow(center, .16f + progress * .57f, .07f + progress * .22f,
            SpellVfxMesh.Alpha(tone, progress * flicker));
        _lines.Submit();
    }

    internal void ApproachStorm(Vector3 center, Vector2 radii, float spread, float progress)
    {
        Color tone = Color.Lerp(Violet, Blue, spread);
        Color leader = Color.Lerp(tone, Color.white, .30f);
        float opacity = Mathf.Lerp(.28f, .91f, progress);
        Vector2 size = StormSize(center, radii.x, spread);
        AnimateStormFrames(0, progress, center, size.x * .86f, size.y, opacity, leader);
    }

    internal void Storm(Vector3 center, Vector2 radii, float spread, float age)
    {
        _pin.enabled = false;
        Color tone = Color.Lerp(Violet, Blue, spread);
        Color core = Color.Lerp(tone, Color.white, .20f);
        float width = radii.x * 2f;
        float collapse = Mathf.InverseLerp(.06f, .52f, age);
        float fadeArc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.30f, .76f, age));
        Vector2 size = StormSize(center, radii.x, spread);
        bool enlarged = size.x > width;
        if (age == 0f && enlarged) _lines.SetSorting(_bolt.sortingLayerID, _bolt.sortingOrder + 1);
        AnimateStormFrames(ContactFrame, collapse, center, size.x, size.y, fadeArc, Color.Lerp(core, tone, collapse));

        float scale = Mathf.SmoothStep(.60f, .99f, Mathf.InverseLerp(.025f, .31f, age));
        float scorch = Mathf.SmoothStep(0f, .85f, Mathf.InverseLerp(.025f, .28f, age)) *
            (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.66f, StormLifetime, age)));
        DrawSprite(_scar, _scar.sprite, center, width * scale, radii.y * 2f * scale, scorch, Burn);

        if (age >= .69f)
        {
            _lines.Hide();
            return;
        }

        _lines.Begin();
        float boundaryAlpha = 1f - Mathf.SmoothStep(0f, 1f, age / .69f);
        Color boundary = enlarged ? Color.Lerp(tone, Color.white, .36f) : tone;
        DrawBoundary(center, radii, .095f, boundary, boundaryAlpha);
        float glow = 1f - Mathf.Clamp01(age / .21f);
        _lines.Glow(center, radii.x * .5f, radii.y * .46f, SpellVfxMesh.Alpha(core, .50f * glow));
        _lines.Submit();
    }

    private void AnimateStormFrames(int start, float progress, Vector3 center, float width, float height,
        float opacity, Color tint)
    {
        float index = Mathf.Clamp01(progress) * 3f;
        int first = Mathf.FloorToInt(index);
        int second = Mathf.Min(first + 1, 3);
        float blend = Mathf.SmoothStep(0f, 1f, index - first);
        Vector3 firstPoint = start == 0 ? center + Vector3.up * LeaderLift[first] : center;
        Vector3 secondPoint = start == 0 ? center + Vector3.up * LeaderLift[second] : center;
        DrawSprite(_bolt, _stormFrames[start + first], firstPoint, width, height, opacity * (1f - blend), tint);
        DrawSprite(_echo, _stormFrames[start + second], secondPoint, width, height, opacity * blend, tint);
    }

    private static Vector2 StormSize(Vector3 center, float radius, float spread)
    {
        float width = radius * 2f;
        float height = Mathf.Clamp(5.6f + radius * .69f, 6.4f, 11f);
        float focus = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.10f, .65f, spread));
        if (focus <= 0f) return new Vector2(width, height);

        const float fallbackHeight = 11.6f;
        const float visibleBoltHeight = .72f;
        float skyHeight = fallbackHeight;
        Camera camera = Camera.main;
        if (camera && camera.orthographic)
        {
            float top = camera.transform.position.y + camera.orthographicSize * 1.20f;
            // Account for transparent space above the bolt so the painted core extends beyond the view.
            skyHeight = Mathf.Max(skyHeight, (top - center.y) / visibleBoltHeight);
        }

        return new Vector2(width * Mathf.Lerp(1f, 1.95f, focus), Mathf.Lerp(height, skyHeight, focus));
    }

    private void DrawBoundary(Vector3 center, Vector2 radii, float width, Color color, float alpha) =>
        _lines.Ring(center, radii.x, width, radii.y / radii.x, SpellVfxMesh.Alpha(color, alpha), steps: 32);

    private void Link(Vector3 from, Vector3 to, float progress, int phase, Color tone, Color spark)
    {
        Vector3 direction = to - from;
        if (direction.sqrMagnitude < .0025f) return;
        Vector3 normal = new Vector3(-direction.y, direction.x).normalized;
        const int segments = 4;
        Vector3 previous = from;
        float frequency = 11f + phase;
        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            float jitter = i == segments ? 0f : .13f * Mathf.Sin(progress * 55f + t * frequency);
            Vector3 next = Vector3.Lerp(from, to, t) + normal * jitter;
            _lines.FeatheredStrip(previous, next, .042f, .042f, SpellVfxMesh.Alpha(tone, .8f));
            _lines.Strip(previous, next, .013f, .013f, spark, spark);
            previous = next;
        }
    }

    private static void DrawSprite(SpriteRenderer renderer, Sprite sprite, Vector3 point,
        float width, float height, float alpha, Color? tone = null)
    {
        renderer.enabled = alpha > .01f;
        if (!renderer.enabled) return;
        if (renderer.sprite != sprite) renderer.sprite = sprite;
        Vector3 size = sprite.bounds.size;
        renderer.transform.position = point;
        renderer.transform.localScale = new Vector3(width / size.x, height / size.y, 1f);
        renderer.color = SpellVfxMesh.Alpha(tone ?? Color.white, alpha);
    }

    internal void Hide()
    {
        if (_pin)
        {
            _pin.enabled = false;
            _lines?.SetSorting(_pin.sortingLayerID, _pin.sortingOrder - 1);
        }
        if (_bolt) _bolt.enabled = false;
        if (_echo) _echo.enabled = false;
        if (_scar) _scar.enabled = false;
        _lines?.Hide();
    }

    private void OnDestroy()
    {
        _lines?.Dispose();
        if (_enteringPin) Destroy(_enteringPin);
        if (_buriedPin) Destroy(_buriedPin);
    }
}

