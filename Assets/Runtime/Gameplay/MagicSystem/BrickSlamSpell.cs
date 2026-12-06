using UnityEngine;

[RequireComponent(typeof(BrickSlamVisual))]
public sealed class BrickSlamSpell : GroundImpactSpell
{
    public override void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        GetComponent<BrickSlamVisual>().SetThrow(definition.AimOrigin(engineer), definition.ArcHeight);
        base.Initialize(engineer, definition, target);
    }
}
