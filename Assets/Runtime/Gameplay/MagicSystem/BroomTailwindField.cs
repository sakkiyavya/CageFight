using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(RageBuff))]
public sealed class BroomTailwindField : MonoBehaviour, ILockedAreaSpell, ISpellRangePreview, ISpellLandingPoint, IActiveSpellWarning
{
    const float Duration = 9f;
    const float Area = 15f;
    const float MinLength = 4f;

    [SerializeField] Sprite floorArt;
    [SerializeField] Material floorMaterial;
    readonly HashSet<GameObject> candidates = new HashSet<GameObject>();
    readonly HashSet<GameObjectProperty> inside = new HashSet<GameObjectProperty>();
    readonly Dictionary<GameObjectProperty, int> recipients = new Dictionary<GameObjectProperty, int>();
    readonly List<GameObjectProperty> departures = new List<GameObjectProperty>();
    SpriteRenderer floor;
    RageBuff rage;
    EngineerController owner;
    Vector2 halfSize;
    int side;
    float expires, nextScan;
    bool active;

    void Awake()
    {
        rage = GetComponent<RageBuff>();
        rage.SetDuration(Duration + 1f);
        floor = new GameObject("顺风疾行阵").AddComponent<SpriteRenderer>();
        floor.transform.SetParent(transform, false);
        floor.sprite = floorArt;
        floor.sharedMaterial = floorMaterial;
        floor.sortingLayerID = SortingLayer.NameToID("OnMap");
        floor.sortingOrder = -1;
        floor.enabled = false;
    }

    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim)
    {
        Vector3 feet = caster.transform.position;
        float drag = aim.x - feet.x;
        float sideSign = Mathf.Sign(drag == 0f ? caster.FacingDirection.x : drag);
        float reach = Mathf.InverseLerp(0f, spell.MaxDistance, Mathf.Abs(drag));
        float maxLength = spell.CastRangeFor(caster);
        float length = Mathf.Lerp(Mathf.Min(MinLength, maxLength), maxLength, reach);
        return feet + Vector3.right * (sideSign * length);
    }

    public void SetWarningGeometry(EngineerController caster, Vector3 landing, ref SpellRangeGeometry area)
    {
        Vector3 feet = caster.transform.position;
        float length = Mathf.Abs(landing.x - feet.x);
        area = SpellRangeGeometry.Lane(feet, landing, Area / length);
    }

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        var area = new SpellRangeGeometry();
        SetWarningGeometry(caster, GetLandingPoint(caster, definition, target), ref area);
        Initialize(caster, area);
    }

    public void Initialize(EngineerController caster, SpellRangeGeometry area)
    {
        owner = caster;
        side = caster.Side;
        halfSize = area.radii;
        transform.SetPositionAndRotation(area.center, Quaternion.Euler(0, 0, area.angle));
        Vector2 native = floorArt.bounds.size;
        floor.transform.localScale = new Vector3(2f * halfSize.x / native.x, 2f * halfSize.y / native.y, 1f);
        floor.color = new Color(1f, 1f, 1f, .64f);
        floor.enabled = active = true;
        expires = Time.time + Duration;
        RefreshOccupants();
    }

    void LateUpdate()
    {
        if (!active || Time.deltaTime <= 0f) return;
        float remaining = expires - Time.time;
        if (remaining <= 0f)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }
        if (remaining < .35f) floor.color = new Color(1f, 1f, 1f, .64f * remaining / .35f);
        if (Time.time >= nextScan) RefreshOccupants();
    }

    void RefreshOccupants()
    {
        nextScan = Time.time + .05f;
        inside.Clear();
        candidates.Clear();
        Vector2 center = transform.position;
        if (MapCells.Instance)
            MapCells.Instance.CollectOccupiersInBounds(Vector2Int.FloorToInt(center - halfSize),
                Vector2Int.CeilToInt(center + halfSize), candidates);
        // Engineers move without claiming troop grid cells.
        AddEngineer(owner);
        AddEngineer(EngineerController.Active);
        foreach (var team in TeamCommander.ActiveTeams)
            if (team) AddEngineer(team.Engineer);

        foreach (var go in candidates)
        {
            if (!go || !go.activeInHierarchy || !go.TryGetComponent<GameObjectProperty>(out var unit) ||
                !unit.isActiveAndEnabled || unit.isDead || !TeamRules.IsSameAlliance(side, unit.side)) continue;
            Vector2 offset = (Vector2)go.transform.position - center;
            if (Mathf.Abs(offset.x) > halfSize.x + .00001f ||
                Mathf.Abs(offset.y) > halfSize.y + .00001f) continue;
            var health = go.GetComponent<CharacterHealth>();
            if ((unit.objectType & GameObjectType.Building) != 0 ||
                (!health && !go.TryGetComponent<EngineerController>(out _))) continue;
            inside.Add(unit);
            if (recipients.TryGetValue(unit, out int version) && version == unit.SpawnVersion &&
                unit.currentBuff.Contains(rage)) continue;
            bool applied = health ? health.ApplyBuff(rage) : rage.ApplyBuff(unit);
            if (!applied) continue;
            if (!health && !unit.currentBuff.Contains(rage)) unit.currentBuff.Add(rage);
            recipients[unit] = unit.SpawnVersion;
        }

        departures.Clear();
        foreach (var item in recipients)
            if (!inside.Contains(item.Key)) departures.Add(item.Key);
        foreach (var unit in departures)
        {
            RemoveLayer(unit, recipients[unit]);
            recipients.Remove(unit);
        }
    }

    void AddEngineer(EngineerController engineer)
    {
        if (engineer && engineer.isActiveAndEnabled && engineer.CurrentHp > 0)
            candidates.Add(engineer.gameObject);
    }

    void RemoveLayer(GameObjectProperty unit, int version)
    {
        if (!unit || unit.SpawnVersion != version) return;
        rage.CancelBuff(unit);
        if (!unit.TryGetComponent<CharacterHealth>(out _))
        {
            unit.currentBuff.Remove(rage);
            if (unit.TryGetComponent<StatusEngravings>(out var marks)) marks.Removed(rage);
        }
    }

    void OnDisable()
    {
        active = false;
        foreach (var item in recipients) RemoveLayer(item.Key, item.Value);
        recipients.Clear();
        inside.Clear();
        candidates.Clear();
        departures.Clear();
        owner = null;
        if (floor) floor.enabled = false;
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        return active && Time.time < expires;
    }
}
