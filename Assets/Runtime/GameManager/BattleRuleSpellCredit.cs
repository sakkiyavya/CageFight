using UnityEngine;

// Some area spells deliberately use the spell object as their damage source.
// Track the casting life separately so kill credit does not alter their damage modifiers.
internal readonly struct BattleRuleSpellCredit
{
    private readonly GameObjectProperty caster;
    private readonly int version;

    internal BattleRuleSpellCredit(EngineerController owner)
    {
        caster = owner ? owner.GetComponent<GameObjectProperty>() : null;
        version = caster ? caster.SpawnVersion : 0;
    }

    internal GameObjectProperty Caster => caster && caster.SpawnVersion == version ? caster : null;

    // GameObjectPool.Releasing removes attribution before the spell instance is reused.
}
