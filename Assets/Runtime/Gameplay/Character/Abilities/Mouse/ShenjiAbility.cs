using UnityEngine;

[RequireComponent(typeof(CharacterHealth), typeof(TransientAshBuff))]
public sealed class ShenjiAbility : BehaviourBase
{
    private GameObjectProperty owner;
    private CharacterHealth health;
    private TransientAshBuff ash;

    private void Awake()
    {
        owner = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
        ash = GetComponent<TransientAshBuff>();
    }

    private void OnEnable() => owner.OnAtt += GrantAsh;
    private void OnDisable() => owner.OnAtt -= GrantAsh;
    private void GrantAsh() => health.ApplyBuff(ash);
}
