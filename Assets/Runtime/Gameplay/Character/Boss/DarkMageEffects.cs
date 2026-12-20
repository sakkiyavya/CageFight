using UnityEngine;

/// <summary>复用预制体中的特效渲染器，播放法阵、黑闪和重击。</summary>
[DisallowMultipleComponent]
public sealed class DarkMageEffects : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _flash;
    [SerializeField] private SpriteRenderer _ritual;
    [SerializeField] private SpriteRenderer _clock;
    [SerializeField] private SpriteRenderer _clockEcho;
    [SerializeField] private SpriteRenderer _impact;
    [SerializeField] private SpriteRenderer _impactCharge;
    [SerializeField] private SpriteRenderer _impactWave;
    [SerializeField] private AudioClip _clockSound;
    [SerializeField] private AudioClip _clockBurstSound;
    [SerializeField] private AudioClip _boltSound;
    [SerializeField] private AudioClip _flashSound;
    [SerializeField] private AudioClip _ritualSound;

    private const float ClockRimCoverage = .90f;
    private static readonly int HeavyAttack = Animator.StringToHash("HeavyAttack");

    private float _flashStart, _ritualStart, _clockStart, _impactStart;
    private float _ritualDuration, _clockPreparation, _clockHold;
    private Vector2 _clockOrigin, _clockRadii;
    private Vector2 _flashOrigin, _flashDirection, _impactOrigin, _impactRadii;
    private Vector2 _impactChargeOrigin, _impactChargeRadii;
    private Animator _impactWindupAnimator;
    private float _flashRange;
    private bool _impactFacesLeft;

    private bool enhanced;

    private void Awake()
    {
        enhanced = GetComponentInParent<DarkMageVisuals>() != null;
        if (enhanced)
        {
            _ritual.forceRenderingOff = true;
            _flash.forceRenderingOff = true;
        }
    }

    private void OnEnable() => Clear();
    private void OnDisable() => Clear();

    /// <summary>关闭当前预制体的全部临时表现。</summary>
    public void Clear()
    {
        _flashStart = _ritualStart = _clockStart = _impactStart = -1f;
        Hide(_flash); Hide(_ritual); Hide(_clock); Hide(_clockEcho); Hide(_impact);
        Hide(_impactWave);
        ClearImpactCharge();
    }

    /// <summary>在出手位置显示短促而极长的黑闪。</summary>
    public void ShowFlash(Vector2 origin, Vector2 direction, float length, bool scatter = false)
    {
        _flashStart = Time.time;
        _flashOrigin = origin;
        _flashDirection = direction;
        _flashRange = length;
        PlaySound(_flashSound, 24u, scatter ? .48f : .86f, scatter ? 1.12f : 1f);
    }

    internal void PlayBoltSound(int volleyIndex) =>
        PlaySound(_boltSound, 38u, .65f, 1f + .05f * volleyIndex);

    /// <summary>渐亮并持续旋转的召唤刻纹。</summary>
    public void ShowRitual(float duration)
    {
        _ritualDuration = duration;
        _ritualStart = Time.time;
        PlaySound(_ritualSound, 36u, .68f);
    }

    /// <summary>播放扩张、冻结收缩和碎圈扭转。</summary>
    public void ShowClock(Vector2 origin, Vector2 radii, float preparation, float hold)
    {
        _clockOrigin = origin;
        _clockRadii = radii;
        _clockPreparation = preparation;
        _clockHold = hold;
        _clockStart = Time.time;
        if (_clockSound && preparation > 0f)
            PlaySound(_clockSound, 30u, .92f, AudioManager.LoadedLength(_clockSound, preparation) / preparation);
    }

    internal void PlayClockBurst() => PlaySound(_clockBurstSound, 24u, .95f);

    private void PlaySound(AudioClip clip, uint priority, float volume, float pitch = 1f)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, priority, transform, volume, pitch);
    }

    /// <summary>在结界兽锁定的落点显示随重击动画增亮的符文。</summary>
    internal void ShowImpactCharge(Vector2 position, Vector2 radii, Animator animator)
    {
        _impactChargeOrigin = position;
        _impactChargeRadii = radii;
        _impactWindupAnimator = animator;
    }

    /// <summary>解除蓄力标记，保留已释放的冲击特效。</summary>
    internal void ClearImpactCharge()
    {
        _impactWindupAnimator = null;
        Hide(_impactCharge);
    }

    /// <summary>在命中帧爆出墨绿裂芒和贴地扩散的冲击波。</summary>
    internal void ShowImpact(Vector2 position, Vector2 radii, bool left)
    {
        _impactOrigin = position;
        _impactRadii = radii;
        _impactFacesLeft = left;
        _impactStart = Time.time;
    }

    private void LateUpdate()
    {
        float now = Time.time;
        if (_flashStart >= 0f)
        {
            float t = (now - _flashStart) / .39f;
            if (t >= 1f) { Hide(_flash); _flashStart = -1f; }
            else
            {
                float stretch = Mathf.Lerp(.68f, 1f, Mathf.Clamp01(t * 12f));
                float length = _flashRange * stretch;
                Place(_flash, _flashOrigin + _flashDirection * length * .5f, length, Mathf.Lerp(2.3f, .62f, t),
                    Mathf.Atan2(_flashDirection.y, _flashDirection.x) * Mathf.Rad2Deg, 1f - t * t, false);
            }
        }

        if (_ritualStart >= 0f)
        {
            float age = now - _ritualStart;
            if (age >= _ritualDuration) { Hide(_ritual); _ritualStart = -1f; }
            else
            {
                float progress = age / _ritualDuration;
                float radius = Mathf.Lerp(1.2f, 3f, Mathf.SmoothStep(0f, 1f, progress));
                Ring(_ritual, transform.position, new Vector2(radius, radius * .5f),
                    age * (23f + progress * 17f), Mathf.Lerp(.18f, 1f, Mathf.Sqrt(progress)));
            }
        }

        if (_clockStart >= 0f)
        {
            DrawClock(now - _clockStart);
            if (enhanced && _clock.enabled)
            {
                var color = _clock.color;
                color.a *= .56f;
                _clock.color = color;
            }
        }

        if (_impactWindupAnimator)
        {
            var state = _impactWindupAnimator.GetCurrentAnimatorStateInfo(0);
            float progress = state.shortNameHash == HeavyAttack ? Mathf.Clamp01(state.normalizedTime / .65f) : 0f;
            Ring(_impactCharge, _impactChargeOrigin, _impactChargeRadii * Mathf.Lerp(.78f, 1.06f, progress),
                -160f * progress, Mathf.Lerp(.35f, .96f, progress));
        }

        if (_impactStart >= 0f) DrawImpact(now - _impactStart);
    }

    private void DrawImpact(float age)
    {
        const float duration = .68f;
        if (age >= duration)
        {
            Hide(_impact);
            Hide(_impactWave);
            _impactStart = -1f;
            return;
        }

        float t = age / duration;
        float spread = Mathf.Lerp(.80f, 1.10f, Mathf.Sqrt(Mathf.Clamp01(t * 3f)));
        float height = _impactRadii.y * Mathf.Lerp(2.14f, 1.48f, t);
        Place(_impact, _impactOrigin + Vector2.up * (.30f * height), 2f * _impactRadii.x * spread, height,
            0f, 1f - Mathf.SmoothStep(0f, 1f, t), _impactFacesLeft);
        float waveSpread = Mathf.Lerp(.52f, 1.16f, Mathf.Sqrt(t));
        Ring(_impactWave, _impactOrigin, _impactRadii * waveSpread, 70f * t, .88f * (1f - t * t));
    }

    private void DrawClock(float age)
    {
        const float release = .45f;
        float after = age - _clockPreparation;
        if (after >= _clockHold + release)
        {
            Hide(_clock); Hide(_clockEcho); _clockStart = -1f;
            return;
        }

        if (after < 0f)
        {
            float t = Mathf.Clamp01(age / _clockPreparation);
            Ring(_clock, _clockOrigin, _clockRadii * (DarkMageClockFootprint.Expansion(t) / ClockRimCoverage), t * t * 348f, Mathf.Lerp(.24f, 1f, t));
            return;
        }

        float fade = 1f - Mathf.Clamp01((after - _clockHold) / release);
        Vector2 liveRadii = _clockRadii * (DarkMageClockFootprint.ActiveScale(after / _clockHold) / ClockRimCoverage);
        Ring(_clock, _clockOrigin, liveRadii, 348f - after * 22f, .92f * fade);
        float burst = Mathf.Clamp01(after / .8f);
        Ring(_clockEcho, _clockOrigin, liveRadii * Mathf.Lerp(1f, .78f, burst), 348f + after * 105f,
            .75f * (1f - burst) * fade);
    }

    private static void Ring(SpriteRenderer sprite, Vector2 center, Vector2 radii, float angle, float alpha)
    {
        if (!sprite || !sprite.sprite) return;
        var parent = sprite.transform.parent;
        parent.position = center;
        float sign = parent.parent.lossyScale.x < 0f ? -1f : 1f;
        parent.localScale = new Vector3(sign * 2f * radii.x / sprite.sprite.bounds.size.x,
            2f * radii.y / sprite.sprite.bounds.size.y, 1f);
        sprite.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        Paint(sprite, alpha);
    }

    private static void Place(SpriteRenderer sprite, Vector2 center, float width, float height,
        float angle, float alpha, bool flip)
    {
        if (!sprite || !sprite.sprite) return;
        var t = sprite.transform;
        Vector3 scale = t.parent.lossyScale;
        t.position = center;
        t.localRotation = Quaternion.Euler(0f, 0f, scale.x < 0f ? -angle : angle);
        t.localScale = new Vector3(width / (sprite.sprite.bounds.size.x * scale.x),
            height / (sprite.sprite.bounds.size.y * scale.y), 1f);
        sprite.flipX = flip;
        Paint(sprite, alpha);
    }

    private static void Paint(SpriteRenderer sprite, float opacity)
    {
        sprite.enabled = opacity > .01f;
        sprite.color = new Color(1f, 1f, 1f, Mathf.Clamp01(opacity));
    }

    private static void Hide(SpriteRenderer sprite)
    {
        if (sprite) sprite.enabled = false;
    }
}

/// <summary>钟表阵显示和停时判定共用的半轴变化曲线。</summary>
internal static class DarkMageClockFootprint
{
    internal static float Expansion(float progress) => Mathf.SmoothStep(.12f, 1f, progress);

    internal static float ActiveScale(float progress)
    {
        if (progress <= .08f) return 1f;
        if (progress < .44f) return Mathf.SmoothStep(1f, .60f, (progress - .08f) / .36f);
        if (progress < .72f) return Mathf.SmoothStep(.60f, .73f, (progress - .44f) / .28f);
        return Mathf.SmoothStep(.73f, .58f, (progress - .72f) / .28f);
    }
}
