using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverStormOrbWeapon : MonoBehaviour
{
    const float BurstDuration = .3f;
    const float CoreDiameter = .87f;
    static readonly Color Electric = new Color(.39f, .85f, 1f);
    static readonly Color Violet = new Color(.71f, .49f, 1f);
    static Material arcMaterial;
    static UniversalEngineerWeaponSettings.StormOrb Tuning => UniversalEngineerWeaponSettings.Current.stormOrb;

    readonly List<Collider2D> overlaps = new List<Collider2D>(32);
    readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly SpriteRenderer[] shells = new SpriteRenderer[UniversalEngineerWeaponSettings.StormOrb.ShellCount];
    readonly LineRenderer[] branches = new LineRenderer[10];
    EngineerController owner;
    GameObjectProperty stats, target;
    Collider2D targetCollider;
    SpriteRenderer ownerArt, orb, bolt;
    Transform visuals;
    Transform burstAudio;
    int soundTake;
    UniversalWeaponAccents accents;
    LineRenderer trail;
    Vector3 follow, velocity, boltPosition, burstPosition;
    Vector2 heading;
    float nextScan, nextShot, chargeAt, firedAt, burstAt, remaining, nextSpark;
    bool positioned;

    public static bool HasArt() => Tuning.bodyTexture && Tuning.projectileTexture;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();
        visuals = new GameObject("StormOrbVisuals").transform;
        visuals.SetParent(transform, false);
        burstAudio = new GameObject("Storm discharge audio").transform;
        burstAudio.SetParent(visuals, false);
        orb = MakeSprite("StormCore", Tuning.bodyTexture);
        bolt = MakeSprite("BallLightning", Tuning.projectileTexture);
        for (int i = 0; i < shells.Length; i++) shells[i] = MakeSprite("BronzeShell", Tuning.shellTexture, false);
        var shader = Shader.Find("Sprites/Default");
        if (!arcMaterial && shader) arcMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        trail = MakeArc("LightningTail", 7);
        for (int i = 0; i < branches.Length; i++)
            branches[i] = MakeArc(i < 5 ? "BurstArc" : "BurstFork", i < 5 ? 6 : 3);
        accents = new UniversalWeaponAccents(visuals, ownerArt);
    }

    SpriteRenderer MakeSprite(string name, Texture2D texture, bool sizeByHeight = true)
    {
        var node = new GameObject(name);
        node.transform.SetParent(visuals, false);
        var sprite = node.AddComponent<SpriteRenderer>();
        sprite.sprite = UniversalEngineerWeaponSettings.SpriteFor(texture, sizeByHeight);
        if (ownerArt) sprite.sharedMaterial = ownerArt.sharedMaterial;
        sprite.enabled = false;
        return sprite;
    }

    LineRenderer MakeArc(string name, int points)
    {
        if (!arcMaterial) return null;
        var node = new GameObject(name);
        node.transform.SetParent(visuals, false);
        var line = node.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = points;
        line.sharedMaterial = arcMaterial;
        line.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, .05f);
        line.enabled = false;
        return line;
    }

    void OnEnable() => ResetAttack();

    void OnDisable()
    {
        ResetAttack();
        visuals.gameObject.SetActive(false);
    }

    void ResetAttack()
    {
        if (positioned && AudioManager.Instance)
        {
            AudioManager.Instance.StopEffectsAt(orb.transform);
            AudioManager.Instance.StopEffectsAt(bolt.transform);
            AudioManager.Instance.StopEffectsAt(burstAudio);
        }
        soundTake = -1;
        positioned = false;
        target = null;
        targetCollider = null;
        chargeAt = firedAt = burstAt = float.NegativeInfinity;
        nextShot = float.PositiveInfinity;
        nextScan = nextSpark = GlobalRuleManager.WeaponTime;
        remaining = 0f;
        bolt.enabled = false;
        if (trail) trail.enabled = false;
        foreach (var branch in branches) if (branch) branch.enabled = false;
        accents.Clear();
    }

    void LateUpdate()
    {
        bool alive = owner && owner.isActiveAndEnabled && stats && !stats.isDead && owner.CurrentHp > 0;
        if (!alive)
        {
            if (positioned) ResetAttack();
            visuals.gameObject.SetActive(false);
            return;
        }
        visuals.gameObject.SetActive(true);
        if (GlobalRuleManager.WeaponDeltaTime <= 0f ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextShot, Tuning.Cooldown)) return;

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
        if (!float.IsNegativeInfinity(burstAt)) burstAudio.position = burstPosition;

        if (remaining > 0f) AdvanceBolt(now);
        if (!owner.IsStunned && remaining <= 0f && now >= nextShot) UpdateCharge(now);
        DrawOrb(now);
        DrawBolt(now);
        DrawBurst(now);
        accents.Draw(now);
    }

    static float InverseScale(float scale) => Mathf.Abs(scale) > .001f ? 1f / scale : 1f;

    void UpdateCharge(float now)
    {
        Vector2 origin = follow;
        if (!targetCollider || !targetCollider.enabled || !targetCollider.gameObject.activeInHierarchy ||
            !HoverWrenchWeapon.IsEnemy(target, owner.Side) ||
            (targetCollider.ClosestPoint(origin) - origin).sqrMagnitude > Tuning.Range * Tuning.Range)
        {
            if (!float.IsNegativeInfinity(chargeAt) && AudioManager.Instance)
                AudioManager.Instance.StopEffectsAt(orb.transform);
            target = null;
            targetCollider = null;
            chargeAt = float.NegativeInfinity;
            if (now < nextScan) return;
            nextScan = now + Tuning.scanInterval;
            Physics2D.OverlapCircle(origin, Tuning.Range, Tuning.TargetFilter(), overlaps);
            float nearest = float.PositiveInfinity;
            foreach (var collider in overlaps)
            {
                if (!TryReceiver(collider, out var candidate, out _)) continue;
                float distance = (collider.ClosestPoint(origin) - origin).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                target = candidate;
                targetCollider = collider;
            }
            if (!targetCollider) return;
            chargeAt = now;
            nextSpark = now;
            soundTake = (soundTake + 1) % Mathf.Max(1, Tuning.chargeSounds?.Length ?? 0);
            Play(Tuning.chargeSounds, orb.transform, Tuning.chargeTime, Tuning.chargeSound, .25f);
        }

        if (now >= nextSpark)
        {
            nextSpark = now + .045f;
            accents.Gather(follow, Electric, now * 24f);
            accents.Gather(follow, Violet, now * 24f + Mathf.PI);
        }

        if (now - chargeAt < Tuning.chargeTime) return;
        Vector2 contact = targetCollider.ClosestPoint(origin);
        Vector2 offset = Vector2.MoveTowards(contact, targetCollider.bounds.center, .25f) - origin;
        heading = offset.sqrMagnitude > .0001f ? offset.normalized : Vector2.right;
        boltPosition = follow;
        remaining = Tuning.Range;
        chargeAt = float.NegativeInfinity;
        firedAt = now;
        nextShot = now + Tuning.Cooldown;
        target = null;
        targetCollider = null;
        accents.Burst(follow, heading, Electric, 9);
        var audio = AudioManager.Instance;
        if (audio) audio.StopEffectsAt(orb.transform);
        Play(Tuning.releaseSounds, orb.transform, fallback: Tuning.shotSound, fallbackGain: .35f);
        bolt.transform.position = boltPosition;
        float flightSeconds = Mathf.Max(.01f, Vector2.Distance(origin, contact) / Tuning.Speed);
        Play(Tuning.flightSounds, bolt.transform, flightSeconds);
        stats.OnAtt?.Invoke();
    }

    void AdvanceBolt(float now)
    {
        float step = Mathf.Min(remaining, Tuning.Speed * GlobalRuleManager.WeaponDeltaTime);
        Physics2D.CircleCast(boltPosition, Tuning.collisionRadius, heading, Tuning.TargetFilter(), hits, step);
        float closest = float.PositiveInfinity;
        Collider2D contact = null;
        foreach (var hit in hits)
        {
            if (hit.distance >= closest || !TryReceiver(hit.collider, out _, out _)) continue;
            closest = hit.distance;
            contact = hit.collider;
        }
        if (contact)
        {
            boltPosition += (Vector3)heading * closest;
            Vector2 surface = contact.ClosestPoint(boltPosition);
            Burst(new Vector3(surface.x, surface.y, boltPosition.z), contact, now);
            return;
        }
        boltPosition += (Vector3)heading * step;
        remaining -= step;
        if (remaining <= 0f)
        {
            if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(bolt.transform);
            accents.Burst(boltPosition, -heading, Electric, 3);
        }
    }

    Damage MakeDamage()
    {
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        damage.type = DamageType.magic;
        damage.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, Tuning.DamageMultiplier);
        damage.repel = Tuning.knockback;
        return damage;
    }

    bool TryReceiver(Collider2D collider, out GameObjectProperty candidate, out ICollide receiver)
    {
        candidate = collider ? collider.GetComponentInParent<GameObjectProperty>() : null;
        receiver = null;
        if (!HoverWrenchWeapon.IsEnemy(candidate, owner.Side)) return false;
        receiver = candidate.GetComponent<ICollide>();
        return receiver != null && !receiver.IsFriendly(MakeDamage());
    }

    void Burst(Vector3 point, Collider2D contact, float now)
    {
        remaining = 0f;
        burstPosition = point;
        burstAt = now;
        burstAudio.position = point;
        if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(bolt.transform);
        var damage = MakeDamage();
        struck.Clear();
        Physics2D.OverlapCircle(point, Tuning.impactRadius, Tuning.TargetFilter(), overlaps);
        Strike(contact, point, damage);
        foreach (var collider in overlaps) Strike(collider, point, damage);
        accents.strokes.Play(WeaponStroke.Lightning, point + (Vector3)heading * .24f, heading, 1.47f, .22f, StrokeMotion.Sweep, .16f);
        accents.strokes.Play(WeaponStroke.ArcRing, point, heading, 2f * Tuning.impactRadius,
            .35f, turn: -23f, delay: .035f, order: 10);
        accents.Burst(point, Vector2.zero, Electric, 17);
        accents.Burst(point, Vector2.up, Violet, 11);
        Play(Tuning.strikeSounds, burstAudio, fallback: Tuning.hitSound, fallbackGain: .43f);
        Play(Tuning.forkSounds, burstAudio);
    }

    void Strike(Collider2D collider, Vector3 point, Damage damage)
    {
        if (!TryReceiver(collider, out var candidate, out var receiver) || !struck.Add(candidate)) return;
        damage.target = candidate.gameObject;
        float dx = collider.bounds.center.x - point.x;
        damage.collideDir = Mathf.Abs(dx) > .001f ? (dx < 0 ? -1 : 1) : (heading.x < 0 ? -1 : 1);
        receiver.OnCollide(damage);
    }

    void DrawOrb(float now)
    {
        float charge = Mathf.Clamp01((now - chargeAt) / Mathf.Max(.01f, Tuning.chargeTime));
        if (!targetCollider) charge = 0f;
        float release = Mathf.Clamp01(1f - (now - firedAt) / .24f);
        Vector3 center = follow - (Vector3)heading * (.14f * release * Tuning.motion);
        Color core = Color.Lerp(Color.white, new Color(.64f, .9f, 1f), charge * .55f);
        float diameter = CoreDiameter + .08f * charge;
        Paint(orb, center, Mathf.Sin(now * 2f) * 9f, diameter, core, 7);

        // Normalize shell art by its width so a new crop keeps the same silhouette.
        float radius = diameter * (UniversalEngineerWeaponSettings.StormOrb.ShellOrbitRatio +
            (-.075f * charge + .19f * release) * Tuning.motion);
        float shellWidth = diameter * UniversalEngineerWeaponSettings.StormOrb.ShellWidthRatio;
        for (int i = 0; i < shells.Length; i++)
        {
            if (!shells[i].sprite) continue;
            UniversalEngineerWeaponSettings.StormOrb.ShellPose(now, i, out Vector2 radial, out float angle);
            Paint(shells[i], center + (Vector3)radial * radius, angle, shellWidth, Color.white, 8);
        }
    }

    void DrawBolt(float now)
    {
        bolt.enabled = remaining > 0f;
        if (trail) trail.enabled = bolt.enabled;
        if (!bolt.enabled) return;
        Paint(bolt, boltPosition, now * 310f, .36f + Mathf.Sin(now * 50f) * .045f, Color.white, 12);
        Vector3 side = Vector2.Perpendicular(heading);
        if (!trail) return;
        float length = Mathf.Min(.86f, Tuning.Range - remaining);
        for (int i = 0; i < trail.positionCount; i++)
        {
            float t = i / (float)(trail.positionCount - 1);
            float wobble = Mathf.Sin(i * 4.7f + Mathf.Floor(now * 38f)) * .12f * Mathf.Sin(t * Mathf.PI);
            trail.SetPosition(i, boltPosition - (Vector3)heading * (length * t) + side * wobble);
        }
        Style(trail, Electric, .09f, 11);
    }

    void DrawBurst(float now)
    {
        float t = (now - burstAt) / BurstDuration;
        for (int i = 0; i < branches.Length; i++)
        {
            var line = branches[i];
            if (!line) continue;
            bool fork = i >= 5;
            line.enabled = t < 1f;
            if (!line.enabled) continue;
            float angle = (i % 5) * 72f + 13f;
            var rotation = Quaternion.Euler(0, 0, angle);
            float radius = Tuning.impactRadius * Mathf.Lerp(.48f, .96f, Mathf.Sqrt(t));
            Vector3 origin = burstPosition;
            if (fork)
            {
                origin += rotation * new Vector3(radius * .6f, ArcJitter(3, i - 5, t) * radius);
                rotation *= Quaternion.Euler(0, 0, i % 2 == 0 ? 35f : -42f);
                radius *= .37f;
            }
            for (int n = 0; n < line.positionCount; n++)
            {
                float u = n / (float)(line.positionCount - 1);
                line.SetPosition(n, origin + rotation * new Vector3(radius * u, ArcJitter(n, i, t) * radius));
            }
            Color start = fork ? Violet : Color.Lerp(Color.white, Electric, Mathf.Clamp01(t * 2.6f));
            start.a = 1f - t;
            Style(line, start, (fork ? .056f : .12f) * (1f - .7f * t), 14);
        }
    }

    static float ArcJitter(int point, int branch, float t) => point == 0 ? 0f :
        Mathf.Sin(point * 7.9f + branch * 4.1f + Mathf.Floor(t * 7f)) * .12f;

    void Style(LineRenderer line, Color color, float width, int order)
    {
        line.startColor = color;
        line.endColor = new Color(color.r, color.g, color.b, color.a * .35f);
        line.widthMultiplier = width;
        line.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        line.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
    }

    void Paint(SpriteRenderer sprite, Vector3 point, float angle, float scale, Color color, int order)
    {
        sprite.enabled = true;
        sprite.color = color;
        sprite.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        sprite.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
        sprite.transform.SetPositionAndRotation(point, Quaternion.Euler(0f, 0f, angle));
        sprite.transform.localScale = Vector3.one * scale;
    }

    void Play(AudioClip[] takes, Transform origin, float seconds = 0f, AudioClip fallback = null, float fallbackGain = 1f)
    {
        if (!isActiveAndEnabled || soundTake < 0) return;
        var clip = takes?.Length > 0 ? takes[soundTake % takes.Length] : null;
        float gain = Tuning.volume;
        float pitch = clip && seconds > 0f ? Mathf.Clamp(clip.length / seconds, .1f, 3f) : 1f;
        if (!clip) { clip = fallback; gain *= fallbackGain; }
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, origin, gain, pitch);
    }
}
