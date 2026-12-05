using UnityEngine;

public class Attack : BehaviourBase
{
    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (prop.isAttack)
        {
            if (prop.target) FaceTarget(prop, prop.target.transform.position.x);
            return true;
        }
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
        bool rangeToLeft = targetCells.xMin == ownCells.xMin ? prop.isFacingLeft : targetCells.xMin < ownCells.xMin;
        RectInt range = CharacterBase.AttackCells(ownCells.min, prop.occupySpace, prop.atkRange, rangeToLeft);
        if (!range.Overlaps(targetCells)) return false;

        FaceTarget(prop, target.transform.position.x);
        prop.atkRangeMin = range.min;
        prop.atkRangeMax = range.max - Vector2Int.one;
        prop.isAttack = true;
        return true;
    }

    private static void FaceTarget(GameObjectProperty prop, float targetX)
    {
        float offset = targetX - prop.transform.position.x;
        // Occupied cells decide reach. Foot positions decide facing, including two opponents in the same cell.
        if (Mathf.Abs(offset) < .01f || prop.isFacingLeft == (offset < 0f)) return;
        prop.isFacingLeft = offset < 0f;
        prop.ApplyFacingToScale();
    }
}
