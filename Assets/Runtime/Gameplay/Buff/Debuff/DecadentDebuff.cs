using System.Collections.Generic;
using UnityEngine;

public class DecadentDebuff : BuffBase
{
    [Min(0.1f)]
    public float duration = 5f;

    public override float buffSustainTime => duration;
    public override bool isDeBuff => true;

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        DecadentState state =
            prop.GetComponent<DecadentState>();

        if (state == null)
        {
            state =
                prop.gameObject.AddComponent<DecadentState>();
        }

        state.AddLayer(this, duration);
        return true;
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        DecadentState state =
            prop.GetComponent<DecadentState>();

        return state != null &&
               state.RemoveLayer(this);
    }

    internal override void ClearFrom(GameObjectProperty prop)
    {
        while (CancelBuff(prop)) { }
    }
}

class DecadentState : MonoBehaviour
{
    private class DecadentLayer
    {
        public DecadentDebuff source;
        public float expireTime;
    }

    private const int MaximumEffectiveLayers = 8;

    private readonly List<DecadentLayer> layers =
        new List<DecadentLayer>();

    private GameObjectProperty prop;
    private CharacterHealth health;

    private SpriteRenderer[] renderers;
    private Color[] originalColors;


    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();

        renderers =
            GetComponentsInChildren<SpriteRenderer>(true);

        originalColors =
            new Color[renderers.Length];

        for (int i = 0; i < renderers.Length; i++)
            originalColors[i] = renderers[i].color;
    }

    public void AddLayer(
        DecadentDebuff source,
        float duration)
    {
        enabled = true;
        layers.Add(new DecadentLayer
        {
            source = source,
            expireTime = Time.time + duration
        });

        UpdateState();
    }

    public bool RemoveLayer(
        DecadentDebuff source)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            if (layers[i].source != source)
                continue;

            RemoveAt(i);
            return true;
        }

        return false;
    }

    private void Update()
    {
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (Time.time >= layers[i].expireTime)
                RemoveAt(i);
        }
    }

    /// <summary>判断该来源是否仍有剩余层（多层同实例时，仅最后一层结束时注销登记）。</summary>
    private bool HasRemainingLayer(DecadentDebuff source)
    {
        for (int i = 0; i < layers.Count; i++)
            if (layers[i].source == source)
                return true;
        return false;
    }

    private void RemoveAt(int index)
    {
        DecadentDebuff source =
            layers[index].source;

        layers.RemoveAt(index);

        // 仅当该来源不再有剩余层时注销登记（多层同实例不得提前摘除）。
        if (health != null && source != null && !HasRemainingLayer(source))
            health.RemoveBuff(source);

        UpdateState();

        if (layers.Count == 0)
            enabled = false;
    }

    private void UpdateState()
    {
        UpdateAttack();
        UpdateColor();
    }

    private void UpdateAttack()
    {
        prop.DecadentAttack = GetAttackReduction(layers.Count);
    }

    private float GetAttackReduction(int count)
    {
        int effectiveLayers =
            Mathf.Min(
                count,
                MaximumEffectiveLayers
            );

        /*
         * 8% + 7% + 6%……
         * 8层时总计36%。
         */
        return
            0.08f * effectiveLayers
            - 0.005f
            * effectiveLayers
            * (effectiveLayers - 1);
    }

    private void UpdateColor()
    {
        int effectiveLayers =
            Mathf.Min(
                layers.Count,
                MaximumEffectiveLayers
            );

        float darkness =
            effectiveLayers * 0.1f;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null)
                continue;

            Color color = Color.Lerp(
                originalColors[i],
                Color.black,
                darkness
            );

            color.a = originalColors[i].a;
            renderers[i].color = color;
        }
    }

    private void OnDisable()
    {
        var ownerHealth = GetComponent<CharacterHealth>();
        if (ownerHealth != null)
            foreach (var layer in layers)
                ownerHealth.RemoveBuff(layer.source);

        RestoreEverything();
    }

    private void RestoreEverything()
    {
        if (prop != null)
        {
            prop.DecadentAttack = 0f;
        }

        layers.Clear();

        if (renderers == null)
            return;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].color =
                    originalColors[i];
        }
    }
}