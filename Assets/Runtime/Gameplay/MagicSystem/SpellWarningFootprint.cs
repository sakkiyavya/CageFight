using UnityEngine;

// World-space axes of the ground artwork. Spells with elliptical gameplay areas supply both axes.
public interface ISpellWarningArea
{
    Vector2 WarningRadii { get; }
}

public interface ISpellWarningAnchor
{
    Vector3 GetWarningCenter(Vector3 aim);
}

public interface ISpellLandingPoint
{
    Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim);
}

public interface ISpellUnitTarget
{
    GameObjectProperty FindAimTarget(EngineerController caster, SpellDefinition spell, Vector3 point);
    bool BeginOnUnit(EngineerController caster, GameObjectProperty unit, int spawnVersion);
}

public static class SpellWarningFootprint
{
    // Legacy spells query a circle in XY. Their ground art shows the horizontal reach
    // at the same shallow perspective as the warning reference.
    internal static Vector2 GroundRadii(float radius) => new Vector2(radius, radius * .31f);

    // Contact, directional and travelling spells use a marker at the aim point.
    // Their existing arc, beam or sweep still describes the path.
    static readonly Vector2 LandingMarker = new Vector2(.82f, .28f);

    public static Vector3 Resolve(GameObject executorOrPrefab, EngineerController caster, SpellDefinition spell,
        Vector3 aim, out Vector3 center, out Vector2 radii) =>
        Resolve(executorOrPrefab, caster, spell, aim, out center, out radii, out _);

    public static Vector3 Resolve(GameObject executorOrPrefab, EngineerController caster, SpellDefinition spell,
        Vector3 aim, out Vector3 center, out Vector2 radii, out GameObjectProperty unit)
    {
        Vector3 landing = ResolveAim(executorOrPrefab, caster, spell, aim);
        center = landing;
        radii = LandingMarker;
        unit = null;
        if (!executorOrPrefab || !caster || !spell) return landing;
        if (executorOrPrefab.TryGetComponent<ISpellWarningArea>(out var area))
            radii = area.WarningRadii;
        if (executorOrPrefab.TryGetComponent<ISpellUnitTarget>(out var targeted))
        {
            unit = targeted.FindAimTarget(caster, spell, center);
            if (unit)
            {
                center = unit.transform.position;
                if (unit.TryGetComponent<BoxCollider2D>(out var body) && body.enabled)
                {
                    float scale = Mathf.Max(1f, body.bounds.extents.x * 1.12f / LandingMarker.x);
                    radii = LandingMarker * scale;
                }
            }
        }
        else if (executorOrPrefab.TryGetComponent<ISpellWarningAnchor>(out var anchor))
            center = anchor.GetWarningCenter(landing);
        return landing;
    }

    public static Vector3 ResolveAim(GameObject executorOrPrefab, EngineerController caster,
        SpellDefinition spell, Vector3 aim)
    {
        if (!caster || !spell) return aim;
        if (executorOrPrefab && executorOrPrefab.TryGetComponent<ISpellLandingPoint>(out var landing))
            return landing.GetLandingPoint(caster, spell, aim);
        Vector3 origin = executorOrPrefab && executorOrPrefab.TryGetComponent<HeldEngineerSpell>(out var held)
            ? held.AimOrigin(caster)
            : spell.AimFromGround ? caster.transform.position : caster.SpellPosition;
        return LimitAim(origin, aim, caster.FacingDirection, spell.CastRangeFor(caster));
    }

    internal static Vector3 LimitAim(Vector3 origin, Vector3 aim, Vector2 facing, float range,
        float minimumDistance = 0f)
    {
        Vector2 delta = aim - origin;
        float distance = delta.magnitude;
        float reach = Mathf.Clamp(distance, Mathf.Min(minimumDistance, range), range);
        Vector2 direction = distance > .0001f ? delta / distance : facing;
        return origin + (Vector3)(reach * direction);
    }

    internal static Vector3 MapPoint(Vector3 point) =>
        MapCells.Instance ? MapCells.Instance.ClampToMap(point) : point;
}
