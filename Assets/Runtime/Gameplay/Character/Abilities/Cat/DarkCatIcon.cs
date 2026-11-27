using UnityEngine;

public class DarkCatIcon : MonoBehaviour
{
    private Transform destination;
    private GameObjectProperty owner;
    private int ownerVersion;
    private CatProjectileVisual visual;
    private Vector3 origin, originalScale;
    private float started, duration;

    private void Awake()
    {
        originalScale = transform.localScale;
        visual = GetComponent<CatProjectileVisual>();
    }

    public void Play(Transform target, GameObjectProperty caster, float time)
    {
        destination = target;
        owner = caster;
        ownerVersion = caster.SpawnVersion;
        origin = transform.position;
        Vector3 toward = target.position - origin;
        if (toward.sqrMagnitude > .0001f) transform.right = toward;
        duration = Mathf.Max(.01f, time);
        started = Time.time;
        visual?.Begin();
    }

    private void Update()
    {
        if (!destination || !owner || !owner.isActiveAndEnabled || owner.SpawnVersion != ownerVersion)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }

        float progress = Mathf.Clamp01((Time.time - started) / duration);
        Vector3 end = destination.position;
        transform.position = Vector3.Lerp(origin, end, progress) +
            Vector3.up * (.44f * Mathf.Sin(progress * Mathf.PI));
        if (visual) visual.SetRemaining(1f - progress);
        else transform.localScale = originalScale * (1f - progress);

        if (progress >= 1f) GameObjectPool.Instance.Release(gameObject);
    }

    private void OnDisable()
    {
        destination = null;
        owner = null;
        transform.localScale = originalScale;
    }
}
