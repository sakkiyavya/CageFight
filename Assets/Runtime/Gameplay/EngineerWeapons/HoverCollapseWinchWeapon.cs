using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverCollapseWinchWeapon : MonoBehaviour
{
    enum Phase { Idle, Charging, Flight, Pull, Hold, Burst }

    struct CapturedTroop
    {
        public CharacterAI ai;
        public GameObjectProperty troop;
        public int version;
        public Vector3 start, end;
    }

    static UniversalEngineerWeaponSettings.CollapseWinch Tuning => UniversalEngineerWeaponSettings.Current.collapseWinch;
    const float GroundAspect = .52f;
    const float BurstTime = .66f;
    readonly List<Collider2D> nearby = new List<Collider2D>(32);
    readonly List<CapturedTroop> captured = new List<CapturedTroop>(16);
    readonly HashSet<GameObjectProperty> seen = new HashSet<GameObjectProperty>();
    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D targetCollider;
    int targetVersion;
    SpriteRenderer ownerArt;
    Transform visuals;
    Transform fieldAudio;
    int soundTake;
    CollapseWinchEffects effects;
    Phase phase;
    Damage shot;
    float started, nextAttack, flightTime, aimAngle;
    bool positioned;
    Vector3 follow, velocity, origin, anchor;

    public static bool HasArt() => Tuning.bodyTexture && Tuning.projectileTexture;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();
        visuals = new GameObject("CollapseWinchVisuals").transform;
        visuals.SetParent(transform, false);
        fieldAudio = new GameObject("Winch field audio").transform;
        fieldAudio.SetParent(visuals, false);
        effects = new CollapseWinchEffects(visuals, ownerArt, Tuning.bodyTexture, Tuning.projectileTexture);
    }

    void OnEnable()
    {
        nextAttack = float.PositiveInfinity;
        aimAngle = 0;
        soundTake = -1;
    }

    void OnDisable() => ResetAttack();

    void ResetAttack()
    {
        ReleaseTroops();
        target = null;
        targetCollider = null;
        phase = Phase.Idle;
        positioned = false;
        nextAttack = float.PositiveInfinity;
        if (!visuals) return;
        StopAudio(effects.Body);
        StopAudio(effects.Crystal);
        StopAudio(fieldAudio);
        effects.Clear();
        visuals.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (!owner || !owner.isActiveAndEnabled || owner.CurrentHp <= 0 || !stats || stats.isDead)
        {
            if (positioned) ResetAttack();
            return;
        }
        if (GlobalRuleManager.WeaponDeltaTime <= 0 || !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, Tuning.cooldown))
            return;

        float now = GlobalRuleManager.WeaponTime;
        UpdateFollow(now);
        switch (phase)
        {
            case Phase.Idle:
                if (!owner.IsStunned && now >= nextAttack && TryAim())
                {
                    StartPhase(Phase.Charging, now);
                    effects.Vent(follow, aimAngle);
                    soundTake = (soundTake + 1) % Mathf.Max(1, Tuning.windSounds?.Length ?? 0);
                    Play(Tuning.windSounds, effects.Body, Tuning.chargeSound, .38f, seconds: Tuning.chargeTime);
                }
                break;
            case Phase.Charging:
                Charge(now);
                break;
            case Phase.Flight:
                if (now - started >= flightTime) Land(now);
                break;
            case Phase.Pull:
                MoveTroops(Mathf.SmoothStep(0, 1, (now - started) / Tuning.pullTime));
                if (now - started >= Tuning.pullTime)
                {
                    StartPhase(Phase.Hold, now);
                    StopAudio(fieldAudio);
                    Play(Tuning.latchSounds, fieldAudio, Tuning.collapseSound, .30f, 1.25f);
                }
                break;
            case Phase.Hold:
                MoveTroops(1f);
                if (now - started >= Tuning.holdTime) Explode(now);
                break;
            case Phase.Burst:
                if (now - started >= BurstTime) phase = Phase.Idle;
                break;
        }
        if (isActiveAndEnabled) Draw(now);
    }

    void UpdateFollow(float now)
    {
        var desired = Tuning.FollowPosition(transform.position, now);
        if (!positioned || (desired - follow).sqrMagnitude > 16f)
        {
            positioned = true;
            follow = desired;
            velocity = Vector3.zero;
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref velocity, Tuning.followSmoothTime);

        var scale = transform.lossyScale;
        visuals.rotation = Quaternion.identity;
        visuals.localScale = new Vector3(InverseScale(scale.x), InverseScale(scale.y), InverseScale(scale.z));
        visuals.gameObject.SetActive(true);
    }

    static float InverseScale(float scale) => Mathf.Abs(scale) > .001f ? 1f / scale : 1f;

    bool TryAim()
    {
        nextAttack = GlobalRuleManager.WeaponTime + Tuning.scanInterval;
        Search(transform.position, Tuning.range);
        float nearest = Tuning.range * Tuning.range;
        foreach (var collider in nearby)
        {
            if (!TryEnemy(collider, out var candidate, out _)) continue;
            float distance = ((Vector2)(GroundPoint(candidate, collider) - transform.position)).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            target = candidate;
            targetCollider = collider;
        }
        if (!targetCollider) return false;
        targetVersion = target.SpawnVersion;
        return true;
    }

    void Charge(float now)
    {
        bool valid = !owner.IsStunned && targetCollider && targetCollider.enabled && target &&
            target.SpawnVersion == targetVersion && HoverWrenchWeapon.IsEnemy(target, owner.Side);
        if (valid)
        {
            anchor = ClampToMap(GroundPoint(target, targetCollider));
            anchor.z = follow.z;
            valid = ((Vector2)(anchor - transform.position)).sqrMagnitude <= Tuning.range * Tuning.range;
        }
        if (!valid)
        {
            StopAudio(effects.Body);
            target = null;
            targetCollider = null;
            phase = Phase.Idle;
            nextAttack = now + Tuning.scanInterval;
            return;
        }

        Vector2 aim = anchor - follow;
        float desiredAngle = aim.sqrMagnitude > .0001f ? Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg : aimAngle;
        aimAngle = Mathf.MoveTowardsAngle(aimAngle, desiredAngle, GlobalRuleManager.WeaponDeltaTime * 260f);
        if (now - started < Tuning.chargeTime || Mathf.Abs(Mathf.DeltaAngle(aimAngle, desiredAngle)) > 5f) return;

        origin = follow + (Vector3)AimDirection * .48f;
        flightTime = Mathf.Clamp(Vector2.Distance(origin, anchor) / Tuning.flightSpeed, .29f, .62f);
        shot = Damage.DefaultDamage;
        shot.source = gameObject;
        shot.side = owner.Side;
        shot.type = DamageType.magic;
        shot.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.damageMultiplier);
        shot.swingAim = new AttackAim();
        target = null;
        targetCollider = null;
        StartPhase(Phase.Flight, now);
        effects.Launch(origin, AimDirection);
        StopAudio(effects.Body);
        effects.Crystal.position = origin;
        Play(Tuning.castSounds, effects.Body, Tuning.shotSound, .52f);
        Play(Tuning.flightSounds, effects.Crystal, seconds: flightTime);
        stats.OnAtt?.Invoke();
    }

    Vector2 AimDirection => Quaternion.Euler(0, 0, aimAngle) * Vector3.right;

    void Land(float now)
    {
        StartPhase(Phase.Pull, now);
        effects.Land(anchor, Tuning.radius, Tuning.pullTime);
        StopAudio(effects.Crystal);
        fieldAudio.position = anchor;
        Play(Tuning.anchorSounds, fieldAudio, Tuning.collapseSound, .48f, .86f);
        Play(Tuning.drawSounds, fieldAudio, seconds: Tuning.pullTime);
        Search(anchor, Tuning.radius);
        seen.Clear();
        foreach (var collider in nearby)
        {
            if (!TryEnemy(collider, out var troop, out _) || !InsideField(GroundPoint(troop, collider)) ||
                !troop.TryGetComponent<CharacterAI>(out var ai) || !ai.isActiveAndEnabled ||
                ai.CollapseWinch || troop.MinecartCarrier || troop.isRepel || troop.blockHits > 0 || !seen.Add(troop))
                continue;

            Vector3 start = troop.transform.position;
            Vector3 offset = start - anchor;
            offset.z = 0;
            float pull = Mathf.Clamp01(.84f * troop.repelTakenMultiplier / Mathf.Max(.8f, troop.antiRepel));
            float distance = offset.magnitude;
            Vector3 end = start - offset * Mathf.Min(pull, Mathf.Max(0, 1f - .19f / Mathf.Max(.19f, distance)));
            ai.CollapseWinch = this;
            captured.Add(new CapturedTroop { ai = ai, troop = troop, version = troop.SpawnVersion, start = start, end = ClampToMap(end) });
        }
    }

    void MoveTroops(float progress)
    {
        for (int i = captured.Count - 1; i >= 0; i--)
        {
            var entry = captured[i];
            if (!entry.ai || entry.ai.CollapseWinch != this || !entry.ai.isActiveAndEnabled ||
                !entry.troop || entry.troop.SpawnVersion != entry.version ||
                !HoverWrenchWeapon.IsEnemy(entry.troop, owner.Side) || entry.troop.isRepel || entry.troop.MinecartCarrier)
            {
                Release(entry);
                captured.RemoveAt(i);
                continue;
            }
            entry.troop.transform.position = Vector3.Lerp(entry.start, entry.end, progress);
        }
    }

    void Release(CapturedTroop entry)
    {
        if (entry.ai && entry.ai.CollapseWinch == this)
            entry.ai.CollapseWinch = null;
    }

    void ReleaseTroops()
    {
        foreach (var entry in captured) Release(entry);
        captured.Clear();
    }

    void Explode(float now)
    {
        ReleaseTroops();
        StartPhase(Phase.Burst, now);
        nextAttack = now + Tuning.cooldown;
        effects.Explode(anchor);
        Play(Tuning.breakSounds, fieldAudio, Tuning.hitSound, .9f);
        Play(Tuning.waveSounds, fieldAudio);

        Search(anchor, Tuning.radius);
        seen.Clear();
        foreach (var collider in nearby)
        {
            if (!TryEnemy(collider, out var enemy, out var receiver)) continue;
            Vector3 point = GroundPoint(enemy, collider);
            if (!InsideField(point) || !seen.Add(enemy)) continue;
            Damage hit = shot;
            hit.target = enemy.gameObject;
            float direction = point.x - anchor.x;
            hit.collideDir = Mathf.Abs(direction) < .04f ? (int)Mathf.Sign(anchor.x - origin.x) : direction < 0 ? -1 : 1;
            hit.repel = Tuning.knockback;
            hit.useRepelPathOnDeath = true;
            receiver.OnCollide(hit);
            if (!isActiveAndEnabled) return;
        }
    }

    bool InsideField(Vector3 position)
    {
        Vector2 offset = position - anchor;
        offset.y /= GroundAspect;
        return offset.sqrMagnitude <= Tuning.radius * Tuning.radius;
    }

    void Search(Vector2 center, float radius)
    {
        Physics2D.SyncTransforms();
        Physics2D.OverlapCircle(center, radius, Tuning.TargetFilter(), nearby);
    }

    bool TryEnemy(Collider2D collider, out GameObjectProperty enemy, out ICollide receiver)
    {
        enemy = collider ? collider.GetComponentInParent<GameObjectProperty>() : null;
        receiver = null;
        if (!HoverWrenchWeapon.IsEnemy(enemy, owner.Side)) return false;
        receiver = enemy.GetComponent<ICollide>();
        var probe = Damage.DefaultDamage;
        probe.source = gameObject;
        probe.side = owner.Side;
        probe.type = DamageType.magic;
        return receiver != null && !receiver.IsFriendly(probe);
    }

    static Vector3 GroundPoint(GameObjectProperty enemy, Collider2D collider)
    {
        Vector3 position = enemy.transform.position;
        var bounds = collider.bounds;
        position.x = Mathf.Clamp(position.x, bounds.min.x, bounds.max.x);
        position.y = Mathf.Clamp(position.y, bounds.min.y, bounds.center.y);
        return position;
    }

    static Vector3 ClampToMap(Vector3 position) => MapCells.Instance ? MapCells.Instance.ClampToMap(position) : position;

    void StartPhase(Phase state, float now)
    {
        phase = state;
        started = now;
    }

    void Draw(float now)
    {
        if (phase == Phase.Pull || phase == Phase.Hold || phase == Phase.Burst)
            fieldAudio.position = anchor;
        float age = now - started;
        float charge = phase == Phase.Charging ? Mathf.Clamp01(age / Tuning.chargeTime) : 0f;
        float recoil = phase == Phase.Flight ? Mathf.Exp(-age * 15f) : 0f;
        if (phase == Phase.Idle)
            aimAngle = Mathf.MoveTowardsAngle(aimAngle, Mathf.Sin(now * 4f) * 4f * Tuning.motion, GlobalRuleManager.WeaponDeltaTime * 180f);
        Vector3 body = follow - (Vector3)AimDirection * ((.13f * charge + .21f * recoil) * Tuning.motion);
        effects.BeginFrame(body, aimAngle, charge, now);
        switch (phase)
        {
            case Phase.Flight: effects.DrawFlight(origin, anchor, age / flightTime); break;
            case Phase.Pull: effects.DrawPull(anchor, Tuning.radius, GroundAspect, age / Tuning.pullTime, now); break;
            case Phase.Hold: effects.DrawHold(anchor, age / Tuning.holdTime, now); break;
            case Phase.Burst: effects.DrawBurst(anchor, Tuning.radius, GroundAspect, age / BurstTime); break;
        }
    }

    static void StopAudio(Transform source)
    {
        if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(source);
    }

    void Play(AudioClip[] takes, Transform source, AudioClip fallback = null, float fallbackGain = 1f,
        float fallbackPitch = 1f, float seconds = 0f)
    {
        var clip = takes?.Length > 0 ? takes[soundTake % takes.Length] : null;
        float gain = Tuning.volume;
        float pitch = clip && seconds > 0f ? Mathf.Clamp(clip.length / seconds, .1f, 3f) : 1f;
        if (!clip) { clip = fallback; gain *= fallbackGain; pitch = fallbackPitch; }
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, source, gain, pitch);
    }
}
