using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverLeafBellWeapon : MonoBehaviour
{
    const float Scatter = .36f;
    static UniversalEngineerWeaponSettings.Bell Tuning => UniversalEngineerWeaponSettings.Current.bell;

    readonly List<Collider2D> nearby = new List<Collider2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly SpriteRenderer[] leaves = new SpriteRenderer[12];
    readonly SpriteRenderer[] impacts = new SpriteRenderer[18];
    readonly Vector3[] impactOrigins = new Vector3[18];
    readonly float[] impactTimes = new float[18];
    EngineerController owner;
    GameObjectProperty stats;
    SpriteRenderer ownerArt, bell;
    Transform visuals;
    Transform landingAudio;
    UniversalWeaponAccents accents;
    static readonly Color Accent = new Color(1f, .54f, .21f);
    Vector3 follow, velocity, throwOrigin, landing;
    bool positioned;
    float started = float.NegativeInfinity, nextAttack, nextTick;
    float flightTime;
    bool landed;
    int impactCursor;
    int castTake, pulseTake;

    public static bool HasArt() => Tuning.bodyTexture && Tuning.projectileTexture;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();
        visuals = new GameObject("EchoBellVisuals").transform;
        visuals.SetParent(transform, false);
        landingAudio = new GameObject("Leaf circle audio").transform;
        landingAudio.SetParent(visuals, false);
        accents = new UniversalWeaponAccents(visuals, ownerArt);
        bell = MakeSprite("Bell", UniversalEngineerWeaponSettings.SpriteFor(Tuning.bodyTexture, true));
        var leafSprite = UniversalEngineerWeaponSettings.SpriteFor(Tuning.projectileTexture, true);
        for (int i = 0; i < leaves.Length; i++) leaves[i] = MakeSprite("OrbitLeaf", leafSprite);
        for (int i = 0; i < impacts.Length; i++) impacts[i] = MakeSprite("HitLeaf", leafSprite);
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite)
    {
        var spriteObject = new GameObject(name);
        spriteObject.transform.SetParent(visuals, false);
        var renderer = spriteObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (ownerArt) renderer.sharedMaterial = ownerArt.sharedMaterial;
        renderer.enabled = false;
        return renderer;
    }

    void OnEnable()
    {
        landed = false;
        castTake = -1;
        pulseTake = 0;
        positioned = false;
        started = float.NegativeInfinity;
        nextAttack = float.PositiveInfinity;
        for (int i = 0; i < impactTimes.Length; i++) impactTimes[i] = float.NegativeInfinity;
    }

    void OnDisable()
    {
        StopSounds();
        accents.Clear();
        if (visuals) visuals.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        bool alive = owner && owner.isActiveAndEnabled && stats && !stats.isDead && owner.CurrentHp > 0;
        visuals.gameObject.SetActive(alive);
        if (!alive)
        {
            if (positioned) { accents.Clear(); StopSounds(); }
            started = float.NegativeInfinity;
            positioned = false;
            return;
        }
        if (GlobalRuleManager.WeaponDeltaTime <= 0f ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, Tuning.Cooldown)) return;

        float now = GlobalRuleManager.WeaponTime;
        var desired = Tuning.FollowPosition(transform.position, now);
        if (!positioned || (desired - follow).sqrMagnitude > 16f)
        {
            follow = desired;
            velocity = Vector3.zero;
            positioned = true;
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref velocity, Tuning.followSmoothTime);

        var scale = transform.lossyScale;
        visuals.localScale = new Vector3(InverseScale(scale.x), InverseScale(scale.y), 1);
        visuals.rotation = Quaternion.identity;

        if (!float.IsNegativeInfinity(started)) landingAudio.position = landing;
        if (landed && now - started - flightTime >= Tuning.Duration)
        {
            landed = false;
            Play(Tuning.scatterSounds, castTake, landingAudio);
        }

        Vector2 aimOrigin = follow - new Vector3(0, 1.65f);
        if (!owner.IsStunned && now >= nextAttack)
        {
            if (TryFindLanding(aimOrigin, out Vector2 target))
            {
                throwOrigin = follow + Vector3.down * .27f;
                landing = new Vector3(target.x, target.y, follow.z);
                flightTime = Mathf.Clamp(Vector2.Distance(aimOrigin, target) / Tuning.TossSpeed, .25f, .55f);
                castTake = (castTake + 1) % Mathf.Max(1, Tuning.tossSounds?.Length ?? 0);
                landingAudio.position = landing;
                started = now;
                landed = false;
                nextAttack = now + flightTime + Tuning.Duration + Tuning.Cooldown;
                accents.strokes.Play(WeaponStroke.Leaf, throwOrigin, landing - throwOrigin, .76f, .28f, StrokeMotion.Sweep, .38f);
                accents.Burst(throwOrigin, landing - throwOrigin, Accent);
                Play(Tuning.tossSounds, castTake, bell.transform, Tuning.shotSound, .35f);
            }
            else nextAttack = now + Tuning.scanInterval;
        }

        float age = now - started;
        float danceAge = age - flightTime;
        if (danceAge >= 0 && danceAge < Tuning.Duration)
        {
            if (!landed)
            {
                landed = true;
                nextTick = now;
                accents.strokes.Play(WeaponStroke.Leaf, landing, Vector2.right, 1.26f, .32f, aspect: .52f, opacity: .72f);
                accents.Burst(landing, Vector2.zero, Accent, 10);
                Play(Tuning.orbitSounds, castTake, landingAudio, Tuning.danceSound, .22f, Tuning.Duration);
            }
            if (now >= nextTick)
            {
                nextTick = now + Tuning.Tick;
                accents.strokes.Play(WeaponStroke.EchoRing, landing - Vector3.up * .26f, Vector2.right,
                    2f * Tuning.Radius, Mathf.Min(.43f, Tuning.Tick), aspect: .46f, opacity: .85f, order: 4);
                if (DamageAt(landing))
                {
                    Play(Tuning.pulseSounds, pulseTake, landingAudio, Tuning.hitSound, .25f);
                    pulseTake = (pulseTake + 1) % Mathf.Max(1, Tuning.pulseSounds?.Length ?? 0);
                }
            }
        }

        float sway = Mathf.Sin(now * 4f) * 4f;
        if (age >= 0 && age < flightTime + .48f)
            sway += Mathf.Sin(age * 20f) * Mathf.Exp(-age * 4.8f) * (landing.x < throwOrigin.x ? -28f : 28f);
        int order = ownerArt ? ownerArt.sortingOrder : 0;
        float kick = age >= 0 ? Mathf.Exp(-age * 19f) : 0f;
        kick *= Tuning.motion;
        Paint(bell, follow + Vector3.up * (.13f * kick), sway * Tuning.motion, .87f + .08f * kick, Color.white, order + 7);
        UpdateLeaves(age, danceAge, order);
        UpdateImpacts(now, order);
        accents.Draw(now);
    }

    static float InverseScale(float scale) => Mathf.Abs(scale) > .001f ? 1f / scale : 1f;


    bool TryFindLanding(Vector2 origin, out Vector2 point)
    {
        Physics2D.OverlapCircle(origin, Tuning.ThrowRange, Tuning.TargetFilter(), nearby);
        point = origin;
        float closest = float.PositiveInfinity;
        var damage = CreateDamage();
        foreach (var collider in nearby)
        {
            if (!collider) continue;
            var target = collider.GetComponentInParent<GameObjectProperty>();
            if (!HoverWrenchWeapon.IsEnemy(target, owner.Side)) continue;
            var receiver = target.GetComponent<ICollide>();
            if (receiver == null || receiver.IsFriendly(damage)) continue;
            Vector2 hitPoint = collider.ClosestPoint(origin);
            float distance = (hitPoint - origin).sqrMagnitude;
            if (distance >= closest) continue;
            closest = distance;
            point = Vector2.MoveTowards(hitPoint, collider.bounds.center, .35f);
        }
        return !float.IsPositiveInfinity(closest);
    }

    Damage CreateDamage()
    {
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        damage.type = DamageType.magic;
        damage.repel = Tuning.knockback;
        damage.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.DamageMultiplier);
        return damage;
    }

    bool DamageAt(Vector2 center)
    {
        Physics2D.OverlapCircle(center, Tuning.Radius, Tuning.TargetFilter(), nearby);
        struck.Clear();
        var damage = CreateDamage();
        foreach (var collider in nearby)
        {
            if (!collider) continue;
            var target = collider.GetComponentInParent<GameObjectProperty>();
            if (!HoverWrenchWeapon.IsEnemy(target, owner.Side) || struck.Contains(target)) continue;
            var receiver = target.GetComponent<ICollide>();
            if (receiver == null || receiver.IsFriendly(damage)) continue;

            struck.Add(target);
            damage.target = target.gameObject;
            damage.collideDir = collider.bounds.center.x < center.x ? -1 : 1;
            Vector3 point = collider.bounds.center;
            point.z = landing.z;
            accents.Burst(point, Vector2.up, Accent, 4);
            receiver.OnCollide(damage);
            for (int i = 0; i < 3; i++)
            {
                impactOrigins[impactCursor] = point;
                impactTimes[impactCursor] = GlobalRuleManager.WeaponTime;
                impactCursor = (impactCursor + 1) % impacts.Length;
            }
        }
        if (struck.Count == 0) return false;
        stats.OnAtt?.Invoke();
        return true;
    }

    void UpdateLeaves(float age, float danceAge, int order)
    {
        float ending = danceAge - Tuning.Duration;
        bool active = age >= 0 && ending < Scatter;
        float flight = active ? Mathf.Clamp01(age / flightTime) : 0f;
        float scatter = Mathf.Clamp01(ending / Scatter);
        float spread = Mathf.SmoothStep(0, 1, danceAge / .16f);
        Vector3 center = Vector3.Lerp(throwOrigin, landing, flight);
        center.y += Mathf.Sin(flight * Mathf.PI) * .87f;

        for (int i = 0; i < leaves.Length; i++)
        {
            var leaf = leaves[i];
            leaf.enabled = active;
            if (!active) continue;

            float phase = i * (Mathf.PI * 2 / leaves.Length);
            float spin = flightTime * 9f + Mathf.Max(0, danceAge) * 8.5f - scatter * scatter * 1.1f;
            float angle = phase + (flight < 1f ? age * 9f : spin);
            float x = Mathf.Cos(angle), y = Mathf.Sin(angle);
            float flutter = Mathf.Sin(age * 16f + phase * 3f);
            float radius = Mathf.Lerp(.27f + .085f * (i % 3), Tuning.Radius * (.84f + .08f * (i % 3)), spread);
            radius *= 1f + .2f * scatter;
            Vector3 point = center + new Vector3(x * radius,
                y * radius + spread * flutter * .15f - scatter * .46f);
            Color color = i % 3 == 0 ? new Color(1f, .75f, .65f) : Color.white;
            color.a = 1f - scatter;
            Paint(leaf, point, angle * Mathf.Rad2Deg + flutter * 28f,
                .21f + .05f * (i % 3), color, order + (y < 0 ? 9 : 4));
        }
    }

    void UpdateImpacts(float now, int order)
    {
        for (int i = 0; i < impacts.Length; i++)
        {
            float t = (now - impactTimes[i]) / .24f;
            impacts[i].enabled = t < 1f;
            if (t >= 1f) continue;
            float direction = i % 3 - 1;
            Vector3 point = impactOrigins[i] + new Vector3(direction * .55f * t, .45f * t);
            bool slash = i % 3 == 1;
            Paint(impacts[i], point, slash ? -35f : direction * (40f + t * 110f),
                slash ? .32f : .17f, new Color(1f, .91f, .54f, 1f - t), order + 15);
            if (slash) impacts[i].transform.localScale = new Vector3(.62f, .085f, 1f);
        }
    }

    void Paint(SpriteRenderer sprite, Vector3 position, float angle, float scale, Color color, int order)
    {
        sprite.enabled = true;
        sprite.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        sprite.sortingOrder = order;
        sprite.color = color;
        sprite.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, angle));
        sprite.transform.localScale = Vector3.one * scale;
    }

    void StopSounds()
    {
        landed = false;
        var audio = AudioManager.Instance;
        if (!audio) return;
        if (bell) audio.StopEffectsAt(bell.transform);
        if (landingAudio) audio.StopEffectsAt(landingAudio);
    }

    void Play(AudioClip[] takes, int take, Transform origin, AudioClip fallback = null,
        float fallbackGain = 1f, float duration = 0f)
    {
        var clip = takes?.Length > 0 ? takes[take % takes.Length] : null;
        float gain = clip ? Tuning.volume : Tuning.volume * fallbackGain;
        float pitch = clip && duration > 0f ? Mathf.Clamp(clip.length / duration, .1f, 3f) : 1f;
        if (!clip) clip = fallback;
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 100, origin, gain, pitch);
    }
}
