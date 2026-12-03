using UnityEngine;

/// <summary>黑闪与时停的状态来源，经单位生命模块处理免疫。</summary>
public sealed class DarkMageDebuff : BuffBase
{
    [SerializeField, Min(.01f)] private float _duration = 1.5f;
    [SerializeField] private bool _stopTime;
    public override float buffSustainTime => _duration;
    public override bool isDeBuff => true;
    internal bool StopsTime => _stopTime;
    internal float AbsoluteEnd { get; set; } = -1f;

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (!prop.TryGetComponent<DarkMageControlState>(out var state))
            state = prop.gameObject.AddComponent<DarkMageControlState>();
        state.Apply(this);
        return true;
    }

    public override bool CancelBuff(GameObjectProperty prop) =>
        prop && prop.TryGetComponent<DarkMageControlState>(out var state) && state.Remove(this);
}
