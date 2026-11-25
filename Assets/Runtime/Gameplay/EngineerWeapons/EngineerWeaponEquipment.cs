internal static class EngineerWeaponEquipment
{
    public const int EchoBellIndex = 3;
    public const int FireflyIndex = 4;
    public const int ShardFanIndex = 5;
    public const int JadeSwordIndex = 6;
    public const int StormOrbIndex = 7;
    public const int SlagBlunderbussIndex = 8;
    public const int PneumaticFistIndex = 9;
    public static readonly string[] Names = { "磁力扳手", "铆钉发射器", "扫帚", "回声菇铃", "跳萤灯", "裂晶扇", "流光飞剑", "缚雷球", "熔渣火铳", "气压铁拳" };

    public static bool IsUniversal(int index) => index >= EchoBellIndex && index < Names.Length;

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

        bool useStarter = !useEchoBell && !useFirefly && !useShardFan && !useJadeSword && !useStormOrb &&
            !useSlagBlunderbuss && !usePneumaticFist;

        if (engineer.TryGetComponent(out HoverWrenchWeapon wrench)) wrench.enabled = useStarter;
        if (engineer.TryGetComponent(out HoverRivetWeapon rivet)) rivet.enabled = useStarter;
        if (engineer.TryGetComponent(out HoverBroomWeapon broom)) broom.enabled = useStarter;
    }
}
