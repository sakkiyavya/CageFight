using System.Collections.Generic;
using UnityEngine;

/// <summary>Locks the selected footprint, then resolves one impact against both alliances.</summary>
public sealed class MeteorSpell : MonoBehaviour, ISpellLandingPoint, ISpellWarningArea, ISpellWarningSequence, IActiveSpellWarning
{
    const float DescentSeconds = 1.10f;

    [SerializeField, Min(1f)] float radius = 11f;
    [SerializeField, Min(1)] int centerDamage = 1200;
    [SerializeField, Min(1)] int edgeDamage = 600;
    [SerializeField, Min(0)] int buildingEngineeringDamage;
    [SerializeField] Material effectMaterial;
    [SerializeField] Texture2D flightAtlas, runeCircle;
    [SerializeField] AudioClip warningChant, approachSound, impactSound;

    readonly List<Collider2D> contacts = new List<Collider2D>(64);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly List<EngineerController> engineers = new List<EngineerController>(4);
    readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    MeteorSpellVisual visual;
    SpellRangeGeometry footprint;
    float startTime, warningSeconds, nextDraw;
    int side;
    bool active, approachPlayed, impacted;

    public Vector2 WarningRadii => SpellWarningFootprint.GroundRadii(radius);

    void Awake() => visual = new MeteorSpellVisual(transform, effectMaterial, flightAtlas, runeCircle);

    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim)
        => SpellWarningFootprint.MapPoint(SpellWarningFootprint.LimitAim(
            caster.transform.position, aim, caster.FacingDirection, spell.CastRangeFor(caster)));

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        // SpawnLocked has already resolved and clamped the aim. Do not retarget it as the caster moves.
        footprint = new SpellRangeGeometry { center = target, radii = WarningRadii };
        transform.SetPositionAndRotation(target, Quaternion.identity);
        side = caster.Side;
        warningSeconds = definition.FlightTime;
        startTime = Time.time;
        nextDraw = startTime;
        active = true;
        visual.Begin(footprint, Camera.main);
        visual.Warning(0f, 0f);
        Play(warningChant, 35, .90f, warningChant ? Mathf.Clamp(warningChant.length / warningSeconds, .3f, 3f) : 1f);
    }

    void Update()
    {
        if (!active) return;
        if (!impacted && GameOverManager.Instance && GameOverManager.Instance.IsGameOver)
        {
            GameObjectPool.Instance.Release(gameObject);
            return;
        }

        float now = Time.time;
        float age = now - startTime;
        if (!impacted && age >= warningSeconds + DescentSeconds)
        {
            impacted = true;
            startTime = now;
            visual.Impact(0f);
            Play(impactSound, 5, 1f, 1f);
            var camera = Camera.main;
            if (camera)
            {
                MeteorScreenFeature.ShowImpact(camera, this, footprint.center, footprint.radii.x);
                if (camera.TryGetComponent<EngineerCameraFollow>(out var follower))
                    follower.ShakeOnHeavyImpact();
            }
            DamageArea();
            return;
        }

        if (impacted)
        {
            float duration = impactSound
                ? Mathf.Max(MeteorSpellVisual.AftermathDuration, impactSound.length)
                : MeteorSpellVisual.AftermathDuration;
            if (age >= duration)
                GameObjectPool.Instance.Release(gameObject);
            else if (age >= MeteorSpellVisual.AftermathDuration)
                visual.Hide();
            else
                visual.Impact(age);
            return;
        }

        float descent = Mathf.Clamp01((age - warningSeconds) / DescentSeconds);
        if (!approachPlayed && descent > 0f)
        {
            approachPlayed = true;
            Play(approachSound, 22, .94f, .92f);
        }
        if (now >= nextDraw)
        {
            nextDraw = now + 1f / 30f;
            visual.Warning(Mathf.Clamp01(age / warningSeconds), descent);
        }
    }

    void DamageArea()
    {
        Vector2 center = footprint.center;
        Physics2D.OverlapBox(center, footprint.radii * 2f, 0f, filter, contacts);
        int peak = EngineerSpellCaster.ScaleDirectSpellDamage(side, centerDamage);
        int rim = EngineerSpellCaster.ScaleDirectSpellDamage(side, edgeDamage);
        for (int i = 0; i < contacts.Count; i++)
        {
            var collider = contacts[i];
            if (!collider) continue;
            var unit = collider.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                struck.Contains(unit) || unit.TryGetComponent<EngineerController>(out _))
                continue;

            float distance = FootprintDistance(collider.ClosestPoint(center));
            if (distance > 1f) continue;
            if (!unit.TryGetComponent<ICollide>(out var receiver) && !collider.TryGetComponent(out receiver))
                receiver = unit.GetComponentInChildren<BuildingHealth>();
            if (receiver == null) continue;
            struck.Add(unit);

            Hit(unit.gameObject, receiver, Mathf.RoundToInt(Mathf.Lerp(peak, rim, distance)));
        }

        if (!active) return;
        // Judge engineers by their map position, independent of sprite height and hurtbox placement.
        engineers.AddRange(EngineerController.ActiveEngineers);
        for (int i = 0; i < engineers.Count; i++)
        {
            var engineer = engineers[i];
            if (!engineer || !engineer.isActiveAndEnabled ||
                !engineer.TryGetComponent<GameObjectProperty>(out var unit) || unit.isDead || unit.isUntargetable)
                continue;
            float distance = FootprintDistance(engineer.transform.position);
            if (distance <= 1f)
                Hit(engineer.gameObject, engineer, Mathf.RoundToInt(Mathf.Lerp(peak, rim, distance)));
        }
        engineers.Clear();
    }

    float FootprintDistance(Vector2 point)
    {
        Vector2 offset = point - (Vector2)footprint.center;
        return new Vector2(offset.x / footprint.radii.x, offset.y / footprint.radii.y).magnitude;
    }

    void Hit(GameObject target, ICollide receiver, int amount)
    {
        Vector3 position = target.transform.position;
        var hit = Damage.DefaultDamage;
        hit.source = gameObject;
        hit.target = target;
        hit.side = side;
        hit.type = DamageType.magic;
        hit.affectsAlliances = true;
        hit.initialDamage = amount;
        hit.engineeringDamage = buildingEngineeringDamage;
        hit.collideDir = position.x < footprint.center.x ? -1 : 1;
        var result = receiver.OnCollide(hit);
        if (receiver is EngineerController && result.finalDamage > 0 && DamageTextPool.Instance)
            DamageTextPool.Instance.ShowDamage(result, position + Vector3.up);
    }

    void Play(AudioClip clip, uint priority, float volume, float pitch)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, priority, transform, volume, pitch, linearFalloff: true);
    }

    void OnDisable()
    {
        if (active && AudioManager.Instance) AudioManager.Instance.StopEffectsAt(transform);
        MeteorScreenFeature.ClearImpact(this);
        active = approachPlayed = impacted = false;
        contacts.Clear();
        struck.Clear();
        engineers.Clear();
        visual?.Hide();
    }

    void OnDestroy() => visual?.Dispose();

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.progress = Mathf.Clamp01((Time.time - startTime) / warningSeconds);
        return active && !impacted;
    }
}
