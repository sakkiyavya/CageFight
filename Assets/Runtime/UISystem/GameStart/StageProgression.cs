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

    // 只覆盖两章正式关卡。调试关、预留章节和两章各自的前四关沿用基础强度。
    internal static bool HasCampaignDamageBonus(StageConfig stage) => stage &&
        ((stage.chapterId == 1 && stage.stageId >= 5 && stage.stageId <= LastMouseStage) ||
         (stage.chapterId == CatChapter && stage.stageId >= FirstCatStage + 4 && stage.stageId <= LastCatStage));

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
        {
            // 已打过第三章的旧存档可能跳过这些原预留关。保留入口，不代领首通奖励。
            if ((stage == FirstCatStage + 6 || stage == FirstCatStage + 13 ||
                 stage == FirstCatStage + 20 || stage == FirstCatStage + 27) &&
                info.IsStageCleared(FirstCityStage, false))
                continue;
            if (IsPlayableStage(stage) && !info.IsStageCleared(stage, false))
                return false;
        }
        return true;
    }

    public static bool IsCatStage(int stageId) => stageId >= FirstCatStage && stageId <= LastCatStage;
    public static bool IsCityStage(int stageId) => stageId >= FirstCityStage && stageId < 3000;

    public static bool IsLocalTestStage(int stageId) => stageId >= 880 && !IsCatStage(stageId) && !IsCityStage(stageId);

    public static bool IsPlayableStage(int stageId) => stageId > 0 &&
        (!IsCityStage(stageId) || IsChapterIncluded(CityChapter));

    public static int NextPlayableStageId(int stageId)
    {
        if (stageId == LastMouseStage) return FirstCatStage;
        if (stageId == LastCatStage) return IsReleaseFinalStage(stageId) ? 0 : FirstCityStage;
        return stageId + 1;
    }

    public static bool IsNormalUnlocked(UserGlobalInfo info, int stageId)
    {
        if (!IsPlayableStage(stageId))
            return false;

        if (stageId == 1)
            return true;

        if (IsCatStage(stageId))
            return IsCatCampaignOpen(info) && (stageId == FirstCatStage ||
                info.IsStageCleared(stageId - 1, false) ||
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
