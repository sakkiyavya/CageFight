using System.Collections.Generic;
using UnityEngine;

/// <summary>吸血增益定义；数值与持续时间由目标上的状态组件持有。</summary>
public class SuckBloodBuff : BuffBase
{
    public override bool isDeBuff => false;
    public override float buffSustainTime => 10f;
    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        var state = prop.GetComponent<SuckBloodState>();
        if (!state) state = prop.gameObject.AddComponent<SuckBloodState>();
        state.Add(this, .1f, buffSustainTime);
        return true;
    }
    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (!prop) return false;
        var state = prop.GetComponent<SuckBloodState>();
        return state && state.Remove(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
}

internal sealed class SuckBloodState : MonoBehaviour
{
    struct Layer { public SuckBloodBuff source; public float amount, expires; }
    readonly List<Layer> layers = new List<Layer>();
    GameObjectProperty prop;
    CharacterHealth health;
    void Awake() { prop = GetComponent<GameObjectProperty>(); health = GetComponent<CharacterHealth>(); }
    public void Add(SuckBloodBuff source, float amount, float duration)
    {
        enabled = true;
        layers.Add(new Layer { source = source, amount = amount, expires = Time.time + duration });
        RefreshBonus();
    }
    public bool Remove(SuckBloodBuff source)
    {
        for (int i = 0; i < layers.Count; i++)
            if (layers[i].source == source) { RemoveAt(i); return true; }
        return false;
    }
    bool HasSource(SuckBloodBuff source)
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
        var layer = layers[index];
        layers.RemoveAt(index);
        RefreshBonus();
        if (health && !HasSource(layer.source)) health.RemoveBuff(layer.source);
        if (layers.Count == 0) enabled = false;
    }
    void RefreshBonus()
    {
        float total = 0f;
        foreach (var layer in layers) total += layer.amount;
        if (prop) prop.SuckBloodBonus = total;
    }
    void OnDisable()
    {
        foreach (var layer in layers)
        {
            if (health) health.RemoveBuff(layer.source);
        }
        layers.Clear();
        RefreshBonus();
    }
}
