using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 指挥官共享全军扫描缓存：每个 <see cref="TeamCommander.TickInterval"/> 周期最多做一次全图
/// 占格收集与 GetComponent，多支敌方队伍在同一周期内复用同一份结果，避免各队重复全图扫描。
/// </summary>
public static class TeamArmyScan
{
    /// <summary>单个在场实体条目：缓存 GameObjectProperty 引用，消费方按 side / 坐标自行筛选。</summary>
    public struct UnitEntry
    {
        public GameObjectProperty prop;
    }

    private static readonly List<UnitEntry> _entries = new List<UnitEntry>();
    private static float _lastScanTime = float.NegativeInfinity;   // 上次实际扫描的游戏时间。
    private static int _scanFrame = -1;                            // 上次扫描所在帧，同帧内重复请求直接复用。

    /// <summary>本扫描周期内收集到的全部有效实体（不含死亡/不可选中对象）。</summary>
    public static IReadOnlyList<UnitEntry> Entries => _entries;

    /// <summary>
    /// 确保缓存新鲜：同帧调用直接复用；距上次扫描不足 <paramref name="interval"/> 秒时也直接复用，
    /// 超过周期（或首次调用）才重新遍历全图。调用方拿到的是本周期内的快照，时效与 0.5 秒决策间隔一致。
    /// </summary>
    /// <param name="interval">扫描周期（秒），与指挥官决策间隔一致即可。</param>
    public static void EnsureFresh(float interval)
    {
        if (Time.frameCount == _scanFrame)
            return;                       // 同帧已有别的指挥官刷过，直接复用。

        if (Time.time - _lastScanTime < interval)
            return;                       // 周期内复用同一份快照。

        _scanFrame = Time.frameCount;
        _lastScanTime = Time.time;

        _entries.Clear();
        MapCells map = MapCells.Instance;
        if (map == null)
            return;

        var units = new HashSet<GameObject>();
        map.CollectOccupiersInBounds(Vector2Int.zero, new Vector2Int(map.width - 1, map.height - 1), units);
        foreach (var unit in units)
        {
            if (unit == null || !unit.activeInHierarchy)
                continue;

            GameObjectProperty prop = unit.GetComponent<GameObjectProperty>();
            if (prop == null || prop.isDead || prop.isUntargetable)
                continue;

            _entries.Add(new UnitEntry { prop = prop });
        }
    }
}
