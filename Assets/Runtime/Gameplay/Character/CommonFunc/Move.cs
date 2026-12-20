using UnityEngine;

public class Move : BehaviourBase
{
    private CharacterBase body;
    private Vector2Int blockedCell;
    private float retryBlockedStepAt;

    private void OnEnable() => retryBlockedStepAt = 0f;

    public override void Init(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        body = self.GetComponent<CharacterBase>();
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (prop.RootSpell || prop.path == null || prop.path.Count == 0) return false;

        Vector2Int next = prop.path[0];
        Vector3 position = self.transform.position;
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
        var destination = new Vector3(next.x + .5f, next.y + .5f, position.z);
        Vector3 moved = Vector3.MoveTowards(position, destination, prop.moveSpeed * Time.deltaTime);
        self.transform.position = moved;
        if (moved.x != position.x)
            prop.isFacingLeft = moved.x < position.x;

        if (prop.isRepel) return true;
        prop.ApplyFacingToScale();
        if (moved == destination)
        {
            self.transform.position = destination;
            prop.path.RemoveAt(0);
        }
        if (body) body.RefreshOccupancy();
        prop.OnMove?.Invoke();
        return true;
    }
}
