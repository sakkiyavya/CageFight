using UnityEngine;

public static class EngineerWeaponEquipment
{
    public const int StarterCannonIndex = 0;
    public const int RivetIndex = 1;
    public const int BroomIndex = 2;
    public const int EchoBellIndex = 3;
    public const int FireflyIndex = 4;
    public const int ShardFanIndex = 5;
    public const int JadeSwordIndex = 6;
    public const int StormOrbIndex = 7;
    public const int SlagBlunderbussIndex = 8;
    public const int PneumaticFistIndex = 9;
    public const int CollapseWinchIndex = 10;
    public const string CollapseWinchName = "坍缩绞盘";
    public const int MagicBackpackIndex = 11;
    public const int MagicBackpackDiscountPercent = 10;
    public const int FurnaceMaskIndex = 14;
    public const int WindFanIndex = 15;
    public const int SteamRotaryCannonIndex = 16;
    public const int WrenchIndex = 17;
    public const int MagicClockworkIndex = 18;
    public const int ThunderKettleIndex = 19;
    public static readonly string[] Names =
    {
        "单发小炮", "铆钉发射器", "扫帚", "回声菇铃", "跳萤灯", "裂晶扇", "流光飞剑", "缚雷球",
        "熔渣火铳", "气压铁拳", CollapseWinchName, "魔法背包", string.Empty, string.Empty, "吞焰鬼面", "风栅折扇", "蒸汽转管机炮", "扳手", "神奇发条", "雷霆咪的水壶"
    };

    public static string Description(int index) => index switch
    {
        StarterCannonIndex => "每秒发射一枚炮弹，优先瞄准一炮可击败的敌人，命中时造成轻微击退。",
        WrenchIndex => "投出回旋扳手，扳手飞出后返回。",
        BroomIndex => "挥动扫帚，向附近的敌人发出风刃。",
        RivetIndex => "锁定附近敌人，短间隔连续发射三枚铆钉。",
        EchoBellIndex => "铃声卷起飞叶，飞向附近敌人。",
        FireflyIndex => "放出萤火，搜寻附近敌人。",
        ShardFanIndex => "展开晶扇，扇形发射晶片。",
        JadeSwordIndex => "放出飞剑，掠向战场上的敌人。",
        StormOrbIndex => "释放雷球，向附近敌人放电。",
        SlagBlunderbussIndex => "向目标方向散射熔渣。",
        PneumaticFistIndex => "用气压驱动拳套，打出冲击。",
        CollapseWinchIndex => "抛出紫晶锚点，把敌人拉拢。短暂停顿后爆开，冲击波掀飞敌人。",
        MagicBackpackIndex => $"额外携带一个法术。局内所有法术的金币消耗降低 {MagicBackpackDiscountPercent}%。",
        FurnaceMaskIndex => "弹开近身敌人，吞下弹幕后喷出大片火浪。",
        WindFanIndex => "张开风墙，弹开近身敌人，吹偏来袭弹幕。",
        SteamRotaryCannonIndex => "炮管预转后连续扫射，停火时排出蒸汽。",
        MagicClockworkIndex => "发条鼠上弦后钻入地下，从敌人脚下破土而出，造成范围伤害并击飞轻型敌人。",
        ThunderKettleIndex => "放出乌云追着敌人降雨，落下蓝色闪电，对积水中的敌人造成魔法伤害并麻痹0.5秒。",
        _ => "暂无武器说明。"
    };

    public const float DefaultBaseDamage = 4f;
    public const int DamageBonusPercentPerLevel = 10;

    public static long DamageBonusPercent(int level) =>
        (level - 1L) * DamageBonusPercentPerLevel;

    public static int AttackDamage(int side, float baseDamage, float multiplier)
    {
        int weaponLevel = side == 1 && UserGlobalInfo.Instance != null
            ? UserGlobalInfo.Instance.EngineerWeaponLevel : TeamCommander.GetForSide(side)?.EngineerWeaponLevel ?? 1;
        return AttackDamage(baseDamage, multiplier, weaponLevel, BattleHeadquarters.Tier(side));
    }

