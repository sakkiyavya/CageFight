using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverShardFanWeapon : MonoBehaviour
{
    const float ImpactDuration = .22f;
    static UniversalEngineerWeaponSettings.Fan Tuning => UniversalEngineerWeaponSettings.Current.fan;

    sealed class Shard
    {
        public SpriteRenderer body;
        public readonly SpriteRenderer[] chips = new SpriteRenderer[3];
        public Vector3 position, impactPoint;
        public Vector2 direction;
        public float remaining, impactUntil;
    }

    readonly Shard[] shards = new Shard[UniversalEngineerWeaponSettings.Fan.MaxShards];
    readonly List<Collider2D> nearby = new List<Collider2D>(32);
    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(32);
    EngineerController owner;
    GameObjectProperty stats;
    SpriteRenderer ownerArt, fan, openFan;
    Sprite closedArt, openArt;
    Transform visuals;
    UniversalWeaponAccents accents;
    static readonly Color Accent = new Color(.81f, .57f, 1f);
    Vector3 follow, velocity;
    Vector2 heading;
    Collider2D lockedCollider;
    GameObjectProperty lockedTarget;
    float nextScan;
    float nextVolley, burstAt, nextTrail;
    bool positioned, volleyActive;
    Damage volleyDamage;
    int secondShardDamage;
    readonly Dictionary<(GameObjectProperty target, int spawn), int> volleyHits =
        new Dictionary<(GameObjectProperty, int), int>();

    public static bool HasArt() => Tuning.bodyTexture && Tuning.projectileTexture;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();
        visuals = new GameObject("ShardFanVisuals").transform;
        visuals.SetParent(transform, false);
        accents = new UniversalWeaponAccents(visuals, ownerArt);
        closedArt = UniversalEngineerWeaponSettings.SpriteFor(Tuning.bodyTexture, false);
        openArt = UniversalEngineerWeaponSettings.SpriteFor(Tuning.openTexture, false);
        var shardArt = UniversalEngineerWeaponSettings.SpriteFor(Tuning.projectileTexture, false);
        fan = MakeSprite("Fan", closedArt);
        openFan = MakeSprite("Spreading fan", openArt);
        for (int i = 0; i < shards.Length; i++)
        {
            var shard = new Shard { body = MakeSprite("Shard", shardArt) };
            for (int j = 0; j < shard.chips.Length; j++) shard.chips[j] = MakeSprite("CrystalChip", shardArt);
            shards[i] = shard;
        }
    }

    SpriteRenderer MakeSprite(string name, Sprite art)
    {
        var node = new GameObject(name);
        node.transform.SetParent(visuals, false);
        var sprite = node.AddComponent<SpriteRenderer>();
        sprite.sprite = art;
        if (ownerArt) sprite.sharedMaterial = ownerArt.sharedMaterial;
        sprite.enabled = false;
        return sprite;
    }

    void ResetVolley()
    {
        accents.Clear();
        volleyHits.Clear();
        positioned = volleyActive = false;
        burstAt = float.NegativeInfinity;
        heading = Vector2.right;
        lockedCollider = null;
        lockedTarget = null;
        nextScan = 0f;
        foreach (var shard in shards)
        {
            shard.remaining = 0f;
            shard.impactUntil = 0f;
            shard.body.enabled = false;
            foreach (var chip in shard.chips) chip.enabled = false;
        }
    }

    void OnEnable()
    {
        nextVolley = float.PositiveInfinity;
        ResetVolley();
    }

    void OnDisable()
    {
        ResetVolley();
        visuals.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        bool alive = owner && owner.isActiveAndEnabled && stats && !stats.isDead && owner.CurrentHp > 0;
        if (!alive)
        {
            if (visuals.gameObject.activeSelf) ResetVolley();
            visuals.gameObject.SetActive(false);
            return;
        }
        visuals.gameObject.SetActive(true);
        if (GlobalRuleManager.WeaponDeltaTime <= 0f ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextVolley, Tuning.Cooldown)) return;

        float now = GlobalRuleManager.WeaponTime;
        Vector3 desired = Tuning.FollowPosition(transform.position, now);
        if (!positioned || (desired - follow).sqrMagnitude > 16f)
        {
            follow = desired;
            velocity = Vector3.zero;
            positioned = true;
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref velocity, Tuning.followSmoothTime);

        Vector3 scale = transform.lossyScale;
        visuals.localScale = new Vector3(InverseScale(scale.x), InverseScale(scale.y), 1f);
        visuals.rotation = Quaternion.identity;

        if (volleyActive) UpdateShards(now);
        UpdateAim(now);
        if (!owner.IsStunned && lockedCollider && now >= nextVolley && !volleyActive &&
            Vector2.Angle(heading, DesiredHeading()) <= 3f)
            Fire(heading, now);
        float age = now - burstAt;
        float prepare = lockedCollider && !volleyActive ? Mathf.InverseLerp(.20f, .01f, nextVolley - now) : 0f;
        float opening = openArt ? Mathf.Max(.45f * prepare, 1f - Mathf.SmoothStep(0, 1, (age - .11f) / .17f)) : 0f;
        float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
        float recoil = age < .24f ? .19f * (1f - age / .24f) : 0f;
        Vector3 pivot = follow - (Vector3)heading * ((recoil + .06f * prepare) * Tuning.motion);
        Paint(fan, pivot, angle, 1.05f, new Color(1, 1, 1, 1f - opening), 7);
        Paint(openFan, pivot, angle, Mathf.Lerp(.82f, .99f, opening), new Color(1, 1, 1, opening), 8);
        openFan.enabled = opening > .005f;
        foreach (var shard in shards) DrawImpact(shard, now);
        accents.Draw(now);
    }

    static float InverseScale(float scale) => Mathf.Abs(scale) > .001f ? 1f / scale : 1f;

    Vector2 DesiredHeading()
    {
        Vector2 origin = follow;
        Vector2 closest = lockedCollider.ClosestPoint(origin);
        Vector2 offset = Vector2.MoveTowards(closest, lockedCollider.bounds.center, .22f) - origin;
        return offset.sqrMagnitude > .0001f ? offset.normalized : heading;
    }

    void UpdateAim(float now)
    {
        Vector2 origin = follow;
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        if (!lockedCollider || !lockedCollider.enabled || !lockedCollider.gameObject.activeInHierarchy ||
            !HoverWrenchWeapon.IsEnemy(lockedTarget, damage.side) ||
            (lockedCollider.ClosestPoint(origin) - origin).sqrMagnitude > Tuning.Range * Tuning.Range)
        {
            lockedCollider = null;
            lockedTarget = null;
        }

        if (!lockedCollider && now >= nextScan)
        {
            nextScan = now + Tuning.scanInterval;
            Physics2D.OverlapCircle(origin, Tuning.Range, Tuning.TargetFilter(), nearby);
            float best = float.PositiveInfinity;
            foreach (var collider in nearby)
            {
                if (!collider) continue;
                var target = collider.GetComponentInParent<GameObjectProperty>();
                if (!HoverWrenchWeapon.IsEnemy(target, damage.side)) continue;
                var receiver = target.GetComponent<ICollide>();
                if (receiver == null || receiver.IsFriendly(damage)) continue;
                float distance = (collider.ClosestPoint(origin) - origin).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                lockedCollider = collider;
                lockedTarget = target;
            }
        }

        if (!lockedCollider) return;
        Vector2 aim = DesiredHeading();
        float current = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
        float desired = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
        float angle = Mathf.MoveTowardsAngle(current, desired, Tuning.TurnSpeed * GlobalRuleManager.WeaponDeltaTime);
        heading = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
    }

    void Fire(Vector2 aim, float now)
    {
        heading = aim;
        nextVolley = now + Tuning.Cooldown;
        burstAt = now;
        volleyActive = true;
        volleyHits.Clear();
        volleyDamage = Damage.DefaultDamage;
        volleyDamage.source = gameObject;
        volleyDamage.side = owner.Side;
        volleyDamage.type = DamageType.magic;
        volleyDamage.repel = Tuning.knockback;
        volleyDamage.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.DamageMultiplier);
        secondShardDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.DamageMultiplier * .5f);
        int burstCount = Mathf.Clamp(Tuning.burstCount, 1, shards.Length);
        for (int i = 0; i < burstCount; i++)
        {
            var shard = shards[i];
            float spread = (i - (burstCount - 1) * .5f) * Tuning.AngleStep;
            shard.direction = Quaternion.Euler(0, 0, spread) * heading;
            shard.position = follow;
            shard.remaining = Tuning.Range;
            Paint(shard.body, follow + (Vector3)heading * .26f, Mathf.Atan2(shard.direction.y, shard.direction.x) * Mathf.Rad2Deg,
                .51f, Color.white, 11);
        }
        nextTrail = now;
        accents.strokes.Play(WeaponStroke.Refraction, follow + (Vector3)heading * .37f, heading,
            1.12f, .21f, StrokeMotion.Sweep, .36f, aspect: 1.08f, opacity: .88f, order: -1);
        accents.Burst(follow + (Vector3)heading * .35f, heading, Accent, 9);
        Play(Tuning.shotSound, .27f);
        stats.OnAtt?.Invoke();
    }

    void UpdateShards(float now)
    {
        volleyActive = false;
        bool playImpact = false;
        bool leaveTrail = now >= nextTrail;
        if (leaveTrail) nextTrail = now + .045f;
        foreach (var shard in shards)
        {
            if (shard.remaining <= 0f) continue;
            float step = Mathf.Min(shard.remaining, Tuning.Speed * GlobalRuleManager.WeaponDeltaTime);
            Physics2D.CircleCast(shard.position, Tuning.collisionRadius, shard.direction, Tuning.TargetFilter(), hits, step);
            if (TryHit(shard, now))
            {
                playImpact = true;
                continue;
            }
            if (leaveTrail) accents.Trail(shard.position, shard.direction, Accent);
            shard.position += (Vector3)shard.direction * step;
            shard.remaining -= step;
            shard.body.transform.position = shard.position;
            shard.body.enabled = shard.remaining > 0f;
            volleyActive |= shard.body.enabled;
        }
        if (playImpact) Play(Tuning.hitSound, .20f);
    }

    bool TryHit(Shard shard, float now)
    {
        float closest = float.PositiveInfinity;
        RaycastHit2D contact = default;
        GameObjectProperty victim = null;
        ICollide receiver = null;
        foreach (var hit in hits)
        {
            if (!hit.collider || hit.distance >= closest) continue;
            var target = hit.collider.GetComponentInParent<GameObjectProperty>();
            if (!HoverWrenchWeapon.IsEnemy(target, volleyDamage.side)) continue;
            var candidate = target.GetComponent<ICollide>();
            if (candidate == null || candidate.IsFriendly(volleyDamage)) continue;
            closest = hit.distance;
            contact = hit;
            victim = target;
            receiver = candidate;
        }
        if (receiver == null) return false;

        Vector2 point = Vector2.MoveTowards(contact.centroid, contact.point, .1f);
        shard.impactPoint = new Vector3(point.x, point.y, shard.position.z);
        shard.impactUntil = now + ImpactDuration;
        shard.remaining = 0f;
        shard.body.enabled = false;
        var key = (victim, victim.SpawnVersion);
        volleyHits.TryGetValue(key, out int previousHits);
        if (previousHits >= 2) return true;
        volleyHits[key] = previousHits + 1;
        var damage = volleyDamage;
        if (previousHits == 1) damage.initialDamage = secondShardDamage;
        damage.target = victim.gameObject;
        damage.collideDir = shard.direction.x < 0f ? -1 : 1;
        accents.strokes.Play(WeaponStroke.Crystal, shard.impactPoint, -shard.direction, .76f, .22f, travel: .24f, turn: 15f);
        accents.Burst(shard.impactPoint, -shard.direction, Accent, 5);
        receiver.OnCollide(damage);
        if (contact.collider)
            contact.collider.GetComponentInParent<IProjectileImpactHandler>()?.OnProjectileDamageTriggered(shard.impactPoint);
        return true;
    }

    void DrawImpact(Shard shard, float now)
    {
        float strength = Mathf.Clamp01((shard.impactUntil - now) / ImpactDuration);
        for (int i = 0; i < shard.chips.Length; i++)
        {
            var chip = shard.chips[i];
            chip.enabled = strength > 0f;
            if (!chip.enabled) continue;
            float angle = 55f + i * 125f;
            Vector3 direction = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
            Paint(chip, shard.impactPoint + direction * ((1f - strength) * .48f), angle + 65f * strength,
                .10f + .12f * strength, new Color(1f, .76f, 1f, strength), 14);
        }
    }

    void Paint(SpriteRenderer sprite, Vector3 position, float rotation, float size, Color color, int order)
    {
        sprite.enabled = true;
        sprite.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        sprite.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
        sprite.color = color;
        sprite.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, rotation));
        sprite.transform.localScale = Vector3.one * size;
    }

    void Play(AudioClip clip, float volume)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, visuals, volume * Tuning.volume, 1f);
    }
}
