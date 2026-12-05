using UnityEngine;

/// <summary>Three interleaved paths converge on the live target while the base director handles interception.</summary>
public sealed class DarkMageSpiralBolt : ProjectileDirector
{
    private GameObjectProperty targetUnit;
    private Collider2D aimCollider;
    private int targetSpawn;
    private float startPhase, age;
    private Vector2 center;

    protected override void OnEnable()
    {
        base.OnEnable();
        targetUnit = null;
        aimCollider = null;
    }

    internal void Launch(GameObject target, int volley)
    {
        targetUnit = target ? target.GetComponent<GameObjectProperty>() : null;
        aimCollider = target ? target.GetComponent<Collider2D>() : null;
        targetSpawn = targetUnit ? targetUnit.SpawnVersion : 0;
        center = transform.position;
        startPhase = volley * (2f * Mathf.PI / 3f);
        age = 0f;
    }

    protected override Vector3 FlightStep(Vector3 from, ref Vector3 direction, float step)
    {
        if (!targetUnit || !targetUnit.isActiveAndEnabled || targetUnit.isDead || targetUnit.isUntargetable ||
            targetUnit.SpawnVersion != targetSpawn)
            return from + direction * step;

        Vector2 aim = aimCollider && aimCollider.enabled ? aimCollider.bounds.center : targetUnit.transform.position;
        Vector2 delta = aim - center;
        Vector2 forward = delta.normalized;
        float remaining = Mathf.Max(0f, delta.magnitude - step);
        center = Vector2.MoveTowards(center, aim, step);
        age += Time.deltaTime;
        float radius = .85f * Mathf.Clamp01(age / .065f) * Mathf.Clamp01(remaining / 2.4f);
        float phase = startPhase + age * (2f * Mathf.PI * 2.4f);
        Vector2 offset = Vector2.Perpendicular(forward) * Mathf.Sin(phase) + forward * (.28f * Mathf.Cos(phase));
        Vector3 next = new Vector3(center.x + radius * offset.x, center.y + radius * offset.y, from.z);
        if ((next - from).sqrMagnitude > .000001f)
        {
            direction = (next - from).normalized;
            transform.right = direction;
        }
        return next;
    }
}