    public static int AttackDamage(float baseDamage, float multiplier, int weaponLevel) =>
        AttackDamage(baseDamage, multiplier, weaponLevel, 1);

    public static int AttackDamage(float baseDamage, float multiplier, int weaponLevel, int headquartersTier)
    {
        float damage = baseDamage * multiplier * BattleHeadquarters.WeaponMultiplier(headquartersTier);
        if (weaponLevel != 1) damage *= 1f + DamageBonusPercent(weaponLevel) / 100f;
        return damage >= int.MaxValue ? int.MaxValue : Mathf.Max(1, Mathf.RoundToInt(damage));
    }

    public static readonly int[] SelectableIndices = { StarterCannonIndex, WrenchIndex, BroomIndex, RivetIndex, EchoBellIndex, FireflyIndex, ShardFanIndex,
        JadeSwordIndex, StormOrbIndex, SlagBlunderbussIndex, PneumaticFistIndex, CollapseWinchIndex,
        MagicBackpackIndex, FurnaceMaskIndex, WindFanIndex, SteamRotaryCannonIndex, MagicClockworkIndex, ThunderKettleIndex };

    // One-time shop unlock; independent of workshop upgrade cost.
    internal static int UnlockDiamondPrice(int index) => ShopProductCatalog.WeaponUnlockPrice(index);

    public static int DefaultUnlockDiamondPrice(int index) => index switch
    {
        BroomIndex => 90,
        WrenchIndex => 105,
        RivetIndex or EchoBellIndex or FireflyIndex => 110,
        ShardFanIndex or JadeSwordIndex or SlagBlunderbussIndex or MagicClockworkIndex => 135,
        StormOrbIndex or PneumaticFistIndex or WindFanIndex or ThunderKettleIndex => 165,
        CollapseWinchIndex or FurnaceMaskIndex => 210,
        SteamRotaryCannonIndex => 600,
        MagicBackpackIndex => 260,
        _ => 0
    };


    public static bool IsStarter(int index) => index == StarterCannonIndex || index == WrenchIndex || index == BroomIndex;
    public static bool IsSelectable(int index) => IsStarter(index) || IsUniversal(index);

    public static int MigrateIndex(int index) => index == 12 || index == 13 ? MagicBackpackIndex : index;

    public static int SpellCost(int cost, int weaponIndex) =>
        cost > 0 && weaponIndex == MagicBackpackIndex
            ? (int)((cost * (100L - MagicBackpackDiscountPercent) + 50) / 100) : cost;

    public static int PlayerSpellCost(int cost) => SpellCost(cost, UserGlobalInfo.Instance?.EquippedEngineerWeaponIndex ?? 0);

    public static bool IsUniversal(int index) => index == RivetIndex || index == MagicClockworkIndex || index == ThunderKettleIndex ||
        (index >= EchoBellIndex && index <= SteamRotaryCannonIndex && !string.IsNullOrEmpty(Names[index]));

    // A weapon can be enabled while the scene is still entering, or when a pooled
    // engineer returns. Start its first cooldown on the first playable frame.
    internal static bool TryArmFirstAttack(ref float nextAttack, float cooldown)
    {
        if (!float.IsPositiveInfinity(nextAttack)) return true;
        var flow = SceneFSM.Instance;
        if (flow && flow.IsTransitioning) return false;
        nextAttack = GlobalRuleManager.WeaponTime + Mathf.Max(.01f, cooldown);
        return true;
    }

    // Identifies the companion authored on the engineer prefab.
    public static int StarterIndex(string engineerId) => engineerId switch
    {
        "mouse_engineer_1" => 0,
        "Bababoyi" => RivetIndex,
        "Broom cat" => BroomIndex,
        _ => -1
    };

