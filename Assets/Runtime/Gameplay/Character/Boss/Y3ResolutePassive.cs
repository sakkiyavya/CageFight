using UnityEngine;

/// <summary>Y-3 血量低于 70% 时才周期获得坚毅；回到 70% 时收起自身的护盾。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterHealth), typeof(GameObjectProperty))]
public sealed class Y3ResolutePassive : MonoBehaviour
{
    [SerializeField, Min(.05f), Tooltip("获得下一批坚毅的间隔（秒）")]
    private float interval = 1.5f;
    [SerializeField, Min(1), Tooltip("每次获得的层数")]
    private int layersPerTick = 2;
    [SerializeField, Min(.05f), Tooltip("每层坚毅持续秒数")]
    private float layerDuration = 3f;

    private CharacterHealth health;
    private GameObjectProperty prop;
    private ResoluteBuff source;
    private const int EnableBelowHpPercent = 70;
    private float nextTick;
    private bool granting;

    private void Awake()
    {
        health = GetComponent<CharacterHealth>();
        prop = GetComponent<GameObjectProperty>();
        source = gameObject.AddComponent<ResoluteBuff>();
    }

    private void OnEnable()
    {
        granting = false;
        nextTick = 0f;
    }

    private void Update()
    {
        bool belowThreshold = !prop.isDead &&
            (long)prop.currentHp * 100 < (long)prop.maxHp * EnableBelowHpPercent;
        if (!belowThreshold)
        {
            if (granting) StopGranting();
            return;
        }

        float now = Time.time;
        if (!granting)
        {
            granting = true;
            nextTick = now;
        }
        if (now < nextTick) return;

        float period = Mathf.Max(.05f, interval);
        nextTick += (1f + Mathf.Floor((now - nextTick) / period)) * period;
        source.SetDuration(Mathf.Max(.05f, layerDuration));
        for (int i = 0; i < layersPerTick; i++)
            health.ApplyBuff(source);
    }

    private void OnDisable() => StopGranting();

    private void StopGranting()
    {
        granting = false;
        if (source) source.ClearFrom(prop);
    }

    private void OnDestroy()
    {
        if (source) Destroy(source);
    }
}
