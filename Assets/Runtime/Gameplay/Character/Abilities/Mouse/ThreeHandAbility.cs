using UnityEngine;

/// <summary>三只手：每段独立掷骰，三倍攻击实际命中时偷取生命。</summary>
[RequireComponent(typeof(GameObjectProperty))]
public class ThreeHandAbility : BehaviourBase
{
    [SerializeField, Min(1f)] private float thirdStrikeMultiplier = 1.5f;
    [SerializeField, Range(0f, 1f)] private float lifeStealPercent = .30f;

    private const int TripleChanceDenominator = 9;
    private const int TripleMultiplier = 3;
    private CharacterHealth health;

    private void Awake() => health = GetComponent<CharacterHealth>();

    public override void Init(GameObject self, GameObjectProperty prop, CharacterHealth unitHealth)
    {
        if (!health) health = unitHealth;
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth unitHealth) => false;

    public void ShootRegularProjectile() => ShootStrike(1f);

    public void ShootThirdProjectile() => ShootStrike(thirdStrikeMultiplier);

    private void ShootStrike(float baseMultiplier)
    {
        if (!TryGetComponent<CharacterAI>(out var ai)) return;
        bool triple = RollTripleStrike();
        ai.ShootProjectileScaled(baseMultiplier, triple ? TripleMultiplier : 1, triple ? this : null);
    }

    private static bool RollTripleStrike() => Random.Range(0, TripleChanceDenominator) == 0;

    internal void HealFromTripleStrike(int damage)
    {
        if (health && damage > 0) health.Heal(Mathf.RoundToInt(damage * lifeStealPercent));
    }
}
