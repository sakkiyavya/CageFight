using System.Collections.Generic;
using UnityEngine;

public class FindEnemy : BehaviourBase
{
    [SerializeField] private bool excludeBuildings;
    [SerializeField] private bool onlyBuildings;
    [SerializeField] private bool preferBuildings;
    [SerializeField, Min(.5f)] private float rescanInterval = 2.5f;

    private readonly List<GameObjectProperty> engineers = new List<GameObjectProperty>();
    private float nextSearch;
    private bool hadTarget;

    private void OnEnable()
    {
        nextSearch = 0f;
        hadTarget = false;
    }

    public void SetExcludeBuildings(bool value) => excludeBuildings = value;

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        GameObjectProperty current = prop.target ? prop.target.GetComponent<GameObjectProperty>() : null;
        bool hasTarget = IsEnemy(prop, current);
        if (!hasTarget)
        {
            prop.target = null;
            if (hadTarget) nextSearch = 0f;
        }
        hadTarget = hasTarget;
        bool blockedByEnemy = prop.RecheckTargetFromObstruction;
        prop.RecheckTargetFromObstruction = false;
        if ((!blockedByEnemy && Time.time < nextSearch) || (hasTarget && prop.isAttack)) return false;

        Vector2Int position = Vector2Int.FloorToInt(self.transform.position);
        GameObjectProperty nearest = null;
        int distance = int.MaxValue;
        var map = MapCells.Instance;
        if (map)
        {
            foreach (GameObjectProperty candidate in map.RegisteredUnits)
                Consider(prop, position, candidate, ref nearest, ref distance);
        }

        engineers.Clear();
        TeamCommander.CollectHostileEngineers(prop.side, engineers);
        foreach (GameObjectProperty candidate in engineers)
            Consider(prop, position, candidate, ref nearest, ref distance);

        if (preferBuildings && !excludeBuildings)
        {
            GameObject mainBase = TeamRules.IsEnemySide(prop.side)
                ? StageObjectInstantiator.LastFriendlyMainBase
                : StageGoalTracker.LastEnemyMainBase;
            if (mainBase && mainBase.TryGetComponent(out GameObjectProperty baseProp))
                Consider(prop, position, baseProp, ref nearest, ref distance);
        }

        int switchMargin = blockedByEnemy ? 0 : 5;
        if (nearest && (!hasTarget || TargetPriority(nearest) > TargetPriority(current) ||
            (TargetPriority(nearest) == TargetPriority(current) && distance + switchMargin < DistanceTo(position, current))))
            prop.target = nearest.gameObject;

        if (!prop.target)
        {
            var marchBase = TeamRules.IsEnemySide(prop.side)
                ? StageObjectInstantiator.LastFriendlyMainBase
                : StageGoalTracker.LastEnemyMainBase;
            if (marchBase && marchBase.TryGetComponent(out GameObjectProperty baseProp) && IsEnemy(prop, baseProp))
                prop.target = marchBase;
        }

        // 无可用目标时短间隔重试，错开同批单位的重新索敌。
        hadTarget = prop.target;
        nextSearch = Time.time + (hadTarget ? rescanInterval : .15f + (self.GetInstanceID() & 7) * .02f);
        return false;
    }

    private void Consider(GameObjectProperty self, Vector2Int position, GameObjectProperty candidate,
        ref GameObjectProperty nearest, ref int distance)
    {
        if (!IsEnemy(self, candidate) || (excludeBuildings && (candidate.objectType & GameObjectType.Building) != 0))
            return;

        int candidateDistance = DistanceTo(position, candidate);
        if (nearest)
        {
            int priority = TargetPriority(candidate);
            int bestPriority = TargetPriority(nearest);
            if (priority < bestPriority || (priority == bestPriority && candidateDistance >= distance))
                return;
        }
        nearest = candidate;
        distance = candidateDistance;
    }

    private int TargetPriority(GameObjectProperty target) =>
        preferBuildings && !excludeBuildings && (target.objectType & GameObjectType.Building) != 0 ? 1 : 0;

    private bool IsEnemy(GameObjectProperty self, GameObjectProperty other)
    {
        return other && other.isActiveAndEnabled && !other.isDead && !other.isUntargetable &&
               (!onlyBuildings || (other.objectType & GameObjectType.Building) != 0) &&
               !TeamRules.IsSameAlliance(self.side, other.side) &&
               (self.unreachableTarget != other.gameObject || Time.time >= self.unreachableUntil);
    }

    private static int DistanceTo(Vector2Int position, GameObjectProperty target)
    {
        RectInt cells = CharacterBase.OccupiedCells(target);
        int dx = Mathf.Max(0, Mathf.Max(cells.xMin - position.x, position.x - cells.xMax + 1));
        int dy = Mathf.Max(0, Mathf.Max(cells.yMin - position.y, position.y - cells.yMax + 1));
        return dx + dy;
    }
}
