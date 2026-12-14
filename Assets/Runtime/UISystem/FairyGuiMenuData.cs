using System;
using UnityEngine;

/// <summary>Menu configuration assets. No scene UI object references are permitted here.</summary>
public sealed class FairyGuiMenuData : ScriptableObject
{
    public BookCatalog bookCatalog;
    public TMPro.TMP_FontAsset fontAsset;
    public Sprite dialogueBubble;
    public string goldAdUnitId, diamondAdUnitId;
    [Tooltip("抖音小游戏胜利结算的激励视频广告位 ID")]
    public string victoryRewardAdUnitId;
    public int goldAdReward => ShopGiftPackCatalog.VideoSupplyAmount(diamond: false);
    public int diamondAdReward => ShopGiftPackCatalog.VideoSupplyAmount(diamond: true);
    public int loginGoldReward = 30, loginDiamondReward = 30;
    public int sidebarGoldReward = 30, sidebarDiamondReward = 60;
    public RaceBase[] raceBases = Array.Empty<RaceBase>();
    public Sprite[] mineRatFrames = Array.Empty<Sprite>();
    public float mineRatFrameDuration = 1f / 12f;
    public Vector2 mineRatPosition = new Vector2(904,367);
    public Vector2 mineRatSize = new Vector2(183.76f,179.31f);
    public Sprite[] bookStarIcons=Array.Empty<Sprite>();
    public BookRaceIcon[] bookRaceIcons=Array.Empty<BookRaceIcon>();
    [Serializable]
    public sealed class BookRaceIcon
    {
        public string id;
        public Sprite sprite;
        [ResourceKey(typeof(Sprite))] public string spriteKey;
    }
    public float avatarPopDuration=.35f, avatarHoldDelay=.15f, lineDuration=1.8f,
        riseDistance=60, fadeStart=.55f, lineInterval=.25f;
    [Serializable] public sealed class RaceBase { public string id, prefabKey; }
    public string RaceBaseKey(string id)
    {
        foreach(var item in raceBases) if(item.id==id)return item.prefabKey;
        return string.Empty;
    }
}
