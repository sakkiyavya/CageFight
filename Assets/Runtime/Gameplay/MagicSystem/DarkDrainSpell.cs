using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(StickyDebuff))]
public sealed class DarkDrainSpell : MonoBehaviour, IEngineerDirectSpellInstance, ISpellLandingPoint, ISpellWarningArea, IActiveSpellWarning
{
    private const float ContractionTime = 6f;
    private const float ScanPeriod = .12f;
    private const float FirstPulse = .4f;
    private const float PulsePeriod = .85f;
    private const int PulseCount = 7;
    private const int PulseDamage = 12;
    internal const int GrowthReference = 180;
    private static readonly int VortexProgress = Shader.PropertyToID("_VortexProgress");

    [SerializeField] private Material vortexMaterial;
    [SerializeField] private DarkMagicMonster summonPrefab;

    private readonly List<Collider2D> contacts = new List<Collider2D>(32);
    private readonly HashSet<CharacterHealth> pulseTargets = new HashSet<CharacterHealth>();
    private readonly Dictionary<GameObjectProperty, int> coated = new Dictionary<GameObjectProperty, int>();
    private readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
    private SpellVfxMesh vortex;
    private MaterialPropertyBlock properties;
    private StickyDebuff sticky;
    private float started, nextScan;
    private int side, absorbed, pulses, defenseMagicLevel;
    private bool running, faceLeft;

    public Vector2 WarningRadii => new Vector2(8.68f, 3.43f);

    private void Awake()
    {
        sticky = GetComponent<StickyDebuff>();
        vortex = new SpellVfxMesh(transform, vortexMaterial, null, initialCapacity: 4, indexBudget: 6);
        vortex.SetSorting(SortingLayer.NameToID("Map"), short.MaxValue);
        properties = new MaterialPropertyBlock();
    }

    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim)
    {
        return SpellWarningFootprint.MapPoint(SpellWarningFootprint.ResolveAim(null, caster, spell, aim));
    }

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        Vector3 origin = EngineerSpellCaster.UsesLockedAim(caster) ? target : GetLandingPoint(caster, definition, target);
        transform.SetPositionAndRotation(origin, Quaternion.identity);
        transform.localScale = Vector3.one;
        Vector3 x = Vector3.right * WarningRadii.x;
        Vector3 y = Vector3.up * WarningRadii.y;
        vortex.Begin();
        vortex.TexturedQuad(origin - x - y, origin - x + y, origin + x + y, origin + x - y, 0f, 1f, 0f, 1f, Color.white);
        vortex.Submit();
        side = caster.Side;
        defenseMagicLevel = caster.GetComponent<GameObjectProperty>().defenseMagicLevel;
        float dx = origin.x - caster.transform.position.x;
        faceLeft = (Mathf.Abs(dx) > .05f ? dx : caster.FacingDirection.x) < 0f;
        started = Time.time;
        absorbed = 0;
        pulses = 0;
        nextScan = ScanPeriod;
        running = true;
        Scan(WarningRadii, false);
        Draw(0f);
    }

    private void Update()
    {
        if (!running || Time.deltaTime <= 0f) return;

        float age = Time.time - started;
        while (pulses < PulseCount && age >= FirstPulse + pulses * PulsePeriod)
        {
            Scan(RadiiAt(FirstPulse + pulses * PulsePeriod), true);
            pulses++;
            nextScan = age + ScanPeriod;
        }

        if (age >= ContractionTime)
        {
            GameObjectPool pool = GameObjectPool.Instance;
            GameObject monster = pool.Get(summonPrefab.gameObject);
            if (monster) monster.GetComponent<DarkMagicMonster>().Summon(transform.position, side, faceLeft, absorbed, defenseMagicLevel);
            pool.Release(gameObject);
            return;
        }

        Vector2 radii = RadiiAt(age);
        if (age >= nextScan)
        {
            Scan(radii, false);
            nextScan = age + ScanPeriod;
        }
        Draw(age);
    }

    private static float ContractionScale(float age) => Mathf.Lerp(1f, .24f, Mathf.SmoothStep(0f, 1f, age / ContractionTime));

    private Vector2 RadiiAt(float age) => WarningRadii * ContractionScale(age);

    private void Scan(Vector2 radii, bool drain)
    {
        Vector2 center = transform.position;
        Physics2D.OverlapBox(center, radii * 2f, 0f, filter, contacts);
        pulseTargets.Clear();
        foreach (Collider2D contact in contacts)
        {
            if (!contact) continue;
            var unit = contact.GetComponentInParent<GameObjectProperty>();
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.isUntargetable ||
                TeamRules.IsSameAlliance(side, unit.side) || !unit.TryGetComponent(out CharacterHealth health)) continue;

            Vector2 offset = ((Vector2)unit.transform.position - center) / radii;
            if (offset.sqrMagnitude > 1f) continue;

            var receiver = health.EffectReceiver;
            if (receiver) health = receiver;
            if (!pulseTargets.Add(health) || !health.TryGetComponent(out GameObjectProperty victim)) continue;

            if (!coated.TryGetValue(victim, out int version) || version != victim.SpawnVersion)
            {
                coated[victim] = victim.SpawnVersion;
                health.ApplyBuff(sticky);
                health.ApplyBuff(sticky);
            }
            if (!drain) continue;

            int hpBefore = health.HP;
            var hit = Damage.DefaultDamage;
            hit.source = gameObject;
            hit.target = victim.gameObject;
            hit.side = side;
            hit.type = DamageType.magic;
            hit.initialDamage = PulseDamage;
            Damage result = health.TakeDamage(hit);
            if (!result.missed)
            {
                int drained = Mathf.Clamp(result.finalDamage, 0, hpBefore);
                absorbed += Mathf.Min(int.MaxValue / 2 - absorbed, drained);
            }
        }
    }

    private void Draw(float age)
    {
        float scale = ContractionScale(age);
        transform.localScale = new Vector3(scale, scale, 1f);
        properties.SetVector(VortexProgress, new Vector4(age, age / ContractionTime,
            Mathf.Clamp01(absorbed / (float)GrowthReference), 0f));
        vortex.SetProperties(properties);
    }

    private void OnDisable()
    {
        running = false;
        vortex?.Hide();
        contacts.Clear();
        pulseTargets.Clear();
        coated.Clear();
    }

    private void OnDestroy() => vortex?.Dispose();

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.area.radii = RadiiAt(Time.time - started);
        return running;
    }
}
