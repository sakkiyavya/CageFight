using UnityEngine;

public class FindPath : BehaviourBase
{
    private GameObject lastTarget;
    private bool usesBossAim;
    private CharacterBase body;
    private float nextPathReview;

    private void OnEnable()
    {
        lastTarget = null;
        nextPathReview = 0f;
    }

    public override void Init(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        var ai = self.GetComponent<CharacterAI>();
        body = self.GetComponent<CharacterBase>();
        usesBossAim = ai && ai.Behaviours != null && ai.Behaviours.Exists(behaviour => behaviour is BossAttackBehaviour);
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (lastTarget != prop.target)
        {
            lastTarget = prop.target;
            prop.path.Clear();
            prop.currentPathSession = null;
            nextPathReview = 0f;
        }
        if (!prop.target || !MapCells.Instance || prop.RootSpell) return false;

        Vector2Int start = Vector2Int.FloorToInt(self.transform.position);
        Vector3 targetPosition = prop.target.transform.position;
        Vector2Int targetCell = Vector2Int.FloorToInt(targetPosition);
        RectInt targetCells = prop.target.TryGetComponent(out GameObjectProperty targetProp)
            ? CharacterBase.OccupiedCells(targetProp) : new RectInt(targetCell, Vector2Int.one);
        Vector2Int range = prop.atkRange;
        Vector2Int footprint = prop.occupySpace;

        if (prop.path.Count > 0)
        {
            Vector2Int last = prop.path[prop.path.Count - 1];
            if (Time.time < nextPathReview || IsAttackPosition(last, footprint, range, targetCells, targetPosition.x))
                return false;
            prop.path.Clear();
        }

        if (prop.currentPathSession == null)
        {
            // 启发式用覆盖全部可攻击位置的范围，终点用与攻击一致的占地矩形。
            var extent = new Vector2Int(range.x + targetCells.width + footprint.x,
                range.y + targetCells.height + footprint.y);
            prop.currentPathSession = new AStarUtility.PathSearchSession(start, targetCell, self, prop.target, extent,
                cell => IsAttackPosition(cell, footprint, range, targetCells, targetPosition.x));
        }

        var search = prop.currentPathSession;
        search.Search(30);
        if (!search.isFinished) return true;

        prop.currentPathSession = null;
        if (search.isSuccess)
        {
            prop.path = search.resultPath;
            if (prop.path.Count == 0)
            {
                Vector2 center = new Vector2(start.x + .5f, start.y + .5f);
                if (center != (Vector2)self.transform.position &&
                    MapCells.Instance.GetMovementPenalty(start, prop, prop.target) == 0)
                    prop.path.Add(start);
            }
            nextPathReview = Time.time + .25f;
        }
        else if (search.end == targetCell)
        {
            // 固定障碍封死路径时才临时换目标。移动单位在规划中只是高代价格。
            prop.unreachableTarget = prop.target;
            prop.unreachableUntil = Time.time + .85f;
            prop.target = null;
        }

        return true;
    }

    private bool IsAttackPosition(Vector2Int cell, Vector2Int footprint, Vector2Int range,
        RectInt targetCells, float targetX)
    {
        if (range.x <= 0 || range.y <= 0) return targetCells.Contains(cell);
        Vector2 position = new Vector2(cell.x + .5f, cell.y + .5f);
        if (usesBossAim && body)
            return body.AttackCellsAt(position, footprint, range, targetX < position.x).Overlaps(targetCells);
        RectInt occupied = CharacterBase.OccupiedCells(footprint, position);
        bool faceLeft = usesBossAim ? targetX < cell.x + .5f : targetCells.xMin < occupied.xMin;
        if (body && body.AttackStartsInFront)
            return body.AttackCellsAt(position, footprint, range, faceLeft).Overlaps(targetCells);
        return CharacterBase.AttackCells(occupied.min, footprint, range, faceLeft).Overlaps(targetCells);
    }
}