    public static void Apply(EngineerController engineer, int weaponIndex, bool playerStarter = false)
    {
        weaponIndex = MigrateIndex(weaponIndex);
        bool useBackpack = weaponIndex == MagicBackpackIndex;
        var pack = engineer.transform.Find("MagicBackpack");
        if (useBackpack && !pack)
        {
            var sprite = UniversalEngineerWeaponSettings.SpriteFor(UniversalEngineerWeaponSettings.Current.magicBackpackTexture, true);
            if (sprite)
            {
                pack = new GameObject("MagicBackpack").transform;
                pack.SetParent(engineer.transform, false);
                pack.gameObject.AddComponent<SpriteRenderer>().sprite = sprite;
                pack.gameObject.AddComponent<FloatingMagicBackpack>();
            }
        }
        if (pack) pack.gameObject.SetActive(useBackpack);
        bool useEchoBell = weaponIndex == EchoBellIndex && HoverLeafBellWeapon.HasArt();
        bool useFirefly = weaponIndex == FireflyIndex && HoverFireflyLanternWeapon.HasArt();
        var bell = engineer.GetComponent<HoverLeafBellWeapon>();
        if (useEchoBell && !bell) bell = engineer.gameObject.AddComponent<HoverLeafBellWeapon>();
        if (bell) bell.enabled = useEchoBell;
        var firefly = engineer.GetComponent<HoverFireflyLanternWeapon>();
        if (useFirefly && !firefly) firefly = engineer.gameObject.AddComponent<HoverFireflyLanternWeapon>();
        if (firefly) firefly.enabled = useFirefly;

        bool useShardFan = weaponIndex == ShardFanIndex && HoverShardFanWeapon.HasArt();
        var shardFan = engineer.GetComponent<HoverShardFanWeapon>();
        if (useShardFan && !shardFan) shardFan = engineer.gameObject.AddComponent<HoverShardFanWeapon>();
        if (shardFan) shardFan.enabled = useShardFan;

        bool useJadeSword = weaponIndex == JadeSwordIndex && HoverJadeSwordWeapon.HasArt();
        var jadeSword = engineer.GetComponent<HoverJadeSwordWeapon>();
        if (useJadeSword && !jadeSword) jadeSword = engineer.gameObject.AddComponent<HoverJadeSwordWeapon>();
        if (jadeSword) jadeSword.enabled = useJadeSword;

        bool useStormOrb = weaponIndex == StormOrbIndex && HoverStormOrbWeapon.HasArt();
        var stormOrb = engineer.GetComponent<HoverStormOrbWeapon>();
        if (useStormOrb && !stormOrb) stormOrb = engineer.gameObject.AddComponent<HoverStormOrbWeapon>();
        if (stormOrb) stormOrb.enabled = useStormOrb;

        bool useSlagBlunderbuss = weaponIndex == SlagBlunderbussIndex && HoverSlagBlunderbussWeapon.HasArt();
        var slagBlunderbuss = engineer.GetComponent<HoverSlagBlunderbussWeapon>();
        if (useSlagBlunderbuss && !slagBlunderbuss) slagBlunderbuss = engineer.gameObject.AddComponent<HoverSlagBlunderbussWeapon>();
        if (slagBlunderbuss) slagBlunderbuss.enabled = useSlagBlunderbuss;

        bool usePneumaticFist = weaponIndex == PneumaticFistIndex && HoverPneumaticFistWeapon.HasArt();
        var pneumaticFist = engineer.GetComponent<HoverPneumaticFistWeapon>();
        if (usePneumaticFist && !pneumaticFist) pneumaticFist = engineer.gameObject.AddComponent<HoverPneumaticFistWeapon>();
        if (pneumaticFist) pneumaticFist.enabled = usePneumaticFist;

        bool useCollapseWinch = weaponIndex == CollapseWinchIndex && HoverCollapseWinchWeapon.HasArt();
        var collapseWinch = engineer.GetComponent<HoverCollapseWinchWeapon>();
        if (useCollapseWinch && !collapseWinch) collapseWinch = engineer.gameObject.AddComponent<HoverCollapseWinchWeapon>();
        if (collapseWinch) collapseWinch.enabled = useCollapseWinch;

        bool useWorkshopWeapon = UniversalEngineerWeaponSettings.Current.WorkshopWeapon(weaponIndex)?.bodyTexture != null;
        var workshopWeapon = engineer.GetComponent<HoverWorkshopWeapon>();
        if (useWorkshopWeapon && !workshopWeapon) workshopWeapon = engineer.gameObject.AddComponent<HoverWorkshopWeapon>();
        if (workshopWeapon) workshopWeapon.Equip(useWorkshopWeapon ? weaponIndex : 0);

        bool useRotary = weaponIndex == SteamRotaryCannonIndex && HoverSteamRotaryCannon.HasArt();
        var rotary = engineer.GetComponent<HoverSteamRotaryCannon>();
        if (useRotary && !rotary) rotary = engineer.gameObject.AddComponent<HoverSteamRotaryCannon>();
        if (rotary) rotary.enabled = useRotary;

        bool useClockwork = weaponIndex == MagicClockworkIndex && UniversalEngineerWeaponSettings.Current.magicClockwork.bodyTexture;
        var clockwork = engineer.GetComponent<HoverMagicClockwork>();
        if (useClockwork && !clockwork) clockwork = engineer.gameObject.AddComponent<HoverMagicClockwork>();
        if (clockwork) clockwork.enabled = useClockwork;

        bool useKettle = weaponIndex == ThunderKettleIndex && UniversalEngineerWeaponSettings.Current.thunderKettle.projectileTexture;
        var kettle = engineer.GetComponent<HoverThunderKettle>();
        if (useKettle && !kettle) kettle = engineer.gameObject.AddComponent<HoverThunderKettle>();
        if (kettle) kettle.enabled = useKettle;

        bool useStarterCannon = playerStarter && weaponIndex == StarterCannonIndex && HoverStarterCannon.HasArt();
        var cannon = engineer.GetComponent<HoverStarterCannon>();
        if (useStarterCannon && !cannon) cannon = engineer.gameObject.AddComponent<HoverStarterCannon>();
        if (cannon) cannon.enabled = useStarterCannon;

        bool useRivet = weaponIndex == RivetIndex;
        var nativeRivet = engineer.GetComponent<HoverRivetWeapon>();
        if (!nativeRivet)
        {
            var mounted = engineer.GetComponentInChildren<HoverRivetWeapon>(true);
            if (!mounted && useRivet)
            {
                var prefab = UniversalEngineerWeaponSettings.Current.rivetPrefab;
                if (prefab) mounted = Object.Instantiate(prefab, engineer.transform, false);
                else useRivet = false;
            }
            if (mounted) mounted.gameObject.SetActive(useRivet);
        }

        var settings = UniversalEngineerWeaponSettings.Current;
        var wrench = engineer.GetComponent<HoverWrenchWeapon>();
        var broom = engineer.GetComponent<HoverBroomWeapon>();
        bool useWrench = playerStarter && weaponIndex == WrenchIndex;
        bool useBroom = playerStarter && weaponIndex == BroomIndex;
        SetMountedStarter(engineer, wrench, settings.wrenchPrefab, useWrench);
        SetMountedStarter(engineer, broom, settings.broomPrefab, useBroom);

        bool useStarter = !playerStarter && !useRivet && !useStarterCannon && !useBackpack && !useEchoBell && !useFirefly && !useShardFan &&
            !useJadeSword && !useStormOrb && !useSlagBlunderbuss && !usePneumaticFist && !useCollapseWinch &&
            !useWorkshopWeapon && !useRotary && !useClockwork && !useKettle;

        if (wrench) wrench.enabled = useWrench || useStarter;
        if (nativeRivet) nativeRivet.enabled = useRivet || useStarter;
        if (broom) broom.enabled = useBroom || useStarter;
    }

    static void SetMountedStarter<T>(EngineerController owner, T native, T prefab, bool selected) where T : Behaviour
    {
        T mounted = null;
        foreach (Transform child in owner.transform)
        {
            if (child.TryGetComponent(out mounted)) break;
        }
        bool useMounted = selected && !native;
        if (useMounted && !mounted && prefab) mounted = Object.Instantiate(prefab, owner.transform, false);
        if (mounted) mounted.gameObject.SetActive(useMounted);
    }
}
