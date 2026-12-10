using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Dedicated large coffin entrance, using the game's normal stage pool and troop stat initialization.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class UdayaStoneCoffin : MonoBehaviour
{
    internal readonly struct Levels
    {
        internal readonly int barracks, dark, sentry, defense, magic;
        internal Levels(GameObjectProperty p)
        { barracks = p.barracksLevel; dark = p.darkBarracksLevel; sentry = p.sentryTowerLevel; defense = p.defenseMagicLevel; magic = p.attackMagicLevel; }
    }
    [SerializeField] private AudioClip entranceAudio;
    private SpriteRenderer art;
    private GameObject prefab;
    private Levels levels;
    private int side, scene;
    private Vector3 ground;
    private Vector3 baseScale;
    private float age;
    private bool playing;

    private void Awake() { art = GetComponent<SpriteRenderer>(); baseScale = transform.localScale; }
    internal void Begin(GameObject unitPrefab, int alliance, Levels sourceLevels, Vector3 location)
    {
        prefab = unitPrefab;
        side = alliance;
        levels = sourceLevels;
        ground = location;
        scene = SceneManager.GetActiveScene().handle;
        age = 0f;
        playing = true;
        Pose();
        if (entranceAudio && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(entranceAudio, 76, transform, followPan: false, linearFalloff: true);
    }

    private void Update()
    {
        if (!playing) return;
        if (SceneManager.GetActiveScene().handle != scene) { Release(); return; }
        age += Time.deltaTime;
        Pose();
        if (age >= 1.02f && prefab)
        {
            var unit = prefab;
            prefab = null;
            Summon(unit, side, levels, ground);
        }
        if (age >= 1.35f) Release();
    }

    private void Pose()
    {
        float rise = Mathf.SmoothStep(0f, 1f, age / .40f);
        float rock = Mathf.InverseLerp(.40f, .76f, age);
        float fall = Mathf.InverseLerp(.76f, 1.02f, age);
        float sign = TeamRules.IsEnemySide(side) ? -1f : 1f;
        float tilt = 15f * (1f-rise) + Mathf.Sin(rock * 4f * Mathf.PI) * 13f - 86f * fall * fall;
        float twist = (1f-rise) * 245f + Mathf.Sin(rock * 2f * Mathf.PI) * 14f;
        transform.SetPositionAndRotation(ground + Vector3.right * (.14f * sign * fall), Quaternion.Euler(0f, twist * sign, tilt * sign));
        transform.localScale = Vector3.Scale(baseScale, new Vector3(1f + .08f * Mathf.Sin(rock * 4f * Mathf.PI), Mathf.Max(.035f, rise), 1f));
        art.color = new Color(1f, 1f, 1f, Mathf.Clamp01(rise * 4f) * (1f - Mathf.InverseLerp(1.04f, 1.35f, age)));
    }

    private void OnDisable() { playing = false; prefab = null; if (art) art.color = Color.clear; }
    private void Release() { if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject); else Destroy(gameObject); }

    internal static void Summon(GameObject prefab, int side, Levels context, Vector3 location)
    {
        if (!prefab || !GameObjectPool.Instance) return;
        var unit = GameObjectPool.Instance.Get(prefab);
        if (!unit) return;
        if (unit.TryGetComponent(out GameObjectProperty p))
        {
            p.side = side;
            p.isFacingLeft = TeamRules.IsEnemySide(side);
            p.ApplyFacingToScale();
            if (MapCells.Instance) location = MapCells.Instance.ClampToMap(location, p.occupySpace);
            p.barracksLevel = Mathf.Max(1, context.barracks);
            p.darkBarracksLevel = Mathf.Max(1, context.dark);
            p.sentryTowerLevel = Mathf.Max(1, context.sentry);
            p.defenseMagicLevel = Mathf.Max(1, context.defense);
            p.attackMagicLevel = Mathf.Max(1, context.magic);
            p.ApplyLevelScale(p.barracksLevel);
            GlobalRuleManager.ApplyTrainedTroopRules(p);
        }
        unit.transform.position = location;
        if (unit.TryGetComponent(out CharacterBase body)) body.RefreshOccupancy();
        if (TeamRules.IsEnemySide(side)) BookProgress.MarkEncountered(prefab.name);
    }
}


