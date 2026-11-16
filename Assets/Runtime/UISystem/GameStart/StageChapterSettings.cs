using System;
using UnityEngine;

/// <summary>Resources 中的章节目录；关卡归属存于 StageConfig.chapterId。</summary>
[Serializable]
public sealed class StageChapterSettings
{
    public int chapterCount = 2;
    static StageChapterSettings cached;
    public static StageChapterSettings Load()
    {
        if (cached != null) return cached;
        var json = Resources.Load<TextAsset>("StageChapters");
        cached = json != null ? JsonUtility.FromJson<StageChapterSettings>(json.text) : new StageChapterSettings();
        if (cached == null) cached = new StageChapterSettings();
        cached.chapterCount = Mathf.Max(2, cached.chapterCount);
        return cached;
    }
}
