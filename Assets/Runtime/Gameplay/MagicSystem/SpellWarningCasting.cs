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
        public Vector3 target, center, spawn;
        public Quaternion rotation;
        public Vector2 radii;
        public float started, duration;
        public bool showLastFrame;
    }

    readonly List<Cast> casts = new List<Cast>(3);
    EngineerController caster;

    internal bool TryCast(EngineerController engineer, SpellDefinition spell, GameObject prefab,
        Vector3 aim, HeldEngineerSpell held)
    {
        caster = engineer;
        bool direct = spell.DeliveryType == SpellDeliveryType.DirectSpawn;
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
        cast.unit = unit;
        cast.spawnVersion = unit ? unit.SpawnVersion : 0;
        cast.target = target;
        cast.center = center;
        cast.radii = radii;
        bool fromEngineer = spell.ReleaseMode == SpellReleaseMode.FromEngineer;
        cast.spawn = direct ? target : fromEngineer ? engineer.ShootPoint + spell.SpawnOffset : Vector3.zero;
        Vector2 facing = engineer.FacingDirection;
        cast.rotation = fromEngineer && spell.FaceEngineerDirection
            ? Quaternion.Euler(0f, 0f, Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg) : Quaternion.identity;
        cast.started = Time.time;
        cast.duration = Mathf.Max(.01f, spell.DirectCastTime);

        if (direct)
            cast.animation = EngineerSpellCaster.PlayCastAnimation(animationPrefab, prefab, caster, spell,
                target, cast.rotation);
        else if (prefab.TryGetComponent<GroundImpactSpell>(out _))
        {
            var instance = Spawn(cast);
            if (!instance) { Clear(cast); return false; }
            cast.falling = instance.GetComponent<GroundImpactSpell>();
            cast.falling.BeginWarningFlight();
            cast.duration = Mathf.Max(.01f, spell.FlightTime);
        }
        cast.ring.Draw(cast.center, cast.radii, 0f);
        return true;
    }

    Cast Acquire()
    {
        foreach (var cast in casts)
        {
            if (cast.spell || cast.showLastFrame) continue;
            // The pooled engineer can survive a scene change while its world-space rings are unloaded.
            if (!cast.ring) cast.ring = SpellWarningRing.CreateGround();
            return cast;
        }
        var next = new Cast { ring = SpellWarningRing.CreateGround() };
        casts.Add(next);
        return next;
    }

    GameObject Spawn(Cast cast) => EngineerSpellCaster.SpawnLocked(cast.prefab, caster,
        cast.spell, cast.target, cast.spawn, cast.rotation, cast.unit, cast.spawnVersion);

    void Update()
    {
        if (!caster || !caster.isActiveAndEnabled) { CancelAll(); return; }
        for (int i = 0; i < casts.Count; i++)
        {
            Cast cast = casts[i];
            if (cast.showLastFrame) { cast.ring.Hide(); cast.showLastFrame = false; }
            if (!cast.spell) continue;
            float progress = Mathf.Clamp01((Time.time - cast.started) / cast.duration);
            cast.ring.Draw(cast.center, cast.radii, progress);
            if (cast.falling && cast.falling.WarningDriven)
                cast.falling.DrawWarningFlight(progress);
            if (progress < 1f) continue;

            if (cast.animation && GameObjectPool.Instance) GameObjectPool.Instance.Release(cast.animation);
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
            cast.showLastFrame = true;
        }
    }

    static void Clear(Cast cast)
    {
        cast.spell = null;
        cast.prefab = null;
        cast.animation = null;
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
            cast.showLastFrame = false;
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
