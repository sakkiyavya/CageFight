using UnityEngine;

/// <summary>结界兽死亡时锁定后撤路线。逻辑脚点留在地面，跳跃弧线由角色绘制层表现。</summary>
internal sealed class DarkMageRetreat
{
    internal const float Duration = 2.46f;
    internal float Age { get; private set; }
    internal readonly float Direction;
    internal readonly Vector2 Start, Entry, Exit, Landing;
    private float lastTick;

    internal DarkMageRetreat(GameObjectProperty owner)
    {
        lastTick = Time.time;
        Start = owner.transform.position;
        Direction = owner.isFacingLeft ? 1f : -1f;
        Vector2 behind = Vector2.right * Direction;
        Vector2 desired = Start + behind * 10f;
        float x = MapCells.Instance ? MapCells.Instance.ClampToMap(desired, owner.occupySpace).x : desired.x;
        Landing = new Vector2(x, Start.y);
        float distance = Mathf.Abs(x - Start.x);
        Entry = Start + behind * Mathf.Min(1.94f, distance * .26f);
        Exit = Landing - behind * Mathf.Min(1.15f, distance * .17f);
    }

    internal void Advance(bool timeStopped)
    {
        float now = Time.time;
        if (!timeStopped) Age += now - lastTick;
        lastTick = now;
    }

    internal float Jump => Mathf.Clamp01((Age - .24f) / .78f);
    internal float Emergence => Mathf.Clamp01((Age - 1.18f) / .74f);
    internal bool AtExit => Age >= 1.08f;
    internal Vector2 GroundPosition => AtExit
        ? Vector2.Lerp(Exit, Landing, Mathf.SmoothStep(0, 1, Emergence))
        : Vector2.Lerp(Start, Entry, Mathf.SmoothStep(0, 1, Jump));
}
