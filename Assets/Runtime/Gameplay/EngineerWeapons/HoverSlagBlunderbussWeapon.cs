using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverSlagBlunderbussWeapon : MonoBehaviour
{
    const float BodyWidth = 1.24f;
    const float MuzzleDistance = .53f;
    const float VentDelay = .12f;
    const float VentDuration = .38f;
    const float VentOpenTime = .085f;
    const float VentCloseTime = .10f;
    const float AimTolerance = 5f;
    static UniversalEngineerWeaponSettings.SlagBlunderbuss Tuning => UniversalEngineerWeaponSettings.Current.slagBlunderbuss;

    readonly List<Collider2D> nearby = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    EngineerController owner;
    GameObjectProperty stats;
    SpriteRenderer ownerArt, body, ventBody;
    Transform visuals;
    UniversalWeaponAccents accents;
    SlagBlunderbussBarrage barrage;
    Collider2D lockedCollider;
    Vector2 lockedLocalCenter;
    Vector3 follow, followVelocity;
    Vector2 heading;
    float chargeStartedAt, steadySince, firedAt, nextScan, nextShot;
    float chargeVisual, windupVisual, aimAngularVelocity, previousTargetAngle;
    bool positioned, ventPending;
    int soundTake;
    bool sprayPending;
    // Two audible contacts preserve the individual splashes even in a dense crowd.
    readonly Vector2[] contactPoints = new Vector2[2];
    readonly float[] contactTimes = new float[2];
    readonly Transform[] contactOrigins = new Transform[2];

    public static bool HasArt() => Tuning.bodyTexture;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();

        visuals = new GameObject("SlagBlunderbussVisuals").transform;
        visuals.SetParent(transform, false);
        for (int i = 0; i < contactOrigins.Length; i++)
        {
            contactOrigins[i] = new GameObject("Slag contact audio").transform;
            contactOrigins[i].SetParent(visuals, false);
        }
        var art = new GameObject("SlagBlunderbussBody");
        art.transform.SetParent(visuals, false);
        body = art.AddComponent<SpriteRenderer>();
        if (ownerArt) body.sharedMaterial = ownerArt.sharedMaterial;
        body.sprite = UniversalEngineerWeaponSettings.SpriteFor(Tuning.bodyTexture, false);
        body.enabled = false;
        var openArt = UniversalEngineerWeaponSettings.SpriteFor(Tuning.openValveTexture, false);
        if (openArt)
        {
            var valveFrame = new GameObject("SlagBlunderbussOpenValve");
            valveFrame.transform.SetParent(art.transform, false);
            ventBody = valveFrame.AddComponent<SpriteRenderer>();
            ventBody.sprite = openArt;
            ventBody.sharedMaterial = body.sharedMaterial;
            ventBody.enabled = false;
        }
        accents = new UniversalWeaponAccents(visuals, ownerArt);
    }

    void OnEnable() => ResetAttack();

    void OnDisable()
    {
        if (!visuals) return;
        ResetAttack();
        visuals.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (barrage) Destroy(barrage.gameObject);
    }

    void ResetAttack()
    {
        positioned = ventPending = false;
        sprayPending = false;
        soundTake = -1;
        for (int i = 0; i < contactOrigins.Length; i++)
        {
            contactTimes[i] = float.PositiveInfinity;
            StopAudio(contactOrigins[i]);
        }
        StopAudio(visuals);
        if (ventBody) StopAudio(ventBody.transform);
        if (barrage)
        {
            StopAudio(barrage.transform);
            StopAudio(barrage.SecondRowLead.transform);
        }
        ClearTarget();
        heading = Vector2.right;
        chargeVisual = windupVisual = aimAngularVelocity = 0f;
        nextScan = 0f;
        nextShot = float.PositiveInfinity;
        firedAt = float.NegativeInfinity;
        body.enabled = false;
        if (ventBody) ventBody.enabled = false;
        accents.Clear();
        if (barrage) barrage.Stop();
        nearby.Clear();
        struck.Clear();
    }

    void LateUpdate()
    {
        bool alive = owner && owner.isActiveAndEnabled && stats && !stats.isDead && owner.CurrentHp > 0;
        if (!alive)
        {
            if (visuals.gameObject.activeSelf) ResetAttack();
            visuals.gameObject.SetActive(false);
            return;
        }

        visuals.gameObject.SetActive(true);
        if (GlobalRuleManager.WeaponDeltaTime <= 0f ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextShot, Tuning.cooldown)) return;
        float now = GlobalRuleManager.WeaponTime;
        Vector3 desired = Tuning.FollowPosition(transform.position, now);
        if (!positioned || (desired - follow).sqrMagnitude > 16f)
        {
            follow = desired;
            followVelocity = Vector3.zero;
            positioned = true;
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref followVelocity, Tuning.followSmoothTime);

        Vector3 scale = transform.lossyScale;
        visuals.localScale = new Vector3(InverseScale(scale.x), InverseScale(scale.y), 1f);
        visuals.rotation = Quaternion.identity;
        bool ready = UpdateAim(now, out var damage);
        DrawWeapon(now);
        if (ready && !owner.IsStunned) Fire(now, damage);
        if (!isActiveAndEnabled || !positioned) return;
        UpdateBarrageAudio(now);
        accents.Draw(now);
    }

    static float InverseScale(float value) => Mathf.Abs(value) > .001f ? 1f / value : 1f;

    bool UpdateAim(float now, out Damage damage)
    {
        damage = Damage.DefaultDamage;
        if (now < nextShot)
        {
            if (now - firedAt >= VentDelay + VentDuration)
                ReturnToIdleAim();
            return false;
        }

        damage.source = gameObject;
        damage.side = owner.Side;
        float searchRange = Tuning.range + MuzzleDistance;
        if (!TryReceiver(lockedCollider, damage, out _, out _) ||
            !TargetInRange(searchRange))
            FindTarget(now, damage, searchRange);

        if (!lockedCollider)
        {
            ReturnToIdleAim();
            return false;
        }

        Vector2 offset = TargetCenter() - (Vector2)follow;
        Vector2 aim = offset.sqrMagnitude > .0001f ? offset.normalized : heading;
        float desiredAngle = AngleOf(aim);
        float trackingDelta = float.IsNaN(previousTargetAngle) ? 0f : Mathf.DeltaAngle(previousTargetAngle, desiredAngle);
        previousTargetAngle = desiredAngle;
        TurnTowards(desiredAngle, Tuning.aimTurnSpeed, trackingDelta);
        bool ready = now - chargeStartedAt >= Tuning.chargeTime && Vector2.Angle(heading, aim) <= AimTolerance;
        if (!ready)
        {
            steadySince = float.PositiveInfinity;
            return false;
        }

        if (float.IsPositiveInfinity(steadySince)) steadySince = now;
        return now - steadySince >= Tuning.aimHoldTime;
    }

    void ClearTarget()
    {
        if (lockedCollider && body) StopAudio(body.transform);
        lockedCollider = null;
        previousTargetAngle = float.NaN;
        steadySince = float.PositiveInfinity;
    }

    void FindTarget(float now, Damage damage, float searchRange)
    {
        ClearTarget();
        if (now < nextScan) return;
        nextScan = now + Tuning.scanInterval;
        Physics2D.SyncTransforms();
        Physics2D.OverlapCircle(follow, searchRange, Tuning.TargetFilter(), nearby);
        float nearest = float.PositiveInfinity;
        foreach (var candidate in nearby)
        {
            if (!TryReceiver(candidate, damage, out _, out _)) continue;
            float distance = (candidate.ClosestPoint(follow) - (Vector2)follow).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            lockedCollider = candidate;
        }

        if (!lockedCollider) return;
        lockedLocalCenter = lockedCollider.transform.InverseTransformPoint(lockedCollider.bounds.center);
        chargeStartedAt = now;
        soundTake = (soundTake + 1) % Mathf.Max(1, Tuning.heatSounds?.Length ?? 0);
        var ember = new Color(1f, .53f, .18f);
        for (int i = 0; i < 4; i++) accents.Gather(follow, ember, .6f + i * Mathf.PI * .5f);
        Play(Tuning.heatSounds, body.transform, fallback: Tuning.chargeSound, fallbackGain: .30f);
    }

    void ReturnToIdleAim() => TurnTowards(0f, Tuning.aimTurnSpeed * .48f);

    static float AngleOf(Vector2 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

    void TurnTowards(float desiredAngle, float speed, float trackingDelta = 0f)
    {
        float currentAngle = AngleOf(heading);
        // Follow changes in the sight line immediately, while easing out the remaining aim error.
        float eased = Mathf.SmoothDampAngle(currentAngle + trackingDelta, desiredAngle, ref aimAngularVelocity,
            .075f, speed, GlobalRuleManager.WeaponDeltaTime);
        float angle = Mathf.MoveTowardsAngle(currentAngle, eased, speed * GlobalRuleManager.WeaponDeltaTime) * Mathf.Deg2Rad;
        heading = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    Vector2 TargetCenter() => lockedCollider.transform.TransformPoint(lockedLocalCenter);

    bool TargetInRange(float range)
    {
        // Moving units write to Transform in Update, ahead of the next physics sync.
        Vector2 displacement = TargetCenter() - (Vector2)lockedCollider.bounds.center;
        Vector2 origin = (Vector2)follow - displacement;
        return (lockedCollider.ClosestPoint(origin) - origin).sqrMagnitude <= range * range;
    }

    static bool TryReceiver(Collider2D collider, Damage damage, out GameObjectProperty target, out ICollide receiver)
    {
        target = null;
        receiver = null;
        if (!collider || !collider.enabled || !collider.gameObject.activeInHierarchy) return false;
        target = collider.GetComponentInParent<GameObjectProperty>();
        if (!HoverWrenchWeapon.IsEnemy(target, damage.side)) return false;
        receiver = target.GetComponent<ICollide>();
        return receiver != null && !receiver.IsFriendly(damage);
    }

    void Fire(float now, Damage damage)
    {
        Physics2D.SyncTransforms();
        if (!TryReceiver(lockedCollider, damage, out _, out _))
        {
            ClearTarget();
            return;
        }

        var pose = body.transform;
        Vector3 muzzle = pose.TransformPoint(Vector3.right * (MuzzleDistance / BodyWidth));
        Vector2 direction = pose.right;
        Vector2 pivot = pose.position;
        // Let targets touching the weapon still be hit before the muzzle has passed them.
        float distanceToTarget = Vector2.Dot(TargetCenter() - pivot, direction);
        Vector2 origin = Vector2.MoveTowards(pivot, muzzle, Mathf.Max(0f, distanceToTarget - .12f));
        float range = Tuning.range;
        float minimumDot = Mathf.Cos(Tuning.halfAngle * Mathf.Deg2Rad);
        if (!IntersectsCone(lockedCollider, origin, direction, range, minimumDot, out _))
        {
            steadySince = float.PositiveInfinity;
            if (!TargetInRange(range + MuzzleDistance)) ClearTarget();
            return;
        }

        firedAt = now;
        accents.strokes.Play(WeaponStroke.FurnaceJet, muzzle + (Vector3)direction * .19f, direction,
            1.02f, .19f, StrokeMotion.Sweep, .26f, aspect: .97f, opacity: .87f, order: -1);
        aimAngularVelocity = 0f;
        nextShot = now + Mathf.Max(Tuning.cooldown, VentDelay + VentDuration);
        ClearTarget();
        ventPending = true;

        damage.type = DamageType.magic;
        damage.repel = Tuning.knockback;
        damage.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.damageMultiplier);

        struck.Clear();
        Physics2D.OverlapCircle(origin, range, Tuning.TargetFilter(), nearby);
        for (int i = 0; i < nearby.Count; i++)
        {
            var collider = nearby[i];
            if (!TryReceiver(collider, damage, out var target, out var receiver) || struck.Contains(target)) continue;
            if (!IntersectsCone(collider, origin, direction, range, minimumDot, out var offset)) continue;
            struck.Add(target);
            damage.target = target.gameObject;
            damage.collideDir = Mathf.Abs(offset.x) > .001f ? (offset.x < 0 ? -1 : 1) : (direction.x < 0 ? -1 : 1);
            Vector2 surface = collider.ClosestPoint(origin);
            float arrival = .36f * Mathf.Clamp01(Vector2.Distance(origin, surface) / range);
            QueueContact(surface, now + arrival);
            accents.strokes.Play(WeaponStroke.Slag, surface, direction, 1.04f, .29f, StrokeMotion.Sweep, .13f, delay: arrival);
            receiver.OnCollide(damage);
        }
        struck.Clear();
        nearby.Clear();
        if (!isActiveAndEnabled || stats.isDead) return;
        // Only the first splash gets a hot core, even in a tightly packed crowd.
        if (!float.IsPositiveInfinity(contactTimes[0]))
            accents.strokes.Play(WeaponStroke.FurnaceJet, contactPoints[0], -direction, .88f, .23f,
                StrokeMotion.Sweep, .24f, -12f, delay: contactTimes[0] - now, opacity: .92f);
        if (!barrage && Tuning.barragePrefab) barrage = Instantiate(Tuning.barragePrefab);
        if (barrage) barrage.Play(muzzle, direction, range, Tuning.halfAngle, ownerArt);
        sprayPending = barrage && barrage.enabled;
        Play(Tuning.blastSounds, sprayPending ? barrage.transform : visuals, fallback: Tuning.shotSound, fallbackGain: .53f);
        stats.OnAtt?.Invoke();
    }

    static bool IntersectsCone(Collider2D collider, Vector2 origin, Vector2 direction, float range, float minimumDot,
        out Vector2 offset)
    {
        offset = (Vector2)collider.bounds.center - origin;
        Vector2 axis = origin + direction * Mathf.Clamp(Vector2.Dot(offset, direction), 0f, range);
        return InsideCone(collider.ClosestPoint(axis) - origin, direction, range, minimumDot) ||
            InsideCone(collider.ClosestPoint(origin) - origin, direction, range, minimumDot);
    }

    static bool InsideCone(Vector2 offset, Vector2 forward, float range, float minimumDot)
    {
        float distanceSquared = offset.sqrMagnitude;
        return distanceSquared <= range * range && Vector2.Dot(offset, forward) >= minimumDot * Mathf.Sqrt(distanceSquared);
    }

    void DrawWeapon(float now)
    {
        float age = now - firedAt;
        chargeVisual = Mathf.MoveTowards(chargeVisual, lockedCollider ? 1f : 0f,
            GlobalRuleManager.WeaponDeltaTime / (lockedCollider ? Mathf.Max(.01f, Tuning.chargeTime) : .19f));
        float windup = lockedCollider
            ? Mathf.Sin(Mathf.PI * Mathf.Clamp01((now - chargeStartedAt) / Mathf.Max(.01f, Tuning.chargeTime))) * .13f
            : 0f;
        windupVisual = Mathf.MoveTowards(windupVisual, windup, 2.5f * GlobalRuleManager.WeaponDeltaTime);
        float recoil = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .042f, age)) *
            Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.042f, .24f, age)) * .19f;
        Vector3 point = follow - (Vector3)heading * ((windupVisual + recoil) * Tuning.motion);
        float angle = AngleOf(heading);
        var rotation = Quaternion.Euler(0f, 0f, angle);
        if (ventPending && age >= VentDelay + VentOpenTime * .6f)
        {
            ventPending = false;
            var valveOffset = new Vector3(-.05f, .23f, 0f);
            accents.Steam(point + rotation * valveOffset);
            Play(Tuning.ventSounds, ventBody ? ventBody.transform : visuals, fallback: Tuning.ventSound, fallbackGain: .23f);
        }

        body.transform.SetPositionAndRotation(point, rotation);
        float width = BodyWidth * (1f + chargeVisual * .045f * Tuning.motion);
        body.transform.localScale = new Vector3(width, width, 1f);
        Color tint = Color.Lerp(new Color(.9f, .88f, .84f), Color.white, chargeVisual);
        int layer = ownerArt ? ownerArt.sortingLayerID : 0;
        int order = (ownerArt ? ownerArt.sortingOrder : 0) + 7;
        float vent = 0f;
        if (ventBody)
        {
            float open = Mathf.InverseLerp(VentDelay, VentDelay + VentOpenTime, age);
            float close = Mathf.InverseLerp(VentDelay + VentDuration, VentDelay + VentDuration - VentCloseTime, age);
            vent = Mathf.SmoothStep(0f, 1f, Mathf.Min(open, close));
            bool wasOpen = ventBody.enabled;
            PaintFrame(ventBody, tint, vent, layer, order + 1);
            if (wasOpen && !ventBody.enabled) Play(Tuning.shutSounds, ventBody.transform);
        }
        PaintFrame(body, tint, 1f - vent, layer, order);
    }

    static void PaintFrame(SpriteRenderer frame, Color tint, float opacity, int layer, int order)
    {
        frame.enabled = frame.sprite && opacity > 0f;
        tint.a = opacity;
        frame.color = tint;
        frame.sortingLayerID = layer;
        frame.sortingOrder = order;
    }

    void QueueContact(Vector2 surface, float at)
    {
        for (int i = 0; i < contactTimes.Length; i++)
        {
            if (at >= contactTimes[i]) continue;
            (at, contactTimes[i]) = (contactTimes[i], at);
            (surface, contactPoints[i]) = (contactPoints[i], surface);
        }
    }

    void UpdateBarrageAudio(float now)
    {
        if (sprayPending && barrage.SecondRowLead.enabled)
        {
            sprayPending = false;
            Play(Tuning.spraySounds, barrage.SecondRowLead.transform);
        }
        for (int i = 0; i < contactTimes.Length; i++)
        {
            if (soundTake < 0) break;
            contactOrigins[i].position = contactPoints[i];
            if (now < contactTimes[i]) continue;
            contactTimes[i] = float.PositiveInfinity;
            Play(Tuning.sizzleSounds, contactOrigins[i], i, i == 0 ? 1f : .69f);
        }
    }

    static void StopAudio(Transform origin)
    {
        if (origin && AudioManager.Instance) AudioManager.Instance.StopEffectsAt(origin);
    }

    void Play(AudioClip[] takes, Transform origin, int offset = 0, float gain = 1f,
        AudioClip fallback = null, float fallbackGain = 1f)
    {
        if (soundTake < 0) return;
        var clip = takes?.Length > 0 ? takes[(soundTake + offset) % takes.Length] : null;
        if (!clip) { clip = fallback; gain *= fallbackGain; }
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, origin, gain * Tuning.volume, 1f);
    }
}
