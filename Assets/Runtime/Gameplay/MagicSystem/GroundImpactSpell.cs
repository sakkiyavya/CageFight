using System.Collections.Generic;
using UnityEngine;
internal struct GroundLaunch
{
    public float height, duration, tilt;
}

public class GroundImpactSpell : MonoBehaviour, IEngineerAimedSpellInstance, ISpellLandingPoint, ISpellWarningArea
{
    internal Vector2 CenterRadii => SpellWarningFootprint.GroundRadii(centerRadius);
    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);

    public Vector3 GetLandingPoint(EngineerController engineer, SpellDefinition spell, Vector3 aim)
    {
        Vector3 origin = engineer.transform.position;
        Vector3 point = SpellWarningFootprint.LimitAim(origin, aim, engineer.FacingDirection, spell.CastRangeFor(engineer));
        return SpellWarningFootprint.MapPoint(point);
    }

    [SerializeField, Min(.1f)] float radius = 2.2f;
    [SerializeField, Min(.1f)] float centerRadius = .95f;
    [SerializeField, Min(1)] int centerDamage = 65;
    [SerializeField, Min(1)] int edgeDamage = 35;
    [SerializeField, Min(0)] int buildingEngineeringDamage;
    [SerializeField, Min(0f)] float launchForce = 2.8f;

    [SerializeField, Min(0f)] float launchArcHeight = 2.2f;
    [SerializeField, Min(.01f)] float launchDuration = .36f;
    [SerializeField, Range(0f, 90f)] float launchTilt;

    readonly List<Collider2D> contacts = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    IGroundImpactVisual visual;
    EngineerController caster;
    float elapsed, flightTime;
    int side, direction;
    bool impacted;

    protected void Awake() => visual = GetComponent<IGroundImpactVisual>();

    public virtual void Initialize(EngineerController engineer, SpellDefinition definition, Vector3 target)
    {
        caster = engineer;
        side = engineer.Side;
        Vector3 origin = engineer.transform.position;
        Vector3 landing = EngineerSpellCaster.UsesLockedAim(engineer) ? target : GetLandingPoint(engineer, definition, target);
        float dx = landing.x - origin.x;
        direction = (Mathf.Abs(dx) > .05f ? dx : engineer.FacingDirection.x) < 0f ? -1 : 1;
        flightTime = definition.FlightTime;
        transform.SetPositionAndRotation(landing, Quaternion.identity);
        visual.Flight(0f, direction, radius);
    }

    internal bool WarningDriven { get; private set; }
    internal void BeginWarningFlight() => WarningDriven = true;
    internal void DrawWarningFlight(float progress) => visual.Flight(progress, direction, radius);

    internal void FinishWarningFlight()
    {
        WarningDriven = false;
        elapsed = flightTime;
        LandImpact();
        visual.Land(0f, direction, radius);
    }

    void LandImpact()
    {
        impacted = true;
        Impact();
        visual.PlayImpact();
    }

    protected void Update()
    {
        if (!caster || !caster.gameObject.activeInHierarchy)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }

        if (WarningDriven) return;
        elapsed += Time.deltaTime;
        if (elapsed < flightTime)
        {
            visual.Flight(elapsed / flightTime, direction, radius);
            return;
        }

        if (!impacted)
        {
            // Display at least one contact frame even if an update crosses the landing time.
            elapsed = flightTime;
            LandImpact();
        }

        float aftermath = elapsed - flightTime;
        if (aftermath >= visual.AftermathDuration)
            GameObjectPool.Instance.Release(gameObject);
        else
            visual.Land(aftermath, direction, radius);
    }

    void Impact()
    {
        Vector3 landing = transform.position;
        Physics2D.OverlapCircle(landing, radius, filter, contacts);
        int center = EngineerSpellCaster.ScaleDirectSpellDamage(side, centerDamage);
        int edge = EngineerSpellCaster.ScaleDirectSpellDamage(side, edgeDamage);
        foreach (var contact in contacts)
        {
            if (!contact) continue;
            var unit = contact.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                TeamRules.IsSameAlliance(side, unit.side) || struck.Contains(unit)) continue;
            if (!unit.TryGetComponent<ICollide>(out var receiver) && !contact.TryGetComponent(out receiver))
                receiver = unit.GetComponentInChildren<BuildingHealth>();
            if (receiver == null) continue;
            struck.Add(unit);

            Vector2 offset = unit.transform.position - landing;
            bool launch = CanLaunch(unit);
            int version = unit.SpawnVersion;
            var damage = Damage.DefaultDamage;
            damage.source = caster.gameObject;
            damage.target = unit.gameObject;
            damage.side = side;
            damage.type = DamageType.magic;
            damage.initialDamage = offset.sqrMagnitude <= centerRadius * centerRadius ? center : edge;
            damage.engineeringDamage = buildingEngineeringDamage;
            damage.collideDir = Mathf.Abs(offset.x) < .05f ? direction : (offset.x < 0f ? -1 : 1);
            damage.repel = launch ? launchForce : 0f;
            damage.useRepelPathOnDeath = launch;
            if (launch && launchTilt > 0f)
                damage.groundLaunch = new GroundLaunch {
                    height = launchArcHeight, duration = launchDuration, tilt = -damage.collideDir * launchTilt
                };
            Damage result = receiver.OnCollide(damage);
            if (!launch || launchTilt > 0f || result.missed || result.finalDamage <= 0 || !unit || !unit.isActiveAndEnabled ||
                unit.SpawnVersion != version || unit.isDead || !unit.isRepel) continue;

            unit.repelEnd = ClampToMap(unit.repelEnd);
            unit.repelControl = (unit.repelStart + unit.repelEnd) * .5f + Vector3.up * launchArcHeight;
            unit.repelDuration = launchDuration;
        }
    }

    internal static bool CanLaunch(GameObjectProperty unit) =>
        unit.blockHits == 0 && !unit.MinecartCarrier && unit.antiRepel < 2f &&
        unit.troopTag != TroopTag.Tank && (unit.objectType & GameObjectType.Character) != 0 &&
        (unit.objectType & GameObjectType.Building) == 0 && unit.TryGetComponent<CharacterAI>(out _) &&
        !unit.TryGetComponent<BossBlackboard>(out _);

    static Vector3 ClampToMap(Vector3 point) => MapCells.Instance ? MapCells.Instance.ClampToMap(point) : point;

    protected void OnDisable()
    {
        WarningDriven = false;
        caster = null;
        impacted = false;
        elapsed = 0f;
        contacts.Clear();
        struck.Clear();
        visual?.Hide();
    }
}

public interface IGroundImpactVisual
{
    float AftermathDuration { get; }
    void Flight(float progress, int direction, float radius);
    void Land(float age, int direction, float radius);
    void PlayImpact();
    void Hide();
}
