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
    UniversalWeaponAccents accents;
    Phase phase;
    Collider2D targetCollider;
    GameObjectProperty target;
    int targetVersion;
    Vector2 targetLocalCenter, heading;
    Vector3 follow, followVelocity, flight, returnFrom;
    float startedAt, nextScan, nextAttack, remaining, facing, desiredFacing;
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
        positioned = false;
        phase = Phase.Idle;
        heading = Vector2.right;
        facing = desiredFacing = 1f;
        nextScan = nextAttack = 0f;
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
        if (Time.deltaTime <= 0f) return;
        float now = Time.time;
        FollowOwner(now);
        UpdateCarrier(now);
        if (!isActiveAndEnabled) return;
        switch (phase)
        {
            case Phase.Idle: Search(now); break;
            case Phase.Charging: Charge(now); break;
            case Phase.Punching: AdvancePunch(now); break;
            case Phase.Returning:
                if (now >= startedAt + Tuning.returnTime) phase = Phase.Idle;
                break;
        }
        if (!isActiveAndEnabled) return;
        DrawHand(now);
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
        startedAt = now;
        punch = damage;
        punch.initialDamage = Mathf.Max(1, Mathf.RoundToInt(stats.atk * Tuning.damageMultiplier));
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
        if (now - startedAt < Tuning.chargeTime || Vector2.Angle(heading, direction) > 7f ||
            Mathf.Abs(facing - desiredFacing) > .1f) return;
        Physics2D.SyncTransforms();
        if ((targetCollider.ClosestPoint(follow) - (Vector2)follow).sqrMagnitude > Tuning.range * Tuning.range)
        {
            CancelCharge();
            return;
        }

        flight = follow - (Vector3)heading * (.13f * Tuning.motion);
        remaining = Tuning.range + Vector2.Distance(flight, follow);
        phase = Phase.Punching;
        nextAttack = now + Tuning.cooldown;
        target = null;
        targetCollider = null;
        Play(Tuning.shotSound, .37f);
        stats.OnAtt?.Invoke();
    }

    void CancelCharge()
    {
        phase = Phase.Idle;
        target = null;
        targetCollider = null;
    }

    void Aim(Vector2 desired)
    {
        if (heading == Vector2.zero) heading = Vector2.right;
        float angle = Mathf.MoveTowardsAngle(AngleOf(heading), AngleOf(desired), Tuning.turnSpeed * Time.deltaTime);
        heading = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
        if (Mathf.Abs(heading.x) > .16f) desiredFacing = Mathf.Sign(heading.x);
        facing = Mathf.MoveTowards(facing, desiredFacing, 18f * Time.deltaTime);
    }

    static float AngleOf(Vector2 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

    void AdvancePunch(float now)
    {
        Physics2D.SyncTransforms();
        float step = Mathf.Min(remaining, Tuning.dashSpeed * Time.deltaTime);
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

        accents.Burst(contact.distance > 0f ? (Vector3)contact.point : flight, heading, ImpactColor, 9);
        Play(Tuning.hitSound, .55f);
        if (!launchable || !victim.isRepel || Mathf.Abs(victim.repelDistance) < Tuning.minimumLaunchDistance) return;

        carrier = victim;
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
        collisionDamage.initialDamage = Mathf.Max(1, Mathf.RoundToInt(stats.atk * Tuning.collisionDamageMultiplier));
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

        Vector3 current = carrier.transform.position;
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
                receiver.OnCollide(damage);
                if (!isActiveAndEnabled) return;
                accents.Burst(hit.point, Vector2.zero, ImpactColor, 4);
            }
        }
        carrierPrevious = current;
        if (!carrierKilled && !carrier.isRepel) ClearCarrier();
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
        Play(Tuning.ventSound, .34f);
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
        hand.localScale = new Vector3(BodyWidth, BodyWidth * facing, 1f);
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

    void Play(AudioClip clip, float volume)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, visuals, volume * Tuning.volume, 1f);
    }
}
