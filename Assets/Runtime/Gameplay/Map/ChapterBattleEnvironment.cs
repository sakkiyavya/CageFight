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

    private void Awake() => Apply(1);

    public void Apply(int chapter)
    {
        var grid = MapCells.Instance ? MapCells.Instance : FindObjectOfType<MapCells>();
        if (sceneGridSize.x == 0 && grid)
        {
            sceneGridSize = new Vector2Int(Mathf.Max(1, grid.width), Mathf.Max(1, grid.height));
            if (road) sceneRoadBounds = road.bounds;
        }

        bool second = chapter == 2;
        Vector2Int size = mapSettings ? mapSettings.GridFor(chapter) : sceneGridSize;
        if (grid && size.x > 0) grid.Configure(size);

        Sprite roadSprite = second ? chapterTwoRoad : mineRoad;
        if (road && roadSprite && sceneGridSize.x > 0 && sceneRoadBounds.size.x > 0f)
        {
            var factor = new Vector3((float)size.x / sceneGridSize.x, (float)size.y / sceneGridSize.y, 1f);
            var target = new Bounds(Vector3.Scale(sceneRoadBounds.center, factor), Vector3.Scale(sceneRoadBounds.size, factor));
            Fit(road, roadSprite, target);
        }

        Sprite backdropSprite = second ? chapterTwoBackdrop : mineBackdrop;
        if (backdrop && backdropSprite && backdrop.sprite != backdropSprite)
            Fit(backdrop, backdropSprite, backdrop.bounds);

        if (appliedChapter != chapter)
        {
            appliedChapter = chapter;
            var follow = FindObjectOfType<EngineerCameraFollow>(true);
            if (follow) follow.RefreshBattleBackground();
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
