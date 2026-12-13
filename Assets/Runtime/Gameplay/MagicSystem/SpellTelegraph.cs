using UnityEngine;

// Effect instances report their actual phase, rather than starting a second damage timer.
internal interface IActiveSpellWarning
{
    bool ReadWarning(ref SpellWarningFrame frame);
}

internal struct SpellWarningFrame
{
    public string id;
    public int side;
    public SpellRangeGeometry area;
    public Vector3 origin;
    public Vector2 inner;
    public float progress, flight, height, pulse;
    public bool active, invalid, storm, bursting;
    public Vector3 pinA, pinB, pinC;
    public Vector2[] fissures;
    public bool[] travelling;
    public int charges;
    public HugeCheeseMagic cheese;

    public static SpellWarningFrame Create(SpellDefinition spell, EngineerController caster,
        GameObject executor, Vector3 landing, SpellRangeGeometry area)
    {
        var frame = new SpellWarningFrame
        {
            id = spell.Id, side = caster.Side, area = area, progress = -1f,
            origin = caster.transform.position
        };
        if (spell.DeliveryType == SpellDeliveryType.Projectile && spell.ArcHeight > 0)
        {
            frame.height = spell.ArcHeight;
            frame.origin = spell.AimFromGround ? spell.AimOrigin(caster) : caster.ShootPoint + spell.SpawnOffset;
            frame.area.center = landing;
        }
        executor.TryGetComponent(out frame.cheese);
        if (executor.TryGetComponent<HundredYearsIce>(out var ice)) frame.inner = ice.InnerRadii;
        if (executor.TryGetComponent<GroundImpactSpell>(out var impact)) frame.inner = impact.CenterRadii;
        if (executor.TryGetComponent<GravityDrillSpell>(out _)) frame.inner = GravityDrillSpell.BlastRadii;
        if (executor.TryGetComponent<ThunderLanceSpell>(out var pin)) pin.PreviewFormation(caster, landing, ref frame);
        return frame;
    }
}

// The same ground artwork serves the HUD, simultaneous windups, echoes and pooled spell instances.
[DefaultExecutionOrder(1100)]
internal sealed class SpellTelegraph : MonoBehaviour
{
    SpellWarningFrame frame;
    IActiveSpellWarning source;
    SpellWarningArt art;
    SpellCrystalArc arc;
    Material material;
    float nextRefresh;
    bool dirty;
    Matrix4x4 previousMatrix;

    internal static SpellTelegraph Create(Transform parent)
    {
        var node = new GameObject("Spell telegraph");
        node.transform.SetParent(parent, false);
        var view = node.AddComponent<SpellTelegraph>();
        view.Initialize();
        view.enabled = false;
        return view;
    }

    internal static void Follow(GameObject instance, SpellWarningFrame initial)
    {
        if (!instance || !instance.activeInHierarchy || !instance.TryGetComponent<IActiveSpellWarning>(out var source)) return;
        if (!instance.TryGetComponent<SpellTelegraph>(out var view))
            view = instance.AddComponent<SpellTelegraph>();
        if (view.art == null) view.Initialize();
        initial.active = true;
        initial.progress = -1;
        initial.storm = false;
        view.source = source;
        view.Show(initial);
    }

    // Use Unity's built-in sprite material. A temporary renderer avoids a shader lookup
    // in stripped builds and keeps the spell's own renderer and material untouched.
    static Material sharedSpriteMaterial;

    void Initialize()
    {
        if (!sharedSpriteMaterial)
        {
            var temp = new GameObject("Spell material source");
            sharedSpriteMaterial = temp.AddComponent<SpriteRenderer>().sharedMaterial;
            Destroy(temp);
        }
        material = sharedSpriteMaterial;
        art = new SpellWarningArt(transform, material);
    }

    internal void Show(SpellWarningFrame value)
    {
        frame = value;
        dirty = true;
        enabled = true;
    }

    void LateUpdate()
    {
        if (source != null && !source.ReadWarning(ref frame))
        {
            enabled = false;
            return;
        }
        // Stationary fields can reuse their mesh between ticks. Moving/rotating parents cannot.
        if (!dirty && frame.height <= 0 && Time.time < nextRefresh &&
            previousMatrix == transform.localToWorldMatrix) return;
        dirty = false;
        nextRefresh = Time.time + .033f;
        previousMatrix = transform.localToWorldMatrix;
        art.Draw(frame);
        if (frame.height > 0)
        {
            arc ??= new SpellCrystalArc(transform, material);
            arc.Draw(frame);
        }
        else arc?.Hide();
    }

    internal void Hide() => enabled = false;

    void OnDisable()
    {
        source = null;
        frame = default;
        art?.Hide();
        arc?.Hide();
        enabled = false;
    }

    void OnDestroy()
    {
        art?.Dispose();
        arc?.Dispose();
    }
}
