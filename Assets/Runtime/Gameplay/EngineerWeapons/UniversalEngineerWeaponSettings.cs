using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class UniversalEngineerWeaponSettings : ScriptableObject
{
    public const string ResourceName = "UniversalEngineerWeaponSettings";
    public Texture2D strokes, highlights, workshopEffects;
#if UNITY_EDITOR
    public const string EditorAssetPath = "Assets/RemoteResource/EngineerWeapons/UniversalEngineerWeaponSettings.asset";
    static UniversalEngineerWeaponSettings editorSettings;
#endif

    public static UniversalEngineerWeaponSettings Current
    {
        get
        {
            var current = ResourceManager.Instance?.WeaponSettings;
#if UNITY_EDITOR
            // Local combat previews can run without the normal stage loader.
            if (!current)
            {
                if (!editorSettings) editorSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalEngineerWeaponSettings>(EditorAssetPath);
                current = editorSettings;
            }
#endif
            return current;
        }
    }

    internal bool IsComplete()
    {
        if (!strokes || !highlights || !workshopEffects || !rivetPrefab || !broomPrefab || !wrenchPrefab ||
            !starterCannon.barrelTexture || !starterCannon.roundPrefab || !stormOrb.shellTexture ||
            !thunderKettle.projectileTexture || !steamRotaryCannon.effectsAtlas) return false;
        foreach (int index in EngineerWeaponEquipment.SelectableIndices)
        {
            if (index == EngineerWeaponEquipment.WrenchIndex || index == EngineerWeaponEquipment.BroomIndex) continue;
            if (!BodyTexture(index)) return false;
        }
        return true;
    }

    [Serializable]
    public class Common
    {
        [InspectorName("武器基础伤害"), Min(1)] public float baseDamage = EngineerWeaponEquipment.DefaultBaseDamage;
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

    public Texture2D magicBackpackTexture;
    public HoverRivetWeapon rivetPrefab;
    public HoverWrenchWeapon wrenchPrefab;
    public HoverBroomWeapon broomPrefab;
    public Texture2D rivetBodyTexture;
    public StarterCannon starterCannon = new StarterCannon { baseDamage = 30f, knockback = .20f };

    public Texture2D BodyTexture(int index)
    {
        return index switch
        {
            EngineerWeaponEquipment.RivetIndex => rivetBodyTexture,
            EngineerWeaponEquipment.StarterCannonIndex => starterCannon?.bodyTexture,
            EngineerWeaponEquipment.MagicBackpackIndex => magicBackpackTexture,
            EngineerWeaponEquipment.EchoBellIndex => bell.bodyTexture,
            EngineerWeaponEquipment.FireflyIndex => lantern.bodyTexture,
            EngineerWeaponEquipment.ShardFanIndex => fan.bodyTexture,
            EngineerWeaponEquipment.JadeSwordIndex => sword.bodyTexture,
            EngineerWeaponEquipment.StormOrbIndex => stormOrb.bodyTexture,
            EngineerWeaponEquipment.SlagBlunderbussIndex => slagBlunderbuss.bodyTexture,
            EngineerWeaponEquipment.PneumaticFistIndex => pneumaticFist.bodyTexture,
            EngineerWeaponEquipment.CollapseWinchIndex => collapseWinch.bodyTexture,
            EngineerWeaponEquipment.SteamRotaryCannonIndex => steamRotaryCannon.bodyTexture,
            EngineerWeaponEquipment.MagicClockworkIndex => magicClockwork.bodyTexture,
            EngineerWeaponEquipment.ThunderKettleIndex => thunderKettle.bodyTexture,
            _ => WorkshopWeapon(index)?.bodyTexture
        };
    }

    [Serializable]
    public sealed class StarterCannon : Common
    {
        public Texture2D barrelTexture, flashTexture;
        public GameObject roundPrefab;
        [Min(.01f)] public float cooldown = 1f;
        [Min(.01f)] public float range = 6.8f;
        [Min(.1f)] public float shotSpeed = 16f;
        [Min(0)] public float damageMultiplier = 1f;
    }

    [Serializable]
    public sealed class Bell : Common
    {
        public AudioClip danceSound;
        public AudioClip[] tossSounds, orbitSounds, pulseSounds, scatterSounds;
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
        public const int MaxShards = 9;
        public Texture2D openTexture;
        [Range(1, MaxShards)] public int burstCount = 5;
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
        public AudioClip[] ascendSounds, crossSounds, contactSounds, gatherSounds, plungeSounds, strikeSounds, returnSounds;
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
        public AudioClip[] chargeSounds, releaseSounds, flightSounds, strikeSounds, forkSounds;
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
        public AudioClip[] heatSounds, blastSounds, spraySounds, sizzleSounds, ventSounds, shutSounds;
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
        public AudioClip[] pumpSounds, releaseSounds, impactSounds, bumpSounds, retractSounds, seatSounds;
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

    [Serializable]
    public sealed class CollapseWinch : Common
    {
        public AudioClip chargeSound, collapseSound;
        public AudioClip[] windSounds, castSounds, flightSounds, anchorSounds, drawSounds, latchSounds, breakSounds, waveSounds;
        [Min(.1f)] public float range = 6.6f;
        [Min(.1f)] public float radius = 2.65f;
        [Min(.01f)] public float chargeTime = .36f;
        [Min(.01f)] public float flightSpeed = 11f;
        [Min(.01f)] public float pullTime = .62f;
        [Min(.01f)] public float holdTime = .28f;
        [Min(.01f)] public float cooldown = 2.6f;
        [Min(0)] public float damageMultiplier = 1.05f;
    }

    [Serializable]
    public class Workshop : Common
    {
        [Min(.1f)] public float range = 3f;
        [Min(.01f)] public float chargeTime = .3f;
        [Min(.01f)] public float cooldown = 2f;
        [Min(0)] public float damageMultiplier = 1f;
    }

    [Serializable]
    public sealed class RatchetAxe : Workshop
    {
        public AudioClip[] drawbackSounds, clutchSounds, swingSounds, hitSounds, followHitSounds, scrapeSounds, recoverSounds, seatSounds;
    }

    [Serializable]
    public sealed class RailKnife : Workshop
    {
        public AudioClip[] railSounds, releaseSounds, outboundSounds, cutSounds, pierceSounds, turnSounds, inboundSounds, catchSounds;
    }

    [Serializable]
    public sealed class PressureHammer : Workshop
    {
        public AudioClip[] liftSounds, valveSounds, dropSounds, impactSounds, outerSounds, aftershockSounds, retrieveSounds, seatSounds;
    }

    [Serializable]
    public sealed class FurnaceMask : Workshop
    {
        [Min(0f)] public float bonusDamagePerAbsorption = 10f;
        public AudioClip[] braceSounds, repelSounds, swallowSounds, igniteSounds, breathSounds, scorchSounds, embersSounds, settleSounds;
    }

    public FurnaceMask furnaceMask = new FurnaceMask { followOffset = new Vector2(1.65f, .88f), range = 2.75f, cooldown = 2.3f, damageMultiplier = .70f, knockback = .65f };
    [Serializable]
    public sealed class WindFan : Workshop
    {
        public AudioClip[] openSounds, wallSounds, pushSounds, flickSounds, slipSounds, foldSounds, seatSounds;
    }

    public WindFan windFan = new WindFan { followOffset = new Vector2(1.85f, .88f), cooldown = 2.1f };

    public Workshop WorkshopWeapon(int index) => index switch
    {
        EngineerWeaponEquipment.FurnaceMaskIndex => furnaceMask,
        EngineerWeaponEquipment.WindFanIndex => windFan,
        _ => null
    };

    [Serializable]
    public sealed class RotaryCannon : Common
    {
        public const int AccelerationIntervals = 3;

        public static float ShotInterval(int shotsFired) =>
            Mathf.Lerp(.15f, .088f, Mathf.Clamp01((shotsFired - 1) / (float)AccelerationIntervals));

        public Texture2D effectsAtlas;
        public RivetProjectile tracerPrefab;
        public AudioClip spinSound, ventSound;
        [Min(.1f)] public float range = 8.2f;
        [Min(.1f)] public float shotSpeed = 13f;
        [Min(.01f)] public float spinUp = .50f, burst = 1.20f, vent = .72f, cooldown = 1.55f;
        [Min(0f)] public float damageMultiplier = .30f;
    }

    public RotaryCannon steamRotaryCannon = new RotaryCannon { followOffset = new Vector2(-.95f, 2.5f), knockback = .08f };
    public CollapseWinch collapseWinch = new CollapseWinch { knockback = 2.7f };
    public PneumaticFist pneumaticFist = new PneumaticFist { knockback = 2.8f };
    public SlagBlunderbuss slagBlunderbuss = new SlagBlunderbuss();
    public StormOrb stormOrb = new StormOrb();
    public Sword sword = new Sword();
    public Bell bell = new Bell { bobHeight = .065f };
    public Lantern lantern = new Lantern();
    public Fan fan = new Fan();

    [Serializable]
    public sealed class MagicClockwork : Common
    {
        public AudioClip chargeSound;
        [Min(.1f)] public float range = 6.5f, radius = 1.55f;
        [Min(.01f)] public float chargeTime = .64f, diveTime = .55f, burrowTime = .56f;
        [Min(.01f)] public float returnTime = 1.71f, cooldown = 2.05f;
        [Min(0f)] public float damageMultiplier = 1f, launchHeight = 2.4f;
        [Min(.01f)] public float launchDuration = .52f;
    }

    public MagicClockwork magicClockwork = new MagicClockwork { baseDamage = 60f, knockback = 1.25f };

    [Serializable]
    public sealed class ThunderKettle : Common
    {
        public AudioClip rainSound, returnSound;
        [Min(.1f)] public float range = 7.2f, radius = 1.95f;
        [Min(.01f)] public float chargeTime = .55f, flightTime = .6f, rainTime = .9f;
        [Min(.01f)] public float cooldown = 1.55f;
        [Min(0f)] public float damageMultiplier = 1f;
    }

    public ThunderKettle thunderKettle = new ThunderKettle { baseDamage = 70f };
}
