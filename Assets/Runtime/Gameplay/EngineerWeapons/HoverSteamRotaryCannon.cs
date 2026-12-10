using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(100), DisallowMultipleComponent, RequireComponent(typeof(EngineerController))]
internal sealed class HoverSteamRotaryCannon : MonoBehaviour
{
    enum Phase { Idle, SpinUp, Firing, Vent }
    readonly List<Collider2D> candidates = new List<Collider2D>(32);
    readonly List<RivetProjectile> rounds = new List<RivetProjectile>(16);
    UniversalEngineerWeaponSettings.RotaryCannon config;
    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D hurtbox;
    int targetVersion, burstShots, puffs;
    Transform world;
    SteamRotaryPresentation art;
    Action<RivetProjectile> recycle;
    Action<Vector3, Vector2> impact;
    Phase phase;
    float started, nextAttack, nextScan, nextRound, angle, turn, spin, tension, heat, recoil, nextImpactSound;

    public static bool HasArt()
    {
        var c = UniversalEngineerWeaponSettings.Current.steamRotaryCannon;
        return c.bodyTexture && c.effectsAtlas && c.tracerPrefab;
    }

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        config = UniversalEngineerWeaponSettings.Current.steamRotaryCannon;
        world = new GameObject("Steam Rotary Cannon Visuals").transform;
        if (gameObject.scene.IsValid()) SceneManager.MoveGameObjectToScene(world.gameObject, gameObject.scene);
        art = new SteamRotaryPresentation(world, GetComponent<SpriteRenderer>(), config);
        recycle = ReturnRound;
        impact = OnImpact;
    }

    void OnEnable() => ResetWeapon();

    void OnDisable() => ResetWeapon();

    void ResetWeapon()
    {
        phase = Phase.Idle;
        target = null;
        hurtbox = null;
        nextAttack = float.PositiveInfinity;
        nextScan = nextImpactSound = 0f;
        angle = turn = spin = tension = heat = recoil = 0f;
        while (rounds.Count > 0)
        {
            int last = rounds.Count - 1;
            var round = rounds[last];
            rounds.RemoveAt(last);
            if (round) round.ReturnToPool();
        }
        art?.Clear();
        if (world) world.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        art?.Dispose();
        if (world) Destroy(world.gameObject);
    }

    bool TargetValid(Vector2 center) => hurtbox && hurtbox.enabled && target && target.SpawnVersion == targetVersion &&
        HoverRivetWeapon.IsEnemy(target, owner.Side) && ((Vector2)hurtbox.bounds.center - center).sqrMagnitude <= config.range * config.range;

    static Vector3 AimPoint(Collider2D body)
    {
        var bounds = body.bounds;
        return bounds.center + Vector3.up * Mathf.Min(.28f, bounds.extents.y * .32f);
    }

    void Acquire(Vector2 center, float now)
    {
        if (TargetValid(center)) return;
        target = null;
        hurtbox = null;
        if (now < nextScan) return;
        nextScan = now + config.scanInterval;
        Physics2D.SyncTransforms();
        Physics2D.OverlapCircle(center, config.range, config.TargetFilter(), candidates);
        float nearest = config.range * config.range;
        foreach (var candidate in candidates)
        {
            var unit = candidate.GetComponentInParent<GameObjectProperty>();
            if (!HoverRivetWeapon.IsEnemy(unit, owner.Side) || unit.GetComponent<ICollide>() == null) continue;
            // A troop can also have a small navigation circle at its feet.
            Collider2D body = unit.GetComponent<BoxCollider2D>();
            if (!body || !body.enabled) body = candidate;
            float distance = ((Vector2)body.bounds.center - center).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            target = unit;
            hurtbox = body;
            targetVersion = unit.SpawnVersion;
        }
    }

    void LateUpdate()
    {
        if (!owner.isActiveAndEnabled || !stats || stats.isDead || owner.CurrentHp <= 0)
        {
            if (world.gameObject.activeSelf) ResetWeapon();
            return;
        }
        float dt = GlobalRuleManager.WeaponDeltaTime;
        if (dt <= 0 || !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, config.cooldown)) return;
        if (world.gameObject.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(world.gameObject, gameObject.scene);
        world.gameObject.SetActive(true);
        float now = GlobalRuleManager.WeaponTime;
        Vector3 center = config.FollowPosition(transform.position, now);
        if (phase != Phase.Vent && !owner.IsStunned) Acquire(center, now);
        bool valid = TargetValid(center) && !owner.IsStunned;
        if ((phase == Phase.SpinUp || phase == Phase.Firing) && !valid && (owner.IsStunned || phase == Phase.SpinUp))
            EndBurst(now);

        float desired = angle;
        if (valid && phase != Phase.Vent)
        {
            Vector2 offset = AimPoint(hurtbox) - center;
            if (offset.sqrMagnitude > .0001f) desired = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
        }
        else if (phase == Phase.Idle) desired = 0f;
        angle = Mathf.MoveTowardsAngle(angle, desired, 460f * dt);

        if (phase == Phase.Idle && valid && now >= nextAttack)
        {
            phase = Phase.SpinUp;
            started = now;
            burstShots = 0;
            Play(config.spinSound, .68f, 1f);
        }
        float age = now - started;
        bool aligned = Mathf.Abs(Mathf.DeltaAngle(angle, desired)) < 7f;
        if (phase == Phase.SpinUp && age >= config.spinUp && valid && aligned)
        {
            phase = Phase.Firing;
            started = nextRound = now;
            age = 0f;
        }
        if (phase == Phase.Firing && age >= config.burst) EndBurst(now);
        if (phase == Phase.Vent && now - started >= config.vent)
        {
            phase = Phase.Idle;
            nextAttack = now + config.cooldown;
        }

        float drive = phase == Phase.SpinUp ? Mathf.SmoothStep(0, 1, (now - started) / config.spinUp) :
            phase == Phase.Firing ? 1f : 0f;
        spin = Mathf.MoveTowards(spin, drive, dt * (drive > spin ? 4f : 2.0f));
        turn = Mathf.Repeat(turn + spin * dt * 8.7f, 2f * Mathf.PI);
        tension = Mathf.MoveTowards(tension, drive, dt * 4f);
        heat = Mathf.MoveTowards(heat, phase == Phase.Firing && burstShots > 0 ? 1f : 0f,
            dt * (phase == Phase.Firing ? 1.6f : 1.1f));
        recoil = Mathf.MoveTowards(recoil, 0f, dt * .92f);

        bool firing = phase == Phase.Firing && now >= nextRound && valid && aligned;
        art.Pose(center, angle, turn, tension, heat, recoil);
        if (firing && Fire(center, now))
        {
            if (!isActiveAndEnabled) return;
            art.Pose(center, angle, turn, tension, heat, recoil);
        }
        if (phase == Phase.Vent && burstShots > 0 && puffs < 6 && now - started >= puffs * .063f)
        {
            art.VentPuff(now);
            puffs++;
        }
        art.Draw(now);
        art.SpinCue(phase == Phase.SpinUp ? spin : 0f, turn);
    }

    bool Fire(Vector3 center, float now)
    {
        var pool = GameObjectPool.Instance;
        if (!pool) return false;
        var obj = pool.Get(config.tracerPrefab.gameObject);
        if (!obj) return false;
        var round = obj.GetComponent<RivetProjectile>();
        bool first = burstShots == 0;
        float spread = first ? 0f : Mathf.Sin(burstShots * 2.40f) * 1.05f;
        var rotation = Quaternion.Euler(0, 0, angle + spread);
        Vector2 direction = rotation * Vector3.right;
        Vector3 muzzle = art.Muzzle;
        // For a target overlapping the barrel, start the collision sweep inside
        // the near hurtbox instead of spawning the round on its far side.
        float axial = Vector2.Dot((Vector2)(hurtbox.bounds.center - center), direction);
        if (axial < Vector2.Distance(center, muzzle)) muzzle = center + (Vector3)direction * Mathf.Max(0f, axial - .12f);
        obj.transform.SetPositionAndRotation(muzzle, rotation);
        obj.transform.localScale = Vector3.one * 1.72f;
        obj.GetComponent<SpriteRenderer>().sprite = art.Tracer;
        rounds.Add(round);
        round.LaunchTracer(owner, direction, EngineerWeaponEquipment.AttackDamage(stats.side, config.baseDamage, config.damageMultiplier),
            config.shotSpeed, config.range, config.knockback, config.targetLayers, recycle, impact);
        burstShots++;
        float interval = UniversalEngineerWeaponSettings.RotaryCannon.ShotInterval(burstShots);
        nextRound = Mathf.Max(nextRound + interval, now + .025f);
        recoil = first ? .145f : .062f;
        art.Fired(direction, transform.position.y, first, now);
        Play(config.shotSound, first ? .75f : .45f, first ? .89f : 1.06f + .025f * (burstShots % 3));
        if (first) stats.OnAtt?.Invoke();
        return true;
    }

    void EndBurst(float now)
    {
        phase = Phase.Vent;
        started = now;
        puffs = 0;
        if (burstShots > 0) Play(config.ventSound, .70f, 1f);
    }

    void ReturnRound(RivetProjectile round) => rounds.Remove(round);

    void OnImpact(Vector3 point, Vector2 direction)
    {
        art.Impact(point, direction);
        if (GlobalRuleManager.WeaponTime < nextImpactSound) return;
        nextImpactSound = GlobalRuleManager.WeaponTime + .16f;
        Play(config.hitSound, .30f, 1.15f);
    }

    void Play(AudioClip clip, float volume, float pitch)
    {
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 100, owner.transform, volume * config.volume, pitch);
    }
}
