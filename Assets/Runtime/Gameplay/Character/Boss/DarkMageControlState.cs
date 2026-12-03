using System.Collections.Generic;
using UnityEngine;

/// <summary>合并黑闪和停时来源，并保证解除状态或回池时恢复单位。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(GameObjectProperty))]
public sealed class DarkMageControlState : MonoBehaviour
{
    private struct Layer
    {
        public DarkMageDebuff Source;
        public float End;
    }

    private readonly List<Layer> _layers = new List<Layer>(4);
    private GameObjectProperty _unit;
    private CharacterHealth _health;
    private SpriteRenderer _body;
    private UnitFreezeLock _freeze;
    private Color _normalColor, _lastColor;
    private bool _tinting, _locked;

    private void Awake()
    {
        _unit = GetComponent<GameObjectProperty>();
        _health = GetComponent<CharacterHealth>();
        _body = GetComponent<SpriteRenderer>();
        TryGetComponent(out _freeze);
        enabled = false;
    }

    /// <summary>同源刷新时间，异源取最强减速并共用一个控制锁。</summary>
    public void Apply(DarkMageDebuff source)
    {
        int i = Find(source);
        var layer = new Layer { Source = source, End = source.AbsoluteEnd >= 0f ? source.AbsoluteEnd : Time.time + source.buffSustainTime };
        if (i < 0) _layers.Add(layer);
        else _layers[i] = layer;
        enabled = true;
        Refresh();
    }

    /// <summary>清除指定来源。</summary>
    public bool Remove(DarkMageDebuff source)
    {
        int i = Find(source);
        if (i < 0) return false;
        _layers.RemoveAt(i);
        Refresh();
        return true;
    }

    internal bool Contains(DarkMageDebuff source) => Find(source) >= 0;

    private int Find(DarkMageDebuff source)
    {
        for (int i = 0; i < _layers.Count; i++)
            if (_layers[i].Source == source) return i;
        return -1;
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        float now = Time.time;
        float shade = 0f;
        bool stop = false;
        for (int i = _layers.Count - 1; i >= 0; i--)
        {
            Layer layer = _layers[i];
            if (!layer.Source || _unit.isDead || layer.End <= now)
            {
                _layers.RemoveAt(i);
                if (_health && layer.Source) _health.RemoveBuff(layer.Source);
                continue;
            }

            if (layer.Source.StopsTime) stop = true;
            else
            {
                const float shockLock = .15f;
                float remaining = layer.End - now;
                float recovery = Mathf.Max(.01f, layer.Source.buffSustainTime - shockLock);
                stop |= remaining > recovery;
                shade = Mathf.Max(shade, Mathf.SmoothStep(0f, 1f, remaining / recovery));
            }
        }
        SetLock(stop);
        _unit.DarkActionRate = Mathf.Lerp(1f, .25f, shade);
        SetTint(shade);
        if (_layers.Count == 0) enabled = false;
    }

    private void SetLock(bool stop)
    {
        if (_locked == stop) return;
        _locked = stop;
        _unit.IsDarkTimeStopped = stop;
        if (stop)
        {
            if (!_freeze && !TryGetComponent(out _freeze)) _freeze = gameObject.AddComponent<UnitFreezeLock>();
            _freeze.Lock();
        }
        else if (_freeze && _freeze.IsLocked) _freeze.Unlock();
    }

    private void SetTint(float shade)
    {
        if (!_body) return;
        if (!_tinting || _body.color != _lastColor) _normalColor = _body.color;
        if (shade <= 0f)
        {
            if (_tinting) _body.color = _normalColor;
            _tinting = false;
            return;
        }
        _tinting = true;
        _lastColor = Color.Lerp(_normalColor, new Color(.055f, .14f, .095f, _normalColor.a), shade);
        _body.color = _lastColor;
    }

    private void OnDisable()
    {
        SetLock(false);
        if (_unit) _unit.DarkActionRate = 1f;
        SetTint(0f);
        if (_health)
            foreach (var layer in _layers)
                if (layer.Source) _health.RemoveBuff(layer.Source);
        _layers.Clear();
    }
}
