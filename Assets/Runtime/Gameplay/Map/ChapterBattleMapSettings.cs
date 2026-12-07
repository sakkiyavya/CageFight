using UnityEngine;

/// <summary>战斗场景共用的章节网格配置，每格对应一个世界单位。</summary>
public sealed class ChapterBattleMapSettings : ScriptableObject
{
    public const string AssetPath = "Assets/RemoteResource/Map BackGround/ChapterBattleMaps.asset";

    [SerializeField] private Vector2Int chapterOne = new Vector2Int(72, 8);
    [SerializeField] private Vector2Int chapterTwo = new Vector2Int(96, 8);

    [SerializeField] private Sprite chapterOneLeft, chapterOneRight;
    [SerializeField] private Sprite chapterTwoLeft, chapterTwoRight;

    public Sprite ForegroundFor(int chapter, bool right) => chapter == 2
        ? (right ? chapterTwoRight : chapterTwoLeft)
        : (right ? chapterOneRight : chapterOneLeft);

    [SerializeField, Min(0f)] private float horizontalMargin = 10f;
    public float HorizontalMargin => Mathf.Max(0f, horizontalMargin);

    public Vector2Int GridFor(int chapter)
    {
        Vector2Int size = chapter == 2 ? chapterTwo : chapterOne;
        return new Vector2Int(Mathf.Max(1, size.x), Mathf.Max(1, size.y));
    }
}
