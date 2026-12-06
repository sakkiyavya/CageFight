using System.Collections.Generic;
using UnityEngine;

/// <summary>Owns released casts for one engineer. Each concurrent cast keeps its own world-space footprint.</summary>
[DisallowMultipleComponent]
public sealed class SpellWarningCasting : MonoBehaviour
{
    sealed class Cast
    {
        public SpellWarningRing ring;
        public SpellDefinition spell;
        public GameObject prefab, animation;
        public GroundImpactSpell falling;
        public HeldEngineerSpell held;
        public GameObjectProperty unit;
        public int spawnVersion;
        public bool followsUnit;
        public Vector3 target, spawn;
        public SpellRangeGeometry area;
        public Quaternion rotation;
        public float started, duration;
        public bool waitingForEcho;
        public bool ownsWarning;
        public Vector3? heldEchoOrigin;
        public GameObject animationPrefab;
    }

    readonly List<Cast> casts = new List<Cast>(3);
    EngineerController caster;

    internal bool TryCast(EngineerController engineer, SpellDefinition spell, GameObject prefab,
        Vector3 aim, HeldEngineerSpell held)
    {
        caster = engineer;
        bool ownsWarning = prefab.TryGetComponent<ISpellWarningSequence>(out _);
        bool direct = !ownsWarning && spell.DeliveryType == SpellDeliveryType.DirectSpawn;
        var animationPrefab = direct ? ResourceManager.Instance.GetGameObject("Cast spell") : null;
        if (direct && !animationPrefab) return false;

        if (!held && prefab.TryGetComponent<HeldEngineerSpell>(out _))
        {
            var instance = GameObjectPool.Instance.Get(prefab);
            if (!instance) return false;
            held = instance.GetComponent<HeldEngineerSpell>();
            held.Hold(engineer, spell);
        }
        if (held)
        {
            Vector3 heldTarget = SpellWarningFootprint.ResolveAim(held.gameObject, engineer, spell, aim);
            if (!held.TryLockAim(engineer, spell, heldTarget))
            {
                held.CancelHold();
                return false;
            }
        }

        Vector3 target = SpellWarningFootprint.Resolve(held ? held.gameObject : prefab, engineer, spell, aim,
            out var center, out var radii, out var unit);
        if (!unit && prefab.TryGetComponent<ISpellUnitTarget>(out _)) return false;
        Cast cast = Acquire();
        cast.spell = spell;
        cast.prefab = prefab;
        cast.held = held;
        cast.ownsWarning = ownsWarning;
        cast.unit = unit;
        cast.spawnVersion = unit ? unit.SpawnVersion : 0;
        cast.followsUnit = unit;
        cast.target = target;
        cast.area = SpellRangeGeometry.ForAim(held ? held.gameObject : prefab, engineer, target, center, radii);
        bool fromEngineer = spell.ReleaseMode == SpellReleaseMode.FromEngineer;
        if (prefab.TryGetComponent<ILockedAreaSpell>(out _)) target = cast.area.center;
        cast.spawn = direct ? target : fromEngineer ? engineer.ShootPoint + spell.SpawnOffset : Vector3.zero;
        Vector2 facing = engineer.FacingDirection;
        cast.rotation = fromEngineer && spell.FaceEngineerDirection
            ? Quaternion.Euler(0f, 0f, Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg) : Quaternion.identity;
        cast.started = Time.time;
        cast.duration = Mathf.Max(.01f, spell.DirectCastTime);
        cast.animationPrefab = animationPrefab;
        if (!BeginWarning(cast)) return false;
        if (engineer.Side == 1 && GlobalRuleManager.EchoPlayerSpells)
            QueueEcho(cast);
        if (cast.ownsWarning) Clear(cast);
        return true;
    }

    // Keep the released footprint and unit generation even if the engineer moves or the target is pooled.
    void QueueEcho(Cast original)
    {
        var echo = Acquire();
        echo.spell = original.spell;
        echo.prefab = original.prefab;
        echo.animationPrefab = original.animationPrefab;
        if (original.held) echo.heldEchoOrigin = original.held.AimOrigin(caster);
        echo.unit = original.unit;
        echo.spawnVersion = original.spawnVersion;
        echo.followsUnit = original.followsUnit;
        echo.target = original.target;
        echo.spawn = original.spawn;
        echo.area = original.area;
        echo.rotation = original.rotation;
        echo.duration = original.duration;
        echo.ownsWarning = original.ownsWarning;
        echo.started = original.started + .5f;
        echo.waitingForEcho = true;
    }

