using UnityEngine;

/// <summary>登记一个法阵的环境效果；重叠区域各自拥有自己的状态来源。</summary>
public sealed class DemonFieldBuff : BuffBase
{
    [SerializeField] private bool _chaos;

    internal bool Chaos => _chaos;
    public override float buffSustainTime => 9f;
    public override bool isDeBuff => false;

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        return prop && !prop.isDead && DemonUnitVisual.For(prop).AddField(this);
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        return prop && prop.TryGetComponent(out DemonUnitVisual visual) && visual.RemoveField(this);
    }
}
