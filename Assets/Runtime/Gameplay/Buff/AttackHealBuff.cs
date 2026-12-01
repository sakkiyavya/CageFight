using System.Collections.Generic;
using UnityEngine;

/// <summary>攻击回血定义；每个目标独立保存层数、事件订阅和到期时间。</summary>
public class AttackHealBuff : BuffBase
{
    public override bool isDeBuff => false;
    public override float buffSustainTime => 10f;

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        var health = prop.GetComponent<CharacterHealth>();
        if (!health) return false;
        var state = prop.GetComponent<AttackHealState>();
        if (!state) state = prop.gameObject.AddComponent<AttackHealState>();
        state.Add(this, 10, buffSustainTime);
        return true;
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (!prop) return false;
        var state = prop.GetComponent<AttackHealState>();
        return state && state.Remove(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
}

internal sealed class AttackHealState : MonoBehaviour
{
    struct Layer { public AttackHealBuff source; public int amount; public float expires; }
    readonly List<Layer> layers = new List<Layer>();
    GameObjectProperty prop;
    CharacterHealth health;

    void Awake() { prop = GetComponent<GameObjectProperty>(); health = GetComponent<CharacterHealth>(); }
    void OnEnable() { prop.OnAtt += OnAttack; }
    void OnDisable()
    {
        prop.OnAtt -= OnAttack;
        foreach (var layer in layers) health.RemoveBuff(layer.source);
        layers.Clear();
    }
    public void Add(AttackHealBuff source, int amount, float duration)
    {
        enabled = true;
        layers.Add(new Layer { source = source, amount = amount, expires = Time.time + duration });
    }
    public bool Remove(AttackHealBuff source)
    {
        for (int i = 0; i < layers.Count; i++)
            if (layers[i].source == source) { RemoveAt(i); return true; }
        return false;
    }
    bool HasSource(AttackHealBuff source)
    {
        foreach (var layer in layers) if (layer.source == source) return true;
        return false;
    }
    void Update()
    {
        for (int i = layers.Count - 1; i >= 0; i--)
            if (Time.time >= layers[i].expires) RemoveAt(i);
    }
    void RemoveAt(int index)
    {
        var source = layers[index].source;
        layers.RemoveAt(index);
        if (!HasSource(source)) health.RemoveBuff(source);
        if (layers.Count == 0) enabled = false;
    }
    void OnAttack()
    {
        int amount = 0;
        foreach (var layer in layers)
            if (Time.time < layer.expires) amount += layer.amount;
        if (amount > 0 && !prop.isDead && health.Heal(amount, true) > 0 && TryGetComponent<StatusEngravings>(out var marks))
            marks.Hit(StatusEngravings.Mark.Heal);
    }
}
