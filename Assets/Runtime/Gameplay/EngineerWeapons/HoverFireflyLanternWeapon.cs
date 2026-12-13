using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverFireflyLanternWeapon : MonoBehaviour
{
    const int MaxHits = 6;
    static UniversalEngineerWeaponSettings.Lantern Tuning => UniversalEngineerWeaponSettings.Current.lantern;
    static Sprite glow;
    readonly List<Collider2D> nearby = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly SpriteRenderer[] trail = new SpriteRenderer[8];
    readonly SpriteRenderer[] flashes = new SpriteRenderer[MaxHits];
    readonly float[] flashUntil = new float[MaxHits];
    readonly Vector3[] flashPoints = new Vector3[MaxHits];
    readonly Vector3[] trailPoints = new Vector3[8];

    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D targetCollider;
    SpriteRenderer ownerArt, lamp, litLamp, firefly;
    Sprite closedLamp, openLamp;
    Transform visuals;
    UniversalWeaponAccents accents;
    static readonly Color Accent = new Color(.76f, 1f, .32f);
    Vector3 lampPosition, lampVelocity, flightStart, insectPosition;
    float legStart, legDuration, nextAttack, nextSearch, nextTrail;
    int hitCount;
    float poseAt = float.NegativeInfinity, lidOpen;
    bool positioned, flying, returning;

    public static bool HasArt() => Tuning.bodyTexture && Tuning.projectileTexture;

    static Sprite MakeGlow()
    {
        const int size = 24;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var offset = new Vector2(x + .5f, y + .5f) / size * 2f - Vector2.one;
            float alpha = Mathf.Clamp01(1f - offset.magnitude);
            texture.SetPixel(x, y, new Color(1, 1, 1, alpha * alpha));
        }
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size);
    }

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();
        visuals = new GameObject("FireflyLanternVisuals").transform;
        visuals.SetParent(transform, false);
        accents = new UniversalWeaponAccents(visuals, ownerArt);
        if (!glow) glow = MakeGlow();
        closedLamp = UniversalEngineerWeaponSettings.SpriteFor(Tuning.bodyTexture, true);
        openLamp = UniversalEngineerWeaponSettings.SpriteFor(Tuning.openTexture, true);
        var fireflyArt = UniversalEngineerWeaponSettings.SpriteFor(Tuning.projectileTexture, true);
        lamp = MakeSprite("Lantern", closedLamp);
        litLamp = MakeSprite("Lantern opening", openLamp);
        firefly = MakeSprite("Firefly", fireflyArt);
        for (int i = 0; i < trail.Length; i++) trail[i] = MakeSprite("FireflyTrail", glow);
        for (int i = 0; i < flashes.Length; i++) flashes[i] = MakeSprite("FireflyImpact", glow);
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite)
    {
        var node = new GameObject(name);
        node.transform.SetParent(visuals, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (ownerArt) renderer.sharedMaterial = ownerArt.sharedMaterial;
        renderer.enabled = false;
        return renderer;
    }

    void ClearFlight()
    {
        accents.Clear();
        poseAt = float.NegativeInfinity;
        lidOpen = 0f;
        flying = returning = false;
        target = null;
        targetCollider = null;
        struck.Clear();
        hitCount = 0;
        foreach (var spark in trail) spark.enabled = false;
        for (int i = 0; i < flashes.Length; i++)
        {
            flashUntil[i] = 0;
            flashes[i].enabled = false;
        }
        firefly.enabled = false;
    }

    void OnEnable()
    {
        positioned = false;
        nextAttack = float.PositiveInfinity;
        nextSearch = GlobalRuleManager.WeaponTime;
        ClearFlight();
    }

    void OnDisable()
    {
        ClearFlight();
        visuals.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        bool alive = owner && owner.isActiveAndEnabled && stats && !stats.isDead && owner.CurrentHp > 0;
        if (!alive)
        {
            if (visuals.gameObject.activeSelf) ClearFlight();
            positioned = false;
            visuals.gameObject.SetActive(false);
            return;
        }
        visuals.gameObject.SetActive(true);
        if (GlobalRuleManager.WeaponDeltaTime <= 0f ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, Tuning.Cooldown)) return;

        float now = GlobalRuleManager.WeaponTime;
        var desired = Tuning.FollowPosition(transform.position, now);
        if (!positioned || (desired - lampPosition).sqrMagnitude > 16f)
        {
            lampPosition = desired;
            lampVelocity = Vector3.zero;
            positioned = true;
        }
        else lampPosition = Vector3.SmoothDamp(lampPosition, desired, ref lampVelocity, Tuning.followSmoothTime);
        var scale = transform.lossyScale;
        visuals.localScale = new Vector3(InverseScale(scale.x), InverseScale(scale.y), 1);
        visuals.rotation = Quaternion.identity;

        if (!owner.IsStunned && !flying && now >= nextAttack && now >= nextSearch)
        {
            nextSearch = now + Tuning.scanInterval;
            struck.Clear();
            hitCount = 0;
            if (FindTarget(lampPosition + Vector3.down * 1.6f, Tuning.StartRange))
            {
                flying = true;
                returning = false;
                insectPosition = lampPosition + Vector3.down * .15f;
                for (int i = 0; i < trail.Length; i++) trailPoints[i] = insectPosition;
                nextTrail = now;
                BeginLeg(now, TargetPosition());
                poseAt = now;
                Vector3 heading = (TargetPosition() - insectPosition).normalized;
                accents.strokes.Play(WeaponStroke.FireflyWake, insectPosition + heading * .25f, heading,
                    1.16f, .34f, StrokeMotion.Sweep, .58f, -16f, .63f, order: -1);
                accents.Burst(insectPosition, heading, Accent);
                Play(Tuning.shotSound, .2f, 1.4f);
            }
        }
        if (flying) AdvanceFlight(now);

        lidOpen = Mathf.MoveTowards(lidOpen, flying && openLamp ? 1f : 0f, GlobalRuleManager.WeaponDeltaTime * (flying ? 10f : 6f));
        float poseAge = now - poseAt;
        float settle = poseAge < .45f ? Mathf.Sin(poseAge * 24f) * Mathf.Exp(-poseAge * 8f) : 0f;
        float sway = Mathf.Sin(now * 4f) * 4f + settle * 21f * Tuning.motion;
        Paint(lamp, lampPosition, sway, .9f, new Color(1, 1, 1, 1f - lidOpen), 7);
        Paint(litLamp, lampPosition + Vector3.up * (.035f * lidOpen), sway, .9f, new Color(1, 1, 1, lidOpen), 8);
        litLamp.enabled = lidOpen > .005f;
        DrawFlight(now);
        accents.Draw(now);
    }

    static float InverseScale(float scale) => Mathf.Abs(scale) > .001f ? 1f / scale : 1f;

    Damage MakeDamage()
    {
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        damage.type = DamageType.magic;
        damage.repel = Tuning.knockback;
        damage.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, (Tuning.DamageMultiplier - Tuning.DamageFalloff * hitCount));
        return damage;
    }

    bool FindTarget(Vector2 origin, float range)
    {
        Physics2D.OverlapCircle(origin, range, Tuning.TargetFilter(), nearby);
        var damage = MakeDamage();
        target = null;
        targetCollider = null;
        float best = float.PositiveInfinity;
        foreach (var collider in nearby)
        {
            if (!collider) continue;
            var candidate = collider.GetComponentInParent<GameObjectProperty>();
            if (!HoverWrenchWeapon.IsEnemy(candidate, owner.Side) || struck.Contains(candidate)) continue;
            var receiver = candidate.GetComponent<ICollide>();
            if (receiver == null || receiver.IsFriendly(damage)) continue;
            float distance = (collider.ClosestPoint(origin) - origin).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            target = candidate;
            targetCollider = collider;
        }
        return target != null;
    }

    Vector3 TargetPosition()
    {
        Vector2 point = targetCollider.ClosestPoint(insectPosition);
        point = Vector2.MoveTowards(point, targetCollider.bounds.center, .25f);
        return new Vector3(point.x, point.y, lampPosition.z);
    }

    void BeginLeg(float now, Vector3 end)
    {
        flightStart = insectPosition;
        legStart = now;
        legDuration = Mathf.Clamp(Vector3.Distance(flightStart, end) / Tuning.FlightSpeed, .14f, .64f);
    }

    void NextLeg(float now)
    {
        returning = hitCount >= Mathf.Clamp(Tuning.maxTargets, 1, MaxHits) || !FindTarget(insectPosition, Tuning.JumpRange);
        if (returning)
        {
            target = null;
            targetCollider = null;
        }
        BeginLeg(now, returning ? lampPosition : TargetPosition());
    }

    void AdvanceFlight(float now)
    {
        if (!returning && (!targetCollider || !targetCollider.enabled || !HoverWrenchWeapon.IsEnemy(target, owner.Side)))
        {
            NextLeg(now);
            return;
        }
        float t = Mathf.Clamp01((now - legStart) / legDuration);
        Vector3 end = returning ? lampPosition : TargetPosition();
        insectPosition = Vector3.Lerp(flightStart, end, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .26f);
        if (t < 1f) return;
        if (returning)
        {
            flying = false;
            nextAttack = now + Tuning.Cooldown;
            poseAt = now;
            accents.strokes.Play(WeaponStroke.Firefly, lampPosition, Vector2.up, .85f, .32f, StrokeMotion.Contract, turn: 30f);
            accents.Burst(lampPosition, Vector2.zero, Accent, 5);
            Play(Tuning.returnSound, .13f, 1.75f);
            return;
        }

        var receiver = target.GetComponent<ICollide>();
        var damage = MakeDamage();
        if (receiver != null && !receiver.IsFriendly(damage))
        {
            struck.Add(target);
            damage.target = target.gameObject;
            damage.collideDir = insectPosition.x < flightStart.x ? -1 : 1;
            flashPoints[hitCount] = insectPosition;
            flashUntil[hitCount++] = now + .24f;
            accents.strokes.Play(WeaponStroke.Firefly, insectPosition, insectPosition - flightStart, .95f, .29f, StrokeMotion.Sweep, .15f, -19f);
            accents.Burst(insectPosition, insectPosition - flightStart, Accent);
            receiver.OnCollide(damage);
            stats.OnAtt?.Invoke();
            Play(Tuning.hitSound, .19f, 1.35f);
        }
        else struck.Add(target);
        NextLeg(now);
    }

    void DrawFlight(float now)
    {
        firefly.enabled = flying;
        if (flying)
        {
            var direction = insectPosition - flightStart;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            Paint(firefly, insectPosition, angle, .34f + Mathf.Sin(now * 55f) * .04f, Color.white, 12);
            if (now >= nextTrail)
            {
                nextTrail = now + .036f;
                for (int i = trailPoints.Length - 1; i > 0; i--) trailPoints[i] = trailPoints[i - 1];
                trailPoints[0] = insectPosition;
            }
        }
        for (int i = 0; i < trail.Length; i++)
        {
            trail[i].enabled = flying;
            if (!flying) continue;
            float strength = 1f - i / (float)trail.Length;
            Paint(trail[i], trailPoints[i], 0f, .10f + .19f * strength,
                new Color(.75f, 1f, .24f, strength), 11);
        }
        for (int i = 0; i < flashes.Length; i++)
        {
            float strength = Mathf.Clamp01((flashUntil[i] - now) / .24f);
            flashes[i].enabled = strength > 0;
            if (strength > 0)
                Paint(flashes[i], flashPoints[i], 0f, .95f - .4f * strength,
                    new Color(.86f, 1f, .28f, strength), 14);
        }
    }

    void Paint(SpriteRenderer sprite, Vector3 position, float angle, float size, Color color, int order)
    {
        sprite.enabled = true;
        sprite.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        sprite.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
        sprite.color = color;
        sprite.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, angle));
        sprite.transform.localScale = Vector3.one * size;
    }

    void Play(AudioClip clip, float volume, float pitch)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, visuals, volume * Tuning.volume, pitch);
    }
}
