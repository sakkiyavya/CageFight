using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverWorkshopWeapon : MonoBehaviour
{
    enum Phase { Idle, Charging, Sweep, Outbound, Returning, Falling, Waves, Guarding, Fire, Recovering }

    const float AxeSweepTime = .36f;
    const float AxeTravelTime = .26f;
    const float RecoveryTime = .32f;
    const float KnifeLaunchTime = .08f;
    const float KnifeBrakeTime = .09f;
    const float KnifeTurnSpeed = 4.5f;
    const float KnifeSpeed = 19f;
    const float KnifeReturnTime = .56f;
    const float HammerFallTime = .23f;
    const float WaveSpeed = 5.4f;
    const float WaveRadius = 2.5f;
    const float WaveDelay = .19f;
    const float GroundAspect = .56f;
    const float MaskGuardTime = .34f;
    const float FanGuardTime = .64f;
    const float GuardMeleePushDistance = 1.55f;
    const int MaskCapacity = 4;
    const float FireTime = .42f;
    const float DefenseScale = 2f;
    const float FanWallDistance = 1.28f * DefenseScale;
    const float FanWallHeight = 2.85f * DefenseScale;
    const float FanWallCenterY = .975f;

    static readonly HashSet<HoverWorkshopWeapon> Defenders = new HashSet<HoverWorkshopWeapon>();
    readonly List<Collider2D> nearby = new List<Collider2D>(24);
    readonly List<RaycastHit2D> contacts = new List<RaycastHit2D>(18);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly HashSet<GameObjectProperty> secondWave = new HashSet<GameObjectProperty>();
    readonly HashSet<(GameObjectProperty, int)> repelled = new HashSet<(GameObjectProperty, int)>();
    float nextMeleeScan;

    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D targetCollider;
    int targetVersion, index, absorbed;
    float started, nextAttack, facing, knifeDistance, waveOne, waveTwo, lastIntercept;
    float bodyAngle, entryAngle, bodySize, entrySize, fanOpen, entryOpen, strikeReach, nextFlameCheck;
    Vector3 bodyPosition, entryPosition, knifeControl;
    Vector3 follow, followVelocity, aimPoint, attackOrigin, knifePosition, knifeEnd, hammerRaised;
    Vector2 heading;
    bool positioned, vented;
    Phase phase;
    Damage shot;
    Transform visuals;
    WorkshopWeaponEffects effects;
    UniversalEngineerWeaponSettings.Workshop tuning;
    UniversalEngineerWeaponSettings.RatchetAxe axe;
    UniversalEngineerWeaponSettings.RailKnife knife;
    UniversalEngineerWeaponSettings.PressureHammer hammer;
    UniversalEngineerWeaponSettings.FurnaceMask mask;
    UniversalEngineerWeaponSettings.WindFan fan;
    Transform defenseContactAudio;
    Vector3? scorchPoint;
    bool scorched;
    Transform hammerGroundAudio;
    const float HammerRetrieveDelay = .16f, HammerRetrieveTime = .52f;
    float previousWaveAge;
    Transform edgeAudio;
    int soundTake, audibleHits;
    bool axeSwept;

    bool IsAxe => axe != null;
    bool IsKnife => knife != null;
    bool IsMask => index == EngineerWeaponEquipment.FurnaceMaskIndex;
    bool IsFan => index == EngineerWeaponEquipment.WindFanIndex;
    bool IsDefense => IsMask || IsFan;
    bool OwnerAlive => owner && owner.isActiveAndEnabled && stats && !stats.isDead && owner.CurrentHp > 0;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        visuals = new GameObject("WorkshopWeaponVisuals").transform;
        // A reflected or hit-bouncing character must never transform an in-flight weapon.
        if (gameObject.scene.IsValid()) SceneManager.MoveGameObjectToScene(visuals.gameObject, gameObject.scene);
        visuals.position = transform.position;
        effects = new WorkshopWeaponEffects(visuals, GetComponent<SpriteRenderer>());
    }

    void OnDestroy()
    {
        effects?.Dispose();
        if (visuals) Destroy(visuals.gameObject);
    }

    void OnEnable()
    {
        ResetAttack();
        if (IsDefense) Defenders.Add(this);
    }

    void OnDisable()
    {
        Defenders.Remove(this);
        ResetAttack();
    }

    internal void Equip(int weaponIndex)
    {
        if (index == weaponIndex && enabled == (weaponIndex != 0)) return;
        Defenders.Remove(this);
        ResetAttack();
        index = weaponIndex;
        tuning = UniversalEngineerWeaponSettings.Current.WorkshopWeapon(index);
        axe = tuning as UniversalEngineerWeaponSettings.RatchetAxe;
        knife = tuning as UniversalEngineerWeaponSettings.RailKnife;
        hammer = tuning as UniversalEngineerWeaponSettings.PressureHammer;
        mask = tuning as UniversalEngineerWeaponSettings.FurnaceMask;
        fan = tuning as UniversalEngineerWeaponSettings.WindFan;
        if (IsDefense && !defenseContactAudio)
        {
            defenseContactAudio = new GameObject("Defense contact audio").transform;
            defenseContactAudio.SetParent(visuals, false);
        }
        if (hammer != null && !hammerGroundAudio)
        {
            hammerGroundAudio = new GameObject("Hammer ground audio").transform;
            hammerGroundAudio.SetParent(visuals, false);
        }
        if (axe != null || knife != null || hammer != null || mask != null)
        {
            if (!edgeAudio)
            {
                edgeAudio = new GameObject("Weapon contact audio").transform;
                edgeAudio.SetParent(effects.WeaponBody, false);
            }
            edgeAudio.localPosition = IsMask ? new Vector2(0f, -.195f) : hammer != null ? HammerNose : IsKnife ? KnifeTip : AxeEdge;
        }
        effects.SetBody(tuning?.bodyTexture, IsFan);
        enabled = tuning != null && tuning.bodyTexture;
        if (isActiveAndEnabled && IsDefense) Defenders.Add(this);
    }

    void ResetAttack()
    {
        if ((axe != null || knife != null || hammer != null || IsDefense) && AudioManager.Instance)
        {
            AudioManager.Instance.StopEffectsAt(effects.WeaponBody);
            AudioManager.Instance.StopEffectsAt(edgeAudio);
            AudioManager.Instance.StopEffectsAt(effects.BladeSkid);
            if (hammerGroundAudio) AudioManager.Instance.StopEffectsAt(hammerGroundAudio);
            if (IsFan) AudioManager.Instance.StopEffectsAt(effects.WindWall);
            if (defenseContactAudio) AudioManager.Instance.StopEffectsAt(defenseContactAudio);
        }
        soundTake = -1;
        axeSwept = false;
        phase = Phase.Idle;
        started = 0;
        target = null;
        targetCollider = null;
        nextAttack = float.PositiveInfinity;
        positioned = false;
        facing = 1f;
        bodyAngle = 0f;
        bodySize = 1f;
        fanOpen = .30f;
        lastIntercept = float.NegativeInfinity;
        nextMeleeScan = 0f;
        repelled.Clear();
        struck.Clear();
        secondWave.Clear();
        if (visuals)
        {
            effects.Clear();
            visuals.gameObject.SetActive(false);
        }
    }

    void LateUpdate()
    {
        if (tuning == null || !OwnerAlive)
        {
            if (positioned) ResetAttack();
            return;
        }
        if (GlobalRuleManager.WeaponDeltaTime <= 0 || !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, tuning.cooldown)) return;

        float now = GlobalRuleManager.WeaponTime;
        UpdateFollow(now);
        float age = now - started;
        switch (phase)
        {
            case Phase.Idle:
                if (!owner.IsStunned && now >= nextAttack)
                {
                    if (IsDefense) CheckMeleeGuard(now);
                    else if (AcquireTarget(now)) Begin(Phase.Charging, now);
                }
                break;
            case Phase.Charging:
                Charge(now);
                break;
            case Phase.Sweep:
                AdvanceSweep(age);
                if (isActiveAndEnabled && age >= AxeSweepTime) Begin(Phase.Recovering, now);
                break;
            case Phase.Outbound:
                AdvanceKnife(now);
                break;
            case Phase.Returning:
                if (age >= KnifeReturnTime) Begin(Phase.Recovering, now);
                break;
            case Phase.Falling:
                if (age >= HammerFallTime) LandHammer(now);
                break;
            case Phase.Waves:
                AdvanceWaves(now, age);
                break;
            case Phase.Guarding:
                if (age >= (IsMask ? MaskGuardTime : FanGuardTime))
                {
                    if (IsMask && absorbed > 0) BreatheFire(now);
                    else FinishAttack(now);
                }
                else if (!owner.IsStunned) CheckMeleeGuard(now);
                break;
            case Phase.Fire:
                AdvanceFire(age);
                if (isActiveAndEnabled && age >= FireTime) FinishAttack(now);
                break;
            case Phase.Recovering:
                if (age >= RecoveryTime)
                {
                    phase = Phase.Idle;
                    if (IsFan) PlayTake(fan.seatSounds, effects.WeaponBody);
                    if (axeSwept) PlayTake(axe.seatSounds, effects.WeaponBody);
                    axeSwept = false;
                }
                break;
        }
        if (isActiveAndEnabled) Draw(now);
    }

    void UpdateFollow(float now)
    {
        Vector3 desired = tuning.FollowPosition(transform.position, now);
        if (IsDefense || !positioned || (desired - follow).sqrMagnitude > 16)
        {
            follow = desired;
            followVelocity = Vector3.zero;
            if (!positioned)
            {
                bodyPosition = desired;
                bodySize = RestSize;
            }
            positioned = true;
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref followVelocity, tuning.followSmoothTime);

        if (visuals.gameObject.scene != gameObject.scene)
            SceneManager.MoveGameObjectToScene(visuals.gameObject, gameObject.scene);
        visuals.position = transform.position;
        visuals.gameObject.SetActive(true);
    }

    bool AcquireTarget(float now)
    {
        nextAttack = now + tuning.scanInterval;
        Vector3 origin = transform.position;
        ProbeArea(origin, tuning.range);
        float nearest = tuning.range * tuning.range;
        foreach (var collider in nearby)
        {
            if (!TryEnemy(collider, out var candidate, out _)) continue;
            float distance = ((Vector2)(GroundPoint(candidate, collider) - origin)).sqrMagnitude;
            if (distance > nearest) continue;
            nearest = distance;
            target = candidate;
            targetCollider = collider;
        }
        if (!targetCollider) return false;
        targetVersion = target.SpawnVersion;
        aimPoint = GroundPoint(target, targetCollider);
        Vector2 offset = aimPoint - origin;
        if (Mathf.Abs(offset.x) > .08f) facing = Mathf.Sign(offset.x);
        heading = offset.sqrMagnitude > .001f ? offset.normalized : Vector2.right * facing;
        return true;
    }

    void Charge(float now)
    {
        if (owner.IsStunned || !targetCollider || !targetCollider.enabled || !target ||
            target.SpawnVersion != targetVersion || !HoverWrenchWeapon.IsEnemy(target, owner.Side))
        {
            CancelCharge(now);
            return;
        }

        Vector3 currentAim = GroundPoint(target, targetCollider);
        if (now - started < tuning.chargeTime * .80f)
            aimPoint = Vector3.MoveTowards(aimPoint, currentAim, GlobalRuleManager.WeaponDeltaTime * 12f);
        Vector2 offset = aimPoint - transform.position;
        if (((Vector2)(currentAim - transform.position)).sqrMagnitude > tuning.range * tuning.range)
        {
            CancelCharge(now);
            return;
        }
        if (offset.sqrMagnitude > .001f)
        {
            float angle = Mathf.MoveTowardsAngle(Angle(heading), Angle(offset), 430f * GlobalRuleManager.WeaponDeltaTime);
            heading = Quaternion.Euler(0, 0, angle) * Vector3.right;
        }
        if (now - started < tuning.chargeTime) return;

        target = null;
        targetCollider = null;
        attackOrigin = transform.position;
        CreateDamage(hammer != null);

        switch (tuning)
        {
            case UniversalEngineerWeaponSettings.RatchetAxe _:
                Begin(Phase.Sweep, now);
                nextAttack = now + tuning.cooldown;
                strikeReach = AxeReach(0f);
                effects.StartTrail();
                break;
            case UniversalEngineerWeaponSettings.RailKnife _:
                knifePosition = KnifeRail;
                heading = ((Vector2)(aimPoint + Vector3.up * .38f - knifePosition)).normalized;
                effects.StartTrail();
                knifeDistance = tuning.range;
                Begin(Phase.Outbound, now);
                break;
            case UniversalEngineerWeaponSettings.PressureHammer _:
                aimPoint = MapCells.Instance ? MapCells.Instance.ClampToMap(aimPoint) : aimPoint;
                aimPoint.z = follow.z;
                PlayTake(hammer.dropSounds, edgeAudio, tuning.shotSound, .52f, HammerFallTime);
                hammerRaised = RaisedHammer;
                Begin(Phase.Falling, now);
                break;
        }
        if (isActiveAndEnabled) stats.OnAtt?.Invoke();
    }

    void CancelCharge(float now)
    {
        target = null;
        targetCollider = null;
        if ((IsAxe || IsKnife || hammer != null) && AudioManager.Instance) AudioManager.Instance.StopEffectsAt(effects.WeaponBody);
        Begin(Phase.Recovering, now);
        nextAttack = now + tuning.scanInterval;
    }

    void AdvanceSweep(float age)
    {
        float reach = AxeReach(Smooth(age / AxeTravelTime));
        if (reach <= strikeReach) return;
        Vector2 start = attackOrigin + (Vector3)heading * strikeReach + Vector3.up * .22f;
        Physics2D.SyncTransforms();
        Physics2D.CircleCast(start, .48f, heading, tuning.TargetFilter(), contacts, reach - strikeReach);
        foreach (var contact in contacts)
        {
            if (!TryEnemy(contact.collider, out var enemy, out var receiver)) continue;
            Vector2 offset = GroundPoint(enemy, contact.collider) - attackOrigin;
            if (Vector2.Dot(offset, heading) < 0f || !struck.Add(enemy)) continue;
            var result = Hit(enemy, receiver, facing);
            if (!isActiveAndEnabled) return;
            effects.Sparks(contact.point, heading, false);
            if (!result.missed && result.finalDamage > 0)
            {
                if (audibleHits == 0) PlayTake(axe.hitSounds, edgeAudio, tuning.hitSound, .76f);
                else if (audibleHits == 1) PlayTake(axe.followHitSounds, edgeAudio);
                audibleHits++;
            }
        }
        if (strikeReach < tuning.range * .60f && reach >= tuning.range * .60f)
        {
            effects.Scrape(attackOrigin + (Vector3)heading * reach, facing);
            PlayTake(axe.scrapeSounds, effects.BladeSkid);
        }
        strikeReach = reach;
    }

    void AdvanceKnife(float now)
    {
        float age = now - started;
        // Integrate the launch ramp analytically so low frame rates cover the same path.
        float elapsed = Mathf.Min(age, KnifeLaunchTime);
        float travelled = KnifeSpeed * (.5f * elapsed * elapsed / KnifeLaunchTime + Mathf.Max(0f, age - KnifeLaunchTime));
        float brakingDistance = (KnifeSpeed + KnifeTurnSpeed) * .5f * KnifeBrakeTime;
        float brakeAt = tuning.range - brakingDistance;
        if (travelled > brakeAt)
        {
            float time = Mathf.Clamp((travelled - brakeAt) / KnifeSpeed, 0f, KnifeBrakeTime);
            travelled = time >= KnifeBrakeTime ? tuning.range :
                brakeAt + KnifeSpeed * time - .5f * (KnifeSpeed - KnifeTurnSpeed) / KnifeBrakeTime * time * time;
        }
        float step = Mathf.Clamp(travelled - (tuning.range - knifeDistance), 0f, knifeDistance);
        if (step <= 0f) return;
        Physics2D.SyncTransforms();
        Physics2D.CircleCast(knifePosition, .30f, heading, tuning.TargetFilter(), contacts, step);
        foreach (var hit in contacts)
        {
            if (!TryEnemy(hit.collider, out var enemy, out var receiver) || !struck.Add(enemy)) continue;
            var result = Hit(enemy, receiver, facing);
            if (!isActiveAndEnabled) return;
            effects.Sparks(hit.point, heading, false);
            if (!result.missed && result.finalDamage > 0)
            {
                if (audibleHits == 0) PlayTake(knife.cutSounds, edgeAudio, tuning.hitSound, .50f);
                else if (audibleHits == 1) PlayTake(knife.pierceSounds, edgeAudio);
                audibleHits++;
            }
        }
        knifePosition += (Vector3)heading * step;
        knifeDistance -= step;
        if (knifeDistance > .0001f) return;
        knifeEnd = knifePosition;
        knifeControl = knifeEnd + (Vector3)heading * .84f + Vector3.up * .22f;
        Begin(Phase.Returning, now);
        nextAttack = now + tuning.cooldown;
    }

    void LandHammer(float now)
    {
        Begin(Phase.Waves, now);
        waveOne = waveTwo = 0f;
        effects.Landing(aimPoint);
        previousWaveAge = 0f;
        hammerGroundAudio.position = aimPoint;
        PlayTake(hammer.impactSounds, hammerGroundAudio, tuning.hitSound, .9f);
        PlayTake(hammer.outerSounds, hammerGroundAudio);
        AdvanceWaves(now, 0f);
    }

    void AdvanceWaves(float now, float age)
    {
        hammerGroundAudio.position = aimPoint;
        if (previousWaveAge < HammerRetrieveDelay && age >= HammerRetrieveDelay)
            PlayTake(hammer.retrieveSounds, edgeAudio, seconds: HammerRetrieveTime);
        float seatAt = HammerRetrieveDelay + HammerRetrieveTime;
        if (previousWaveAge < seatAt && age >= seatAt)
            PlayTake(hammer.seatSounds, effects.WeaponBody);
        previousWaveAge = age;
        float outer = Mathf.Min(WaveRadius, .34f + age * WaveSpeed);
        if (waveOne < outer) HitWave(waveOne, outer, struck, 1f);
        waveOne = outer;
        if (!isActiveAndEnabled) return;
        if (age >= WaveDelay)
        {
            if (waveTwo == 0f) PlayTake(hammer.aftershockSounds, hammerGroundAudio);
            float inner = Mathf.Min(WaveRadius, .30f + (age - WaveDelay) * WaveSpeed);
            if (waveTwo < inner) HitWave(waveTwo, inner, secondWave, .54f);
            waveTwo = inner;
        }
        if (isActiveAndEnabled && age >= WaveDelay + WaveRadius / WaveSpeed + .18f) FinishAttack(now);
    }

    void HitWave(float previous, float radius, HashSet<GameObjectProperty> hit, float multiplier)
    {
        ProbeArea(aimPoint, radius);
        foreach (var collider in nearby)
        {
            if (!TryEnemy(collider, out var enemy, out var receiver)) continue;
            Vector2 offset = GroundPoint(enemy, collider) - aimPoint;
            offset.y /= GroundAspect;
            float distance = offset.magnitude;
            if (distance > radius || distance < previous - .20f || !hit.Add(enemy)) continue;
            Hit(enemy, receiver, Mathf.Abs(offset.x) < .05f ? facing : Mathf.Sign(offset.x), multiplier);
            if (!isActiveAndEnabled) return;
        }
    }

    void BreatheFire(float now)
    {
        if (owner.IsStunned)
        {
            FinishAttack(now);
            return;
        }
        Begin(Phase.Fire, now);
        attackOrigin = transform.position;
        heading = new Vector2(facing, 0f);
        effects.Strokes.Play(WeaponStroke.Ember, MaskMouth(GuardPosition), heading, 1.3f, .30f, StrokeMotion.Sweep, .63f, 48f * facing);
        CreateDamage(true, mask.baseDamage + mask.bonusDamagePerAbsorption * (absorbed - 1));
        scorchPoint = null;
        scorched = false;
        PlayTake(mask.igniteSounds, edgeAudio, tuning.hitSound, .75f);
        PlayTake(mask.breathSounds, edgeAudio, seconds: FireTime, level: .88f + .04f * Mathf.Min(absorbed, 4));
        nextFlameCheck = now;
        strikeReach = 0f;
        if (isActiveAndEnabled) stats.OnAtt?.Invoke();
    }

    void AdvanceFire(float age)
    {
        float t = Mathf.Clamp01(age / FireTime);
        if ((t > .80f && strikeReach >= FireLength(1f)) || GlobalRuleManager.WeaponTime < nextFlameCheck) return;
        nextFlameCheck = GlobalRuleManager.WeaponTime + .024f;
        float reach = FireLength(t);
        if (reach <= .01f) return;
        strikeReach = reach;
        // Compare feet in the lane plane. The visible mouth sits above that plane.
        var origin = MaskMouth(FiringPosition(t)) - Vector3.up * .64f;
        float fullReach = FireLength(1f);
        bool targetsAhead = false;
        ProbeArea(origin, (scorched ? reach : fullReach) + .55f);
        foreach (var collider in nearby)
        {
            if (!TryEnemy(collider, out var enemy, out var receiver)) continue;
            Vector2 offset = GroundPoint(enemy, collider) - origin;
            float forward = offset.x * facing;
            if (forward < 0f || forward > fullReach || Mathf.Abs(offset.y) > .15f * DefenseScale + .24f * forward) continue;
            if (forward > reach) { targetsAhead |= !struck.Contains(enemy); continue; }
            if (!struck.Add(enemy)) continue;
            Vector3 point = GroundPoint(enemy, collider);
            var result = Hit(enemy, receiver, facing);
            if (!isActiveAndEnabled) return;
            if (!result.missed && result.finalDamage > 0 && (!scorchPoint.HasValue || (point.x - scorchPoint.Value.x) * facing > 0f))
                scorchPoint = point;
            effects.Sparks(GroundPoint(enemy, collider) + Vector3.up * .25f, heading, false);
        }
        if (!scorched && !targetsAhead && scorchPoint.HasValue)
        {
            scorched = true;
            defenseContactAudio.position = scorchPoint.Value;
            PlayTake(mask.scorchSounds, defenseContactAudio);
        }
    }

    void CreateDamage(bool magic, float? baseDamage = null)
    {
        struck.Clear();
        secondWave.Clear();
        shot = Damage.DefaultDamage;
        shot.source = gameObject;
        shot.side = owner.Side;
        shot.type = magic ? DamageType.magic : DamageType.normal;
        shot.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, baseDamage ?? tuning.baseDamage, tuning.damageMultiplier);
        shot.repel = tuning.knockback;
        shot.swingAim = new AttackAim();
    }

    Damage Hit(GameObjectProperty enemy, ICollide receiver, float direction, float multiplier = 1f)
    {
        Damage hit = shot;
        hit.target = enemy.gameObject;
        hit.collideDir = direction < 0f ? -1 : 1;
        hit.initialDamage = Mathf.Max(1, Mathf.RoundToInt(hit.initialDamage * multiplier));
        hit.repel *= Mathf.Min(1f, multiplier);
        hit.useRepelPathOnDeath = hit.repel > 0;
        return receiver.OnCollide(hit);
    }

    void ProbeArea(Vector2 origin, float range)
    {
        Physics2D.SyncTransforms();
        Physics2D.OverlapCircle(origin, range, tuning.TargetFilter(), nearby);
    }

    bool TryEnemy(Collider2D collider, out GameObjectProperty enemy, out ICollide receiver)
    {
        enemy = collider ? collider.GetComponentInParent<GameObjectProperty>() : null;
        receiver = null;
        if (!HoverWrenchWeapon.IsEnemy(enemy, owner.Side)) return false;
        receiver = enemy.GetComponent<ICollide>();
        var probe = shot;
        probe.side = owner.Side;
        probe.source = gameObject;
        return receiver != null && !receiver.IsFriendly(probe);
    }

    static Vector3 GroundPoint(GameObjectProperty enemy, Collider2D collider)
    {
        var point = enemy.transform.position;
        var bounds = collider.bounds;
        point.x = Mathf.Clamp(point.x, bounds.min.x, bounds.max.x);
        point.y = Mathf.Clamp(point.y, bounds.min.y, bounds.center.y);
        return point;
    }

    internal static bool TryIntercept(DamageSource projectile, Vector3 from, Vector3 to,
        out Vector3 contact, out Vector2 redirect)
    {
        if (projectile) return TryIntercept(projectile.damage, from, to, out contact, out redirect, projectile.transform);
        contact = default;
        redirect = default;
        return false;
    }

    internal static bool TryIntercept(Damage incoming, Vector3 from, Vector3 to,
        out Vector3 contact, out Vector2 redirect, Transform projectile = null)
    {
        contact = default;
        redirect = default;
        if (Defenders.Count == 0 || incoming.initialDamage <= 0) return false;
        HoverWorkshopWeapon selected = null;
        float nearest = float.PositiveInfinity;
        float selectedSide = 0f;
        foreach (var defender in Defenders)
        {
            if (!defender || !defender.CanGuard(incoming.side) ||
                !defender.CrossesGuard(from, to, out float t, out float side) || t >= nearest)
                continue;
            nearest = t;
            selected = defender;
            selectedSide = side;
        }
        if (!selected) return false;
        contact = Vector3.LerpUnclamped(from, to, nearest);
        redirect = selected.Intercept(contact, selectedSide, projectile);
        return true;
    }

    internal static void ConsumeProjectile(GameObject projectile)
    {
        var pool = GameObjectPool.Instance;
        if (pool && pool.GetPrefab(projectile))
            pool.Release(projectile);
        else
        {
            projectile.SetActive(false);
            Destroy(projectile);
        }
    }

    bool CanGuard(int side)
    {
        if (!OwnerAlive || owner.IsStunned || TeamRules.IsSameAlliance(owner.Side, side)) return false;
        if (phase == Phase.Idle) return GlobalRuleManager.WeaponTime >= nextAttack;
        return phase == Phase.Guarding &&
            GlobalRuleManager.WeaponTime - started < (IsMask ? MaskGuardTime : FanGuardTime) && (!IsMask || absorbed < MaskCapacity);
    }

    void StartGuard(float side, float now)
    {
        facing = side;
        absorbed = 0;
        repelled.Clear();
        lastIntercept = now;
        audibleHits = 0;
        Begin(Phase.Guarding, now);
        if (IsFan)
        {
            effects.Strokes.Play(WeaponStroke.Wind, GuardPosition, Vector2.right * side, 1.45f, .34f, StrokeMotion.Sweep, .34f, -14f * side);
            soundTake = (soundTake + 1) % Mathf.Max(1, fan.openSounds?.Length ?? 0);
            effects.WindWall.position = transform.position + new Vector3(facing * FanWallDistance, FanWallCenterY);
            Vector3 foot = effects.WindWall.position - Vector3.up * (FanWallCenterY - .26f);
            effects.Strokes.Play(WeaponStroke.WindFoot, foot, Vector2.right, 2.06f, .46f,
                aspect: .76f, delay: .065f, opacity: .92f, order: 13);
            PlayTake(fan.openSounds, effects.WeaponBody, tuning.shotSound, .45f);
            PlayTake(fan.wallSounds, effects.WindWall, seconds: FanGuardTime);
        }
        else
        {
            soundTake = (soundTake + 1) % Mathf.Max(1, mask.braceSounds?.Length ?? 0);
            effects.Strokes.Play(WeaponStroke.HeatRing, GuardPosition, Vector2.right, 1.8f, .4f,
                StrokeMotion.Contract, turn: 107f * side, opacity: .9f, order: 8);
            PlayTake(mask.braceSounds, edgeAudio, tuning.shotSound, .45f);
        }
    }

    void CheckMeleeGuard(float now)
    {
        if (now < nextMeleeScan) return;
        nextMeleeScan = now + .055f;
        float reach = IsFan ? FanWallDistance : 1.48f;
        Vector2 origin = transform.position;
        ProbeArea(origin, reach);
        float nearest = float.PositiveInfinity;
        float side = facing;
        bool seeking = phase == Phase.Idle;
        foreach (var collider in nearby)
        {
            if (!TryEnemy(collider, out var enemy, out _) || enemy.isRemoteAtk || enemy.troopTag == TroopTag.Ranged ||
                !enemy.TryGetComponent<CharacterAI>(out var troop) || !troop.isActiveAndEnabled) continue;
            // Some siege/support prefabs use long attack rectangles without the ranged flag.
            if (enemy.troopTag != TroopTag.Melee && enemy.troopTag != TroopTag.Tank && enemy.atkRange.x > 4) continue;
            Vector2 offset = (Vector2)GroundPoint(enemy, collider) - origin;
            float distance = offset.sqrMagnitude;
            if (distance > reach * reach) continue;
            float outward = Mathf.Abs(offset.x) < .02f ? facing : Mathf.Sign(offset.x);
            if (seeking)
            {
                if (distance >= nearest) continue;
                nearest = distance;
                side = outward;
                continue;
            }
            if (outward != facing || !repelled.Add((enemy, enemy.SpawnVersion))) continue;
            lastIntercept = now;
            effects.Sparks(collider.bounds.center, Vector2.right * outward, IsFan);
            if (IsMask)
                effects.Strokes.Play(WeaponStroke.Pressure, collider.bounds.center, Vector2.right * outward,
                    1.12f, .26f, travel: .25f, aspect: 1.25f);
            if (enemy.blockHits > 0) continue;
            float distanceToPush = GuardMeleePushDistance * enemy.repelTakenMultiplier / Mathf.Max(.1f, enemy.antiRepel);
            enemy.StartRepel(enemy.transform.position, outward * distanceToPush);
            if (distanceToPush > 0f && audibleHits++ == 0)
            {
                defenseContactAudio.position = enemy.transform.position;
                PlayTake(IsMask ? mask.repelSounds : fan.pushSounds, defenseContactAudio);
            }
        }
        if (seeking && nearest < float.PositiveInfinity)
            StartGuard(side, now);
    }

    bool CrossesGuard(Vector3 from, Vector3 to, out float t, out float side)
    {
        var point = transform.position;
        side = from.x >= point.x ? 1f : -1f;
        t = 0f;
        if (phase == Phase.Guarding && side != facing) return false;
        float change = (to.x - from.x) * side;
        if (change >= -.0001f) return false;
        float plane = point.x + side * (IsMask ? 1.48f : FanWallDistance);
        // A shot may be spawned inside the protected span, especially by a nearby unit.
        t = Mathf.Max(0f, (plane - from.x) / (to.x - from.x));
        if (t > 1f) return false;
        float y = Mathf.LerpUnclamped(from.y, to.y, t) - point.y;
        return IsMask ? y >= -.45f && y <= 2.05f : Mathf.Abs(y - FanWallCenterY) <= FanWallHeight * .5f;
    }

    Vector2 Intercept(Vector3 contact, float side, Transform projectile)
    {
        if (phase == Phase.Idle)
            StartGuard(side, GlobalRuleManager.WeaponTime);
        lastIntercept = GlobalRuleManager.WeaponTime;
        absorbed++;
        if (IsMask)
        {
            effects.Absorb(contact);
            PlayTake(mask.swallowSounds, edgeAudio, variationOffset: absorbed - 1);
            return Vector2.zero;
        }
        float height = contact.y - transform.position.y - .70f;
        float vertical = Mathf.Abs(height) < .06f ? (absorbed % 2 == 0 ? -1f : 1f) : Mathf.Sign(height);
        var redirect = new Vector2(side * .48f, vertical).normalized;
        effects.Strokes.Play(WeaponStroke.Wind, contact, redirect, .95f, .28f, StrokeMotion.Sweep, .46f, 28f * side);
        effects.Sparks(contact, redirect, true);
        defenseContactAudio.position = contact;
        PlayTake(fan.flickSounds, defenseContactAudio, variationOffset: absorbed - 1);
        PlayTake(fan.slipSounds, projectile ? projectile : defenseContactAudio, variationOffset: absorbed - 1);
        return redirect;
    }

    void Begin(Phase next, float now)
    {
        entryPosition = bodyPosition;
        entryAngle = bodyAngle;
        entrySize = bodySize;
        entryOpen = fanOpen;
        if (next == Phase.Charging) vented = false;
        if (axe != null)
        {
            if (next == Phase.Charging)
            {
                soundTake = (soundTake + 1) % Mathf.Max(1, axe.drawbackSounds?.Length ?? 0);
                PlayTake(axe.drawbackSounds, effects.WeaponBody, seconds: tuning.chargeTime);
            }
            else if (next == Phase.Sweep)
            {
                axeSwept = true;
                audibleHits = 0;
                PlayTake(axe.swingSounds, edgeAudio, tuning.shotSound, .52f);
            }
            else if (next == Phase.Recovering && axeSwept)
                PlayTake(axe.recoverSounds, edgeAudio, seconds: RecoveryTime);
        }
        if (knife != null)
        {
            switch (next)
            {
                case Phase.Charging:
                    soundTake = (soundTake + 1) % Mathf.Max(1, knife.railSounds?.Length ?? 0);
                    PlayTake(knife.railSounds, effects.WeaponBody, seconds: tuning.chargeTime);
                    break;
                case Phase.Outbound:
                    audibleHits = 0;
                    float travelTime = tuning.range / KnifeSpeed + .5f * (KnifeLaunchTime + KnifeBrakeTime * (1f - KnifeTurnSpeed / KnifeSpeed));
                    PlayTake(knife.releaseSounds, effects.WeaponBody, tuning.shotSound, .52f);
                    PlayTake(knife.outboundSounds, edgeAudio, seconds: travelTime);
                    break;
                case Phase.Returning:
                    PlayTake(knife.turnSounds, edgeAudio);
                    PlayTake(knife.inboundSounds, edgeAudio, seconds: KnifeReturnTime);
                    break;
                case Phase.Recovering when phase == Phase.Returning:
                    PlayTake(knife.catchSounds, effects.WeaponBody);
                    break;
            }
        }
        if (hammer != null && next == Phase.Charging)
        {
            soundTake = (soundTake + 1) % Mathf.Max(1, hammer.liftSounds?.Length ?? 0);
            PlayTake(hammer.liftSounds, effects.WeaponBody, seconds: tuning.chargeTime);
        }
        phase = next;
        started = now;
    }

    void FinishAttack(float now)
    {
        if (IsMask)
        {
            if (phase == Phase.Fire) PlayTake(mask.embersSounds, edgeAudio);
            PlayTake(mask.settleSounds, effects.WeaponBody);
        }
        if (IsFan) PlayTake(fan.foldSounds, effects.WeaponBody, seconds: RecoveryTime);
        Begin(Phase.Recovering, now);
        nextAttack = now + tuning.cooldown;
    }

    // All landmarks are measured on the original unflipped cutouts. Angles rotate the
    // complete rigid body. The axe edge and hammer nose stay on their authored paths.
    static readonly Vector2 KnifeTip = new Vector2(-.37f, -.44f);
    static readonly Vector2 AxeEdge = new Vector2(-.26f, -.33f);
    static readonly Vector2 HammerNose = new Vector2(-.33f, -.435f);
    const float AxeSize = 1.72f;
    const float HammerSize = 1.60f;
    float RestSize => IsFan ? 1.55f : IsMask ? 1.28f : IsKnife ? 1.10f : 1.40f;
    Vector3 KnifeRail => transform.position + Vector3.up * .38f - (Vector3)heading * .24f;
    Vector3 RaisedHammer => aimPoint + new Vector3(-facing * .26f, 2.70f);
    Vector3 GuardPosition => transform.position + new Vector3(facing * (IsMask ? 1.4f : 1.65f), .88f);
    float HammerAngle => -90f - Angle(HammerNose);
    static float Angle(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
    static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, t);
    static Vector3 Offset(Vector2 landmark, float angle, float size) =>
        Quaternion.Euler(0, 0, angle) * (Vector3)(landmark * size);

    float AxeReach(float t) => Mathf.Lerp(-.48f, tuning.range, t);

    void AxePose(Vector3 origin, float t, out Vector3 center, out float angle)
    {
        // At the end of the stroke the haft is above and behind the cutting edge.
        angle = Angle(heading) + 130f + facing * Mathf.Lerp(-150f, -28f, t);
        var edge = origin + (Vector3)heading * AxeReach(t) +
            Vector3.up * (Mathf.Lerp(1.05f, .17f, t) - .45f * Mathf.Sin(t * Mathf.PI));
        center = edge - Offset(AxeEdge, angle, AxeSize);
    }

    void Draw(float now)
    {
        effects.BeginFrame(now);
        float age = now - started;
        float idleAngle = Mathf.Sin(now * 2.8f) * 3f * tuning.motion;
        Vector3 position = follow;
        float angle = idleAngle, size = RestSize, open = .30f;
        switch (phase)
        {
            case Phase.Charging:
                float t = Smooth(age / tuning.chargeTime);
                if (IsAxe)
                {
                    AxePose(transform.position, 0f, out position, out angle);
                    size = AxeSize;
                }
                else if (IsKnife)
                {
                    angle = Angle(heading) + 130f;
                    position = KnifeRail - Offset(KnifeTip, angle, size);
                    effects.Rail(KnifeRail, heading, t);
                }
                else
                {
                    position = RaisedHammer;
                    angle = HammerAngle - facing * 74f;
                    size = HammerSize;
                    effects.Telegraph(aimPoint, t);
                }
                position = Vector3.Lerp(entryPosition, position, t) + Vector3.up * (.22f * Mathf.Sin(t * Mathf.PI));
                angle = Mathf.LerpAngle(entryAngle, angle, t);
                size = Mathf.Lerp(entrySize, size, t);
                if (!IsKnife)
                {
                    var detail = IsAxe ? new Vector2(-.16f, -.15f) : new Vector2(-.05f, .045f);
                    var hub = position + Offset(detail, angle, size);
                    effects.Pressure(hub, t, IsAxe);
                    if (!vented && t >= .75f)
                    {
                        effects.Vent(hub, IsAxe ? Vector2.up : new Vector2(-facing * .62f, 1f));
                        if (IsAxe) PlayTake(axe.clutchSounds, effects.WeaponBody);
                        else if (hammer != null) PlayTake(hammer.valveSounds, effects.WeaponBody);
                        vented = true;
                    }
                }
                break;
            case Phase.Sweep:
                float cut = Smooth(age / AxeTravelTime);
                AxePose(attackOrigin, cut, out position, out angle);
                size = AxeSize;
                effects.Trail(position + Offset(AxeEdge, angle, size), .28f, false, now);
                break;
            case Phase.Outbound:
                angle = Angle(heading) + 130f;
                position = knifePosition - Offset(KnifeTip, angle, size);
                effects.Trail(position, .14f, false, now);
                break;
            case Phase.Returning:
                float back = Mathf.Clamp01(age / KnifeReturnTime);
                position = KnifeReturnPoint(back, out var tangent);
                angle = Mathf.MoveTowardsAngle(bodyAngle, Angle(tangent) + 130f, 780f * GlobalRuleManager.WeaponDeltaTime);
                position -= Offset(KnifeTip, angle, size) * (1f - Smooth(back));
                effects.Trail(position, .085f, true, now);
                break;
            case Phase.Falling:
                float fall = Mathf.Clamp01(age / HammerFallTime);
                float gravity = fall * fall;
                size = HammerSize;
                angle = Mathf.LerpAngle(HammerAngle - facing * 74f, HammerAngle, Smooth(fall));
                position = Vector3.Lerp(hammerRaised, aimPoint - Offset(HammerNose, HammerAngle, size), gravity);
                effects.HammerDrop(position + Offset(HammerNose, angle, size), aimPoint, fall);
                break;
            case Phase.Waves:
                float lift = Smooth((age - HammerRetrieveDelay) / HammerRetrieveTime);
                float rebound = Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / .15f)) * .115f;
                size = Mathf.Lerp(HammerSize, RestSize, lift);
                angle = Mathf.LerpAngle(HammerAngle, idleAngle, lift);
                position = Vector3.Lerp(aimPoint - Offset(HammerNose, HammerAngle, HammerSize), follow, lift)
                    + Vector3.up * rebound;
                effects.Waves(aimPoint, waveOne, waveTwo, age, WaveRadius, WaveDelay, WaveSpeed, GroundAspect);
                break;
            case Phase.Guarding:
                float deploy = Smooth(age / (IsMask ? .17f : .20f));
                float reaction = Mathf.Exp(-14f * (now - lastIntercept)) * Mathf.Sin((now - lastIntercept) * 28f);
                position = DefenseTravel(GuardPosition, deploy) - Vector3.right * (facing * reaction * .14f);
                angle = Mathf.LerpAngle(entryAngle, facing * (IsMask ? 5f : -16f), deploy) + facing * reaction * 5f;
                open = Mathf.Lerp(entryOpen, 1f, deploy);
                if (IsFan)
                    effects.Wind(transform.position + new Vector3(facing * FanWallDistance, FanWallCenterY),
                        facing, age / FanGuardTime, FanWallHeight, 1.36f * DefenseScale);
                else if (absorbed > 0) effects.DrawAbsorption(MaskMouth(position), now, absorbed);
                break;
            case Phase.Fire:
                float blow = Mathf.Clamp01(age / FireTime);
                position = FiringPosition(blow);
                angle = facing * (5f + 9f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(blow * 2.3f)));
                effects.Fire(MaskMouth(position), facing, FireLength(blow), blow, DefenseScale);
                break;
            case Phase.Recovering:
                float ease = Smooth(age / RecoveryTime);
                position = IsDefense ? DefenseTravel(follow, ease) : Vector3.Lerp(entryPosition, follow, ease);
                angle = Mathf.LerpAngle(entryAngle, idleAngle, ease);
                size = Mathf.Lerp(entrySize, RestSize, ease);
                open = Mathf.Lerp(entryOpen, open, ease);
                break;
        }
        bodyPosition = position;
        bodyAngle = angle;
        bodySize = size;
        fanOpen = open;
        effects.Body(position, angle, size, open);
    }

    Vector3 MaskMouth(Vector3 center) => center + Offset(new Vector2(0f, -.195f), bodyAngle, RestSize);
    Vector3 FiringPosition(float t) => GuardPosition - Vector3.right * (facing * .18f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 2.3f)));
    float FireLength(float t) => DefenseScale * (tuning.range - .75f) * Smooth(t / .40f);

    Vector3 DefenseTravel(Vector3 destination, float t)
    {
        var point = Vector3.Lerp(entryPosition, destination, t);
        // Route below the face when deploying to the left or returning to the right.
        if ((entryPosition.x - transform.position.x) * (destination.x - transform.position.x) < 0f)
            point.y -= .72f * Mathf.Sin(t * Mathf.PI);
        return point;
    }

    Vector3 KnifeReturnPoint(float t, out Vector3 tangent)
    {
        t += t * t * (1f - t);
        Vector3 approach = follow - (Vector3)heading * .55f + Vector3.up * 1.85f;
        float u = 1f - t;
        tangent = u * u * (knifeControl - knifeEnd) + 2f * u * t * (approach - knifeControl) + t * t * (follow - approach);
        return u * u * u * knifeEnd + 3f * u * u * t * knifeControl + 3f * u * t * t * approach + t * t * t * follow;
    }

    void PlayTake(AudioClip[] takes, Transform source, AudioClip fallback = null, float fallbackGain = 1f,
        float seconds = 0f, float level = 1f, int variationOffset = 0)
    {
        if (soundTake < 0) return;
        var clip = takes?.Length > 0 ? takes[(soundTake + variationOffset) % takes.Length] : null;
        float gain = tuning.volume * level;
        float pitch = clip && seconds > 0f ? Mathf.Clamp(clip.length / seconds, .1f, 3f) : 1f;
        if (!clip) { clip = fallback; gain *= fallbackGain; }
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 100, source, gain, pitch, followPan: IsKnife || hammer != null || IsDefense);
    }
}
