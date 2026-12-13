using System.Collections.Generic;
using UnityEngine;

/// <summary>One pooled countdown and one damage event for the falling mineral field.</summary>
[RequireComponent(typeof(CrystalPressVisual))]
public sealed class MagicEnergySing : MonoBehaviour, IEngineerDirectSpellInstance, ISpellWarningArea, ISpellLandingPoint, IActiveSpellWarning
{
    const int DropCount = 9;
    const float FirstLanding = .34f;
    const float LastLanding = 3.28f;

    [SerializeField, Min(1)] int baseDamage = 180;
    [SerializeField, Min(0)] float repel = 4f;
    [SerializeField] Vector2 radii = new Vector2(2.35f, 1.25f);
    [SerializeField] LayerMask targetLayers = ~0;
    [SerializeField] AudioClip startAlarm, stoneImpact, finalAlarm, explosionSound;

    public Vector2 WarningRadii => radii;

    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim) =>
        SpellWarningFootprint.MapPoint(SpellWarningFootprint.ResolveAim(null, caster, spell, aim));

    const float RainTime = 3.5f;
    const float FinalWarningTime = .40f;
    const float BlastLife = 1.38f;
    const uint BlastAudioPriority = 8;

    enum Phase { Idle, Rain, Armed, Burst }
    readonly List<Collider2D> hits = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    CrystalPressVisual visual;
    GameObject casterObject;
    int casterSide, landed;
    float started, deadline;
    Phase phase;

    void Awake() => visual = GetComponent<CrystalPressVisual>();

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        if (!caster || !GameObjectPool.Instance || !GameObjectPool.Instance.GetPrefab(gameObject))
        {
            gameObject.SetActive(false);
            return;
        }

        casterSide = caster.Side;
        casterObject = caster.gameObject;
        transform.position = SpellWarningFootprint.MapPoint(target);
        landed = 0;
        started = Time.time;
        deadline = started + RainTime;
        phase = Phase.Rain;
        visual.Begin(WarningRadii, started, RainTime, DropCount, FirstLanding, LastLanding);
        Play(startAlarm, .88f);
    }

    void Update()
    {
        if (phase == Phase.Idle || Time.deltaTime <= 0f) return;
        float now = Time.time;
        if (phase == Phase.Rain)
        {
            int before = landed;
            while (landed < DropCount && now - started >= LandingTime(landed, DropCount, FirstLanding, LastLanding))
                landed++;
            if (landed > before)
            {
                visual.Land(landed, now);
                Play(stoneImpact, .52f, .92f + landed % 3 * .08f);
            }
            if (now < deadline) return;

            phase = Phase.Armed;
            deadline = now + FinalWarningTime;
            visual.Arm(now);
            Play(finalAlarm, .95f);
            return;
        }
        if (now < deadline) return;
        if (phase == Phase.Armed)
        {
            phase = Phase.Burst;
            deadline = now + BlastLife;
            visual.Burst(now, BlastLife);
            if (explosionSound && AudioManager.Instance)
                AudioManager.Instance.PlayEffectClip(explosionSound, BlastAudioPriority, transform, linearFalloff: true);
            ApplyBlast();
        }
        else Release();
    }

    internal static float LandingTime(int index, int count, float first, float last) =>
        Mathf.Lerp(first, last, index / (float)Mathf.Max(1, count - 1));

    void ApplyBlast()
    {
        Physics2D.SyncTransforms();
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(targetLayers);
        Vector2 center = transform.position;
        Vector2 area = WarningRadii;
        Physics2D.OverlapBox(center, 2f * area + Vector2.one, 0f, filter, hits);
        int amount = EngineerSpellCaster.ScaleDirectSpellDamage(casterSide, baseDamage);
        foreach (var hit in hits)
        {
            if (!hit) continue;
            var unit = hit.GetComponentInParent<GameObjectProperty>();
            if (!unit || unit.isDead || unit.isUntargetable || TeamRules.IsSameAlliance(unit.side, casterSide) ||
                !unit.TryGetComponent<ICollide>(out var receiver)) continue;

            Vector2 separation = (Vector2)unit.transform.position - center;
            Vector2 normalized = new Vector2(separation.x / area.x, separation.y / area.y);
            if (normalized.sqrMagnitude > 1f || !struck.Add(unit)) continue;

            var damage = Damage.DefaultDamage;
            damage.source = casterObject;
            damage.target = unit.gameObject;
            damage.side = casterSide;
            damage.type = DamageType.magic;
            damage.initialDamage = amount;
            damage.repel = repel;
            damage.collideDir = separation.x < 0f ? -1 : 1;
            if (!receiver.IsFriendly(damage)) receiver.OnCollide(damage);
        }
    }

    void Play(AudioClip clip, float volume, float pitch = 1f)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 64, transform, volume, pitch);
    }

    void Release()
    {
        if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
        else gameObject.SetActive(false);
    }

    void OnDisable()
    {
        phase = Phase.Idle;
        casterObject = null;
        hits.Clear();
        struck.Clear();
    }

    bool IActiveSpellWarning.ReadWarning(ref SpellWarningFrame f)
    {
        f.progress = (Time.time - started) / (RainTime + FinalWarningTime);
        f.pulse = phase == Phase.Armed ? Mathf.Clamp01(1f - (deadline - Time.time) / FinalWarningTime) : 0f;
        return phase == Phase.Rain || phase == Phase.Armed;
    }
}