    bool BeginWarning(Cast cast)
    {
        if (cast.ownsWarning)
        {
            if (Spawn(cast)) return true;
            Clear(cast);
            return false;
        }
        if (cast.heldEchoOrigin.HasValue)
        {
            var pool = GameObjectPool.Instance;
            var instance = pool ? pool.Get(cast.prefab) : null;
            if (!instance) { Clear(cast); return false; }
            cast.held = instance.GetComponent<HeldEngineerSpell>();
            if (!cast.held.TryLockEcho(caster, cast.spell, cast.heldEchoOrigin.Value, cast.target))
            {
                pool.Release(instance);
                Clear(cast);
                return false;
            }
        }
        if (cast.animationPrefab)
            cast.animation = EngineerSpellCaster.PlayCastAnimation(cast.animationPrefab, cast.prefab, caster,
                cast.spell, cast.spawn, cast.rotation);
        else if (cast.prefab.TryGetComponent<GroundImpactSpell>(out _))
        {
            var instance = Spawn(cast);
            if (!instance) { Clear(cast); return false; }
            cast.falling = instance.GetComponent<GroundImpactSpell>();
            cast.falling.BeginWarningFlight();
            cast.duration = Mathf.Max(.01f, cast.spell.FlightTime);
        }
        cast.ring.Draw(cast.area, 0f);
        return true;
    }

    Cast Acquire()
    {
        foreach (var cast in casts)
        {
            if (cast.spell) continue;
            // The pooled engineer can survive a scene change while its world-space rings are unloaded.
            if (!cast.ring) cast.ring = SpellWarningRing.CreateGround();
            return cast;
        }
        var next = new Cast { ring = SpellWarningRing.CreateGround() };
        casts.Add(next);
        return next;
    }

    GameObject Spawn(Cast cast) => EngineerSpellCaster.SpawnLocked(cast.prefab, caster,
        cast.spell, cast.target, cast.spawn, cast.rotation, cast.unit, cast.spawnVersion, cast.area);

    void Update()
    {
        if (!caster || !caster.isActiveAndEnabled) { CancelAll(); return; }
        for (int i = 0; i < casts.Count; i++)
        {
            Cast cast = casts[i];
            if (!cast.spell) continue;
            if (cast.waitingForEcho)
            {
                if (!GlobalRuleManager.EchoPlayerSpells || (GameOverManager.Instance && GameOverManager.Instance.IsGameOver))
                {
                    if (cast.held) cast.held.CancelHold();
                    Clear(cast);
                    continue;
                }
                if (Time.time < cast.started) continue;
                cast.waitingForEcho = false;
                if (!BeginWarning(cast)) continue;
                if (cast.ownsWarning)
                {
                    Clear(cast);
                    continue;
                }
            }
            float progress = Mathf.Clamp01((Time.time - cast.started) / cast.duration);
            if (!cast.followsUnit)
                cast.ring.Draw(cast.area, progress);
            else if (cast.unit && cast.unit.isActiveAndEnabled && !cast.unit.isDead &&
                cast.unit.SpawnVersion == cast.spawnVersion)
            {
                cast.area.center = cast.unit.transform.position;
                cast.ring.Draw(cast.area, progress);
            }
            else cast.ring.Hide();
            if (cast.falling && cast.falling.WarningDriven)
                cast.falling.DrawWarningFlight(progress);
            if (progress < 1f) continue;

            if (cast.animation && GameObjectPool.Instance) GameObjectPool.Instance.Release(cast.animation);
            cast.ring.Hide();
            if (cast.falling)
            {
                if (cast.falling.WarningDriven) cast.falling.FinishWarningFlight();
            }
            else if (cast.held)
            {
                if (!cast.held.Discharge(caster, cast.spell, cast.target)) cast.held.CancelHold();
            }
            else Spawn(cast);
            Clear(cast);
        }
    }

    static void Clear(Cast cast)
    {
        cast.spell = null;
        cast.prefab = null;
        cast.animation = null;
        cast.animationPrefab = null;
        cast.waitingForEcho = false;
        cast.ownsWarning = false;
        cast.heldEchoOrigin = null;
        cast.falling = null;
        cast.held = null;
        cast.unit = null;
    }

    internal void CancelAll()
    {
        foreach (var cast in casts)
        {
            var pool = GameObjectPool.Instance;
            if (cast.held && pool) cast.held.CancelHold();
            if (cast.animation && pool && cast.animation.activeSelf) pool.Release(cast.animation);
            if (cast.falling && pool && cast.falling.WarningDriven) pool.Release(cast.falling.gameObject);
            if (cast.ring) cast.ring.Hide();
            Clear(cast);
        }
    }

    void OnDisable() => CancelAll();

    void OnDestroy()
    {
        foreach (var cast in casts)
            if (cast.ring) Destroy(cast.ring.gameObject);
    }
}

// The executor draws the whole released warning sequence and owns its impact time.
internal interface ISpellWarningSequence : IEngineerAimedSpellInstance { }
