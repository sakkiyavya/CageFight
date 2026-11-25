using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class UniversalEngineerWeaponSettings : ScriptableObject
{
    public const string ResourceName = "UniversalEngineerWeaponSettings";
    static UniversalEngineerWeaponSettings current;

    public static UniversalEngineerWeaponSettings Current
    {
        get
        {
            if (!current) current = Resources.Load<UniversalEngineerWeaponSettings>(ResourceName);
            if (!current) current = CreateInstance<UniversalEngineerWeaponSettings>();
            return current;
        }
    }

    [Serializable]
    public class Common
    {
        public Texture2D bodyTexture, projectileTexture;
        public AudioClip shotSound, hitSound;
        public Vector2 followOffset = new Vector2(-.82f, 2.25f);
        [Min(.01f)] public float followSmoothTime = .09f;
        [Min(0)] public float bobHeight = .07f;
        [Min(0)] public float bobFrequency = .7957747f;
        public LayerMask targetLayers = ~0;
        [Min(.01f)] public float scanInterval = .16f;
        [Min(0)] public float knockback;
        [Range(0, 2)] public float volume = 1f;
        [Range(0, 2)] public float motion = 1f;

        public ContactFilter2D TargetFilter()
        {
            var filter = new ContactFilter2D { useTriggers = true };
            filter.SetLayerMask(targetLayers);
            return filter;
        }

        public Vector3 FollowPosition(Vector3 owner, float now)
        {
            return owner + (Vector3)followOffset +
                Vector3.up * (Mathf.Sin(now * bobFrequency * Mathf.PI * 2f) * bobHeight);
        }
    }

    static readonly Dictionary<(Texture2D, bool), Sprite> sprites = new Dictionary<(Texture2D, bool), Sprite>();

    public static Sprite SpriteFor(Texture2D texture, bool sizeByHeight)
    {
        if (!texture) return null;
        var key = (texture, sizeByHeight);
        if (!sprites.TryGetValue(key, out var sprite) || !sprite)
        {
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                Vector2.one * .5f, sizeByHeight ? texture.height : texture.width);
            sprites[key] = sprite;
        }
        return sprite;
    }

    public Texture2D BodyTexture(int index)
    {
        return index switch
        {
            EngineerWeaponEquipment.EchoBellIndex => bell.bodyTexture,
            EngineerWeaponEquipment.FireflyIndex => lantern.bodyTexture,
            EngineerWeaponEquipment.ShardFanIndex => fan.bodyTexture,
            EngineerWeaponEquipment.JadeSwordIndex => sword.bodyTexture,
            EngineerWeaponEquipment.StormOrbIndex => stormOrb.bodyTexture,
            EngineerWeaponEquipment.SlagBlunderbussIndex => slagBlunderbuss.bodyTexture,
            EngineerWeaponEquipment.PneumaticFistIndex => pneumaticFist.bodyTexture,
            _ => null
        };
    }

    [Serializable]
    public sealed class Bell : Common
    {
        public AudioClip danceSound;
        [InspectorName("伤害半径"), Min(.01f)] public float Radius = 1.65f;
        [InspectorName("投掷射程"), Min(.01f)] public float ThrowRange = 5.5f;
        [InspectorName("投掷速度"), Min(.01f)] public float TossSpeed = 11f;
        [InspectorName("持续时间（秒）"), Min(.01f)] public float Duration = 1.2f;
        [InspectorName("伤害间隔（秒）"), Min(.01f)] public float Tick = .3f;
        [InspectorName("冷却（秒）"), Min(.01f)] public float Cooldown = 2.2f;
        [InspectorName("伤害倍率"), Min(0)] public float DamageMultiplier = .32f;
    }

    [Serializable]
    public sealed class Lantern : Common
    {
        public Texture2D openTexture;
        public AudioClip returnSound;
        [Range(1, 6)] public int maxTargets = 3;
        [InspectorName("索敌射程"), Min(.01f)] public float StartRange = 5.5f;
        [InspectorName("跳跃半径"), Min(.01f)] public float JumpRange = 3f;
        [InspectorName("冷却（秒）"), Min(.01f)] public float Cooldown = 1.8f;
        [InspectorName("飞行速度"), Min(.01f)] public float FlightSpeed = 12f;
        [InspectorName("首击伤害倍率"), Min(0)] public float DamageMultiplier = .65f;
        [InspectorName("每跳伤害衰减"), Min(0)] public float DamageFalloff = .10f;
    }

    [Serializable]
    public sealed class Fan : Common
    {
        public Texture2D openTexture;
        [Range(1, 9)] public int burstCount = 5;
        [Min(.01f)] public float collisionRadius = .1f;
        [InspectorName("射程"), Min(.01f)] public float Range = 6.5f;
        [InspectorName("弹片速度"), Min(.01f)] public float Speed = 12f;
        [InspectorName("冷却（秒）"), Min(.01f)] public float Cooldown = 1.45f;
        [InspectorName("相邻弹片夹角"), Min(0)] public float AngleStep = 11f;
        [InspectorName("瞄准转速（度/秒）"), Min(.01f)] public float TurnSpeed = 720f;
        [InspectorName("单枚弹片伤害倍率"), Min(0)] public float DamageMultiplier = .34f;
    }

    [Serializable]
    public sealed class Sword : Common
    {
        [Min(.01f)] public float Range = 5.8f;
        [Min(.01f)] public float Cooldown = 1.6f;
        [Min(0)] public float DamageMultiplier = .55f;
        [Min(0)] public float finisherMultiplier = 1.05f;
        [Min(.01f)] public float slashTime = .21f;
        [Min(.01f)] public float chargeTime = .24f;
        [Min(.01f)] public float collisionRadius = .45f;
        [Min(.01f)] public float impactRadius = 1.35f;
    }

    [Serializable]
    public sealed class StormOrb : Common
    {
        public const int ShellCount = 3;
        public const float ShellWidthRatio = .84f;
        public const float ShellOrbitRatio = .56f;

        public static void ShellPose(float elapsed, int index, out Vector2 radial, out float angle)
        {
            angle = elapsed * 27f - 24f + index * (360f / ShellCount);
            float radians = angle * Mathf.Deg2Rad;
            radial = new Vector2(-Mathf.Sin(radians), Mathf.Cos(radians));
        }

        public Texture2D shellTexture;
        public AudioClip chargeSound;
        [Min(.01f)] public float Range = 6.5f;
        [Min(.01f)] public float Speed = 10f;
        [Min(.01f)] public float chargeTime = .42f;
        [Min(.01f)] public float Cooldown = 1.8f;
        [Min(0)] public float DamageMultiplier = 1.15f;
        [Min(.01f)] public float collisionRadius = .16f;
        [Min(.01f)] public float impactRadius = 1.55f;
    }

    [Serializable]
    public sealed class SlagBlunderbuss : Common
    {
        public SlagBlunderbussBarrage barragePrefab;
        public Texture2D openValveTexture;
        public AudioClip chargeSound;
        public AudioClip ventSound;
        [Min(.01f)] public float range = 3.4f;
        [Range(1f, 80f)] public float halfAngle = 32f;
        [Min(1f)] public float aimTurnSpeed = 420f;
        [Min(0f)] public float aimHoldTime = .085f;
        [Min(.01f)] public float chargeTime = .36f;
        [Min(.01f)] public float cooldown = 1.9f;
        [Min(0)] public float damageMultiplier = .95f;
    }

    [Serializable]
    public sealed class PneumaticFist : Common
    {
        public Texture2D closedTexture;
        public AudioClip ventSound;
        [Min(.1f)] public float range = 3.6f;
        [Min(.01f)] public float hitRadius = .36f;
        [Min(.01f)] public float chargeTime = .28f;
        [Min(1f)] public float turnSpeed = 720f;
        [Min(.01f)] public float dashSpeed = 17f;
        [Min(.01f)] public float returnTime = .32f;
        [Min(.01f)] public float cooldown = 1.65f;
        [Min(0f)] public float damageMultiplier = 1.15f;
        [Min(0f)] public float collisionDamageMultiplier = .5f;
        [Min(.01f)] public float minimumLaunchDistance = 1.1f;
    }

    public PneumaticFist pneumaticFist = new PneumaticFist { knockback = 2.8f };
    public SlagBlunderbuss slagBlunderbuss = new SlagBlunderbuss();
    public StormOrb stormOrb = new StormOrb();
    public Sword sword = new Sword();
    public Bell bell = new Bell { bobHeight = .065f };
    public Lantern lantern = new Lantern();
    public Fan fan = new Fan();
}
