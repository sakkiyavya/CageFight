using UnityEngine;

// Only the mineral's Trauma scales with the caster's spell tier.
// Other sources continue to use their own Trauma settings.
public sealed class StrangeMineTraumaDebuff : TraumaDebuff
{
    const int ReferenceDamage = 10; // Matches this spell's prefab baseDamage.

    protected override int GetLevelBonus(GameObjectProperty casterProp) =>
        casterProp ? EngineerSpellCaster.ScaleDirectSpellDamage(casterProp.side, ReferenceDamage) - ReferenceDamage : 0;
}
