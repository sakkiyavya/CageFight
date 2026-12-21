using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家全局信息背景板。
/// 仅负责在内存中维护玩家信息以及 JSON 的序列化、反序列化；
/// 本地存档、抖音 SDK 和服务器通信由外部模块负责。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public sealed class UserGlobalInfo : MonoBehaviour
{
    private const int MaxLoadoutIdLength = 128;

    public static UserGlobalInfo Instance { get; private set; }

    #region 需要序列化的字段
    [Header("玩家全局信息")]
    [SerializeField] private UserGlobalInfoData data = new UserGlobalInfoData();
    #endregion

    #region 不需要序列化的字段
    private StageType currentStageType;
    private int selectedGlobalRuleMask;   // 本局全局规则位掩码（选关界面选择，临时、不存档；支持多规则并存）。
    private bool masterModeEnabled;       // 大师难度开关（选关界面 Difficult，临时、不存档；开启时本局敌方等级+3并抽取随机规则）。
    #endregion

    /// <summary>
    /// 当前关卡的玩法类型。
    /// </summary>
    public enum StageType
    {
        Defense,
        Attack,
        Boss,
    }

    private UserGlobalInfoData Data
    {
        get
        {
            EnsureDataExists();
            return data;
        }
    }

    public int DefenseMagicLevel => Data.defenseMagicLevel;
    public int AttackMagicLevel => Data.attackMagicLevel;
    public int BarracksLevel => Data.barracksLevel;
    public int DarkBarracksLevel => Data.darkBarracksLevel;
    public int SentryTowerLevel => Data.sentryTowerLevel;
    public int EngineerWeaponLevel => Data.engineerWeaponLevel;
    public int DiamondCount => Data.diamondCount;
    public int BrassKeyCount => Data.brassKeyCount;
    public int CrystalKeyCount => Data.crystalKeyCount;
    /// <summary>当前存档中所有入口完整观看激励广告的累计次数。猫族和礼包共用，解锁时不扣减。</summary>
    public int RewardedVideoCompletedCount => Data.rewardedVideoCompletedCount;
    public const int CatRaceVideoGoal = 10;
    internal IReadOnlyList<string> CatStarterTroopIds => Data.catStarterTroopIds;
    public bool CatRaceUnlocked => RewardedVideoCompletedCount >= CatRaceVideoGoal;
    public bool CanSelectRace(string raceId)
    {
        if (string.Equals(raceId, "Cat", StringComparison.OrdinalIgnoreCase)) return CatRaceUnlocked;
        var resources = ResourceManager.Instance;
        return !resources || !resources.TryGetRace(raceId, out var race) || !race.PreviewOnly;
    }
    internal bool HasCatRaceHero(string id) => CatRaceUnlocked && IsTroopOwned(id)
        && ShopProductCatalog.TryGetProduct("troop/" + id, out var product) && product.catStar == 7;

    internal void RecordRewardedVideoCompletion()
    {
        var profile = Data;
        if (profile.rewardedVideoCompletedCount == int.MaxValue) return;
        profile.rewardedVideoCompletedCount++;
        GrantCatStartersIfNeeded();
        Changed?.Invoke();
    }
    public int GoldBarCount => Data.goldBarCount;
    public uint UnlockedStage => Data.unlockedStage;

    /// <summary>总等级：三个建筑等级（兵营/黑暗兵营/哨塔）中的最低值（至少 1）。</summary>
    public int TotalLevel =>
        LevelScale.TotalLevel(BarracksLevel, DarkBarracksLevel, SentryTowerLevel);

    public float Volume => Data.volume;
    public bool ShowDamage => Data.showDamage;
    public int EquippedEngineerWeaponIndex
    {
        get
        {
            int index = Data.engineerWeaponIndex;
            // The old checkbox could represent the bell without writing an explicit index.
            if (Data.useEchoBell && !EngineerWeaponEquipment.IsUniversal(index) &&
                index != EngineerWeaponEquipment.WrenchIndex && index != EngineerWeaponEquipment.BroomIndex)
                index = EngineerWeaponEquipment.EchoBellIndex;
            return OwnsEngineerWeapon(index) ? index : EngineerWeaponEquipment.StarterCannonIndex;
        }
    }

    internal bool OwnsEngineerWeapon(int index) =>
        index == EngineerWeaponEquipment.StarterCannonIndex ||
        (EngineerWeaponEquipment.IsSelectable(index) && OwnsGiftWeapon(index));

    internal bool TryPurchaseEngineerWeapon(int index, int quotedPrice)
    {
        var persistence = GetComponent<UserGlobalInfoPersistence>();
        int price = EngineerWeaponEquipment.UnlockDiamondPrice(index);
        if ((persistence != null && !persistence.IsLoaded) || price <= 0 || quotedPrice != price ||
            ShopGiftPackCatalog.WeaponGiftSource(index) != null ||
            OwnsEngineerWeapon(index) || DiamondCount < price) return false;
        var profile = Data;
        profile.ownedEngineerWeaponIndices ??= new List<int>();
        profile.ownedEngineerWeaponIndices.Add(index);
        profile.diamondCount -= price;
        SaveRecruitment();
        return true;
    }

    public void SetEngineerWeapon(int weaponIndex)
    {
        if (!OwnsEngineerWeapon(weaponIndex)) return;
        if (EquippedEngineerWeaponIndex == weaponIndex) return;
        Data.engineerWeaponIndex = weaponIndex;
        Data.useEchoBell = false;
        Changed?.Invoke();
    }


    internal const string StarterEngineerId = "mouse_engineer_1";

    public bool CanSelectEngineer(string engineerId) => OwnsEngineer(Data, engineerId);

    private static bool OwnsEngineer(UserGlobalInfoData save, string id) =>
        string.Equals(id, StarterEngineerId, StringComparison.Ordinal) ||
        (!string.IsNullOrEmpty(id) && save.ownedEngineerIds?.Contains(id) == true);

    private static void RestoreAvailableEngineer(UserGlobalInfoData save)
    {
        if (!string.IsNullOrEmpty(save.selectedEngineerId) && !OwnsEngineer(save, save.selectedEngineerId))
            save.selectedEngineerId = StarterEngineerId;
    }

    public string SelectedEngineerId
    {
        get
        {
            string id = Data.selectedEngineerId;
            return string.IsNullOrEmpty(id) || CanSelectEngineer(id) ? id : StarterEngineerId;
        }
    }
    public string SelectedRaceId => Data.selectedRaceId;
    internal const string FirstClearAttackSpellId = "brick_slam";
    internal const string FirstClearSupportSpellId = "healing_circle";
    internal static bool IsFirstClearSpell(string id) =>
        id == FirstClearAttackSpellId || id == FirstClearSupportSpellId;
    internal ShopProductDefinition TutorialTroop =>
        !Learned(Lesson.Recruit) && !string.IsNullOrEmpty(Data.tutorialTroopId) &&
        IsTroopOwned(Data.tutorialTroopId) && ShopProductCatalog.TryGetProduct("troop/" + Data.tutorialTroopId,out var product)
            ? product : null;

    void RememberRecruit(ShopProductKind kind, string id)
    {
        if (kind == ShopProductKind.Troop && !Learned(Lesson.Recruit) && IsStageCleared(1,false))
            Data.tutorialTroopId = id;
    }

    internal bool Learned(Lesson lesson) => (Data.tutorialFlags & (int)lesson) != 0;

    internal bool HasSeenHint(BattleHint hint) => (Data.battleHintFlags & (int)hint) != 0;

    internal void MarkHintSeen(BattleHint hint)
    {
        if (HasSeenHint(hint)) return;
        Data.battleHintFlags |= (int)hint;
        GetComponent<UserGlobalInfoPersistence>()?.SaveNow();
    }

    internal void Learn(Lesson lesson)
    {
        int flags = Data.tutorialFlags | (int)lesson;
        if (Data.tutorialFlags == flags) return;
        Data.tutorialFlags = flags;
        GetComponent<UserGlobalInfoPersistence>()?.SaveNow();
    }

    internal bool FirstSpellGuideSeen => Data.firstSpellGuideSeen;

    internal void MarkFirstSpellGuideSeen()
    {
        if (Data.firstSpellGuideSeen) return;
        Data.firstSpellGuideSeen = true;
        Changed?.Invoke();
    }

    private static bool OwnsSelectableSpell(UserGlobalInfoData save, string id) =>
        !string.IsNullOrEmpty(id) && !IsRetiredSpell(id) && save.ownedSpellIds?.Contains(id) == true;

    public bool CanSelectSpell(string id) => OwnsSelectableSpell(Data, id) &&
        ShopProductCatalog.IsSelectableSpell(id, ResourceManager.Instance);

    private static string AvailableSpell(UserGlobalInfoData save, string id) =>
        OwnsSelectableSpell(save, id) ? id : string.Empty;

    private static void GrantFirstClearSpells(UserGlobalInfoData save)
    {
        var owned = save.ownedSpellIds ?? (save.ownedSpellIds = new List<string>());
        if (!owned.Contains(FirstClearAttackSpellId)) owned.Add(FirstClearAttackSpellId);
        if (!owned.Contains(FirstClearSupportSpellId)) owned.Add(FirstClearSupportSpellId);
    }

    private static void RestoreAvailableSpells(UserGlobalInfoData save)
    {
        if (save.clearedNormalStageIds?.Contains(1) == true || save.unlockedStage > 1 ||
            save.clearedMasterStageIds?.Contains(1) == true)
            GrantFirstClearSpells(save);

        save.selectedSpellSlot1Id = AvailableSpell(save, save.selectedSpellSlot1Id);
        save.selectedSpellSlot2Id = AvailableSpell(save, save.selectedSpellSlot2Id);
        save.selectedSpellSlot3Id = AvailableSpell(save, save.selectedSpellSlot3Id);
    }

    public string SelectedSpellSlot1Id => AvailableSpell(Data, Data.selectedSpellSlot1Id);
    public string SelectedSpellSlot2Id => AvailableSpell(Data, Data.selectedSpellSlot2Id);
    public bool HasMagicBackpack => EquippedEngineerWeaponIndex == EngineerWeaponEquipment.MagicBackpackIndex;
    public int SelectableSpellCount => HasMagicBackpack ? 3 : 2;
    public string SelectedSpellSlot3Id => HasMagicBackpack ? AvailableSpell(Data, Data.selectedSpellSlot3Id) : string.Empty;
    public string EquippedSpellId(int slot) => slot switch
    {
        0 => SelectedSpellSlot1Id, 1 => SelectedSpellSlot2Id, 2 => SelectedSpellSlot3Id, _ => string.Empty
    };

    public bool SetBackpackSpell(string id)
    {
        id = NormalizeLoadoutId(id);
        if (!HasMagicBackpack || !IsLoadoutIdValid(id) || id == Data.selectedSpellSlot3Id ||
            (id.Length > 0 && (!CanSelectSpell(id) || id == SelectedSpellSlot1Id || id == SelectedSpellSlot2Id))) return false;
        Data.selectedSpellSlot3Id = id;
        Changed?.Invoke();
        return true;
    }

    public string SelectedRaceMainBasePrefabKey => Data.selectedRaceMainBasePrefabKey;
    public StageType CurrentStageType => currentStageType;

    /// <summary>本局选中的全局规则位掩码（选关界面选择，临时不存档；支持多规则并存）。</summary>
    public int SelectedGlobalRuleMask => selectedGlobalRuleMask;

    /// <summary>大师难度是否开启（选关界面 Difficult 开关，临时不存档）。</summary>
    public bool MasterModeEnabled => masterModeEnabled;

    /// <summary>
    /// 任意一项信息被修改、成功导入 JSON 或重置后触发。
    /// </summary>
    public event Action Changed;

    #region 生命周期
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[UserGlobalInfo] 场景中存在重复实例，后创建的组件将被销毁。", this);
            Destroy(this);
            return;
        }

        Instance = this;
        if (!transform.parent) DontDestroyOnLoad(gameObject);
        EnsureDataExists();
        NormalizeInspectorData();
        GrantCatStartersIfNeeded();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnValidate()
    {
        EnsureDataExists();
        NormalizeInspectorData();
    }
    #endregion

    #region 信息修改
    /// <summary>
    /// 设置本局关卡类型。该信息仅在运行时传递给关卡内组件，不参与存档。
    /// </summary>
    public void SetCurrentStageType(StageType stageType)
    {
        currentStageType = stageType;
    }

    /// <summary>设置本局全局规则位掩码（临时状态：不触发 Changed、不参与存档）。</summary>
    public bool SetSelectedGlobalRuleMask(int value)
    {
        if (selectedGlobalRuleMask == value)
            return false;

        selectedGlobalRuleMask = value;
        return true;
    }

    /// <summary>设置大师难度开关（临时状态：不触发 Changed、不参与存档）。</summary>
    public bool SetMasterModeEnabled(bool value)
    {
        if (masterModeEnabled == value)
            return false;

        masterModeEnabled = value;
        return true;
    }

    public bool SetDefenseMagicLevel(int value)
    {
        EnsureDataExists();
        return SetNonNegativeValue(ref data.defenseMagicLevel, value, nameof(DefenseMagicLevel));
    }

    public bool SetAttackMagicLevel(int value)
    {
        EnsureDataExists();
        return SetNonNegativeValue(ref data.attackMagicLevel, value, nameof(AttackMagicLevel));
    }

    public bool SetBarracksLevel(int value)
    {
        EnsureDataExists();
        return SetAtLeastOneValue(ref data.barracksLevel, value, nameof(BarracksLevel));
    }

    public bool SetDarkBarracksLevel(int value)
    {
        EnsureDataExists();
        return SetAtLeastOneValue(ref data.darkBarracksLevel, value, nameof(DarkBarracksLevel));
    }

    /// <summary>图鉴条目是否已解锁（已持久化到本地）。</summary>
    public bool IsBookEntryUnlocked(string entryId)
    {
        if (string.IsNullOrEmpty(entryId))
            return false;

        EnsureDataExists();
        return data.bookUnlockedIds != null && data.bookUnlockedIds.Contains(entryId);
    }

    /// <summary>解锁图鉴条目并持久化；已解锁时返回 false（幂等）。</summary>
    public bool TryUnlockBookEntry(string entryId)
    {
        if (string.IsNullOrEmpty(entryId))
            return false;

        EnsureDataExists();
        if (data.bookUnlockedIds == null)
            data.bookUnlockedIds = new List<string>();
        if (data.bookUnlockedIds.Contains(entryId))
            return false;

        data.bookUnlockedIds.Add(entryId);
        Changed?.Invoke();
        return true;
    }

    /// <summary>图鉴条目对应兵种是否已被玩家拥有（已持久化到本地）。</summary>
    public bool IsBookEntryOwned(string entryId)
    {
        if (string.IsNullOrEmpty(entryId))
            return false;

        EnsureDataExists();
        return data.bookOwnedIds != null && data.bookOwnedIds.Contains(entryId);
    }

    /// <summary>该关卡在该模式下是否已通关（已领取通关奖励）。</summary>
    public bool IsStageCleared(int stageId, bool masterMode)
    {
        EnsureDataExists();

        List<int> list = masterMode ? data.clearedMasterStageIds : data.clearedNormalStageIds;
        return list != null && list.Contains(stageId);
    }

    /// <summary>标记该关卡在该模式下已通关（重复标记返回 false；已持久化）。</summary>
    public bool MarkStageCleared(int stageId, bool masterMode)
    {
        EnsureDataExists();

        List<int> list = masterMode ? data.clearedMasterStageIds : data.clearedNormalStageIds;
        if (list == null)
        {
            list = new List<int>();
            if (masterMode) data.clearedMasterStageIds = list;
            else data.clearedNormalStageIds = list;
        }

        if (list.Contains(stageId))
            return false;

        list.Add(stageId);
        if (stageId == 1 && !masterMode)
        {
            GrantFirstClearSpells(data);
            if (string.IsNullOrEmpty(SelectedSpellSlot1Id) &&
                SelectedSpellSlot2Id != FirstClearAttackSpellId && SelectedSpellSlot3Id != FirstClearAttackSpellId)
                data.selectedSpellSlot1Id = FirstClearAttackSpellId;
            if (string.IsNullOrEmpty(SelectedSpellSlot2Id) &&
                SelectedSpellSlot1Id != FirstClearSupportSpellId && SelectedSpellSlot3Id != FirstClearSupportSpellId)
                data.selectedSpellSlot2Id = FirstClearSupportSpellId;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>记录图鉴条目已拥有并持久化；已拥有时返回 false（幂等）。</summary>
    public bool TryOwnBookEntry(string entryId)
    {
        if (string.IsNullOrEmpty(entryId))
            return false;

        EnsureDataExists();
        if (data.bookOwnedIds == null)
            data.bookOwnedIds = new List<string>();
        if (data.bookOwnedIds.Contains(entryId))
            return false;

        data.bookOwnedIds.Add(entryId);
        Changed?.Invoke();
        return true;
    }

    public bool IsProductOwned(ShopProductKind kind, string contentId)
    {
        contentId = NormalizeLoadoutId(contentId);
        if (contentId.Length == 0) return false;
        List<string> owned = OwnedIds(kind);
        return owned != null && owned.Contains(contentId);
    }

    internal DailyRecruitmentState Recruitment => Data.dailyRecruitment;

    internal void CommitRecruitment(DailyRecruitmentState next)
    {
        Data.dailyRecruitment = next;
        SaveRecruitment();
    }

    internal bool CommitRecruitmentPurchase(ShopProductDefinition product)
    {
        if (!DailyRecruitment.Eligible(this, product)
            || Data.diamondCount < product.recruitDiamondPrice)
            return false;
        Data.diamondCount -= product.recruitDiamondPrice;
        EnsureOwnedIds(ShopProductKind.Troop).Add(product.contentId);
        RememberRecruit(product.kind,product.contentId);
        SaveRecruitment();
        return true;
    }

    private void SaveRecruitment()
    {
        GetComponent<UserGlobalInfoPersistence>()?.SaveNow();
        Changed?.Invoke();
    }

    public bool IsTroopOwned(string troopId) => IsProductOwned(ShopProductKind.Troop, troopId);

    private void GrantCatStartersIfNeeded()
    {
        if (!CatRaceUnlocked || data.catStarterTroopIds?.Count > 0) return;
        var owned = EnsureOwnedIds(ShopProductKind.Troop);
        var draws = new List<string>(7);
        for (int star = 1; star <= 7; star++)
        {
            var candidates = new List<string>();
            foreach (var product in ShopProductCatalog.GetProducts(ShopProductKind.Troop))
                if (product.catStar == star && ShopGiftPackCatalog.GiftSource(product.kind, product.contentId) == null)
                    candidates.Add(product.contentId);
            if (candidates.Count == 0)
            {
                Debug.LogError($"猫族初始兵种缺少 {star} 星配置，未发放奖励。");
                return;
            }
            // Preserve previously recruited troops and prefer a new one where possible.
            if (candidates.Exists(id => !owned.Contains(id))) candidates.RemoveAll(owned.Contains);
            draws.Add(candidates[UnityEngine.Random.Range(0, candidates.Count)]);
        }
        foreach (string id in draws)
            if (!owned.Contains(id)) owned.Add(id);
        data.catStarterTroopIds = draws;
        DailyRecruitment.ReconcileOffers(this, data.dailyRecruitment);
    }

    internal bool GrantNewProfileBrassKey()
    {
        var profile = Data;
        if (LocalContentPreview.Active || profile.starterBrassKeyGranted || profile.brassKeyCount == int.MaxValue)
            return false;
        profile.brassKeyCount++;
        profile.starterBrassKeyGranted = true;
        SaveRecruitment();
        return true;
    }

    internal (int brass, int crystal) GrantVictoryChestKeys(bool brass, bool crystal)
    {
        var profile = Data;
        int brassAward = brass && profile.brassKeyCount < int.MaxValue ? 1 : 0;
        int crystalAward = crystal && profile.crystalKeyCount < int.MaxValue ? 1 : 0;
        profile.brassKeyCount += brassAward;
        profile.crystalKeyCount += crystalAward;
        if (brassAward + crystalAward > 0) SaveRecruitment();
        return (brassAward, crystalAward);
    }

    internal ShopChestRewards.Prize? OpenShopChest(bool crystal)
    {
        var profile = Data;
        if ((crystal ? profile.crystalKeyCount : profile.brassKeyCount) <= 0) return null;
        var odds = new ShopChestRewards(this, crystal);
        if (!odds.HasGoldRoom) return null;
        var prize = odds.Pick(UnityEngine.Random.Range(0, 100), count => UnityEngine.Random.Range(0, count));
        if (prize.Product != null)
        {
            var owned = EnsureOwnedIds(prize.Product.kind);
            if (owned == null || owned.Contains(prize.Product.contentId)) return null;
            owned.Add(prize.Product.contentId);
            RememberRecruit(prize.Product.kind,prize.Product.contentId);
        }
        if (crystal) profile.crystalKeyCount--;
        else { profile.brassKeyCount--; profile.tutorialFlags |= (int)Lesson.Chest; }
        switch (prize.Type)
        {
            case ShopChestRewards.Kind.Gold: profile.goldBarCount += prize.Amount; break;
            case ShopChestRewards.Kind.Diamonds: profile.diamondCount += prize.Amount; break;
            case ShopChestRewards.Kind.BrassKey: profile.brassKeyCount += prize.Amount; break;
            case ShopChestRewards.Kind.CrystalKey: profile.crystalKeyCount += prize.Amount; break;
        }
        SaveRecruitment();
        return prize;
    }


    public bool TryOwnTroop(string troopId) => TryOwnProduct(ShopProductKind.Troop, troopId);

    public bool TryOwnProduct(ShopProductKind kind, string contentId)
    {
        contentId = NormalizeLoadoutId(contentId);
        if (contentId.Length == 0 || (kind == ShopProductKind.Spell && IsRetiredSpell(contentId)) ||
            ShopGiftPackCatalog.GiftSource(kind, contentId) != null) return false;
        List<string> owned = EnsureOwnedIds(kind);
        if (owned == null || owned.Contains(contentId)) return false;
        owned.Add(contentId);
        RememberRecruit(kind,contentId);
        Changed?.Invoke();
        return true;
    }

    /// <summary>扣除钻石并登记唯一商品；一次 Changed 触发一次存档请求。</summary>
    public bool TryPurchaseProduct(ShopProductDefinition product)
    {
        if (product == null || (product.kind == ShopProductKind.Troop && product.recruitDiamondPrice > 0) ||
            product.currency != ShopCurrency.Diamond ||
            product.diamondPrice < 1 || string.IsNullOrWhiteSpace(product.contentId)) return false;
        if (!ShopProductCatalog.TryGetProduct(product.productId, out ShopProductDefinition configured) ||
            !ReferenceEquals(configured, product) ||
            ShopGiftPackCatalog.GiftSource(product.kind, product.contentId) != null) return false;
        List<string> owned = EnsureOwnedIds(product.kind);
        if (owned == null || owned.Contains(product.contentId) || DiamondCount < product.diamondPrice)
            return false;
        data.diamondCount -= product.diamondPrice;
        owned.Add(product.contentId);
        RememberRecruit(product.kind,product.contentId);
        Changed?.Invoke();
        return true;
    }

    public bool OwnsGiftWeapon(int index) => Data.ownedEngineerWeaponIndices?.Contains(index) == true;

    internal bool HasClaimedGiftPack(ShopGiftPackCatalog.Offer offer) =>
        offer.HasOneTimeClaim && Data.claimedGiftPackIds?.Contains(offer.oneTimeClaimId) == true;

    internal enum DailyReward { Login, Sidebar }

    internal bool HasClaimedToday(DailyReward reward) =>
        (reward == DailyReward.Sidebar ? Data.lastSidebarRewardDay : Data.lastLoginRewardDay) >= DailyRecruitment.Today;

    internal bool TryClaimDailyReward(DailyReward reward, int gold, int diamonds)
    {
        var persistence = GetComponent<UserGlobalInfoPersistence>();
        if ((persistence && !persistence.IsLoaded) || gold < 0 || diamonds < 0 || (gold == 0 && diamonds == 0))
            return false;

        int today = DailyRecruitment.Today;
        var profile = Data;
        if (profile.goldBarCount > int.MaxValue - gold || profile.diamondCount > int.MaxValue - diamonds)
            return false;
        // 在任何回调或存档请求之前，一起提交领取日期和余额，防止连点、回调重入和时钟回拨。
        var sidebar = DouyinSidebarRevisit.Instance;
        switch (reward)
        {
            case DailyReward.Login:
                if (profile.lastLoginRewardDay >= today) return false;
                profile.lastLoginRewardDay = today;
                break;
            case DailyReward.Sidebar:
                if (profile.lastSidebarRewardDay >= today || !sidebar || sidebar.ReturnDay != today) return false;
                profile.lastSidebarRewardDay = today;
                break;
            default: return false;
        }
        profile.goldBarCount += gold;
        profile.diamondCount += diamonds;
        persistence?.SaveNow();
        if (reward == DailyReward.Sidebar) sidebar.ConsumeSidebarReturn();
        Changed?.Invoke();
        return true;
    }

    internal int DailyGiftCount(ShopGiftPackCatalog.Offer offer, int today)
    {
        var profile = Data;
        if (profile.dailyGiftDay < today) return 0;
        if (profile.dailyGiftDay > today) return offer.dailyClaimLimit;
        var claim = profile.dailyGiftClaims?.Find(entry => entry != null && entry.id == offer.dailyClaimId);
        return Mathf.Max(0, claim?.count ?? 0);
    }

    private void RecordDailyGift(ShopGiftPackCatalog.Offer offer, int day)
    {
        var profile = Data;
        var claims = profile.dailyGiftClaims ??= new List<UserGlobalInfoData.DailyGiftClaim>();
        if (profile.dailyGiftDay != day)
        {
            claims.Clear();
            profile.dailyGiftDay = day;
        }
        var claim = claims.Find(entry => entry != null && entry.id == offer.dailyClaimId);
        if (claim == null)
        {
            claim = new UserGlobalInfoData.DailyGiftClaim { id = offer.dailyClaimId };
            claims.Add(claim);
        }
        claim.count = Mathf.Max(0, claim.count) + 1;
    }

    internal string GiftPurchaseIssue(ShopGiftPackCatalog.Offer offer, ShopGiftPackCatalog.Reward? choice = null) =>
        GiftPurchaseIssue(offer, choice, DailyRecruitment.Today);

    private string GiftPurchaseIssue(ShopGiftPackCatalog.Offer offer, ShopGiftPackCatalog.Reward? choice, int today)
    {
        if (offer == null || !offer.visible || !offer.CanPurchase) return "礼包不可购买";
        var hint = offer.GetUnlockHint(this);
        if (hint != null) return hint;
        if (HasClaimedGiftPack(offer)) return "礼包已领取";
        if (offer.IsDailyVideo && DailyGiftCount(offer, today) >= offer.dailyClaimLimit)
            return "今日已领完";
        if (OwnsAllGiftRewards(offer)) return "奖励已全部拥有";
        int goldCost = offer.payment == ShopGiftPackCatalog.Payment.Gold ? offer.Price : 0;
        int gemCost = offer.payment == ShopGiftPackCatalog.Payment.Diamond ? offer.Price : 0;
        if (GoldBarCount < goldCost) return "金条不足";
        if (DiamondCount < gemCost) return "钻石不足";
        if (!offer.ChooseOne)
        {
            if ((long)GoldBarCount - goldCost + offer.goldBars > int.MaxValue ||
                (long)DiamondCount - gemCost + offer.diamonds > int.MaxValue) return "资源已达上限";
            foreach (var reward in offer.Rewards())
                if (offer.IsOtherGift(reward)) return "奖励仅限指定礼包领取";
            string keyIssue = KeyRewardIssue(offer.brassKeys, offer.crystalKeys);
            if (keyIssue != null) return keyIssue;
        }
        var choices = offer.ChoicesFor(this);
        if (choices != null)
        {
            foreach (var reward in choices.Rewards())
            {
                if (choice.HasValue && !reward.Equals(choice.Value)) continue;
                string issue = GiftOptionIssue(offer, reward);
                if (choice.HasValue || issue == null) return issue;
            }
            return choice.HasValue ? "所选奖励已变更" : "当前没有可领取的奖励";
        }
        return choice.HasValue ? "此礼包无需选择" : null;
    }

    private string KeyRewardIssue(int brass, int crystal)
    {
        if ((long)BrassKeyCount + brass > int.MaxValue) return "黄铜钥匙已达上限";
        if ((long)CrystalKeyCount + crystal > int.MaxValue) return "水晶钥匙已达上限";
        return null;
    }

    internal string GiftOptionIssue(ShopGiftPackCatalog.Offer offer, ShopGiftPackCatalog.Reward reward)
    {
        if (offer.IsOtherGift(reward)) return "奖励仅限指定礼包领取";
        if (reward.Product != null && reward.Product.catStar > 0 && !CatRaceUnlocked) return "请先解锁猫族";
        if ((reward.Hero && IsTroopOwned(reward.Hero.Id)) ||
            reward.Product != null && IsProductOwned(reward.Product.kind, reward.Product.contentId) ||
            reward.WeaponIndex >= 0 && OwnsGiftWeapon(reward.WeaponIndex)) return "已拥有";
        if (reward.Gold > 0 && (long)GoldBarCount + reward.Gold -
            (offer.payment == ShopGiftPackCatalog.Payment.Gold ? offer.Price : 0) > int.MaxValue) return "金条已达上限";
        if (reward.Diamonds > 0 && (long)DiamondCount + reward.Diamonds -
            (offer.payment == ShopGiftPackCatalog.Payment.Diamond ? offer.Price : 0) > int.MaxValue) return "钻石已达上限";
        return KeyRewardIssue(reward.BrassKeys, reward.CrystalKeys);
    }

    internal bool OwnsAllGiftRewards(ShopGiftPackCatalog.Offer offer)
    {
        if (offer.IsMineUpgrade) return HasClaimedGiftPack(offer);
        if (!offer.HasItems || offer.goldBars > 0 || offer.diamonds > 0 || offer.HasKeys) return false;
        if (offer.HasHeroChoices)
            foreach (var hero in offer.heroChoices)
                if (!hero || !IsTroopOwned(hero.Id)) return false;
        if (offer.productIds != null)
            foreach (var id in offer.productIds)
                if (!ShopProductCatalog.TryGetProduct(id, out var product) || !IsProductOwned(product.kind, product.contentId)) return false;
        if (offer.weaponIndices != null)
            foreach (int index in offer.weaponIndices)
                if (!OwnsGiftWeapon(index)) return false;
        return true;
    }

    internal bool TryPurchaseGiftPack(ShopGiftPackCatalog.Offer offer, int videosCompleted,
        List<ShopGiftPackCatalog.Reward> granted, ShopGiftPackCatalog.Reward? choice = null)
    {
        // 跨午夜的广告按完整观看回调当天结算，校验和写入使用同一天。
        int today = DailyRecruitment.Today;
        if (offer == null || offer.VideosNeeded != videosCompleted ||
            (offer.ChoicesFor(this) != null) != choice.HasValue || GiftPurchaseIssue(offer, choice, today) != null)
            return false;
        var profile = Data;
        if (offer.payment == ShopGiftPackCatalog.Payment.Gold) profile.goldBarCount -= offer.Price;
        if (offer.payment == ShopGiftPackCatalog.Payment.Diamond) profile.diamondCount -= offer.Price;
        if (offer.IsMineUpgrade)
        {
            // Settle once using both the old rate and old limits. Time spent full cannot backfill new space.
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var pending = GetMineStatus(now);
            profile.mineGoldPending = pending.GoldPending;
            profile.mineDiamondPending = pending.DiamondPending;
            profile.mineLastCollectUtc = Math.Max(profile.mineLastCollectUtc, now);
        }
        foreach (var reward in offer.ClaimRewards(choice))
        {
            if (reward.Hero)
            {
                EnsureOwnedIds(ShopProductKind.Troop).Add(reward.Hero.Id);
            }
            else if (reward.Product != null)
            {
                var product = reward.Product;
                var owned = EnsureOwnedIds(product.kind);
                if (owned.Contains(product.contentId)) continue;
                owned.Add(product.contentId);
                if (product.kind == ShopProductKind.Troop)
                    DailyRecruitment.ReconcileOffers(this, profile.dailyRecruitment, product.contentId);
            }
            else if (reward.WeaponIndex >= 0)
            {
                if (profile.ownedEngineerWeaponIndices == null) profile.ownedEngineerWeaponIndices = new List<int>();
                if (OwnsGiftWeapon(reward.WeaponIndex)) continue;
                profile.ownedEngineerWeaponIndices.Add(reward.WeaponIndex);
            }
            else if (!reward.IsMineBonus)
            {
                profile.goldBarCount += reward.Gold;
                profile.diamondCount += reward.Diamonds;
                profile.brassKeyCount += reward.BrassKeys;
                profile.crystalKeyCount += reward.CrystalKeys;
            }
            granted?.Add(reward);
        }
        if (offer.IsDailyVideo) RecordDailyGift(offer, today);
        if (offer.HasOneTimeClaim)
        {
            if (profile.claimedGiftPackIds == null) profile.claimedGiftPackIds = new List<string>();
            profile.claimedGiftPackIds.Add(offer.oneTimeClaimId);
        }
        if (offer.HasOneTimeClaim || offer.IsDailyVideo) GetComponent<UserGlobalInfoPersistence>()?.SaveNow();
        Changed?.Invoke();
        return true;
    }

    private List<string> OwnedIds(ShopProductKind kind)
    {
        switch (kind)
        {
            case ShopProductKind.Troop: return Data.ownedTroopIds;
            case ShopProductKind.Engineer: return Data.ownedEngineerIds;
            case ShopProductKind.Spell: return Data.ownedSpellIds;
            default: return null;
        }
    }

    private List<string> EnsureOwnedIds(ShopProductKind kind)
    {
        List<string> owned = OwnedIds(kind);
        if (owned != null) return owned;
        owned = new List<string>();
        switch (kind)
        {
            case ShopProductKind.Troop: Data.ownedTroopIds = owned; break;
            case ShopProductKind.Engineer: Data.ownedEngineerIds = owned; break;
            case ShopProductKind.Spell: Data.ownedSpellIds = owned; break;
            default: return null;
        }
        return owned;
    }

    public bool SetSentryTowerLevel(int value)
    {
        EnsureDataExists();
        return SetAtLeastOneValue(ref data.sentryTowerLevel, value, nameof(SentryTowerLevel));
    }

    /// <summary>
    /// 按总等级缩放直接伤害，使用建筑和兵种共用的等级倍率。
    /// 总等级 = 三个建筑等级中的最低值；等级 1 时原值返回。
    /// </summary>
    public int ScaleDamageByTotalLevel(int baseDamage)
    {
        return LevelScale.ScaleStat(baseDamage, LevelScale.Pow(TotalLevel));
    }

    public bool SetBrassKeyCount(int value)
    {
        EnsureDataExists();
        return SetNonNegativeValue(ref data.brassKeyCount, value, nameof(BrassKeyCount));
    }

    public bool SetCrystalKeyCount(int value)
    {
        EnsureDataExists();
        return SetNonNegativeValue(ref data.crystalKeyCount, value, nameof(CrystalKeyCount));
    }

    public bool SetDiamondCount(int value)
    {
        EnsureDataExists();
        return SetNonNegativeValue(ref data.diamondCount, value, nameof(DiamondCount));
    }

    internal bool TryWorkshopUpgrade(WorkshopUpgrade item, int expectedLevel, long quotedCost)
    {
        if (quotedCost < 0 || quotedCost > int.MaxValue || expectedLevel == int.MaxValue ||
            quotedCost != WorkshopPrices.GetCost(item, expectedLevel))
            return false;

        var profile = Data;
        switch (item)
        {
            case WorkshopUpgrade.Barracks: return ApplyWorkshopUpgrade(ref profile.barracksLevel, ref profile.goldBarCount, expectedLevel, (int)quotedCost);
            case WorkshopUpgrade.DarkBarracks: return ApplyWorkshopUpgrade(ref profile.darkBarracksLevel, ref profile.goldBarCount, expectedLevel, (int)quotedCost);
            case WorkshopUpgrade.Sentry: return ApplyWorkshopUpgrade(ref profile.sentryTowerLevel, ref profile.goldBarCount, expectedLevel, (int)quotedCost);
            case WorkshopUpgrade.Weapon: return ApplyWorkshopUpgrade(ref profile.engineerWeaponLevel, ref profile.goldBarCount, expectedLevel, (int)quotedCost);
            case WorkshopUpgrade.AttackMagic: return ApplyWorkshopUpgrade(ref profile.attackMagicLevel, ref profile.diamondCount, expectedLevel, (int)quotedCost);
            case WorkshopUpgrade.DefenseMagic: return ApplyWorkshopUpgrade(ref profile.defenseMagicLevel, ref profile.diamondCount, expectedLevel, (int)quotedCost);
            default: return false;
        }
    }

    private bool ApplyWorkshopUpgrade(ref int level, ref int balance, int expectedLevel, int cost)
    {
        if (level != expectedLevel || balance < cost) return false;
        balance -= cost;
        level++;
        Changed?.Invoke();
        return true;
    }

    public bool SetGoldBarCount(int value)
    {
        EnsureDataExists();
        return SetNonNegativeValue(ref data.goldBarCount, value, nameof(GoldBarCount));
    }

    // Apply both currencies before notifying listeners. Return only what fit in the wallet.
    internal (int gold, int diamond) CreditCurrency(long gold, long diamond)
    {
        var profile = Data;
        int bars = (int)Math.Min(Math.Max(0L, gold), int.MaxValue - profile.goldBarCount);
        int gems = (int)Math.Min(Math.Max(0L, diamond), int.MaxValue - profile.diamondCount);
        if (bars == 0 && gems == 0) return (0, 0);
        profile.goldBarCount += bars;
        profile.diamondCount += gems;
        Changed?.Invoke();
        return (bars, gems);
    }

    #region 矿洞挂机收益

    /// <summary>矿洞每小时金条产量（默认值，后续可接升级/策划配置）。</summary>
    public const float MineGoldPerHour = 60f;
    /// <summary>矿洞每小时钻石产量。</summary>
    public const float MineDiamondPerHour = 12f;
    public bool HasGoldenPickaxe => Data.claimedGiftPackIds?.Contains(ShopGiftPackCatalog.GoldenPickaxeClaimId) == true;
    public bool HasSuperMinecart => Data.claimedGiftPackIds?.Contains(ShopGiftPackCatalog.SuperMinecartClaimId) == true;
    public float CurrentMineDiamondPerHour => MineDiamondPerHour +
        (HasGoldenPickaxe ? ShopGiftPackCatalog.GoldenPickaxeDiamondBonus : 0);
    // 基础容量独立于时产。原 480 金条和 96 钻石的 60%，按整份资源四舍五入。
    public const int BaseMineGoldCapacity = 288;
    public const int BaseMineDiamondCapacity = 58;
    private const int PickaxeBonusHours = 8;

    /// <summary>矿洞当前累积状态的只读快照。</summary>
    public readonly struct MineStatus
    {
        public readonly double GoldPending;
        public readonly double DiamondPending;
        public readonly double GoldCapacity;
        public readonly double DiamondCapacity;

        public MineStatus(double goldPending, double diamondPending, double goldCapacity, double diamondCapacity)
        {
            GoldPending = goldPending;
            DiamondPending = diamondPending;
            GoldCapacity = goldCapacity;
            DiamondCapacity = diamondCapacity;
        }
        public float GoldWhole => (int)GoldPending;
        public float DiamondWhole => (int)DiamondPending;
        public float GoldProgress => GoldCapacity <= 0 ? 0f : Mathf.Clamp01((float)(GoldPending / GoldCapacity));
        public float DiamondProgress => DiamondCapacity <= 0 ? 0f : Mathf.Clamp01((float)(DiamondPending / DiamondCapacity));
    }

    /// <summary>
    /// 计算矿洞当前累积量：待收量 = min(封顶， 上次零头 + 距上次结算的产量)。
    /// 首次调用时会初始化结算时间戳（避免老存档突然获得一笔巨额离线收益）。
    /// </summary>
    public MineStatus GetMineStatus() => GetMineStatus(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    private MineStatus GetMineStatus(long now)
    {
        var snapshot = Data;
        int extraCapacity = HasSuperMinecart ? ShopGiftPackCatalog.SuperMinecartCapacityBonus : 0;
        double goldCapacity = BaseMineGoldCapacity + extraCapacity;
        double diamondRate = CurrentMineDiamondPerHour;
        double diamondCapacity = BaseMineDiamondCapacity + extraCapacity +
            (diamondRate - MineDiamondPerHour) * PickaxeBonusHours;
        if (snapshot.mineLastCollectUtc <= 0)
        {
            snapshot.mineLastCollectUtc = now;
            return new MineStatus(snapshot.mineGoldPending, snapshot.mineDiamondPending, goldCapacity, diamondCapacity);
        }
        double elapsedHours = Math.Max(0, now - snapshot.mineLastCollectUtc) / 3600.0;
        // 旧存档在购买矿具时已经结算的待收量可以超出新上限，领走前不再增长。
        return new MineStatus(
            Math.Min(Math.Max(goldCapacity, snapshot.mineGoldPending), snapshot.mineGoldPending + elapsedHours * MineGoldPerHour),
            Math.Min(Math.Max(diamondCapacity, snapshot.mineDiamondPending), snapshot.mineDiamondPending + elapsedHours * diamondRate),
            goldCapacity,
            diamondCapacity);
    }

    /// <summary>
    /// 收取矿洞收益：把累积量的整数部分计入货币，小数零头留在矿仓继续积累，
    /// 并重置结算时间戳。返回 (金条, 钻石) 实收数量。
    /// </summary>
    public (int gold, int diamond) CollectMine()
    {
        var snapshot = Data;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        MineStatus status = GetMineStatus(now);
        int gold = (int)Math.Min(status.GoldPending, int.MaxValue - snapshot.goldBarCount);
        int diamond = (int)Math.Min(status.DiamondPending, int.MaxValue - snapshot.diamondCount);
        if (gold == 0 && diamond == 0) return (0, 0);
        snapshot.mineGoldPending = status.GoldPending - gold;
        snapshot.mineDiamondPending = status.DiamondPending - diamond;
        snapshot.mineLastCollectUtc = Math.Max(snapshot.mineLastCollectUtc, now);
        return CreditCurrency(gold, diamond);
    }

    #endregion

    public bool SetUnlockedStage(uint value)
    {
        EnsureDataExists();

        if (value < 1u)
        {
            Debug.LogWarning("[UserGlobalInfo] UnlockedStage 不能小于 1。", this);
            return false;
        }

        if (data.unlockedStage == value)
        {
            return false;
        }

        data.unlockedStage = value;
        Changed?.Invoke();
        return true;
    }

    public bool SetVolume(float value)
    {
        EnsureDataExists();

        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > 1f)
        {
            Debug.LogWarning("[UserGlobalInfo] Volume 必须是 0 到 1 之间的有效数值。", this);
            return false;
        }

        if (Mathf.Approximately(data.volume, value))
        {
            return false;
        }

        data.volume = value;
        Changed?.Invoke();
        return true;
    }

    public bool SetShowDamage(bool value)
    {
        EnsureDataExists();

        if (data.showDamage == value)
        {
            return false;
        }

        data.showDamage = value;
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// 原子地写入工程师、种族和两个自选法术的稳定 ID，并保留现有种族大本营 Key。
    /// </summary>
    public bool SetLoadoutSelection(
        string engineerId,
        string raceId,
        string spellSlot1Id,
        string spellSlot2Id)
    {
        return SetLoadoutSelection(
            engineerId,
            raceId,
            spellSlot1Id,
            spellSlot2Id,
            Data.selectedRaceMainBasePrefabKey);
    }

    /// <summary>
    /// 原子地写入工程师、种族、两个自选法术及所选种族大本营的预制体 Key。
    /// 大本营 Key 来自选装界面配置，空字符串表示该种族当前不生成大本营。
    /// </summary>
    public bool SetLoadoutSelection(
        string engineerId,
        string raceId,
        string spellSlot1Id,
        string spellSlot2Id,
        string raceMainBasePrefabKey)
    {
        EnsureDataExists();

        engineerId = NormalizeLoadoutId(engineerId);
        if (engineerId.Length > 0 && !CanSelectEngineer(engineerId)) return false;
        raceId = NormalizeLoadoutId(raceId);
        if (!CanSelectRace(raceId)) return false;
        spellSlot1Id = NormalizeLoadoutId(spellSlot1Id);
        spellSlot2Id = NormalizeLoadoutId(spellSlot2Id);
        if ((spellSlot1Id.Length > 0 && !CanSelectSpell(spellSlot1Id)) ||
            (spellSlot2Id.Length > 0 && !CanSelectSpell(spellSlot2Id))) return false;
        raceMainBasePrefabKey = NormalizeLoadoutId(raceMainBasePrefabKey);
        if (!AreLoadoutIdsValid(
                engineerId,
                raceId,
                spellSlot1Id,
                spellSlot2Id,
                raceMainBasePrefabKey,
                out string error))
        {
            Debug.LogWarning($"[UserGlobalInfo] {error}", this);
            return false;
        }

        if (data.selectedEngineerId == engineerId &&
            data.selectedRaceId == raceId &&
            data.selectedSpellSlot1Id == spellSlot1Id &&
            data.selectedSpellSlot2Id == spellSlot2Id &&
            data.selectedRaceMainBasePrefabKey == raceMainBasePrefabKey)
            return false;

        data.selectedEngineerId = engineerId;
        data.selectedRaceId = raceId;
        data.selectedSpellSlot1Id = spellSlot1Id;
        data.selectedSpellSlot2Id = spellSlot2Id;
        if (data.selectedSpellSlot3Id == spellSlot1Id || data.selectedSpellSlot3Id == spellSlot2Id)
            data.selectedSpellSlot3Id = string.Empty;
        data.selectedRaceMainBasePrefabKey = raceMainBasePrefabKey;
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// 将内存数据恢复为该版本定义的默认值。此操作不删除任何外部存档。
    /// </summary>
    public void ResetToDefault()
    {
        data = new UserGlobalInfoData();
        Changed?.Invoke();
    }
    #endregion

    #region JSON 转换
    /// <summary>
    /// 将当前内存数据转换为 JSON。
    /// </summary>
    public string SerializeToJson(bool prettyPrint = false)
    {
        EnsureDataExists();
        data.schemaVersion = UserGlobalInfoData.CurrentSchemaVersion;
        return JsonUtility.ToJson(data, prettyPrint);
    }

    /// <summary>
    /// 尝试用 JSON 原子替换当前内存数据。
    /// 解析、版本迁移或数据校验失败时，当前数据保持不变。
    /// </summary>
    public bool TryDeserializeFromJson(string json, out string error)
    {
        if (!TryReadSave(json, out var candidate, out error) || !TryValidateSave(candidate, out error))
            return false;

        candidate.brassKeyCount = Mathf.Max(0, candidate.brassKeyCount);
        candidate.crystalKeyCount = Mathf.Max(0, candidate.crystalKeyCount);
        candidate.rewardedVideoCompletedCount = Mathf.Max(0, candidate.rewardedVideoCompletedCount);
        data = candidate;
        // 旧版「踏上旅途」只有金条，已领过的玩家补齐后来加入的铆钉发射器，不重发货币。
        var rivetGift = ShopGiftPackCatalog.FixedWeaponGiftSource(EngineerWeaponEquipment.RivetIndex);
        if (rivetGift?.oneTimeClaimId == "adventure_expedition" && HasClaimedGiftPack(rivetGift) &&
            !OwnsGiftWeapon(EngineerWeaponEquipment.RivetIndex))
        {
            data.ownedEngineerWeaponIndices ??= new List<int>();
            data.ownedEngineerWeaponIndices.Add(EngineerWeaponEquipment.RivetIndex);
        }
        data.engineerWeaponIndex = EquippedEngineerWeaponIndex;
        data.useEchoBell = false;
        GrantCatStartersIfNeeded();
        DailyRecruitment.ReconcileOffers(this, data.dailyRecruitment);
        Changed?.Invoke();
        return true;
    }

    /// <summary>读取并迁移一份快照，供存档工具检查或修复，不改变当前玩家。</summary>
    public static bool TryReadSave(string json, out UserGlobalInfoData save, out string error)
    {
        save = null;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "JSON 不能为空。";
            return false;
        }

        string trimmedJson = json.Trim();
        if (trimmedJson.Length < 2 ||
            trimmedJson[0] != '{' ||
            trimmedJson[trimmedJson.Length - 1] != '}')
        {
            error = "JSON 根节点必须是对象。";
            return false;
        }

        UserGlobalInfoData candidate = new UserGlobalInfoData
        {
            // 没有 schemaVersion 的旧 JSON 必须从版本 0 开始迁移，不能被误认为当前版本。
            schemaVersion = 0
        };
        try
        {
            // 只覆盖临时默认对象，既保证导入原子性，也让旧 JSON 缺少的新增字段保留新版本默认值。
            JsonUtility.FromJsonOverwrite(trimmedJson, candidate);

            // 版本 0/1 的货币字段名为 coinCount；只在导入旧 JSON 时读取并迁移，
            // 当前版本导出的 JSON 仅包含 goldBarCount。
            if (candidate.schemaVersion <= 1)
            {
                LegacyCurrencyDataV1 legacyCurrency = new LegacyCurrencyDataV1();
                JsonUtility.FromJsonOverwrite(trimmedJson, legacyCurrency);
                candidate.goldBarCount = legacyCurrency.coinCount;
            }
        }
        catch (ArgumentException exception)
        {
            error = $"JSON 解析失败：{exception.Message}";
            return false;
        }

        if (!TryMigrate(candidate, out error)) return false;
        save = candidate;
        return true;
    }
    #endregion

    #region 内部辅助
    private bool SetNonNegativeValue(ref int currentValue, int newValue, string valueName)
    {
        if (newValue < 0)
        {
            Debug.LogWarning($"[UserGlobalInfo] {valueName} 不能小于 0。", this);
            return false;
        }

        if (currentValue == newValue)
        {
            return false;
        }

        currentValue = newValue;
        Changed?.Invoke();
        return true;
    }

    /// <summary>写入“至少 1 级起步”的建筑等级（兵营/黑暗兵营/哨塔）。</summary>
    private bool SetAtLeastOneValue(ref int currentValue, int newValue, string valueName)
    {
        if (newValue < 1)
        {
            Debug.LogWarning($"[UserGlobalInfo] {valueName} 不能小于 1。", this);
            return false;
        }

        if (currentValue == newValue)
        {
            return false;
        }

        currentValue = newValue;
        Changed?.Invoke();
        return true;
    }

    private static bool TryMigrate(UserGlobalInfoData candidate, out string error)
    {
        error = null;

        if (candidate.schemaVersion > UserGlobalInfoData.CurrentSchemaVersion)
        {
            error =
                $"存档版本 {candidate.schemaVersion} 高于当前支持版本 " +
                $"{UserGlobalInfoData.CurrentSchemaVersion}。";
            return false;
        }

        if (candidate.schemaVersion < 0)
        {
            error = $"存档版本 {candidate.schemaVersion} 非法。";
            return false;
        }

        while (candidate.schemaVersion < UserGlobalInfoData.CurrentSchemaVersion)
        {
            switch (candidate.schemaVersion)
            {
                // 版本 0 视为首版发布前、不带版本号但字段结构与版本 1 相同的数据。
                case 0:
                    candidate.schemaVersion = 1;
                    break;

                // 版本 2 将玩家货币字段从 coinCount 更名为 goldBarCount。
                // 旧字段值已在 JSON 解析阶段读入 goldBarCount。
                case 1:
                    candidate.schemaVersion = 2;
                    break;

                // 版本 3 新增玩家设置，以及最小为 1 的已解锁关卡记录。
                // 反序列化使用默认候选对象，旧 JSON 缺少这些字段时会保留默认值。
                case 2:
                    candidate.schemaVersion = 3;
                    break;

                // 版本 4 新增工程师、种族和两个可选法术的稳定 ID。
                // 旧存档缺少这些字段时，候选对象保留空字符串默认值。
                case 3:
                    candidate.selectedEngineerId = NormalizeLoadoutId(candidate.selectedEngineerId);
                    candidate.selectedRaceId = NormalizeLoadoutId(candidate.selectedRaceId);
                    candidate.selectedSpellSlot1Id = NormalizeLoadoutId(candidate.selectedSpellSlot1Id);
                    candidate.selectedSpellSlot2Id = NormalizeLoadoutId(candidate.selectedSpellSlot2Id);
                    candidate.schemaVersion = 4;
                    break;

                // 版本 5 新增由选装按钮配置的种族大本营预制体 Key。
                // 旧存档缺少该字段时保留空字符串，避免未配置的位置意外生成大本营。
                case 4:
                    candidate.selectedRaceMainBasePrefabKey =
                        NormalizeLoadoutId(candidate.selectedRaceMainBasePrefabKey);
                    candidate.schemaVersion = 5;
                    break;

                // 版本 6：三个建筑等级改为“至少 1 级起步”，旧存档中的 0 统一抬到 1。
                case 5:
                    candidate.barracksLevel = Mathf.Max(1, candidate.barracksLevel);
                    candidate.darkBarracksLevel = Mathf.Max(1, candidate.darkBarracksLevel);
                    candidate.sentryTowerLevel = Mathf.Max(1, candidate.sentryTowerLevel);
                    candidate.schemaVersion = 6;
                    break;

                case 6:
                    candidate.ownedTroopIds = candidate.ownedTroopIds ?? new List<string>();
                    candidate.ownedEngineerIds = candidate.ownedEngineerIds ?? new List<string>();
                    candidate.ownedSpellIds = candidate.ownedSpellIds ?? new List<string>();
                    candidate.schemaVersion = 7;
                    break;

                case 7:
                    // Existing saves had unrestricted access to these exact weapons.
                    // Do not use SelectableIndices here: later releases may add new weapons.
                    candidate.ownedEngineerWeaponIndices ??= new List<int>();
                    foreach (int index in new[] { 1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 14, 15, 16 })
                        if (!candidate.ownedEngineerWeaponIndices.Contains(index))
                            candidate.ownedEngineerWeaponIndices.Add(index);
                    candidate.schemaVersion = 8;
                    break;


                case 8:
                    // These two were free through version 8; preserve access on upgrade.
                    candidate.ownedEngineerWeaponIndices ??= new List<int>();
                    foreach (int index in new[] { 2, 17 })
                        if (!candidate.ownedEngineerWeaponIndices.Contains(index))
                            candidate.ownedEngineerWeaponIndices.Add(index);
                    candidate.schemaVersion = 9;
                    break;

                // 后续提升 CurrentSchemaVersion 时，必须在这里补充逐版本迁移分支。
                default:
                    error = $"缺少从存档版本 {candidate.schemaVersion} 开始的迁移逻辑。";
                    return false;
            }
        }

        return true;
    }

    private static void RestoreAvailableRace(UserGlobalInfoData profile)
    {
        if (profile.rewardedVideoCompletedCount >= CatRaceVideoGoal ||
            !string.Equals(profile.selectedRaceId, "Cat", StringComparison.OrdinalIgnoreCase)) return;
        profile.selectedRaceId = "mouse_race_1";
        profile.selectedRaceMainBasePrefabKey = "Mouse Base1";
    }

    /// <summary>按加载规则校验并规范化传入的存档快照。</summary>
    public static bool TryValidateSave(UserGlobalInfoData candidate, out string error)
    {
        if (candidate == null)
        {
            error = "存档为空。";
            return false;
        }
        candidate.selectedEngineerId = NormalizeLoadoutId(candidate.selectedEngineerId);
        candidate.selectedRaceId = NormalizeLoadoutId(candidate.selectedRaceId);
        RestoreAvailableRace(candidate);
        candidate.selectedSpellSlot1Id = NormalizeLoadoutId(candidate.selectedSpellSlot1Id);
        candidate.selectedSpellSlot2Id = NormalizeLoadoutId(candidate.selectedSpellSlot2Id);
        candidate.selectedRaceMainBasePrefabKey =
            NormalizeLoadoutId(candidate.selectedRaceMainBasePrefabKey);
        candidate.ownedTroopIds = candidate.ownedTroopIds ?? new List<string>();
        candidate.ownedEngineerIds = candidate.ownedEngineerIds ?? new List<string>();
        candidate.ownedSpellIds = candidate.ownedSpellIds ?? new List<string>();
        RemoveRetiredSpells(candidate);

        if (candidate.defenseMagicLevel < 0)
        {
            error = "defenseMagicLevel 不能小于 0。";
            return false;
        }

        if (candidate.attackMagicLevel < 0)
        {
            error = "attackMagicLevel 不能小于 0。";
            return false;
        }

        if (candidate.barracksLevel < 1)
        {
            error = "barracksLevel 不能小于 1。";
            return false;
        }

        if (candidate.darkBarracksLevel < 1)
        {
            error = "darkBarracksLevel 不能小于 1。";
            return false;
        }

        if (candidate.sentryTowerLevel < 1)
        {
            error = "sentryTowerLevel 不能小于 1。";
            return false;
        }

        if (candidate.engineerWeaponLevel < 1)
        {
            error = "engineerWeaponLevel 不能小于 1。";
            return false;
        }

        if (candidate.diamondCount < 0)
        {
            error = "diamondCount 不能小于 0。";
            return false;
        }

        if (candidate.goldBarCount < 0)
        {
            error = "goldBarCount 不能小于 0。";
            return false;
        }

        if (candidate.unlockedStage < 1u)
        {
            error = "unlockedStage 不能小于 1。";
            return false;
        }

        if (float.IsNaN(candidate.volume) ||
            float.IsInfinity(candidate.volume) ||
            candidate.volume < 0f ||
            candidate.volume > 1f)
        {
            error = "volume 必须是 0 到 1 之间的有效数值。";
            return false;
        }

        if (!AreLoadoutIdsValid(
                candidate.selectedEngineerId,
                candidate.selectedRaceId,
                candidate.selectedSpellSlot1Id,
                candidate.selectedSpellSlot2Id,
                candidate.selectedRaceMainBasePrefabKey,
                out error))
            return false;

        RestoreAvailableEngineer(candidate);
        RestoreAvailableSpells(candidate);
        error = null;
        return true;
    }

    private void EnsureDataExists()
    {
        if (data == null)
        {
            data = new UserGlobalInfoData();
        }
    }

    private void NormalizeInspectorData()
    {
        if (data.schemaVersion < 3)
        {
            data.unlockedStage = 1u;
            data.volume = 1f;
            data.showDamage = true;
        }

        data.schemaVersion = UserGlobalInfoData.CurrentSchemaVersion;
        data.defenseMagicLevel = Mathf.Max(0, data.defenseMagicLevel);
        data.attackMagicLevel = Mathf.Max(0, data.attackMagicLevel);
        data.barracksLevel = Mathf.Max(1, data.barracksLevel);
        data.darkBarracksLevel = Mathf.Max(1, data.darkBarracksLevel);
        data.sentryTowerLevel = Mathf.Max(1, data.sentryTowerLevel);
        data.engineerWeaponLevel = Mathf.Max(1, data.engineerWeaponLevel);
        data.diamondCount = Mathf.Max(0, data.diamondCount);
        data.brassKeyCount = Mathf.Max(0, data.brassKeyCount);
        data.crystalKeyCount = Mathf.Max(0, data.crystalKeyCount);
        data.rewardedVideoCompletedCount = Mathf.Max(0, data.rewardedVideoCompletedCount);
        data.goldBarCount = Mathf.Max(0, data.goldBarCount);
        data.mineGoldPending = Math.Max(0, data.mineGoldPending);
        data.mineDiamondPending = Math.Max(0, data.mineDiamondPending);
        data.mineLastCollectUtc = Math.Max(0, data.mineLastCollectUtc);

        if (data.unlockedStage < 1u)
        {
            data.unlockedStage = 1u;
        }

        data.volume = float.IsNaN(data.volume) || float.IsInfinity(data.volume)
            ? 1f
            : Mathf.Clamp01(data.volume);

        data.selectedEngineerId = NormalizeLoadoutId(data.selectedEngineerId);
        data.selectedRaceId = NormalizeLoadoutId(data.selectedRaceId);
        RestoreAvailableRace(data);
        data.selectedSpellSlot1Id = NormalizeLoadoutId(data.selectedSpellSlot1Id);
        data.selectedSpellSlot2Id = NormalizeLoadoutId(data.selectedSpellSlot2Id);
        data.selectedRaceMainBasePrefabKey =
            NormalizeLoadoutId(data.selectedRaceMainBasePrefabKey);
        data.ownedTroopIds = data.ownedTroopIds ?? new List<string>();
        data.ownedEngineerIds = data.ownedEngineerIds ?? new List<string>();
        data.ownedSpellIds = data.ownedSpellIds ?? new List<string>();
        RestoreAvailableEngineer(data);
        RemoveRetiredSpells(data);
        RestoreAvailableSpells(data);
    }

    private static void RemoveRetiredSpells(UserGlobalInfoData save)
    {
        save.engineerWeaponIndex = EngineerWeaponEquipment.MigrateIndex(save.engineerWeaponIndex);
        var owned = save.ownedEngineerWeaponIndices;
        if (owned != null && (owned.Contains(12) || owned.Contains(13)))
        {
            owned.RemoveAll(index => index == 12 || index == 13);
            if (!owned.Contains(EngineerWeaponEquipment.MagicBackpackIndex)) owned.Add(EngineerWeaponEquipment.MagicBackpackIndex);
        }
        save.selectedSpellSlot3Id = NormalizeLoadoutId(save.selectedSpellSlot3Id);
        if (!IsLoadoutIdValid(save.selectedSpellSlot3Id) || IsRetiredSpell(save.selectedSpellSlot3Id) ||
            save.selectedSpellSlot3Id == save.selectedSpellSlot1Id || save.selectedSpellSlot3Id == save.selectedSpellSlot2Id)
            save.selectedSpellSlot3Id = string.Empty;
        if (IsRetiredSpell(save.selectedSpellSlot1Id)) save.selectedSpellSlot1Id = string.Empty;
        if (IsRetiredSpell(save.selectedSpellSlot2Id)) save.selectedSpellSlot2Id = string.Empty;
        save.ownedSpellIds.RemoveAll(IsRetiredSpell);
        MigrateNightmareBookEntry(save.bookOwnedIds);
        MigrateNightmareBookEntry(save.bookUnlockedIds);
        save.bookOwnedIds?.RemoveAll(IsRetiredSpellCard);
        save.bookUnlockedIds?.RemoveAll(IsRetiredSpellCard);
    }

    internal static bool IsRetiredSpell(string id) =>
        id == "ember_wheel" || id == "crystal_axe";

    private static void MigrateNightmareBookEntry(List<string> entries)
    {
        if (entries == null || entries.RemoveAll(id => id == "status.SuckBloodBuff") == 0) return;
        if (!entries.Contains("status.PhantomNightmareBuff")) entries.Add("status.PhantomNightmareBuff");
    }

    private static bool IsRetiredSpellCard(string id) =>
        id != null && id.StartsWith("spell.", StringComparison.Ordinal) && IsRetiredSpell(id.Substring(6));

    private static string NormalizeLoadoutId(string value) => (value ?? string.Empty).Trim();

    private static bool AreLoadoutIdsValid(
        string engineerId,
        string raceId,
        string spellSlot1Id,
        string spellSlot2Id,
        string raceMainBasePrefabKey,
        out string error)
    {
        if (!IsLoadoutIdValid(engineerId) ||
            !IsLoadoutIdValid(raceId) ||
            !IsLoadoutIdValid(spellSlot1Id) ||
            !IsLoadoutIdValid(spellSlot2Id) ||
            !IsLoadoutIdValid(raceMainBasePrefabKey))
        {
            error = $"出战选择 ID 和大本营预制体 Key 可以为空，但不得超过 {MaxLoadoutIdLength} 个字符。";
            return false;
        }

        error = null;
        return true;
    }

    private static bool IsLoadoutIdValid(string value)
    {
        return value != null && value.Length <= MaxLoadoutIdLength;
    }

    /// <summary>
    /// 仅用于读取版本 0/1 JSON 中已经废弃的金币字段。
    /// </summary>
    [Serializable]
    private sealed class LegacyCurrencyDataV1
    {
        public int coinCount = 0;
    }
    #endregion
}
