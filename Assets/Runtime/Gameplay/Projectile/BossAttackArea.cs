using UnityEngine;

/// <summary>让定点攻击的伤害区覆盖 Boss 在开火时使用的网格射程。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class BossAttackArea : MonoBehaviour
{
    private BoxCollider2D hitbox;
    private Vector2 defaultOffset;
    private Vector2 defaultSize;

    private void Awake()
    {
        hitbox = GetComponent<BoxCollider2D>();
        defaultOffset = hitbox.offset;
        defaultSize = hitbox.size;
    }

    internal void FitToAttackCells(Vector2Int min, Vector2Int max)
    {
        if (min.x > max.x || min.y > max.y)
            return;

        // 射程包含最远那一格。发射点定位特效，碰撞框定位到地面射程。
        float depth = transform.position.z;
        Vector3 localMin = transform.InverseTransformPoint(new Vector3(min.x, min.y, depth));
        Vector3 localMax = transform.InverseTransformPoint(new Vector3(max.x + 1f, max.y + 1f, depth));
        hitbox.offset = (localMin + localMax) * .5f;
        hitbox.size = new Vector2(Mathf.Abs(localMax.x - localMin.x), Mathf.Abs(localMax.y - localMin.y));
    }

    private void OnDisable()
    {
        hitbox.offset = defaultOffset;
        hitbox.size = defaultSize;
    }
}
