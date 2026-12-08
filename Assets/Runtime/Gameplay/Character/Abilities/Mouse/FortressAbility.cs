using UnityEngine;

/// <summary>堡垒车体接触敌人时造成少量伤害；每台堡垒共享一次碰撞冷却。</summary>
[RequireComponent(typeof(GameObjectProperty))]
public class FortressAbility : BehaviourBase
{
    [Header("碰撞伤害")]
    [SerializeField, Range(0f, 1f)] private float collisionDamagePercent = .01f;
    [SerializeField, Min(.01f)] private float collisionInterval = .4f;
    [SerializeField, Min(0f)] private float collisionRepel = 2f;

    private GameObjectProperty _prop;
    private float _nextCollisionTime;

    private void Awake() => _prop = GetComponent<GameObjectProperty>();
    private void OnEnable() => _nextCollisionTime = 0f;

    private void OnTriggerEnter2D(Collider2D collision) => TryRam(collision);
    private void OnTriggerStay2D(Collider2D collision) => TryRam(collision);

    private void TryRam(Collider2D collision)
    {
        if (!isActiveAndEnabled || !_prop || _prop.isDead || Time.time < _nextCollisionTime)
            return;

        var target = collision.GetComponentInParent<GameObjectProperty>();
        if (!target || target.isDead || target.isUntargetable || TeamRules.IsSameAlliance(_prop.side, target.side))
            return;

        var unit = target.GetComponent<CharacterHealth>();
        var building = target.GetComponent<BuildingHealth>();
        if ((!unit && !building) || (unit && unit.IsReforming))
            return;

        _nextCollisionTime = Time.time + collisionInterval;
        float dx = target.transform.position.x - transform.position.x;

        Damage impact = Damage.DefaultDamage;
        impact.side = _prop.side;
        impact.source = gameObject;
        impact.target = target.gameObject;
        impact.initialDamage = Mathf.Max(1, Mathf.RoundToInt(_prop.maxHp * collisionDamagePercent));
        impact.collideDir = Mathf.Abs(dx) < .001f ? (_prop.isFacingLeft ? -1 : 1) : (dx < 0f ? -1 : 1);
        impact.repel = unit ? collisionRepel : 0f;
        if (unit) unit.OnCollide(impact);
        else building.OnCollide(impact);
    }
}
