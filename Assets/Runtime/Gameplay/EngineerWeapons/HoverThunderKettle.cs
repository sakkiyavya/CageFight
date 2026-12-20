using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100), DisallowMultipleComponent]
internal sealed class HoverThunderKettle : MonoBehaviour
{
    enum Phase { Idle, Charging, Flight, Rain, Recovery }
    static UniversalEngineerWeaponSettings.ThunderKettle Tuning => UniversalEngineerWeaponSettings.Current.thunderKettle;

    readonly HashSet<GameObjectProperty> struck = new HashSet<GameObjectProperty>();
    EngineerController owner;
    GameObjectProperty stats;
    GroundWeaponAim aim;
    ParalysisDebuff paralysis;
    ThunderKettleVisuals art;
    Phase phase;
    float started, nextAttack;
    Vector3 launchPoint;
    int facing;

    void Awake()
    {
        owner = GetComponent<EngineerController>();
        stats = GetComponent<GameObjectProperty>();
        aim = new GroundWeaponAim(owner, Tuning);
        art = new ThunderKettleVisuals(transform, GetComponent<SpriteRenderer>(), Tuning);
        paralysis = art.Root.gameObject.AddComponent<ParalysisDebuff>();
    }

    void OnDestroy() => art?.Dispose();
    void OnEnable() => nextAttack = float.PositiveInfinity;
    void OnDisable() => ResetAttack();

    void ResetAttack()
    {
        nextAttack = float.PositiveInfinity;
        phase = Phase.Idle;
        aim.Release();
        struck.Clear();
        art.Hide();
    }

    void LateUpdate()
    {
        if (!owner || !owner.isActiveAndEnabled || owner.CurrentHp <= 0 || !stats || stats.isDead)
        {
            if (art.Root.gameObject.activeSelf) ResetAttack();
            return;
        }
        var w = Tuning;
        if (GlobalRuleManager.WeaponDeltaTime <= 0 ||
            !EngineerWeaponEquipment.TryArmFirstAttack(ref nextAttack, w.cooldown)) return;

        float now = GlobalRuleManager.WeaponTime;
        art.Follow(now);
        float age = now - started;
        switch (phase)
        {
            case Phase.Idle:
                facing = owner.FacingDirection.x < 0 ? -1 : 1;
                art.Docked(facing, 0);
                if (owner.IsStunned || now < nextAttack) break;
                nextAttack = now + w.scanInterval;
                if (!aim.Acquire(w.range)) break;
                facing = aim.Point.x < transform.position.x ? -1 : 1;
                Begin(Phase.Charging, now, w.shotSound, w.chargeTime + w.flightTime);
                break;
            case Phase.Charging:
                if (owner.IsStunned || !aim.Track(transform.position, w.range))
                {
                    ResetAttack();
                    nextAttack = now + w.scanInterval;
                    break;
                }
                art.Docked(facing, Mathf.Clamp01(age / w.chargeTime));
                if (age < w.chargeTime) break;
                launchPoint = transform.position;
                Begin(Phase.Flight, now);
                stats.OnAtt?.Invoke();
                break;
            case Phase.Flight:
                aim.Track(launchPoint, w.range);
                art.Fly(facing, aim.Point, Mathf.Clamp01(age / w.flightTime));
                if (age >= w.flightTime) Begin(Phase.Rain, now, w.rainSound, w.rainTime);
                break;
            case Phase.Rain:
                aim.Track(launchPoint, w.range);
                if (age < w.rainTime)
                {
                    art.Rain(facing, aim.Point, age / w.rainTime);
                    break;
                }
                aim.Release();
                nextAttack = now + w.cooldown;
                Begin(Phase.Recovery, now, w.hitSound, AudioManager.LoadedLength(w.hitSound, 1f));
                art.Recover(facing, aim.Point, 0);
                Strike();
                break;
            case Phase.Recovery:
                art.Recover(facing, aim.Point, age);
                if (age >= Mathf.Min(w.cooldown, ThunderKettleVisuals.RecoveryTime)) phase = Phase.Idle;
                break;
        }
    }

    void Begin(Phase state, float now, AudioClip clip = null, float duration = 1f)
    {
        phase = state;
        started = now;
        if (clip) art.Play(clip, duration);
    }

    void Strike()
    {
        float radius = Tuning.radius;
        struck.Clear();
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.side = owner.Side;
        damage.type = DamageType.magic;
        damage.initialDamage = EngineerWeaponEquipment.AttackDamage(owner.Side, Tuning.baseDamage, Tuning.damageMultiplier);
        damage.repel = Tuning.knockback;
        damage.swingAim = new AttackAim();
        foreach (var contact in aim.Search(aim.Point, radius))
        {
            if (!aim.TryEnemy(contact, out var unit, out var receiver)) continue;
            // A hovering unit may touch the water with only the lower edge of its collider.
            Vector2 delta = contact.ClosestPoint(aim.Point) - (Vector2)aim.Point;
            delta.y /= ThunderKettleVisuals.Depth;
            if (delta.sqrMagnitude > radius * radius || !struck.Add(unit)) continue;
            var hit = damage;
            hit.target = unit.gameObject;
            hit.collideDir = Mathf.Abs(delta.x) < .05f ? facing : delta.x < 0 ? -1 : 1;
            int version = unit.SpawnVersion;
            var result = receiver.OnCollide(hit);
            if (!isActiveAndEnabled) return;
            // Match Thunder Lance: shields, misses and recycled targets cannot receive the stun.
            if (result.missed || result.finalDamage <= 0 || !unit || !unit.isActiveAndEnabled ||
                unit.isDead || unit.SpawnVersion != version) continue;
            if (receiver is CharacterHealth health)
                health.ApplyBuff(paralysis, hit);
            else if (receiver is EngineerController engineer && paralysis.ApplyBuff(unit, hit) &&
                     unit.TryGetComponent<UnitFreezeLock>(out var control))
                engineer.TrackParalysis(control);
            if (!isActiveAndEnabled) return;
        }
    }
}

