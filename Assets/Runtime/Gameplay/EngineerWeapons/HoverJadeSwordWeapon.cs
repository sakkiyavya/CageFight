using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverJadeSwordWeapon : MonoBehaviour
{
    enum Phase { Idle, AscendSlash, CrossSlash, Rise, Charge, Plunge, Return }

    static readonly Color Jade = new Color(.22f, 1f, .83f);
    static readonly Color Gold = new Color(1f, .76f, .29f);
    const float BladeScale = 1.18f * 1.2f;
    const float ImpactFlashTime = .34f;
    const int RingSegments = 32;
    static Material trailMaterial;
    static UniversalEngineerWeaponSettings.Sword Tuning => UniversalEngineerWeaponSettings.Current.sword;
    readonly List<Collider2D> overlaps = new List<Collider2D>(32);
    readonly List<RaycastHit2D> contacts = new List<RaycastHit2D>(32);
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    readonly SpriteRenderer[] echoes = new SpriteRenderer[9];
    readonly float[] echoTimes = new float[9];
    readonly Vector3[] echoPositions = new Vector3[9];
    readonly float[] echoAngles = new float[9];

    EngineerController owner;
    GameObjectProperty stats;
    SpriteRenderer ownerArt, blade;
    Transform visuals;
    TrailRenderer ribbon, core;
    LineRenderer impactRing, impactStreak;
    Vector3 impactPoint;
    float impactAt;
    UniversalWeaponAccents accents;
    Phase phase;
    Vector3 follow, velocity, position, aim, from, bend, to;
    float phaseAt, duration, nextAttack, angle, nextEcho, nextParticle;
    int facing, echoIndex;
    int comboTake, contactTake;
    float lastContactSound;
    bool positioned;

    public static bool HasArt() => Tuning.bodyTexture;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        ownerArt = GetComponent<SpriteRenderer>();
        visuals = new GameObject("JadeSwordVisuals").transform;
        visuals.SetParent(transform, false);
        var art = UniversalEngineerWeaponSettings.SpriteFor(Tuning.bodyTexture, true);
        blade = MakeBlade("Blade", art);
        for (int i = 0; i < echoes.Length; i++) echoes[i] = MakeBlade("SwordAfterimage", art);
        ribbon = MakeTrail("JadeRibbon", new Color(.13f, .91f, .75f, .86f), .46f);
        core = MakeTrail("WhiteEdge", new Color(.9f, 1f, .98f, .98f), .115f);
        impactRing = MakeImpactLine("JadeShockwave", RingSegments, true);
        impactStreak = MakeImpactLine("PlungeFlash", 3, false);
        if (impactStreak) impactStreak.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0f), new Keyframe(.48f, 1f), new Keyframe(1f, 0f));
        accents = new UniversalWeaponAccents(visuals, ownerArt);
    }

    SpriteRenderer MakeBlade(string name, Sprite art)
    {
        var node = new GameObject(name);
        node.transform.SetParent(visuals, false);
        var sprite = node.AddComponent<SpriteRenderer>();
        sprite.sprite = art;
        if (ownerArt) sprite.sharedMaterial = ownerArt.sharedMaterial;
        sprite.enabled = false;
        return sprite;
    }

    TrailRenderer MakeTrail(string name, Color color, float width)
    {
        var shader = Shader.Find("Sprites/Default");
        if (!trailMaterial && shader) trailMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        if (!trailMaterial) return null;
        var node = new GameObject(name);
        node.transform.SetParent(visuals, false);
        var trail = node.AddComponent<TrailRenderer>();
        trail.sharedMaterial = trailMaterial;
        trail.time = name == "WhiteEdge" ? .21f : .32f;
        trail.minVertexDistance = .045f;
        trail.numCapVertices = 2;
        trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        trail.widthMultiplier = width;
        trail.startColor = color;
        trail.endColor = new Color(color.r, color.g, color.b, 0f);
        trail.emitting = false;
        return trail;
    }

    LineRenderer MakeImpactLine(string name, int points, bool loop)
    {
        if (!trailMaterial) return null;
        var node = new GameObject(name);
        node.transform.SetParent(visuals, false);
        var line = node.AddComponent<LineRenderer>();
        line.sharedMaterial = trailMaterial;
        line.useWorldSpace = true;
        line.loop = loop;
        line.positionCount = points;
        line.enabled = false;
        return line;
    }

    void OnEnable()
    {
        ResetVisuals();
        nextAttack = float.PositiveInfinity;
    }

    void OnDisable()
    {
        ResetVisuals();
        visuals.gameObject.SetActive(false);
    }

    void ResetVisuals()
    {
        if (positioned && AudioManager.Instance)
        {
            AudioManager.Instance.StopEffectsAt(blade.transform);
            AudioManager.Instance.StopEffectsAt(impactRing ? impactRing.transform : visuals);
        }
        comboTake = -1;
        contactTake = 0;
        lastContactSound = float.NegativeInfinity;
        phase = Phase.Idle;
        positioned = false;
        blade.enabled = false;
        struck.Clear();
        accents.Clear();
        impactAt = float.NegativeInfinity;
        if (impactRing) impactRing.enabled = false;
        if (impactStreak) impactStreak.enabled = false;
        SetTrail(ribbon, false, true);
        SetTrail(core, false, true);
        for (int i = 0; i < echoes.Length; i++)
        {
            echoes[i].enabled = false;
            echoTimes[i] = float.NegativeInfinity;
        }
    }

    void LateUpdate()
    {
        bool alive = owner && owner.isActiveAndEnabled && stats && !stats.isDead && owner.CurrentHp > 0;
        if (!alive)
        {
            if (positioned) ResetVisuals();
            visuals.gameObject.SetActive(false);
            return;
        }
        visuals.gameObject.SetActive(true);
        if (GlobalRuleManager.WeaponDeltaTime <= 0f ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, Tuning.Cooldown)) return;
        float now = GlobalRuleManager.WeaponTime;
        var desired = Tuning.FollowPosition(transform.position, now);
        if (!positioned)
        {
            follow = position = desired;
            velocity = Vector3.zero;
            positioned = true;
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref velocity, Tuning.followSmoothTime);
        var scale = transform.lossyScale;
        visuals.localScale = new Vector3(InverseScale(scale.x), InverseScale(scale.y), 1);
        visuals.rotation = Quaternion.identity;

        if (phase == Phase.Idle)
        {
            position = follow;
            angle = -22f + Mathf.Sin(now * 4f) * 5f * Tuning.motion;
            if (!owner.IsStunned && now >= nextAttack)
            {
                nextAttack = now + Tuning.scanInterval;
                if (TryTarget(out aim))
                {
                    facing = aim.x < follow.x ? -1 : 1;
                    nextEcho = nextParticle = now;
                    BeginSlash(Phase.AscendSlash, aim + new Vector3(facing * 1.3f, .65f), now);
                    comboTake = (comboTake + 1) % Mathf.Max(1, Tuning.ascendSounds?.Length ?? 0);
                    PlayPhase(Tuning.ascendSounds, Tuning.shotSound, .34f, .92f);
                    stats.OnAtt?.Invoke();
                }
            }
        }
        else Move(now);

        bool cutting = IsCut(phase);
        DrawTrail(ribbon, cutting, 12);
        DrawTrail(core, cutting, 13);
        float charge = phase == Phase.Charge ? Mathf.Clamp01((now - phaseAt) / duration) : 0f;
        DrawBlade(blade, position, angle, Color.Lerp(Color.white, Jade, charge * .52f), 14);
        for (int i = 0; i < echoes.Length; i++)
        {
            float strength = Mathf.Clamp01((echoTimes[i] + .31f - now) / .31f);
            echoes[i].enabled = strength > 0f;
            if (strength > 0f)
                DrawBlade(echoes[i], echoPositions[i], echoAngles[i], new Color(.45f, .98f, .87f, strength * .48f), 11);
        }
        DrawImpact(now);
        accents.Draw(now);
    }

    static bool IsCut(Phase value) =>
        value == Phase.AscendSlash || value == Phase.CrossSlash || value == Phase.Plunge;

    static float InverseScale(float value) => Mathf.Abs(value) > .001f ? 1f / value : 1f;

    void Begin(Phase next, Vector3 destination, Vector3 curve, float time, float now)
    {
        phase = next;
        phaseAt = now;
        duration = Mathf.Max(.01f, time);
        struck.Clear();
        from = position;
        to = destination;
        bend = (from + to) * .5f + curve;
    }

    void BeginSlash(Phase next, Vector3 destination, float now)
    {
        // Both arcs cross the marked target point halfway through the cut.
        Vector3 curve = (aim - (position + destination) * .5f) * 2f;
        Begin(next, destination, curve, Tuning.slashTime, now);
        // A single brush stroke per pass, independent of the number of targets struck.
        Vector3 tangent = (destination - position).normalized;
        accents.strokes.Play(WeaponStroke.JadeSlash, aim - tangent * .32f, tangent, 2.18f,
            .25f, StrokeMotion.Sweep, .71f, next == Phase.AscendSlash ? 19f : -19f,
            aspect: .8f, delay: duration * .32f, order: 10);
    }

    void Move(float now)
    {
        float t = Mathf.Clamp01((now - phaseAt) / duration);
        Vector3 previous = position;
        if (phase == Phase.Return)
        {
            position = Vector3.Lerp(from, follow, t * (2f - t));
            angle = Mathf.MoveTowardsAngle(angle, -22f, 760f * GlobalRuleManager.WeaponDeltaTime);
        }
        else if (phase == Phase.Charge)
        {
            angle = 180f;
            if (now >= nextParticle)
            {
                nextParticle = now + .045f;
                Vector3 tip = position + Vector3.down * (.42f * 1.2f);
                accents.Gather(tip, Jade, now * 19f);
                accents.Gather(tip, Gold, now * 19f + Mathf.PI);
            }
        }
        else
        {
            float u = phase == Phase.Plunge ? t * t : t;
            position = Vector3.Lerp(Vector3.Lerp(from, bend, u), Vector3.Lerp(bend, to, u), u);
            Vector3 step = position - previous;
            if (step.sqrMagnitude > .00001f)
                angle = Mathf.Atan2(step.y, step.x) * Mathf.Rad2Deg - 90f;
            if (IsCut(phase))
            {
                if (phase != Phase.Plunge) Sweep(previous, step);
                if (now >= nextEcho)
                {
                    nextEcho = now + .029f;
                    echoTimes[echoIndex] = now;
                    echoPositions[echoIndex] = position;
                    echoAngles[echoIndex] = angle;
                    echoIndex = (echoIndex + 1) % echoes.Length;
                    accents.Trail(position, step.normalized, Jade);
                }
            }
        }
        if (t < 1f) return;

        switch (phase)
        {
            case Phase.AscendSlash:
                BeginSlash(Phase.CrossSlash, aim + new Vector3(-facing * 1.25f, -.47f), now);
                PlayPhase(Tuning.crossSounds, Tuning.shotSound, .37f, 1.12f);
                break;
            case Phase.CrossSlash:
                Begin(Phase.Rise, aim + Vector3.up * 2.5f, Vector3.zero, .12f, now);
                break;
            case Phase.Rise:
                Begin(Phase.Charge, position, Vector3.zero, Tuning.chargeTime, now);
                PlayPhase(Tuning.gatherSounds);
                break;
            case Phase.Charge:
                Begin(Phase.Plunge, aim, Vector3.zero, .15f, now);
                PlayPhase(Tuning.plungeSounds, Tuning.shotSound, .48f, .75f);
                break;
            case Phase.Plunge:
                Physics2D.OverlapCircle(aim, Tuning.impactRadius, Tuning.TargetFilter(), overlaps);
                foreach (var collider in overlaps) Hit(collider, aim, Vector2.down, Tuning.finisherMultiplier, false);
                impactPoint = aim;
                impactAt = now;
                accents.Burst(aim, Vector2.zero, Jade, 22);
                accents.Burst(aim, Vector2.up, Gold, 13);
                var impactOrigin = impactRing ? impactRing.transform : visuals;
                if (impactRing) impactOrigin.position = aim;
                PlayTake(Tuning.strikeSounds, comboTake, impactOrigin, fallback: Tuning.hitSound, fallbackGain: .5f, fallbackPitch: .82f);
                Begin(Phase.Return, follow, Vector3.zero, .31f, now);
                PlayPhase(Tuning.returnSounds);
                break;
            case Phase.Return:
                phase = Phase.Idle;
                nextAttack = now + Tuning.Cooldown;
                break;
        }
    }

    bool TryTarget(out Vector3 point)
    {
        point = follow;
        Vector2 origin = owner.transform.position;
        Physics2D.OverlapCircle(origin, Tuning.Range, Tuning.TargetFilter(), overlaps);
        float nearest = float.PositiveInfinity;
        foreach (var collider in overlaps)
        {
            if (!TryReceiver(collider, out _, out _)) continue;
            float distance = (collider.ClosestPoint(origin) - origin).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            Vector2 center = Vector2.MoveTowards(collider.ClosestPoint(origin), collider.bounds.center, .45f);
            point = new Vector3(center.x, center.y, follow.z);
        }
        return !float.IsPositiveInfinity(nearest);
    }

    bool TryReceiver(Collider2D collider, out GameObjectProperty target, out ICollide receiver)
    {
        target = collider ? collider.GetComponentInParent<GameObjectProperty>() : null;
        receiver = null;
        if (!HoverWrenchWeapon.IsEnemy(target, owner.Side)) return false;
        receiver = target.GetComponent<ICollide>();
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        damage.type = DamageType.magic;
        return receiver != null && !receiver.IsFriendly(damage);
    }

    void Sweep(Vector3 origin, Vector3 step)
    {
        float length = step.magnitude;
        if (length < .001f) return;
        Vector2 heading = step / length;
        Physics2D.CircleCast(origin, Tuning.collisionRadius, heading, Tuning.TargetFilter(), contacts, length);
        bool hit = false;
        foreach (var contact in contacts)
        {
            var point = new Vector3(contact.point.x, contact.point.y, position.z);
            hit |= Hit(contact.collider, point, heading, Tuning.DamageMultiplier, true);
        }
        if (hit && GlobalRuleManager.WeaponTime - lastContactSound > .03f)
        {
            float gain = GlobalRuleManager.WeaponTime - lastContactSound < .10f ? .62f : 1f;
            PlayTake(Tuning.contactSounds, contactTake, blade.transform, gain: gain, fallback: Tuning.hitSound,
                fallbackGain: .28f, fallbackPitch: phase == Phase.CrossSlash ? 1.13f : 1f);
            contactTake = (contactTake + 1) % Mathf.Max(1, Tuning.contactSounds?.Length ?? 0);
            lastContactSound = GlobalRuleManager.WeaponTime;
        }
    }

    bool Hit(Collider2D collider, Vector3 point, Vector2 direction, float multiplier, bool emit)
    {
        if (!TryReceiver(collider, out var target, out var receiver) || !struck.Add(target)) return false;
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        damage.type = DamageType.magic;
        damage.target = target.gameObject;
        damage.initialDamage = EngineerWeaponEquipment.AttackDamage(stats.side, Tuning.baseDamage, multiplier);
        damage.repel = Tuning.knockback;
        damage.collideDir = direction.x == 0f ? facing : direction.x < 0f ? -1 : 1;
        if (emit) accents.Burst(point, direction, Jade, 5);
        receiver.OnCollide(damage);
        return true;
    }

    void DrawBlade(SpriteRenderer sprite, Vector3 point, float rotation, Color color, int order)
    {
        sprite.enabled = true;
        sprite.color = color;
        sprite.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        sprite.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
        sprite.transform.SetPositionAndRotation(point, Quaternion.Euler(0, 0, rotation));
        sprite.transform.localScale = Vector3.one * BladeScale;
    }

    void DrawImpact(float now)
    {
        float t = (now - impactAt) / ImpactFlashTime;
        if (impactRing)
        {
            impactRing.enabled = t < 1f;
            if (impactRing.enabled)
            {
                float radius = Tuning.impactRadius * Mathf.Lerp(.18f, 1f, t * (2f - t));
                for (int i = 0; i < RingSegments; i++)
                {
                    float a = i * (Mathf.PI * 2f / RingSegments);
                    float edge = radius * (1f + .045f * Mathf.Sin(a * 7f));
                    impactRing.SetPosition(i, impactPoint + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * edge);
                }
                SetImpactLook(impactRing, new Color(.28f, 1f, .8f, .82f * (1f - t)), .12f * (1f - t), 12);
            }
        }
        if (!impactStreak) return;
        impactStreak.enabled = t < .62f;
        if (!impactStreak.enabled) return;
        float fade = 1f - t / .62f;
        impactStreak.SetPosition(0, impactPoint + Vector3.down * .28f);
        impactStreak.SetPosition(1, impactPoint + Vector3.up * .44f);
        impactStreak.SetPosition(2, impactPoint + Vector3.up * 2.65f);
        SetImpactLook(impactStreak, new Color(1f, .97f, .78f, fade), .27f * fade, 16);
    }

    void SetImpactLook(LineRenderer line, Color color, float width, int order)
    {
        line.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        line.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
        line.startColor = line.endColor = color;
        line.widthMultiplier = width;
    }

    void DrawTrail(TrailRenderer trail, bool emitting, int order)
    {
        if (!trail) return;
        trail.sortingLayerID = ownerArt ? ownerArt.sortingLayerID : 0;
        trail.sortingOrder = (ownerArt ? ownerArt.sortingOrder : 0) + order;
        trail.transform.position = position + Quaternion.Euler(0, 0, angle) * Vector3.up * (.33f * 1.2f);
        SetTrail(trail, emitting, false);
    }

    static void SetTrail(TrailRenderer trail, bool emitting, bool clear)
    {
        if (!trail) return;
        trail.emitting = emitting;
        if (clear) trail.Clear();
    }

    void PlayPhase(AudioClip[] takes, AudioClip fallback = null, float fallbackGain = 1f, float fallbackPitch = 1f)
    {
        PlayTake(takes, comboTake, blade.transform, duration, fallback: fallback, fallbackGain: fallbackGain, fallbackPitch: fallbackPitch);
    }

    void PlayTake(AudioClip[] takes, int take, Transform origin, float phaseDuration = 0f, float gain = 1f,
        AudioClip fallback = null, float fallbackGain = 1f, float fallbackPitch = 1f)
    {
        var clip = takes?.Length > 0 ? takes[take % takes.Length] : null;
        float pitch = clip && phaseDuration > 0f ? Mathf.Clamp(clip.length / phaseDuration, .1f, 3f) : 1f;
        if (!clip) { clip = fallback; gain = fallbackGain; pitch = fallbackPitch; }
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 100, origin, gain * Tuning.volume, pitch);
    }
}
