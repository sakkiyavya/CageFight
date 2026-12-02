using UnityEngine;

/// <summary>
/// BOSS 弹幕动画事件转发器：挂在 BOSS 根物体（Animator 所在物体）上。
/// 仅向子节点上的攻击模组转发。与 Animator 同节点的模组会直接收到同一次事件。
/// </summary>
[DisallowMultipleComponent]
public sealed class BossBarrageRelay : MonoBehaviour
{
    private BossAttackBehaviour[] _modules;

    private void Awake()
    {
        _modules = GetComponentsInChildren<BossAttackBehaviour>(true);
    }

    /// <summary>动画事件调用入口：转发给当前正在播放的攻击模组。</summary>
    public void FireBarrage()
    {
        if (_modules == null)
            return;

        foreach (BossAttackBehaviour module in _modules)
        {
            if (module != null && module.gameObject != gameObject)
                module.FireBarrage();
        }
    }
}
