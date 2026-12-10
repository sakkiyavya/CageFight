using System.Collections.Generic;
using UnityEngine;

internal sealed class BattleRuleField : MonoBehaviour
{
    private struct Marker
    {
        internal GameObjectProperty unit;
        internal int life;
        internal float until;
        internal SpriteRenderer art;
        internal Color priorColor;
        internal int priorLayer, priorOrder;
        internal Vector3 priorScale;
    }

    private MapCells grid;
    private bool bell, duel;
    private float started, nextScan;
    private Sprite sword, medal;
    private SpriteRenderer band;
    private Sprite tile;
    private readonly List<Marker> markers = new List<Marker>();
    private GameObject markerPrefab;
    private readonly HashSet<GameObjectProperty> isolated = new HashSet<GameObjectProperty>();

    internal void Initialize(MapCells map, bool useBell, bool useDuel, Sprite swordArt, Sprite medalArt)
    {
        grid = map;
        bell = useBell;
        duel = useDuel;
        sword = swordArt;
        medal = medalArt;
        started = Time.time;
        if (useDuel || medalArt)
        {
            var resources = ResourceManager.Instance;
            markerPrefab = resources ? resources.GetGameObject("UnitVisualFollower") : null;
            if (markerPrefab && GameObjectPool.Instance)
                GameObjectPool.Instance.WarmIdle(markerPrefab, 24);
        }
        if (!bell) return;
        var white = Texture2D.whiteTexture;
        tile = Sprite.Create(white, new Rect(0, 0, white.width, white.height), Vector2.one * .5f, white.width);
        band = NewArt("擂台中央四列", transform, tile, -1);
        band.color = new Color(1f, .67f, .14f, .28f);
        foreach (float x in new[] { -.5f, .5f })
        {
            var edge = NewArt("边线", band.transform, tile, 0);
            edge.transform.localPosition = Vector3.right * x;
            edge.transform.localScale = new Vector3(.012f, 1f, 1f);
            edge.color = new Color(1f, .83f, .28f, .9f);
        }
        band.gameObject.SetActive(false);
    }

    private int BandWidth => Mathf.Min(4, grid.width);
    private int BandLeft => (grid.width - BandWidth) / 2;
    internal static bool BellWindow(float age) => age >= 25f && age % 25f < 6f;

    internal bool InActiveBand(Vector2 at) => bell && grid && BellWindow(Time.time - started) &&
        at.x >= BandLeft && at.x < BandLeft + BandWidth && at.y >= 0 && at.y < grid.height;

    private void LateUpdate()
    {
        if (!grid) return;
        float now = Time.time;
        if (bell)
        {
            bool visible = BellWindow(now - started);
            if (visible != band.gameObject.activeSelf) band.gameObject.SetActive(visible);
            if (visible)
            {
                band.transform.position = new Vector3(BandLeft + .5f * BandWidth, .5f * grid.height);
                band.transform.localScale = new Vector3(BandWidth, grid.height, 1f);
            }
        }
        bool scan = duel && now >= nextScan;
        if (scan)
        {
            nextScan = now + .16f;
            isolated.Clear();
            foreach (var unit in grid.RegisteredUnits)
                if (GlobalRuleManager.IsIsolated(unit)) isolated.Add(unit);
        }
        for (int i = markers.Count - 1; i >= 0; i--)
        {
            var m = markers[i];
            bool valid = m.art && m.art.gameObject.activeSelf && m.unit && m.unit.isActiveAndEnabled && !m.unit.isDead && m.unit.SpawnVersion == m.life;
            if (valid && (m.until > 0f ? now < m.until : !scan || isolated.Remove(m.unit)))
            {
                Place(m);
                continue;
            }
            ReleaseMarker(m);
            markers.RemoveAt(i);
        }
        if (scan)
            foreach (var unit in isolated) Show(unit, sword, 0f);
    }

    internal void ShowMedal(GameObjectProperty unit) => Show(unit, medal, Time.time + 1.4f);

    private void Show(GameObjectProperty unit, Sprite sprite, float until)
    {
        var pool = GameObjectPool.Instance;
        if (!sprite || !markerPrefab || !pool) return;
        var effect = pool.Get(markerPrefab);
        if (!effect) return;
        if (!effect.TryGetComponent(out SpriteRenderer art) || !effect.TryGetComponent(out UnitVisualFollower _))
        {
            pool.Release(effect);
            return;
        }
        var m = new Marker { art = art, priorColor = art.color, priorLayer = art.sortingLayerID,
            priorOrder = art.sortingOrder, priorScale = art.transform.localScale };
        art.color = Color.white;
        art.sortingLayerID = SortingLayer.NameToID("Player");
        art.sortingOrder = 1000;
        m.unit = unit;
        m.life = unit.SpawnVersion;
        m.until = until;
        m.art.sprite = sprite;
        m.art.enabled = true;
        m.art.transform.localScale = Vector3.one * ((until > 0f ? .64f : .43f) / sprite.bounds.size.y);
        Place(m);
        markers.Add(m);
    }

    private static void ReleaseMarker(Marker m)
    {
        if (!m.art || !m.art.TryGetComponent(out UnitVisualFollower follower)) return;
        m.art.color = m.priorColor;
        m.art.sortingLayerID = m.priorLayer;
        m.art.sortingOrder = m.priorOrder;
        m.art.transform.localScale = m.priorScale;
        if (m.art.gameObject.activeSelf && GameObjectPool.Instance) follower.Finish();
    }

    private void OnDisable()
    {
        foreach (var marker in markers) ReleaseMarker(marker);
        markers.Clear();
        isolated.Clear();
    }

    private static void Place(Marker m)
    {
        float height = Mathf.Max(.8f, m.unit.occupySpace.y * .5f + .45f);
        if (m.until > 0f) height += .45f + .22f * (1.4f - (m.until - Time.time));
        m.art.transform.position = m.unit.transform.position + Vector3.up * height;
    }

    private static SpriteRenderer NewArt(string label, Transform parent, Sprite sprite, int order, string layer = "OnMap")
    {
        var art = new GameObject(label).AddComponent<SpriteRenderer>();
        art.transform.SetParent(parent, false);
        art.sortingLayerID = SortingLayer.NameToID(layer);
        art.sortingOrder = order;
        art.sprite = sprite;
        return art;
    }

    private void OnDestroy()
    {
        if (tile) Destroy(tile);
    }
}
