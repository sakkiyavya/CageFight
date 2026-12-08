using System.Collections;
using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(CharacterHealth))]
public sealed class InnateNightmarePower : PhantomNightmareBuff
{
    [SerializeField, Min(1)] private int startingLayers = 4;
    CharacterHealth health;
    GameObjectProperty unit;
    bool granted;
    float healRemainder;

    public override float buffSustainTime => float.PositiveInfinity;

    void Awake()
    {
        health = GetComponent<CharacterHealth>();
        unit = GetComponent<GameObjectProperty>();
    }

    void OnEnable()
    {
        granted = false;
        healRemainder = 0f;
        StartCoroutine(GrantAfterSpawn());
    }

    IEnumerator GrantAfterSpawn()
    {
        // Training and stage spawns assign the side and magic levels after activating the unit.
        yield return null;
        Grant();
    }

    internal void Grant()
    {
        if (granted || unit.isDead) return;
        granted = true;
        for (int i = 0; i < startingLayers; i++) health.ApplyBuff(this);
    }

    internal void HealFromDamage(int damage)
    {
        Grant();
        if (damage <= 0 || unit.isDead || health.HP >= unit.maxHp) return;
        float total = damage * unit.suckBlood + healRemainder;
        int heal = Mathf.FloorToInt(total);
        healRemainder = total - heal;
        if (heal > 0) health.Heal(heal);
    }
}
