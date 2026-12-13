using UnityEngine;

public class Move : BehaviourBase
{
    private CharacterBase body;
    private bool continuousSteps;
    private Vector2Int blockedCell;
    private float retryBlockedStepAt;

    private void OnEnable() => retryBlockedStepAt = 0f;

    public override void Init(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        body = self.GetComponent<CharacterBase>();
        continuousSteps = self.TryGetComponent<BellCatEncounter>(out _);
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (prop.RootSpell || prop.path == null || prop.path.Count == 0) return false;

        Vector3 start = self.transform.position;
        Vector3 position = start;
        float remaining = prop.moveSpeed * Time.deltaTime;
        // 三更按实际路程采样步态。跨过格心时继续走完本帧剩余路程，每格仍检查阻挡。
        do
        {
            Vector2Int next = prop.path[0];
            if (!CanEnter(self, prop, position, next))
            {
                if (position == start) return false;
                break;
            }

            var destination = new Vector3(next.x + .5f, next.y + .5f, position.z);
            Vector3 moved = Vector3.MoveTowards(position, destination, remaining);
            if (prop.isRepel)
            {
                self.transform.position = moved;
                if (moved.x != start.x) prop.isFacingLeft = moved.x < start.x;
                return true;
            }
            if (moved != destination && (!continuousSteps || (moved - destination).sqrMagnitude > 1e-8f))
            {
                position = moved;
                break;
            }
            if (continuousSteps) remaining -= Vector3.Distance(position, destination);
            position = destination;
            prop.path.RemoveAt(0);
        }
        while (continuousSteps && remaining > .0001f && prop.path.Count > 0);

        self.transform.position = position;
        if (position.x != start.x) prop.isFacingLeft = position.x < start.x;
        prop.ApplyFacingToScale();
        if (body) body.RefreshOccupancy();
        prop.OnMove?.Invoke();
        return true;
    }

    private bool CanEnter(GameObject self, GameObjectProperty prop, Vector3 position, Vector2Int next)
    {
        var grid = MapCells.Instance;
        if (grid)
        {
            int penalty = grid.GetMovementPenalty(next, prop, prop.target);
            bool enemyCrowd = penalty < 0 &&
                grid.GetMovementPenalty(next, prop, prop.target, planning: true) > 0;
            bool allyCrowd = penalty > 0 &&
                grid.GetMovementPenalty(Vector2Int.FloorToInt(position), prop, prop.target) <= penalty;
            if (enemyCrowd || allyCrowd)
            {
                if (retryBlockedStepAt <= 0f || blockedCell != next)
                {
                    blockedCell = next;
                    retryBlockedStepAt = Time.time + .18f + (self.GetInstanceID() & 7) * .02f;
                }
                if (Time.time < retryBlockedStepAt) return false;
                prop.RecheckTargetFromObstruction = enemyCrowd;
                penalty = -1;
            }
            if (penalty < 0)
            {
                prop.path.Clear();
                prop.currentPathSession = null;
                retryBlockedStepAt = 0f;
                return false;
            }
        }

        retryBlockedStepAt = 0f;
        return true;
    }
}
