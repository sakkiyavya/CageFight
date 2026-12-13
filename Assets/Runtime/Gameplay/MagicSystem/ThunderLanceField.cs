using UnityEngine;

/// <summary>保存一名工程师已经落地、等待结阵的雷钉。</summary>
[DisallowMultipleComponent]
public sealed class ThunderLanceField : MonoBehaviour
{
    private ThunderLanceSpell _first, _second;

    internal bool TryPair(out ThunderLanceSpell first, out ThunderLanceSpell second)
    {
        first = _first;
        second = _second;
        return first && second;
    }

    internal void Plant(ThunderLanceSpell pin)
    {
        if (!_first)
        {
            _first = pin;
            return;
        }
        if (!_second)
        {
            _second = pin;
            return;
        }

        var first = _first;
        var second = _second;
        _first = _second = null;
        pin.Gather(first, second);
    }

    internal void Forget(ThunderLanceSpell pin)
    {
        if (_second == pin) _second = null;
        if (_first != pin) return;
        _first = _second;
        _second = null;
    }

    private void OnDisable()
    {
        var first = _first;
        var second = _second;
        _first = _second = null;
        if (first) first.Recycle();
        if (second) second.Recycle();
    }
}
