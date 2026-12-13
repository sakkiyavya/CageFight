using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverPneumaticFistWeapon : MonoBehaviour
{
    enum Phase { Idle, Charging, Punching, Returning }

    const float BodyWidth = 1.28f;
    const float CarrierLifetime = .44f;
    static readonly Color ImpactColor = new Color(1f, .69f, .32f);
    static UniversalEngineerWeaponSettings.PneumaticFist Tuning => UniversalEngineerWeaponSettings.Current.pneumaticFist;

    readonly List<Collider2D> candidates = new List<Collider2D>(32);
    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(32);
    readonly HashSet<GameObjectProperty> bumped = new HashSet<GameObjectProperty>();
    EngineerController owner;
    GameObjectProperty stats;
    SpriteRenderer ownerArt, openHand, closedHand;
    Transform visuals, hand;
    Transform impactAudio, bumpAudio;
    Vector3 impactPosition, bumpPosition;
    int soundTake;
    bool bumpPlayed;
    UniversalWeaponAccents accents;
    Phase phase;
    Collider2D targetCollider;
    GameObjectProperty target;
    int targetVersion;
    Vector2 targetLocalCenter, heading;
    Vector3 follow, followVelocity, flight, returnFrom;
    float startedAt, nextScan, nextAttack, remaining;
    bool positioned;
    Damage punch;

    GameObjectProperty carrier;
    int carrierVersion, carrierDirection;
    bool carrierKilled;
    float carrierUntil, carrierRadius;
    Vector3 carrierOffset, carrierPrevious, carrierRepelStart;
    Damage collisionDamage;

    public static bool HasArt() => Tuning.bodyTexture && Tuning.closedTexture;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();
        visuals = new GameObject("PneumaticFistVisuals").transform;
        visuals.SetParent(transform, false);
        hand = new GameObject("PneumaticFistHand").transform;
        hand.SetParent(visuals, false);
        impactAudio = new GameObject("Fist impact audio").transform;
        impactAudio.SetParent(visuals, false);
        bumpAudio = new GameObject("Knockback collision audio").transform;
        bumpAudio.SetParent(visuals, false);
        openHand = CreateFrame("Open Hand", Tuning.bodyTexture);
        closedHand = CreateFrame("Closed Fist", Tuning.closedTexture);
        accents = new UniversalWeaponAccents(visuals, ownerArt);
    }

    SpriteRenderer CreateFrame(string name, Texture2D art)
    {
        var node = new GameObject(name);
        node.transform.SetParent(hand, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = UniversalEngineerWeaponSettings.SpriteFor(art, false);
        if (ownerArt) renderer.sharedMaterial = ownerArt.sharedMaterial;
        return renderer;
    }

    void OnEnable() => ResetAttack();

    void OnDisable()
    {
        if (!visuals) return;
        ResetAttack();
        visuals.gameObject.SetActive(false);
    }

    void ResetAttack()
    {
        if (AudioManager.Instance)
        {
            AudioManager.Instance.StopEffectsAt(hand);
            AudioManager.Instance.StopEffectsAt(impactAudio);
            AudioManager.Instance.StopEffectsAt(bumpAudio);
        }
        soundTake = -1;
        positioned = false;
        phase = Phase.Idle;
        heading = Vector2.right;
        nextScan = 0f;
        nextAttack = float.PositiveInfinity;
        target = null;
        targetCollider = null;
        ClearCarrier();
        accents.Clear();
        openHand.enabled = closedHand.enabled = false;
        candidates.Clear();
        hits.Clear();
    }

    void ClearCarrier()
    {
        carrier = null;
        bumped.Clear();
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
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, Tuning.cooldown)) return;
        float now = GlobalRuleManager.WeaponTime;
        FollowOwner(now);
        UpdateCarrier(now);
        if (!isActiveAndEnabled) return;
        switch (phase)
        {
            case Phase.Idle: Search(now); break;
            case Phase.Charging: Charge(now); break;
            case Phase.Punching: AdvancePunch(now); break;
            case Phase.Returning:
                if (now >= startedAt + Tuning.returnTime)
                {
                    phase = Phase.Idle;
                    Play(Tuning.seatSounds, hand);
                }
                break;
        }
        if (!isActiveAndEnabled) return;
        DrawHand(now);
        impactAudio.position = impactPosition;
        bumpAudio.position = bumpPosition;
        accents.Draw(now);
    }

    void FollowOwner(float now)
    {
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
    }

    static float InverseScale(float scale) => Mathf.Abs(scale) > .001f ? 1f / scale : 1f;

    void Search(float now)
    {
        Aim(Vector2.right);
        if (owner.IsStunned || now < nextAttack || now < nextScan) return;
        nextScan = now + Tuning.scanInterval;
        Physics2D.SyncTransforms();
        Physics2D.OverlapCircle(follow, Tuning.range, Tuning.TargetFilter(), candidates);
        float nearest = float.PositiveInfinity;
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        foreach (var collider in candidates)
        {
            if (!TryReceiver(collider, damage, out var candidate, out _)) continue;
            float distance = (collider.ClosestPoint(follow) - (Vector2)follow).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            target = candidate;
            targetCollider = collider;
        }

        if (!targetCollider) return;
        targetVersion = target.SpawnVersion;
        targetLocalCenter = targetCollider.transform.InverseTransformPoint(targetCollider.bounds.center);
        phase = Phase.Charging;
        soundTake = (soundTake + 1) % Mathf.Max(1, Tuning.pumpSounds?.Length ?? 0);
        Play(Tuning.pumpSounds, hand, seconds: Tuning.chargeTime);
        startedAt = now;
        punch = damage;
        punch.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.damageMultiplier);
        punch.swingAim = new AttackAim();
    }

    void Charge(float now)
    {
        if (owner.IsStunned || !targetCollider || !targetCollider.enabled || !target ||
            target.SpawnVersion != targetVersion || !HoverWrenchWeapon.IsEnemy(target, owner.Side))
        {
            CancelCharge();
            return;
        }

        Vector2 center = targetCollider.transform.TransformPoint(targetLocalCenter);
        Vector2 offset = center - (Vector2)follow;
        Vector2 direction = offset.sqrMagnitude > .0001f ? offset.normalized : heading;
        Aim(direction);
        if (now - startedAt < Tuning.chargeTime || Vector2.Angle(heading, direction) > 7f) return;
        Physics2D.SyncTransforms();
        if ((targetCollider.ClosestPoint(follow) - (Vector2)follow).sqrMagnitude > Tuning.range * Tuning.range)
        {
            CancelCharge();
            return;
        }

        flight = follow - (Vector3)heading * (.13f * Tuning.motion);
        remaining = Tuning.range + Vector2.Distance(flight, follow);
        phase = Phase.Punching;
        accents.strokes.Play(WeaponStroke.Pressure, flight, heading, .97f, .25f, travel: -.24f, aspect: 1.25f);
        nextAttack = now + Tuning.cooldown;
        target = null;
        targetCollider = null;
        if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(hand);
        Play(Tuning.releaseSounds, hand, Tuning.shotSound, .37f);
        stats.OnAtt?.Invoke();
    }

    void CancelCharge()
    {
        if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(hand);
        phase = Phase.Idle;
        target = null;
        targetCollider = null;
    }

    void Aim(Vector2 desired)
    {
        if (heading == Vector2.zero) heading = Vector2.right;
        float angle = Mathf.MoveTowardsAngle(AngleOf(heading), AngleOf(desired), Tuning.turnSpeed * GlobalRuleManager.WeaponDeltaTime);
        heading = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
    }

    static float AngleOf(Vector2 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

    void AdvancePunch(float now)
    {
        Physics2D.SyncTransforms();
        float step = Mathf.Min(remaining, Tuning.dashSpeed * GlobalRuleManager.WeaponDeltaTime);
        Physics2D.CircleCast(flight, Tuning.hitRadius, heading, Tuning.TargetFilter(), hits, step);
        float closest = float.PositiveInfinity;
        RaycastHit2D contact = default;
        GameObjectProperty victim = null;
        ICollide receiver = null;
        foreach (var hit in hits)
        {
            if (hit.distance >= closest || !TryReceiver(hit.collider, punch, out var candidate, out var handler)) continue;
            closest = hit.distance;
            contact = hit;
            victim = candidate;
            receiver = handler;
        }

        if (receiver != null)
        {
            flight += (Vector3)heading * contact.distance;
            Strike(victim, receiver, contact, now);
            if (isActiveAndEnabled) StartReturn(now);
            return;
        }

        flight += (Vector3)heading * step;
        remaining -= step;
        if (remaining <= 0f) StartReturn(now);
    }

    void Strike(GameObjectProperty victim, ICollide receiver, RaycastHit2D contact, float now)
    {
        var damage = punch;
        damage.target = victim.gameObject;
        damage.collideDir = heading.x < 0f ? -1 : 1;
        float pushDistance = Tuning.knockback / Mathf.Max(.01f, victim.antiRepel) * victim.repelTakenMultiplier;
        bool launchable = pushDistance >= Tuning.minimumLaunchDistance && victim.TryGetComponent<CharacterAI>(out _);
        damage.repel = launchable ? Tuning.knockback : 0f;
        damage.useRepelPathOnDeath = launchable;
        var bounds = contact.collider.bounds;
        int version = victim.SpawnVersion;
        var impact = receiver.OnCollide(damage);
        if (!isActiveAndEnabled || !victim || victim.SpawnVersion != version || impact.missed || impact.finalDamage <= 0) return;

        Vector3 contactPoint = contact.distance > 0f ? (Vector3)contact.point : flight;
        accents.strokes.Play(WeaponStroke.Pressure, contactPoint, heading, 1.24f, .29f, travel: .16f, aspect: 1.15f);
        accents.strokes.Play(WeaponStroke.AirRing, contactPoint, heading, 1.85f, .32f,
            travel: .26f, aspect: 1.09f, delay: .035f, opacity: .86f);
        accents.Burst(contactPoint, heading, ImpactColor, 9);
        impactAudio.position = impactPosition = contactPoint;
        Play(Tuning.impactSounds, impactAudio, Tuning.hitSound, .55f);
        if (!launchable || !victim.isRepel || Mathf.Abs(victim.repelDistance) < Tuning.minimumLaunchDistance) return;

        carrier = victim;
        bumpPlayed = false;
        carrierVersion = version;
        carrierKilled = victim.isDead;
        carrierDirection = damage.collideDir;
        carrierUntil = now + CarrierLifetime;
        carrierRepelStart = victim.repelStart;
        carrierOffset = bounds.center - victim.transform.position;
        carrierPrevious = victim.transform.position;
        carrierRadius = Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.y) + .1f, .24f, .65f);
        bumped.Clear();
        collisionDamage = punch;
        collisionDamage.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.collisionDamageMultiplier);
        collisionDamage.collideDir = carrierDirection;
    }

    void UpdateCarrier(float now)
    {
        if (!carrier) return;
        if (!carrier.isActiveAndEnabled || carrier.SpawnVersion != carrierVersion || now >= carrierUntil ||
            carrier.isDead != carrierKilled || (!carrierKilled && carrier.repelStart != carrierRepelStart))
        {
            ClearCarrier();
            return;
        }

        // 死亡翻滚离开击退终点后只剩表现；最后一次扫到终点即结束碰撞。
        Vector3 current = carrierKilled && !carrier.isRepel ? carrier.repelEnd : carrier.transform.position;
        Vector2 step = current - carrierPrevious;
        if (step.x * carrierDirection > .001f)
        {
            Physics2D.SyncTransforms();
            Physics2D.CircleCast(carrierPrevious + carrierOffset, carrierRadius, step.normalized,
                Tuning.TargetFilter(), hits, step.magnitude);
            for (int i = 0; i < hits.Count; i++)
            {
                var hit = hits[i];
                if (!TryReceiver(hit.collider, collisionDamage, out var victim, out var receiver) ||
                    victim == carrier || !bumped.Add(victim)) continue;
                var damage = collisionDamage;
                damage.target = victim.gameObject;
                var result = receiver.OnCollide(damage);
                if (!isActiveAndEnabled) return;
                if (!bumpPlayed && !result.missed && result.finalDamage > 0)
                {
                    bumpAudio.position = bumpPosition = hit.point;
                    Play(Tuning.bumpSounds, bumpAudio);
                    bumpPlayed = true;
                }
                accents.Burst(hit.point, Vector2.zero, ImpactColor, 4);
            }
        }
        carrierPrevious = current;
        if (!carrier.isRepel) ClearCarrier();
    }

    static bool TryReceiver(Collider2D collider, Damage damage, out GameObjectProperty victim, out ICollide receiver)
    {
        victim = collider ? collider.GetComponentInParent<GameObjectProperty>() : null;
        receiver = null;
        if (!HoverWrenchWeapon.IsEnemy(victim, damage.side)) return false;
        receiver = victim.GetComponent<ICollide>();
        return receiver != null && !receiver.IsFriendly(damage);
    }

    void StartReturn(float now)
    {
        phase = Phase.Returning;
        startedAt = now;
        returnFrom = flight;
        Vector3 exhaust = flight - (Vector3)heading * .46f;
        Vector3 side = Vector2.Perpendicular(heading) * .11f;
        accents.Steam(exhaust + side, -heading);
        accents.Steam(exhaust - side, -heading);
        Play(Tuning.retractSounds, hand, Tuning.ventSound, .34f, Tuning.returnTime);
    }

    void DrawHand(float now)
    {
        float closed = 0f;
        Vector3 position = follow;
        if (phase == Phase.Charging)
        {
            float progress = Mathf.InverseLerp(startedAt, startedAt + Tuning.chargeTime, now);
            closed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .8f, progress));
            position -= (Vector3)heading * (.13f * progress * Tuning.motion);
        }
        else if (phase == Phase.Punching)
        {
            closed = 1f;
            position = flight;
        }
        else if (phase == Phase.Returning)
        {
            float progress = Mathf.InverseLerp(startedAt, startedAt + Tuning.returnTime, now);
            closed = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.14f, .78f, progress));
            position = Vector3.Lerp(returnFrom, follow, Mathf.SmoothStep(0f, 1f, progress));
        }

        hand.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, AngleOf(heading)));
        hand.localScale = new Vector3(BodyWidth, BodyWidth, 1f);
        SetFrame(openHand, 1f - closed, 7);
        SetFrame(closedHand, closed, 8);
    }

    void SetFrame(SpriteRenderer frame, float alpha, int order)
    {
        frame.enabled = frame.sprite && alpha > 0f;
        frame.color = new Color(1f, 1f, 1f, alpha);
        frame.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        frame.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
    }

    void Play(AudioClip[] takes, Transform origin, AudioClip fallback = null, float fallbackGain = 1f, float seconds = 0f)
    {
        if (soundTake < 0) return;
        var clip = takes?.Length > 0 ? takes[soundTake % takes.Length] : null;
        float gain = Tuning.volume;
        float pitch = clip && seconds > 0f ? Mathf.Clamp(clip.length / seconds, .1f, 3f) : 1f;
        if (!clip) { clip = fallback; gain *= fallbackGain; }
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, origin, gain, pitch);
    }
}
