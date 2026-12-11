using UnityEngine;

/// <summary>
/// 关卡解锁规则的唯一入口。普通模式逐关推进；大师模式只依赖同编号普通关卡是否通关。
/// </summary>
public static class StageProgression
{
    // 第二章使用独立的关卡编号段；旧存档的 unlockedStage 始终表示鼠族进度。
    public const int CatChapter = 2;
    public const int CityChapter = 3;
    public const int FirstCatStage = 1001;
    public const int FirstCityStage = 2001;
    public const int CatUnlockStage = 15;
    const int LastMouseStage = 35;
    const int LastCatStage = FirstCatStage + 29;

    public static bool IsCatCampaignOpen(UserGlobalInfo info)
    {
        return info != null && (info.IsStageCleared(CatUnlockStage, false) || info.UnlockedStage > CatUnlockStage);
    }

    public static bool IsChapterIncluded(int chapter) =>
        chapter <= StageChapterSettings.Load().chapterCount ||
        (chapter == CityChapter && LocalContentPreview.Active);

    public static bool IsReleaseFinalStage(int stageId) => stageId == LastCatStage && !IsChapterIncluded(CityChapter);

    public static bool IsChapterOpen(UserGlobalInfo info, int chapter) => IsChapterIncluded(chapter) && (chapter switch
    {
        CatChapter => IsCatCampaignOpen(info),
        CityChapter => info != null && AllCleared(info, 1, LastMouseStage) &&
            AllCleared(info, FirstCatStage, LastCatStage),
        _ => true
    });

    static bool AllCleared(UserGlobalInfo info, int first, int last)
    {
        for (int stage = first; stage <= last; stage++)
            if (IsPlayableStage(stage) && !info.IsStageCleared(stage, false))
                return false;
        return true;
    }

    public static bool IsCatStage(int stageId) => stageId >= FirstCatStage && stageId <= LastCatStage;
    public static bool IsCityStage(int stageId) => stageId >= FirstCityStage && stageId < 3000;

    public static bool IsLocalTestStage(int stageId) => stageId >= 880 && !IsCatStage(stageId) && !IsCityStage(stageId);

    // Boss 装配时在这里移除对应的预留编号，恢复前后关的顺序。
    static bool IsReservedBoss(int stageId) =>
        stageId == FirstCatStage + 6 || stageId == FirstCatStage + 13 ||
        stageId == FirstCatStage + 20 || stageId == FirstCatStage + 27;

    public static bool IsPlayableStage(int stageId) => stageId > 0 && !IsReservedBoss(stageId)
        && (!IsCityStage(stageId) || IsChapterIncluded(CityChapter));

    public static int NextPlayableStageId(int stageId)
    {
        if (stageId == LastMouseStage) return FirstCatStage;
        if (stageId == LastCatStage) return IsReleaseFinalStage(stageId) ? 0 : FirstCityStage;
        int next = stageId + 1;
        return IsReservedBoss(next) ? next + 1 : next;
    }

    public static bool IsNormalUnlocked(UserGlobalInfo info, int stageId)
    {
        if (!IsPlayableStage(stageId))
            return false;

        if (stageId == 1)
            return true;

        if (IsCatStage(stageId))
            return IsCatCampaignOpen(info) && (stageId == FirstCatStage ||
                info.IsStageCleared(IsReservedBoss(stageId - 1) ? stageId - 2 : stageId - 1, false) ||
                info.IsStageCleared(stageId, false));

        if (IsCityStage(stageId))
            return IsChapterOpen(info, CityChapter) && (stageId == FirstCityStage ||
                info.IsStageCleared(stageId - 1, false) || info.IsStageCleared(stageId, false));

        return info != null &&
            ((uint)stageId <= info.UnlockedStage || info.IsStageCleared(stageId - 1, false));
    }

    public static bool IsMasterUnlocked(UserGlobalInfo info, int stageId)
    {
        int chapter = IsCityStage(stageId) ? CityChapter : IsCatStage(stageId) ? CatChapter : 1;
        return IsPlayableStage(stageId) && info != null && IsChapterOpen(info, chapter) &&
            info.IsStageCleared(stageId, false);
    }

    public static bool CanEnter(UserGlobalInfo info, int stageId, bool masterMode)
    {
        if (LocalContentPreview.Active) return IsPlayableStage(stageId);
        return masterMode
            ? IsMasterUnlocked(info, stageId)
            : IsNormalUnlocked(info, stageId);
    }

    /// <summary>
    /// 记录胜利并推进进度。大师胜利不影响其他大师关卡；普通胜利只开放下一普通关。
    /// </summary>
    public static bool RecordVictory(UserGlobalInfo info, int stageId, bool masterMode)
    {
        if (info == null || !IsPlayableStage(stageId))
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

        if (IsCatStage(stageId) || IsCityStage(stageId))
            return IsNormalUnlocked(info, stageId) && info.MarkStageCleared(stageId, false);

        bool changed = info.MarkStageCleared(stageId, false);
        uint nextStage = (uint)stageId + 1u;
        changed |= info.SetUnlockedStage(System.Math.Max(info.UnlockedStage, nextStage));
        return changed;
    }
}
