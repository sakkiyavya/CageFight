using UnityEngine;

public class FindPath : BehaviourBase
{
    private GameObject lastTarget;
    private bool usesBossAim;
    private bool continuousSteps;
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
        continuousSteps = self.TryGetComponent<BellCatEncounter>(out _);
        usesBossAim = ai && ai.Behaviours != null &&
            ai.Behaviours.Exists(behaviour => behaviour is BossAttackBehaviour || behaviour is BellCatEncounter);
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

        if (prop.path.Count > 0 && prop.currentPathSession == null)
        {
            Vector2Int last = prop.path[prop.path.Count - 1];
            if (Time.time < nextPathReview || IsAttackPosition(last, footprint, range, targetCells, targetPosition.x))
                return false;
            // 目标迎面走来时，原路径的中途常已有合适的出手格。截掉多余的尾段，
            // 避免反复清空仍然可走的路径，等待新的分帧搜索。每一步仍由 Move 检查通行。
            if (continuousSteps)
            {
                for (int i = prop.path.Count - 2; i >= 0; --i)
                {
                    if (!IsAttackPosition(prop.path[i], footprint, range, targetCells, targetPosition.x)) continue;
                    prop.path.RemoveRange(i + 1, prop.path.Count - i - 1);
                    nextPathReview = Time.time + .25f;
                    return false;
                }
            }

            // 目标走远或横移时，保留仍在接近目标的前两格，在移动期间从衔接点继续分帧寻路。
            // 如果下一格已堵塞，Move 会同时取消路径和搜索会话。
            int keep = 0;
            if (continuousSteps)
            {
                float distance = ((Vector2)(targetPosition - self.transform.position)).sqrMagnitude;
                while (keep < prop.path.Count && keep < 2)
                {
                    Vector2Int cell = prop.path[keep];
                    float next = ((Vector2)targetPosition - ((Vector2)cell + Vector2.one * .5f)).sqrMagnitude;
                    if (next >= distance) break;
                    distance = next;
                    start = cell;
                    keep++;
                }
            }
            prop.path.RemoveRange(keep, prop.path.Count - keep);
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
        if (!search.isFinished) return prop.path.Count == 0;

        prop.currentPathSession = null;
        if (search.isSuccess)
        {
            if (prop.path.Count > 0) prop.path.AddRange(search.resultPath);
            else prop.path = search.resultPath;
            if (prop.path.Count == 0)
            {
                Vector2 center = new Vector2(start.x + .5f, start.y + .5f);
                if (center != (Vector2)self.transform.position &&
                    MapCells.Instance.GetMovementPenalty(start, prop, prop.target) == 0)
                    prop.path.Add(start);
            }
            nextPathReview = Time.time + .25f;
            // 路径已就绪，三更本帧即可交给 Move，追逐移动目标时不用每次重新寻路都停一步。
            if (continuousSteps && prop.path.Count > 0) return false;
        }
        else if (search.end == targetCell)
        {
            prop.path.Clear();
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
