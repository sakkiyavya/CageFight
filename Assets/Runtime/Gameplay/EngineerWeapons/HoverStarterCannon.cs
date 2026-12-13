using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(100), DisallowMultipleComponent, RequireComponent(typeof(EngineerController))]
internal sealed class HoverStarterCannon : MonoBehaviour
{
    const float BarrelCenter = .36f;
    const float BarrelWidth = .80f;
    const float BarrelTip = .39f;
    const float RecoilTime = .24f;
    const float FlashTime = .13f;
    const float ImpactTime = .21f;

    readonly List<Collider2D> nearby = new List<Collider2D>(32);
    readonly List<RivetProjectile> rounds = new List<RivetProjectile>(2);
    readonly SpriteRenderer[] sparks = new SpriteRenderer[3];
    UniversalEngineerWeaponSettings.StarterCannon tuning;
    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D hurtbox;
    SpriteRenderer ownerSprite, body, barrel, flash;
    Transform visuals, drone, aim;
    WeaponStrokePlayer strokes;
    Action<RivetProjectile> recycle;
    Action<Vector3, Vector2> impact;
    Vector3 follow, followVelocity, impactOrigin;
    Vector2 impactHeading;
    float aimAngle, nextScan, nextShot, firedAt, hitAt;
    int targetVersion;

