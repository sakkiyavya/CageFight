using UnityEngine;

/// <summary>使用战场原有寻路，允许融合怪在任一继承招式可触及目标时停步。</summary>
[RequireComponent(typeof(CageEnvoyFusion)), DisallowMultipleComponent]
public sealed class CageEnvoyFusionPursuit : BehaviourBase
{
    private CageEnvoyFusion _fusion;
    private GameObject _lastTarget;

    private void Awake() => _fusion = GetComponent<CageEnvoyFusion>();
    private void OnEnable() => _lastTarget = null;

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (_lastTarget != prop.target)
        {
            _lastTarget = prop.target;
            prop.path.Clear();
            prop.currentPathSession = null;
        }
        if (!prop.target || !MapCells.Instance || prop.RootSpell) return false;
        if (!prop.target.TryGetComponent(out GameObjectProperty target)) return false;

        Vector2 targetPosition = target.transform.position;
        RectInt targetCells = CharacterBase.OccupiedCells(target);
        Vector2Int start = Vector2Int.FloorToInt(self.transform.position);
        Vector2Int goal = Vector2Int.FloorToInt(targetPosition);
        if (prop.path.Count > 0)
        {
            if (CanEndAt(prop.path[prop.path.Count - 1], targetCells, targetPosition.x)) return false;
            prop.path.Clear();
        }
        if (prop.currentPathSession == null)
        {
            Vector2Int extent = prop.atkRange + targetCells.size + prop.occupySpace;
            prop.currentPathSession = new AStarUtility.PathSearchSession(start, goal, self, prop.target, extent,
                cell => CanEndAt(cell, targetCells, targetPosition.x));
        }

        var search = prop.currentPathSession;
        search.Search(30);
        if (!search.isFinished) return true;
        prop.currentPathSession = null;
        if (search.isSuccess)
        {
            prop.path = search.resultPath;
            if (prop.path.Count == 0 && MapCells.Instance.GetMovementPenalty(start, prop, prop.target) == 0)
                prop.path.Add(start);
        }
        else if (search.end == goal)
        {
            prop.unreachableTarget = prop.target;
            prop.unreachableUntil = Time.time + .85f;
            prop.target = null;
        }
        return true;
    }

    private bool CanEndAt(Vector2Int cell, RectInt target, float targetX) =>
        _fusion.CanAttackFrom(new Vector2(cell.x + .5f, cell.y + .5f), target, targetX);
}
