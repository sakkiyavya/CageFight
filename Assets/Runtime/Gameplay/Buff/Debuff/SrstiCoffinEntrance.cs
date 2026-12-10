using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>One pooled entrance. Only the landing frame activates the normal summoned troop.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class SrstiCoffinEntrance : MonoBehaviour
{
    private const float RiseEnd = .34f;
    private const float RockEnd = .66f;
    private const float Land = .91f;
    private const float End = 1.20f;
    private GameObject summonPrefab;
    private SpriteRenderer spriteRenderer;
    private Vector3 origin;
    private float age;
    private int side;
    private int sceneHandle;
    private bool playing;

    internal void Begin(GameObject prefab, int alliance, Vector3 ground)
    {
        if (!spriteRenderer) spriteRenderer = GetComponent<SpriteRenderer>();
        summonPrefab = prefab;
        side = alliance;
        origin = ground;
        sceneHandle = SceneManager.GetActiveScene().handle;
        age = 0f;
        playing = true;
        Pose();
    }

    private void Update()
    {
        if (!playing) return;
        if (SceneManager.GetActiveScene().handle != sceneHandle)
        {
            Recycle();
            return;
        }
        age += Time.deltaTime;
        Pose();
        if (age >= Land && summonPrefab)
        {
            var prefab = summonPrefab;
            summonPrefab = null;
            SpawnTroop(prefab, side, origin);
        }
        if (age >= End) Recycle();
    }

    private void Pose()
    {
        float direction = TeamRules.IsEnemySide(side) ? -1f : 1f;
        float rise = Mathf.Clamp01(age / RiseEnd);
        float rock = Mathf.InverseLerp(RiseEnd, RockEnd, age);
        float fall = Mathf.InverseLerp(RockEnd, Land, age);
        float appear = Mathf.SmoothStep(0f, 1f, rise);
        float twist = 270f * (1f - rise) * direction;
        float tilt = age < RiseEnd ? 18f * (1f - rise) * direction
            : age < RockEnd ? Mathf.Sin(rock * 4f * Mathf.PI) * (8f + 9f * rock) * direction
            : -88f * fall * fall * direction;
        float bounce = age >= Land ? .055f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((age - Land) / .13f)) : 0f;
        transform.SetPositionAndRotation(origin + new Vector3(.07f * fall * direction, bounce, 0f),
            Quaternion.Euler(0f, twist, tilt));
        transform.localScale = new Vector3(1f, Mathf.Max(.04f, appear), 1f);
        spriteRenderer.color = new Color(1f, 1f, 1f,
            Mathf.Clamp01(rise * 4f) * (1f - Mathf.InverseLerp(Land + .035f, End, age)));
    }

    private void Recycle()
    {
        if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
        else Destroy(gameObject);
    }

    private void OnDisable()
    {
        playing = false;
        summonPrefab = null;
        if (spriteRenderer) spriteRenderer.color = Color.clear;
    }

    internal static void SpawnTroop(GameObject prefab, int ownerSide, Vector3 location)
    {
        if (!prefab || !GameObjectPool.Instance) return;
        var unit = GameObjectPool.Instance.Get(prefab);
        if (!unit) return;
        var prop = unit.GetComponent<GameObjectProperty>();
        if (prop)
        {
            prop.side = ownerSide;
            prop.isFacingLeft = TeamRules.IsEnemySide(ownerSide);
            prop.ApplyFacingToScale();
            if (MapCells.Instance) location = MapCells.Instance.ClampToMap(location, prop.occupySpace);
        }
        unit.transform.position = location;
        if (unit.TryGetComponent(out CharacterHealth spawnedHealth)) spawnedHealth.SetPercentHp(1f);
        if (unit.TryGetComponent(out CharacterBase spawnedBody)) spawnedBody.RefreshOccupancy();
        if (TeamRules.IsEnemySide(ownerSide)) BookProgress.MarkEncountered(prefab.name);
    }
}