    internal static bool HasArt()
    {
        var config = UniversalEngineerWeaponSettings.Current.starterCannon;
        return config != null && config.bodyTexture && config.barrelTexture && config.flashTexture && config.roundPrefab;
    }

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerSprite = GetComponent<SpriteRenderer>();
        tuning = UniversalEngineerWeaponSettings.Current.starterCannon;
        visuals = new GameObject("Starter Cannon Visuals").transform;
        if (gameObject.scene.IsValid()) SceneManager.MoveGameObjectToScene(visuals.gameObject, gameObject.scene);
        strokes = new WeaponStrokePlayer(visuals, ownerSprite);
        drone = Node(visuals, "Drone");
        body = MakeSprite(drone, "Cannon Body", tuning.bodyTexture);
        aim = Node(drone, "Cannon Aim");
        barrel = MakeSprite(aim, "Cannon Barrel", tuning.barrelTexture);
        flash = MakeSprite(visuals, "Muzzle Flash", tuning.flashTexture);
        for (int i = 0; i < sparks.Length; i++)
            sparks[i] = MakeSprite(visuals, "Impact Spark " + (i + 1), tuning.flashTexture);
        recycle = RecycleRound;
        impact = OnImpact;
    }

    void OnEnable() => ResetWeapon();
    void OnDisable() => ResetWeapon();
    void OnDestroy() { if (visuals) Destroy(visuals.gameObject); }

    void ResetWeapon()
    {
        target = null;
        hurtbox = null;
        aimAngle = nextScan = 0f;
        nextShot = float.PositiveInfinity;
        firedAt = hitAt = float.NegativeInfinity;
        followVelocity = Vector3.zero;
        while (rounds.Count > 0)
        {
            int last = rounds.Count - 1;
            var round = rounds[last];
            rounds.RemoveAt(last);
            if (round) round.ReturnToPool();
        }
        strokes?.Clear();
        if (visuals) visuals.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (!owner.isActiveAndEnabled || stats.isDead || owner.CurrentHp <= 0)
        {
            if (visuals.gameObject.activeSelf) ResetWeapon();
            return;
        }
        float dt = GlobalRuleManager.WeaponDeltaTime;
        if (dt <= 0f || !EngineerWeaponEquipment.TryArmFirstAttack(ref nextShot, tuning.cooldown)) return;

        if (visuals.gameObject.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(visuals.gameObject, gameObject.scene);
        float now = GlobalRuleManager.WeaponTime;
        Vector3 desired = tuning.FollowPosition(transform.position, now);
        if (!visuals.gameObject.activeSelf)
        {
            follow = desired;
            visuals.gameObject.SetActive(true);
        }
        follow = Vector3.SmoothDamp(follow, desired, ref followVelocity, tuning.followSmoothTime, Mathf.Infinity, dt);

        bool aiming = !owner.IsStunned && AcquireTarget(now);
        Vector3 targetPoint = aiming ? hurtbox.bounds.center : follow + Vector3.right;
        bool facingLeft = targetPoint.x < follow.x;
        Vector3 pivot = follow + Vector3.right * (facingLeft ? -.17f : .17f);
        Vector2 toTarget = targetPoint - pivot;
        float desiredAngle = toTarget.sqrMagnitude > .0001f
            ? Mathf.Atan2(toTarget.y, toTarget.x) * Mathf.Rad2Deg : aimAngle;
        aimAngle = Mathf.MoveTowardsAngle(aimAngle, desiredAngle, dt * 760f);
        Vector2 heading = Quaternion.Euler(0f, 0f, aimAngle) * Vector3.right;
        if (aiming && now >= nextShot && Mathf.Abs(Mathf.DeltaAngle(aimAngle, desiredAngle)) < 2f)
            Fire(pivot, heading, targetPoint, now);
        Draw(now, pivot, heading, facingLeft);
        strokes.Draw(now);
    }

    bool AcquireTarget(float now)
    {
        float radiusSquared = tuning.range * tuning.range;
        bool valid = hurtbox && hurtbox.enabled && target && target.SpawnVersion == targetVersion &&
            HoverRivetWeapon.IsEnemy(target, owner.Side) &&
            ((Vector2)(hurtbox.bounds.center - follow)).sqrMagnitude <= radiusSquared;
        if (now < nextScan) return valid;

        nextScan = now + tuning.scanInterval;
        int power = EngineerWeaponEquipment.AttackDamage(stats.side, tuning.baseDamage, tuning.damageMultiplier);
        bool hasFinisher = false;
        float closest = float.PositiveInfinity;
        target = null;
        hurtbox = null;
        Physics2D.OverlapCircle(follow, tuning.range, tuning.TargetFilter(), nearby);
        foreach (var candidate in nearby)
        {
            var unit = candidate.GetComponentInParent<GameObjectProperty>();
            if (!HoverRivetWeapon.IsEnemy(unit, owner.Side) || !unit.TryGetComponent(out ICollide receiver)) continue;
            Collider2D bounds = unit.GetComponent<BoxCollider2D>();
            if (!bounds || !bounds.enabled) bounds = candidate;
            float distance = ((Vector2)(bounds.bounds.center - follow)).sqrMagnitude;
            if (distance > radiusSquared) continue;

            int hp = receiver switch
            {
                BuildingHealth building => building.HP,
                EngineerController engineer => engineer.CurrentHp,
                _ => unit.currentHp
            };
            bool finisher = hp > 0 && !unit.ActiveShield &&
                !(receiver is CharacterHealth health && (health.IsReforming || health.EffectReceiver)) &&
                hp <= DamageComputor.EstimateNormalHit(power, stats, unit);
            if (hasFinisher && !finisher || finisher == hasFinisher && distance >= closest) continue;
            hasFinisher = finisher;
            closest = distance;
            hurtbox = bounds;
            target = unit;
            targetVersion = unit.SpawnVersion;
        }
        return hurtbox != null;
    }

    void Fire(Vector3 pivot, Vector2 heading, Vector3 targetPoint, float now)
    {
        var pool = GameObjectPool.Instance;
        if (!pool) return;
        var instance = pool.Get(tuning.roundPrefab);
        if (!instance) return;
        if (!instance.TryGetComponent(out RivetProjectile round))
        {
            pool.Release(instance);
            return;
        }

        float muzzleDistance = BarrelCenter + BarrelTip;
        // Begin the sweep before the hurtbox if the target is inside the barrel.
        float axialDistance = Vector2.Dot(targetPoint - pivot, heading);
        float launchDistance = Mathf.Clamp(axialDistance - .12f, 0f, muzzleDistance);
        round.transform.SetPositionAndRotation(pivot + (Vector3)heading * launchDistance, Quaternion.Euler(0f, 0f, aimAngle));
        round.transform.localScale = Vector3.one;
        rounds.Add(round);
        round.LaunchTracer(owner, heading,
            EngineerWeaponEquipment.AttackDamage(stats.side, tuning.baseDamage, tuning.damageMultiplier),
            tuning.shotSpeed, tuning.range, tuning.knockback, tuning.targetLayers, recycle, impact);

        firedAt = now;
        nextShot = now + tuning.cooldown;
        flash.transform.position = pivot + (Vector3)heading * muzzleDistance;
        Play(tuning.shotSound, flash.transform, .80f);
        stats.OnAtt?.Invoke();
    }

    void RecycleRound(RivetProjectile round) => rounds.Remove(round);

    void OnImpact(Vector3 point, Vector2 heading)
    {
        // Draw the sparks outward from the surface where the shell stopped.
        impactOrigin = point;
        impactHeading = -heading;
        strokes.Play(WeaponStroke.ShellPop, point - (Vector3)heading * .12f, -heading, 1.18f, .24f,
            travel: .17f, turn: -12f);
        hitAt = GlobalRuleManager.WeaponTime;
        sparks[1].transform.position = point;
        Play(tuning.hitSound, sparks[1].transform, .48f);
    }

    void Draw(float now, Vector3 pivot, Vector2 heading, bool facingLeft)
    {
        float age = now - firedAt;
        float recoil = 1f - Mathf.Clamp01(age / RecoilTime);
        recoil *= recoil;
        drone.position = follow - (Vector3)heading * (.058f * recoil);
        body.flipX = facingLeft;
        aim.position = pivot - (Vector3)heading * (.058f * recoil);
        aim.rotation = Quaternion.Euler(0f, 0f, aimAngle + recoil * (facingLeft ? -5f : 5f));
        barrel.transform.localPosition = Vector3.right * (BarrelCenter - .21f * recoil);
        barrel.transform.localScale = Vector3.one * BarrelWidth;
        barrel.flipY = Mathf.Cos(aimAngle * Mathf.Deg2Rad) < 0f;
        SetOrder(body, 5);
        SetOrder(barrel, 6);

        DrawFlash(flash, barrel.transform.position + aim.right * BarrelTip, aim.right, .67f, age / FlashTime);
        float impactProgress = (now - hitAt) / ImpactTime;
        for (int i = 0; i < sparks.Length; i++)
        {
            Vector2 sparkHeading = Quaternion.Euler(0f, 0f, (i - 1) * 42f) * impactHeading;
            DrawFlash(sparks[i], impactOrigin + (Vector3)sparkHeading * (.16f * Mathf.Clamp01(impactProgress)),
                sparkHeading, i == 1 ? .39f : .24f, impactProgress);
        }
    }

    void DrawFlash(SpriteRenderer sprite, Vector3 origin, Vector2 heading, float width, float progress)
    {
        sprite.enabled = progress < 1f;
        if (!sprite.enabled) return;
        width *= Mathf.Lerp(.83f, 1.24f, progress);
        sprite.transform.position = origin + (Vector3)heading * (width * .37f);
        sprite.transform.right = heading;
        sprite.transform.localScale = Vector3.one * width;
        sprite.color = new Color(1f, 1f, 1f, 1f - progress * progress);
        SetOrder(sprite, 13);
    }

    static Transform Node(Transform parent, string label)
    {
        var node = new GameObject(label).transform;
        node.SetParent(parent, false);
        return node;
    }

    static SpriteRenderer MakeSprite(Transform parent, string label, Texture2D texture)
    {
        var sprite = Node(parent, label).gameObject.AddComponent<SpriteRenderer>();
        sprite.sprite = UniversalEngineerWeaponSettings.SpriteFor(texture, false);
        return sprite;
    }

    void SetOrder(SpriteRenderer sprite, int offset)
    {
        sprite.sortingLayerID = ownerSprite.sortingLayerID;
        sprite.sortingOrder = ownerSprite.sortingOrder + offset;
    }

    void Play(AudioClip clip, Transform origin, float gain)
    {
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 100, origin, gain * tuning.volume);
    }
}
