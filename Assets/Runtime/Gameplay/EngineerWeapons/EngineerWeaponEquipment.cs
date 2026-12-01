using UnityEngine;

public static class EngineerWeaponEquipment
{
    public const int EchoBellIndex = 3;
    public const int FireflyIndex = 4;
    public const int ShardFanIndex = 5;
    public const int JadeSwordIndex = 6;
    public const int StormOrbIndex = 7;
    public const int SlagBlunderbussIndex = 8;
    public const int PneumaticFistIndex = 9;
    public const int CollapseWinchIndex = 10;
    public const string CollapseWinchName = "坍缩绞盘";
    public const int RatchetAxeIndex = 11;
    public const int RailKnifeIndex = 12;
    public const int PressureHammerIndex = 13;
    public const int FurnaceMaskIndex = 14;
    public const int WindFanIndex = 15;
    public const int SteamRotaryCannonIndex = 16;
    public static readonly string[] Names =
    {
        "磁力扳手", "铆钉发射器", "扫帚", "回声菇铃", "跳萤灯", "裂晶扇", "流光飞剑", "缚雷球",
        "熔渣火铳", "气压铁拳", CollapseWinchName, "棘轮重斧", "滑轨切刀", "铜胆震锤", "吞焰鬼面", "风栅折扇", "蒸汽转管机炮"
    };

    public static string Description(int index) => index switch
    {
        EchoBellIndex => "铃声卷起飞叶，飞向附近敌人。",
        FireflyIndex => "放出萤火，搜寻附近敌人。",
        ShardFanIndex => "展开晶扇，扇形发射晶片。",
        JadeSwordIndex => "放出飞剑，掠向战场上的敌人。",
        StormOrbIndex => "释放雷球，向附近敌人放电。",
        SlagBlunderbussIndex => "向目标方向散射熔渣。",
        PneumaticFistIndex => "用气压驱动拳套，打出冲击。",
        CollapseWinchIndex => "抛出紫晶锚点，把敌人拉拢。短暂停顿后爆开，冲击波掀飞敌人。",
        RatchetAxeIndex => "棘轮蓄力后贴地横扫，击退前排敌人。",
        RailKnifeIndex => "沿直线穿过敌阵，再从上方沿弧线飞回。",
        PressureHammerIndex => "垂直砸落，震出两圈贴地冲击波。",
        FurnaceMaskIndex => "弹开近身敌人，吞下弹幕后喷出大片火浪。",
        WindFanIndex => "张开风墙，弹开近身敌人，吹偏来袭弹幕。",
        SteamRotaryCannonIndex => "炮管预转后连续扫射，停火时排出蒸汽。",
        _ => "使用当前工程师的初始武器。"
    };

    public const float DefaultBaseDamage = 10f;
    public const int DamageBonusPercentPerLevel = 10;

    public static long DamageBonusPercent(int level) =>
        (level - 1L) * DamageBonusPercentPerLevel;

    public static int AttackDamage(int side, float baseDamage, float multiplier)
    {
        int weaponLevel = side == 1 && UserGlobalInfo.Instance != null
            ? UserGlobalInfo.Instance.EngineerWeaponLevel : TeamCommander.GetForSide(side)?.EngineerWeaponLevel ?? 1;
        return AttackDamage(baseDamage, multiplier, weaponLevel);
    }

    public static int AttackDamage(float baseDamage, float multiplier, int weaponLevel)
    {
        float damage = baseDamage * multiplier;
        if (weaponLevel != 1) damage *= 1f + DamageBonusPercent(weaponLevel) / 100f;
        return damage >= int.MaxValue ? int.MaxValue : Mathf.Max(1, Mathf.RoundToInt(damage));
    }

    public static bool IsUniversal(int index) => index >= EchoBellIndex && index < Names.Length;

    // A weapon can be enabled while the scene is still entering, or when a pooled
    // engineer returns. Start its first cooldown on the first playable frame.
    internal static bool TryArmFirstAttack(ref float nextAttack, float cooldown)
    {
        if (!float.IsPositiveInfinity(nextAttack)) return true;
        var flow = SceneFSM.Instance;
        if (flow && flow.IsTransitioning) return false;
        nextAttack = Time.time + Mathf.Max(.01f, cooldown);
        return true;
    }

    // Combat uses the companion already installed on the engineer prefab.
    public static int StarterIndex(string engineerId) => engineerId switch
    {
        "mouse_engineer_1" => 0,
        "Bababoyi" => 1,
        "Broom cat" => 2,
        _ => -1
    };

    public static void Apply(EngineerController engineer, int weaponIndex)
    {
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

        bool useStarter = !useEchoBell && !useFirefly && !useShardFan && !useJadeSword && !useStormOrb &&
            !useSlagBlunderbuss && !usePneumaticFist && !useCollapseWinch && !useWorkshopWeapon && !useRotary;

        if (engineer.TryGetComponent(out HoverWrenchWeapon wrench)) wrench.enabled = useStarter;
        if (engineer.TryGetComponent(out HoverRivetWeapon rivet)) rivet.enabled = useStarter;
        if (engineer.TryGetComponent(out HoverBroomWeapon broom)) broom.enabled = useStarter;
    }
}
