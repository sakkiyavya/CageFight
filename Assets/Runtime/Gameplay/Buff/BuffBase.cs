using UnityEngine;

public abstract class BuffBase : MonoBehaviour
{
    public float buffApplyTime = 0;    // Buff 成功施加时的游戏时间。
    public abstract float buffSustainTime{get;}
    public abstract bool isDeBuff{get;}
    internal bool IsPermanent { get; set; }

    #region Buff 生命周期
    /// <summary>属性入口也必须遵循角色的效果转移、免疫及转化过滤器。</summary>
    public bool ApplyBuff(GameObjectProperty prop) => ApplyBuff(prop, Damage.DefaultDamage);

    public bool ApplyBuff(GameObjectProperty prop, Damage damage)
    {
        if (!prop) return false;
        return prop.TryGetComponent<CharacterHealth>(out var receiver)
            ? receiver.ApplyBuff(this, damage)
            : ApplyAccepted(prop, damage); // 工程师使用独立的生命组件。
    }

    // CharacterHealth calls this after filtering. Never dispatch to the public entry here.
    internal bool ApplyAccepted(GameObjectProperty prop, Damage damage)
    {
        if (!prop || prop.isDead || prop.TryGetComponent<BuildingBase>(out _)) return false;
        if (!ApplyBuffInternal(prop, damage)) return false;
        StatusEngravings.Applied(prop, this);
        return true;
    }

    protected abstract bool ApplyBuffInternal(GameObjectProperty prop);
    protected virtual bool ApplyBuffInternal(GameObjectProperty prop, Damage damage) => ApplyBuffInternal(prop);

    /// <summary>
    /// 从目标属性组件移除此前施加的 Buff 效果。
    /// </summary>
    /// <param name="prop">需要移除 Buff 的目标属性组件。</param>
    /// <returns>效果成功撤销时返回 <see langword="true"/>。</returns>
    public abstract bool CancelBuff(GameObjectProperty prop);

    // 普通取消只移除一层；运行时重置可清除该来源的全部层。
    internal virtual void ClearFrom(GameObjectProperty prop) => CancelBuff(prop);

    #endregion
}
