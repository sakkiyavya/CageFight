using UnityEngine;

/// <summary>沿现有伤害弹体的真实轨迹采样。线与两层残像都在同一个预制体内，与弹体一起回池。</summary>
[RequireComponent(typeof(DamageSource), typeof(DarkMageSpiralBolt)), DisallowMultipleComponent]
public sealed class BossInkTrail : MonoBehaviour
{
    [SerializeField] private LineRenderer _trail;
    [SerializeField] private SpriteRenderer _body, _near, _far;
    private const int Steps = 10;
    private readonly Vector3[] _points = new Vector3[Steps];
    private float _previous;
    private int _used;

    private void Awake()
    {
        if (_body && _trail && _near && _far) return;
        Debug.LogError("墨月斩缺少拖尾或残影，请检查 Shadow Captain Bolt。", this);
        enabled = false;
    }

    private void OnEnable() => Clear();
    private void OnDisable() => Clear();

    private void Clear()
    {
        _used = 0;
        if (_trail) _trail.enabled = false;
        if (_near) _near.enabled = false;
        if (_far) _far.enabled = false;
    }

    private void LateUpdate()
    {
        var p = transform.position;
        if (_used == 0 || (p - _points[0]).sqrMagnitude > 21f)
        {
            for (int i = 0; i < Steps; i++) _points[i] = p;
            _used = 1;
            _previous = Time.time;
            return;
        }
        if (Time.time - _previous >= .021f)
        {
            _previous = Time.time;
            for (int i = Steps - 1; i > 0; i--) _points[i] = _points[i - 1];
            _used = Mathf.Min(_used + 1, Steps);
        }
        _points[0] = p;
        _trail.SetPositions(_points);
        if (!_trail.enabled) _trail.enabled = true;
        Echo(_near, 1);
        Echo(_far, 3);
    }

    private void Echo(SpriteRenderer layer, int offset)
    {
        if (_used <= offset) return;
        var direction = _points[offset - 1] - _points[offset];
        layer.transform.position = _points[offset];
        if (direction.sqrMagnitude > .0001f) layer.transform.right = direction;
        if (!layer.enabled) layer.enabled = true;
    }
}