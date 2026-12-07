using UnityEngine;

/// <summary>在关卡对象生成前切换章节网格和战场美术。</summary>
public sealed class ChapterBattleEnvironment : MonoBehaviour
{
    public SpriteRenderer road;
    public SpriteRenderer backdrop;
    public Sprite mineRoad;
    public Sprite mineBackdrop;
    public Sprite chapterTwoRoad;
    public Sprite chapterTwoBackdrop;
    [SerializeField] private ChapterBattleMapSettings mapSettings;

    private Vector2Int sceneGridSize;
    private Bounds sceneRoadBounds;
    private int appliedChapter;
    private BattleForegroundFollow foreground;

    private void Awake() => Apply(1);

    public void Apply(int chapter)
    {
        var grid = MapCells.Instance ? MapCells.Instance : FindObjectOfType<MapCells>();
        if (sceneGridSize.x == 0 && grid)
        {
            sceneGridSize = new Vector2Int(Mathf.Max(1, grid.width), Mathf.Max(1, grid.height));
            if (road) sceneRoadBounds = road.bounds;
        }

        float margin = mapSettings ? mapSettings.HorizontalMargin : 0f;
        bool second = chapter == 2;
        Vector2Int size = mapSettings ? mapSettings.GridFor(chapter) : sceneGridSize;
        if (grid && size.x > 0) grid.Configure(size);

        Sprite roadSprite = second ? chapterTwoRoad : mineRoad;
        if (road && roadSprite && sceneGridSize.x > 0 && sceneRoadBounds.size.x > 0f)
        {
            var factor = new Vector3((float)size.x / sceneGridSize.x, (float)size.y / sceneGridSize.y, 1f);
            var target = new Bounds(Vector3.Scale(sceneRoadBounds.center, factor), Vector3.Scale(sceneRoadBounds.size, factor));
            if (mapSettings)
            {
                target.center = new Vector3(size.x * .5f, target.center.y, target.center.z);
                target.size = new Vector3(size.x + 2f * margin, target.size.y, target.size.z);
            }
            Fit(road, roadSprite, target);
        }

        Sprite backdropSprite = second ? chapterTwoBackdrop : mineBackdrop;
        if (backdrop && backdropSprite && backdrop.sprite != backdropSprite)
            Fit(backdrop, backdropSprite, backdrop.bounds);

        if (road && mapSettings)
        {
            if (!foreground) foreground = road.gameObject.AddComponent<BattleForegroundFollow>();
            foreground.SetArt(mapSettings.ForegroundFor(chapter, false), mapSettings.ForegroundFor(chapter, true));
        }

        if (appliedChapter != chapter)
        {
            appliedChapter = chapter;
            var follow = FindObjectOfType<EngineerCameraFollow>(true);
            if (follow)
            {
                if (mapSettings) follow.horizontalExtraView = margin;
                follow.RefreshBattleBackground();
            }
        }
    }

    private static void Fit(SpriteRenderer renderer, Sprite sprite, Bounds target)
    {
        renderer.sprite = sprite;
        Vector3 size = renderer.bounds.size;
        if (size.x <= 0f || size.y <= 0f) return;

        Vector3 scale = renderer.transform.localScale;
        renderer.transform.localScale = new Vector3(scale.x * target.size.x / size.x,
            scale.y * target.size.y / size.y, scale.z);
        renderer.transform.position += target.center - renderer.bounds.center;
    }
}
