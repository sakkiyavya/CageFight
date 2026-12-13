using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverMagicClockwork : MonoBehaviour
{
    enum Phase { Idle, Winding, Diving, Underground, Returning }

    static UniversalEngineerWeaponSettings.MagicClockwork Tuning => UniversalEngineerWeaponSettings.Current.magicClockwork;
    GroundWeaponAim aim;
    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    EngineerController owner;
    GameObjectProperty stats;
    int heading;
    Phase phase;
    float started, nextAttack, nextTrace;
    SpriteRenderer reference;
    Vector3 follow, velocity, origin, entry, launchPoint;
    Transform root, cart;
    SpriteRenderer body, key;
    UniversalWeaponAccents effects;
    bool positioned;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        aim = new GroundWeaponAim(owner, Tuning);
        root = new GameObject("MagicClockworkVisuals").transform;
        root.SetParent(transform, false);
        cart = new GameObject("Clockwork mouse").transform;
        cart.SetParent(root, false);
        reference = GetComponent<SpriteRenderer>();
        effects = new UniversalWeaponAccents(root, reference);

        // Split the key at its spindle. Both sprites share the original shop illustration.
        var art = Tuning.bodyTexture;
        int split = Mathf.RoundToInt(art.width * (400f / 1536f));
        key = Part("Wind-up key", new Rect(0, 0, split, art.height));
        body = Part("Mine cart", new Rect(split, 0, art.width - split, art.height));
        root.gameObject.SetActive(false);

        SpriteRenderer Part(string label, Rect rect)
        {
            var part = new GameObject(label).AddComponent<SpriteRenderer>();
            part.transform.SetParent(cart, false);
            var pivot = new Vector2(.5f, 1f - 572f / 1024f);
            part.sprite = Sprite.Create(art, rect, pivot, art.width, 0, SpriteMeshType.FullRect);
            part.transform.localPosition = Vector3.right * (rect.center.x / art.width - .5f);
            if (reference) part.sharedMaterial = reference.sharedMaterial;
            return part;
        }
    }

    void OnDestroy()
    {
        if (body) Destroy(body.sprite);
        if (key) Destroy(key.sprite);
    }

    void OnEnable() => nextAttack = float.PositiveInfinity;
    void OnDisable() => ResetAttack();

    void ResetAttack()
    {
        phase = Phase.Idle;
        positioned = false;
        nextAttack = float.PositiveInfinity;
        aim.Release();
        struck.Clear();
        if (!root) return;
        if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(cart);
        effects.Clear();
        root.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (!owner || !owner.isActiveAndEnabled || owner.CurrentHp <= 0 || !stats || stats.isDead)
        {
            if (positioned) ResetAttack();
            return;
        }
        if (GlobalRuleManager.WeaponDeltaTime <= 0 ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, Tuning.cooldown)) return;

        float now = GlobalRuleManager.WeaponTime;
        UpdateFollow(now);
        float age = now - started;
        switch (phase)
        {
            case Phase.Idle:
                Pose(follow, owner.FacingDirection.x < 0 ? -1 : 1, Mathf.Sin(now * 4f) * 2f);
                if (!owner.IsStunned && now >= nextAttack && Acquire(now))
                {
                    Begin(Phase.Winding, now);
                    nextTrace = now;
                    Play(Tuning.chargeSound, Tuning.chargeTime);
                }
                break;
            case Phase.Winding:
                if (owner.IsStunned || !aim.Track(transform.position, Tuning.range))
                {
                    if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(cart);
                    nextAttack = now + Tuning.scanInterval;
                    aim.Release();
                    Begin(Phase.Idle, now);
                    break;
                }
                Wind(now, Mathf.Clamp01(age / Tuning.chargeTime));
                if (age >= Tuning.chargeTime)
                {
                    origin = cart.position;
                    launchPoint = transform.position;
                    entry = Vector3.Lerp(launchPoint, aim.Point, .42f);
                    Begin(Phase.Diving, now);
                    Play(Tuning.shotSound, Tuning.diveTime + Tuning.burrowTime);
                    stats.OnAtt?.Invoke();
                }
                break;
            case Phase.Diving:
                aim.Track(launchPoint, Tuning.range);
                Dive(Mathf.Clamp01(age / Tuning.diveTime));
                if (age >= Tuning.diveTime)
                {
                    Begin(Phase.Underground, now);
                    nextTrace = now;
                    Earth(entry, .85f);
                }
                break;
            case Phase.Underground:
                // A lost or recycled target leaves the last valid landing spot behind.
                aim.Track(launchPoint, Tuning.range);
                cart.position = Vector3.Lerp(entry, aim.Point, age / Tuning.burrowTime);
                if (age >= Tuning.burrowTime) Erupt(now);
                else if (now >= nextTrace)
                {
                    nextTrace = now + .065f;
                    Earth(cart.position, .52f);
                }
                break;
            case Phase.Returning:
                Return(Mathf.Clamp01(age / Tuning.returnTime));
                if (age >= Tuning.returnTime) Begin(Phase.Idle, now);
                break;
        }
        if (positioned) effects.Draw(now);
    }

    void Begin(Phase state, float now)
    {
        phase = state;
        started = now;
    }

    bool Acquire(float now)
    {
        nextAttack = now + Tuning.scanInterval;
        return aim.Acquire(Tuning.range);
    }

    void Erupt(float now)
    {
        Begin(Phase.Returning, now);
        nextAttack = now + Tuning.cooldown;
        aim.Release();
        Return(0);
        Earth(aim.Point, 2f * Tuning.radius);
        effects.Burst(aim.Point, Vector2.up, new Color(1f, .73f, .29f), 11);
        effects.strokes.Play(WeaponStroke.CrystalDirt, aim.Point + Vector3.up * .38f, Vector2.right,
            Tuning.radius * 1.62f, .38f, aspect: .85f, delay: .035f, order: 9);
        effects.strokes.Play(WeaponStroke.Crystal, aim.Point, Vector2.up, 1.28f, .32f, StrokeMotion.Sweep, .94f, delay: .065f);
        Play(Tuning.hitSound, Tuning.returnTime);

        var contacts = aim.Search(aim.Point, Tuning.radius);
        struck.Clear();
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        damage.type = DamageType.magic;
        damage.initialDamage = EngineerWeaponEquipment.AttackDamage(owner.Side, Tuning.baseDamage, Tuning.damageMultiplier);
        damage.swingAim = new AttackAim();
        foreach (var contact in contacts)
        {
            if (!aim.TryEnemy(contact, out var unit, out var receiver)) continue;
            Vector2 delta = GroundWeaponAim.GroundPoint(unit, contact) - aim.Point;
            delta.y /= .52f;
            if (delta.sqrMagnitude > Tuning.radius * Tuning.radius || !struck.Add(unit)) continue;
            var hit = damage;
            hit.target = unit.gameObject;
            hit.collideDir = Mathf.Abs(delta.x) < .05f ? heading : delta.x < 0 ? -1 : 1;
            if (GroundImpactSpell.CanLaunch(unit))
            {
                hit.repel = Tuning.knockback;
                hit.useRepelPathOnDeath = true;
                hit.groundLaunch = new GroundLaunch { duration = Tuning.launchDuration,
                    height = Tuning.launchHeight, tilt = -25f * hit.collideDir };
            }
            receiver.OnCollide(hit);
            if (!isActiveAndEnabled) return;
        }
    }

    void UpdateFollow(float now)
    {
        Vector3 desired = Tuning.FollowPosition(transform.position, now);
        if (!positioned || (desired - follow).sqrMagnitude > 16f)
        {
            positioned = true;
            follow = desired;
            velocity = Vector3.zero;
            root.gameObject.SetActive(true);
        }
        else follow = Vector3.SmoothDamp(follow, desired, ref velocity, Tuning.followSmoothTime);

        var scale = transform.lossyScale;
        root.rotation = Quaternion.identity;
        root.localScale = new Vector3(Inverse(scale.x), Inverse(scale.y), Inverse(scale.z));
        if (reference)
        {
            body.sortingLayerID = key.sortingLayerID = reference.sortingLayerID;
            body.sortingOrder = key.sortingOrder = reference.sortingOrder + 8;
        }
        float Inverse(float s) => Mathf.Abs(s) < .001f ? 1f : 1f / s;
    }

    void Pose(Vector3 point, int facing, float angle, float size = 1f, float winding = 1f)
    {
        body.enabled = key.enabled = size > .01f;
        cart.SetPositionAndRotation(point, Quaternion.Euler(0, 0, facing * angle));
        cart.localScale = new Vector3(facing, 1f, 1f) * (1.35f * size);
        key.transform.localScale = new Vector3(1f, winding, 1f);
    }

    void Wind(float now, float t)
    {
        heading = aim.Point.x < transform.position.x ? -1 : 1;
        var pull = new Vector3(-.19f * heading, -.11f + .02f * Mathf.Sin(now * 63f)) * (t * Tuning.motion);
        Pose(follow + pull, heading, -10f * t, 1f, .16f + .84f * Mathf.Abs(Mathf.Cos(t * 4f * Mathf.PI)));
        if (now < nextTrace) return;
        nextTrace = now + .075f;
        effects.Gather(cart.position + Vector3.up * .19f, new Color(.84f, .49f, 1f), t * 720f);
    }

    void Dive(float t)
    {
        Vector3 point = Vector3.Lerp(origin, entry, t);
        point.y = Mathf.Lerp(origin.y, entry.y, t * t) + .32f * Mathf.Sin(t * Mathf.PI);
        Pose(point, heading, -10f - 64f * t, 1f - Mathf.SmoothStep(0f, 1f, (t - .77f) / .23f));
    }

    void Earth(Vector3 point, float size)
    {
        effects.strokes.Play(WeaponStroke.Earth, point, Vector2.right, size, .32f, aspect: .58f);
        effects.Burst(point, Vector2.up, new Color(.78f, .48f, .24f), 5);
    }

    void Return(float t)
    {
        var crest = aim.Point + new Vector3(.36f * heading, 2.65f, 0f);
        if (t < .40f)
        {
            float u = t / .40f;
            Vector3 point = Vector3.Lerp(aim.Point, crest, 1f - (1f - u) * (1f - u));
            Pose(point, heading, 66f * (1f - u), Mathf.Lerp(.42f, 1f, u * 5f));
        }
        else
        {
            float u = Mathf.SmoothStep(0f, 1f, (t - .40f) / .6f);
            Vector3 point = Vector3.Lerp(crest, follow, u) + Vector3.up * (.66f * Mathf.Sin(Mathf.PI * u));
            int facing = u > .95f ? (owner.FacingDirection.x < 0 ? -1 : 1) : (follow.x < crest.x ? -1 : 1);
            Pose(point, facing, 15f * Mathf.Sin(u * Mathf.PI * 2f));
        }
    }

    void Play(AudioClip clip, float duration)
    {
        if (!clip || !AudioManager.Instance) return;
        float speed = GlobalRuleManager.WeaponDeltaTime / Mathf.Max(Time.deltaTime, .0001f);
        AudioManager.Instance.PlayEffectClip(clip, 100, cart, Tuning.volume, Mathf.Clamp(speed * clip.length / duration, .1f, 3f));
    }
}
