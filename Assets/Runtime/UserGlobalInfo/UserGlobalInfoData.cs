using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 玩家全局信息的可序列化快照。
/// 该类型只描述 JSON 数据结构，不负责本地、网络或平台存储。
/// </summary>
[Serializable]
public sealed class UserGlobalInfoData
{
    public const int CurrentSchemaVersion = 9;
    public DailyRecruitmentState dailyRecruitment;

    [HideInInspector]
    public int schemaVersion = CurrentSchemaVersion;

    [Header("玩法信息")]
    [Min(0)] public int defenseMagicLevel;
    [Min(0)] public int attackMagicLevel;
    [Min(1), Tooltip("兵营等级（至少 1 级起步）")]
    public int barracksLevel = 1;
    [Min(1), Tooltip("黑暗兵营等级（至少 1 级起步）")]
    public int darkBarracksLevel = 1;
    [Min(1), Tooltip("哨塔等级（至少 1 级起步）")]
    public int sentryTowerLevel = 1;
    [Min(1)] public int engineerWeaponLevel = 1;
    [Min(0)] public int diamondCount;
    [Min(0)] public int brassKeyCount;
    [Min(0)] public int crystalKeyCount;
    [HideInInspector] public bool starterBrassKeyGranted;
    [Min(0)] public int rewardedVideoCompletedCount;
    public List<string> catStarterTroopIds = new List<string>();
    [FormerlySerializedAs("coinCount")]
    [Min(0)] public int goldBarCount;

    [Header("矿洞挂机收益")]
    [Tooltip("矿洞中已积累、待收获的金条（含小数零头）")]
    public double mineGoldPending;
    [Tooltip("矿洞中已积累、待收获的钻石（含小数零头）")]
    public double mineDiamondPending;
    [Tooltip("上次矿洞结算的 UTC 时间戳（Unix 秒；0 表示从未结算，首次进入时初始化）")]
    public long mineLastCollectUtc;

    [Min(1)] public uint unlockedStage = 1;

    [Header("玩家设置")]
    [Range(0f, 1f)] public float volume = 1f;
    public bool showDamage = true;

    [Header("出战选择（稳定 ID）")]
    public bool useEchoBell; // Legacy save field.
    public int engineerWeaponIndex;
    public string selectedEngineerId = string.Empty;
    public string selectedRaceId = string.Empty;
    public string selectedSpellSlot1Id = string.Empty;
    public string selectedSpellSlot2Id = string.Empty;
    public string selectedSpellSlot3Id = string.Empty;

    [Header("种族大本营（选装界面配置的预制体 Key）")]
    public string selectedRaceMainBasePrefabKey = string.Empty;

    [Header("图鉴解锁")]
    public List<string> bookUnlockedIds = new List<string>();

    [Header("图鉴拥有")]
    public List<string> bookOwnedIds = new List<string>();

    [Header("仓库拥有（定义稳定 ID）")]
    public List<string> ownedTroopIds = new List<string>();
    public List<string> ownedEngineerIds = new List<string>();
    public List<int> ownedEngineerWeaponIndices = new List<int>();
    public List<string> ownedSpellIds = new List<string>();
    public bool firstSpellGuideSeen;
    public int tutorialFlags;
    public int battleHintFlags;
    public string tutorialTroopId = string.Empty;
    public List<string> claimedGiftPackIds = new List<string>();
    [Serializable]
    public sealed class DailyGiftClaim
    {
        public string id;
        public int count;
    }
    public int dailyGiftDay;
    public List<DailyGiftClaim> dailyGiftClaims = new List<DailyGiftClaim>();
    // 北京时间 yyyyMMdd。旧存档缺失时默认为 0，两个入口各自限领。
    public int lastLoginRewardDay;
    public int lastSidebarRewardDay;

    [Header("通关奖励进度")]
    [Tooltip("已通关（已领取奖励）的普通模式关卡 ID 列表")]
    public List<int> clearedNormalStageIds = new List<int>();

    [Tooltip("已通关（已领取奖励）的大师模式关卡 ID 列表")]
    public List<int> clearedMasterStageIds = new List<int>();
}
