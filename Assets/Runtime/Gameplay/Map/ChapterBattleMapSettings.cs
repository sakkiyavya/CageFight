using System.Collections.Generic;
using UnityEngine;

/// <summary>战斗场景共用的章节网格配置，每格对应一个世界单位。</summary>
public sealed class ChapterBattleMapSettings : ScriptableObject
{
    public const string AssetPath = "Assets/RemoteResource/Map BackGround/ChapterBattleMaps.asset";
    public const float CityFacadeHeight = 11.5f;
    public const float CityFacadeRoadOverlap = .45f;
    public const float CityRoadEdgeDepth = .14f;
    public const float CityRoadEdgeOpacity = .66f;
    public const float CityRoadTopMargin = .25f;
    public const float CityRoadBottomMargin = 1.5f;

    [SerializeField] private Vector2Int chapterOne = new Vector2Int(72, 8);
    [SerializeField] private Vector2Int chapterTwo = new Vector2Int(96, 8);
    [SerializeField] private Vector2Int chapterThree = new Vector2Int(80, 14);

    [SerializeField] private Sprite chapterOneLeft, chapterOneRight;
    [SerializeField] private Sprite chapterTwoLeft, chapterTwoRight;
    // 地面、远景、街屋、前景左、前景右。只在第三章通过 SpriteRegistry 加载。
    [SerializeField, ResourceKey(typeof(Sprite))] private string[] citySpriteKeys;
    public IReadOnlyList<string> CitySpriteKeys => citySpriteKeys;

    public Sprite ForegroundFor(int chapter, bool right) => chapter == 2
        ? (right ? chapterTwoRight : chapterTwoLeft)
        : (right ? chapterOneRight : chapterOneLeft);

    [SerializeField, Min(0f)] private float horizontalMargin = 10f;
    public float HorizontalMargin => Mathf.Max(0f, horizontalMargin);

    public Vector2Int GridFor(int chapter)
    {
        Vector2Int size = chapter switch { 2 => chapterTwo, 3 => chapterThree, _ => chapterOne };
        return new Vector2Int(Mathf.Max(1, size.x), Mathf.Max(1, size.y));
    }
}
