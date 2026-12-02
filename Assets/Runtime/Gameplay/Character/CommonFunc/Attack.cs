using UnityEngine;

public class Attack : BehaviourBase
{
    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (prop.isAttack) return true;
        if (!prop.target || prop.atkRange.x <= 0 || prop.atkRange.y <= 0) return false;
        if (!prop.target.TryGetComponent(out GameObjectProperty target) || !target.isActiveAndEnabled ||
            target.isDead || target.isUntargetable || TeamRules.IsSameAlliance(prop.side, target.side))
        {
            prop.target = null;
            return false;
        }

        var targetHealth = target.GetComponent<CharacterHealth>();
        var buildingHealth = target.GetComponent<BuildingHealth>();
        if ((!targetHealth && !buildingHealth && !target.GetComponent<EngineerController>()) ||
            (targetHealth && targetHealth.IsDead()) || (buildingHealth && buildingHealth.IsDead()))
        {
            prop.target = null;
            return false;
        }

        RectInt ownCells = CharacterBase.OccupiedCells(prop);
        RectInt targetCells = CharacterBase.OccupiedCells(target);
        bool faceLeft = targetCells.xMin == ownCells.xMin ? prop.isFacingLeft : targetCells.xMin < ownCells.xMin;
        RectInt range = CharacterBase.AttackCells(ownCells.min, prop.occupySpace, prop.atkRange, faceLeft);
        if (!range.Overlaps(targetCells)) return false;

        if (prop.isFacingLeft != faceLeft)
        {
            prop.isFacingLeft = faceLeft;
            prop.ApplyFacingToScale();
        }

        prop.atkRangeMin = range.min;
        prop.atkRangeMax = range.max - Vector2Int.one;
        prop.isAttack = true;
        return true;
    }
}
