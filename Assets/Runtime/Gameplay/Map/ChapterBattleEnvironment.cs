using System.Collections;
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
    private Bounds sceneBackdropBounds;
    private int appliedChapter;
    private BattleForegroundFollow foreground;
    private SpriteRenderer cityFacade;
    private SpriteRenderer cityRoadEdge;
    private Sprite cityRoadEdgeSprite;
    private Sprite[] citySprites;
    public int AppliedChapter => appliedChapter;

    private void Awake() => Apply(1);

    public IEnumerator ApplyForStage(int chapter)
    {
        if (chapter != StageProgression.CityChapter)
        {
            Apply(chapter);
            yield break;
        }

        var resources = ResourceManager.Instance;
        var keys = mapSettings ? mapSettings.CitySpriteKeys : null;
        if (!resources || keys == null || keys.Count != 5)
        {
            Apply(1);
            yield break;
        }

        var art = new Sprite[keys.Count];
        for (int i = 0; i < keys.Count; i++)
        {
            yield return resources.LoadRegisteredSprite(keys[i]);
            if (!this) yield break;
            if (!resources) { Apply(1); yield break; }
            art[i] = resources.GetSprite(keys[i]);
            if (!art[i])
            {
                Debug.LogError("[ChapterBattleEnvironment] 缺少章节精灵：" + keys[i], this);
                Apply(1);
                yield break;
            }
        }
        if (appliedChapter == chapter) appliedChapter = 0;
        citySprites = art;
        Apply(chapter);
    }

    public void Apply(int chapter)
    {
        bool city = chapter == StageProgression.CityChapter;
        if (city && (citySprites == null || !mapSettings || !road || !backdrop)) return;
        var grid = MapCells.Instance ? MapCells.Instance : FindObjectOfType<MapCells>();
        if (city && !grid) return;
        if (sceneGridSize.x == 0 && grid)
        {
            sceneGridSize = new Vector2Int(Mathf.Max(1, grid.width), Mathf.Max(1, grid.height));
            if (road) sceneRoadBounds = road.bounds;
            if (backdrop) sceneBackdropBounds = backdrop.bounds;
        }

        float margin = mapSettings ? mapSettings.HorizontalMargin : 0f;
        bool second = chapter == 2;
        Vector2Int size = mapSettings ? mapSettings.GridFor(chapter) : sceneGridSize;
        if (grid && size.x > 0) grid.Configure(size);

        Sprite roadSprite = city ? citySprites[0] : second ? chapterTwoRoad : mineRoad;
        if (road && roadSprite && sceneGridSize.x > 0 && sceneRoadBounds.size.x > 0f)
        {
            var factor = new Vector3((float)size.x / sceneGridSize.x, (float)size.y / sceneGridSize.y, 1f);
            var target = new Bounds(Vector3.Scale(sceneRoadBounds.center, factor), Vector3.Scale(sceneRoadBounds.size, factor));
            if (city)
            {
                // Keep the curb above the movement boundary and pavement under the camera at the lower edge.
                float roadTop = size.y + ChapterBattleMapSettings.CityRoadTopMargin;
                float bottomMargin = ChapterBattleMapSettings.CityRoadBottomMargin;
                target.center = new Vector3(size.x * .5f, (roadTop - bottomMargin) * .5f, target.center.z);
                target.size = new Vector3(size.x + 2f * margin, roadTop + bottomMargin, target.size.z);
            }
            else if (mapSettings)
            {
                target.center = new Vector3(size.x * .5f, target.center.y, target.center.z);
                target.size = new Vector3(size.x + 2f * margin, target.size.y, target.size.z);
            }
            Fit(road, roadSprite, target);
        }

        Sprite backdropSprite = city ? citySprites[1] : second ? chapterTwoBackdrop : mineBackdrop;
        if (backdrop && backdropSprite && backdrop.sprite != backdropSprite)
        {
            Bounds target = appliedChapter == StageProgression.CityChapter || city
                ? sceneBackdropBounds : backdrop.bounds;
            if (city) target.size = new Vector3(target.size.y * backdropSprite.rect.width / backdropSprite.rect.height,
                target.size.y, target.size.z);
            Fit(backdrop, backdropSprite, target);
        }

        if (city)
        {
            FitCityFacade(citySprites[2]);
            FitCityRoadEdge();
        }
        else if (cityFacade)
        {
            cityFacade.enabled = false;
            cityFacade.sprite = null;
            if (cityRoadEdge) cityRoadEdge.enabled = false;
        }

        if (road && mapSettings)
        {
            if (!foreground) foreground = road.gameObject.AddComponent<BattleForegroundFollow>();
            foreground.SetArt(city ? citySprites[3] : mapSettings.ForegroundFor(chapter, false),
                city ? citySprites[4] : mapSettings.ForegroundFor(chapter, true));
        }

        if (appliedChapter != chapter)
        {
            appliedChapter = chapter;
            var follow = FindObjectOfType<EngineerCameraFollow>(true);
            if (follow)
            {
                if (mapSettings) follow.horizontalExtraView = margin;
                follow.BottomExtraView = city ? ChapterBattleMapSettings.CityRoadBottomMargin : 0f;
                follow.RefreshBattleBackground();
            }
        }
        if (!city) citySprites = null;
    }

    private void FitCityFacade(Sprite sprite)
    {
        if (!cityFacade) cityFacade = AddRoadLayer("Clock market street houses", -1);

        Bounds ground = road.bounds;
        float height = ChapterBattleMapSettings.CityFacadeHeight;
        float facadeBase = ground.max.y - ChapterBattleMapSettings.CityFacadeRoadOverlap;
        var bounds = new Bounds(new Vector3(ground.center.x, facadeBase + height * .5f,
            ground.center.z), new Vector3(ground.size.x, height, 0f));
        Fit(cityFacade, sprite, bounds);
        cityFacade.enabled = true;
    }

    private void FitCityRoadEdge()
    {
        if (!cityRoadEdge)
        {
            var gradient = new Texture2D(1, 4, TextureFormat.RGBA32, false)
            {
                name = "Clock market curb shadow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color black = Color.black * ChapterBattleMapSettings.CityRoadEdgeOpacity;
            gradient.SetPixels(new[] { Color.clear, black * .15f, black * .56f, black });
            gradient.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            cityRoadEdgeSprite = Sprite.Create(gradient, new Rect(0, 0, 1, 4), new Vector2(.5f, .5f),
                1f, 0, SpriteMeshType.FullRect);
            cityRoadEdge = AddRoadLayer("Clock market curb shadow", 1);
        }

        Bounds ground = road.bounds;
        float depth = ChapterBattleMapSettings.CityRoadEdgeDepth;
        var bounds = new Bounds(new Vector3(ground.center.x, ground.max.y - depth * .5f, ground.center.z),
            new Vector3(ground.size.x, depth, 0f));
        Fit(cityRoadEdge, cityRoadEdgeSprite, bounds);
        cityRoadEdge.enabled = true;
    }

    private SpriteRenderer AddRoadLayer(string label, int sortingOffset)
    {
        var layer = new GameObject(label);
        layer.transform.SetParent(road.transform, false);
        var renderer = layer.AddComponent<SpriteRenderer>();
        renderer.sharedMaterial = road.sharedMaterial;
        renderer.sortingLayerID = road.sortingLayerID;
        renderer.sortingOrder = road.sortingOrder + sortingOffset;
        return renderer;
    }

    private void OnDestroy()
    {
        if (!cityRoadEdgeSprite) return;
        Destroy(cityRoadEdgeSprite.texture);
        Destroy(cityRoadEdgeSprite);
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
