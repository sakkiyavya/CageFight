using UnityEngine;

public enum SpellRangeShape { Ellipse, Lane, Fan }

public struct SpellRangeGeometry
{
    public Vector3 center;
    public Vector2 radii;
    public float angle;
    public SpellRangeShape shape;

    public static SpellRangeGeometry Lane(Vector3 from, Vector3 to, float width)
    {
        Vector2 axis = to - from;
        return new SpellRangeGeometry { center = (from + to) * .5f,
            radii = new Vector2(axis.magnitude * .5f, width * .5f),
            angle = Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg, shape = SpellRangeShape.Lane };
    }

    internal static SpellRangeGeometry ForAim(GameObject executor, EngineerController caster,
        Vector3 landing, Vector3 center, Vector2 radii)
    {
        var area = new SpellRangeGeometry { center = center, radii = radii };
        if (executor.TryGetComponent<ISpellRangePreview>(out var preview))
            preview.SetWarningGeometry(caster, landing, ref area);
        return area;
    }
}

public interface ISpellRangePreview
{
    void SetWarningGeometry(EngineerController caster, Vector3 landing, ref SpellRangeGeometry area);
}
