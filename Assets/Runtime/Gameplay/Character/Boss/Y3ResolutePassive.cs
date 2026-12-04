using UnityEngine;

/// <summary>Y-3 每隔一段战斗时间获得一批独立计时的坚毅层。</summary>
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
    private float nextTick;

    private void Awake()
    {
        health = GetComponent<CharacterHealth>();
        prop = GetComponent<GameObjectProperty>();
        source = gameObject.AddComponent<ResoluteBuff>();
    }

    private void OnEnable() => nextTick = Time.time + Mathf.Max(.05f, interval);

    private void Update()
    {
        float now = Time.time;
        if (prop.isDead || now < nextTick) return;

        float period = Mathf.Max(.05f, interval);
        nextTick += (1f + Mathf.Floor((now - nextTick) / period)) * period;
        source.SetDuration(Mathf.Max(.05f, layerDuration));
        for (int i = 0; i < layersPerTick; i++)
            health.ApplyBuff(source);
    }

    private void OnDisable()
    {
        if (source) source.ClearFrom(prop);
    }

    private void OnDestroy()
    {
        if (source) Destroy(source);
    }
}
