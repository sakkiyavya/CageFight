using UnityEngine;

/// <summary>
/// 关卡解锁规则的唯一入口。普通模式逐关推进；大师模式只依赖同编号普通关卡是否通关。
/// </summary>
public static class StageProgression
{
    public static bool IsNormalUnlocked(UserGlobalInfo info, int stageId)
    {
        if (stageId < 1)
            return false;

        if (stageId == 1)
            return true;

        return info != null &&
            ((uint)stageId <= info.UnlockedStage || info.IsStageCleared(stageId - 1, false));
    }

    public static bool IsMasterUnlocked(UserGlobalInfo info, int stageId)
    {
        return stageId >= 1 && info != null && info.IsStageCleared(stageId, false);
    }

    public static bool CanEnter(UserGlobalInfo info, int stageId, bool masterMode)
    {
        return masterMode
            ? IsMasterUnlocked(info, stageId)
            : IsNormalUnlocked(info, stageId);
    }

    /// <summary>
    /// 记录胜利并推进进度。大师胜利不影响其他大师关卡；普通胜利只开放下一普通关。
    /// </summary>
    public static bool RecordVictory(UserGlobalInfo info, int stageId, bool masterMode)
    {
        if (info == null || stageId < 1)
            return false;

        if (masterMode)
        {
            if (!IsMasterUnlocked(info, stageId))
            {
                Debug.LogWarning($"[StageProgression] 普通模式第 {stageId} 关尚未通关，不能记录对应大师模式胜利。");
                return false;
            }

            return info.MarkStageCleared(stageId, true);
        }

        bool changed = info.MarkStageCleared(stageId, false);
        uint nextStage = (uint)stageId + 1u;
        changed |= info.SetUnlockedStage(System.Math.Max(info.UnlockedStage, nextStage));
        return changed;
    }
}
