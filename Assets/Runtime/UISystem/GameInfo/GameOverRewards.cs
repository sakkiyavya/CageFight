using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// GameOverCanvas 的结算奖励：
/// - 胜利时按关卡配置发放通关奖励：**普通模式与大师模式的数值分别来自关卡配置**
///   （普通默认是大师的一半，也可以在关卡里单独自定义；大师模式按「大师值 − 普通已领的部分」补发，
///   所以两种模式加起来正好等于大师值）；已通关的模式不再重复发放；
/// - Gold/Diamond 文本显示本次实际获得的资源数量；
/// - 完整观看激励视频后，补发一份本次结算奖励（合计两倍）。
/// </summary>
[DisallowMultipleComponent]
public sealed class GameOverRewards : MonoBehaviour, IPointerDownHandler,
    IPointerUpHandler, IPointerExitHandler
{
    [SerializeField, Tooltip("金条奖励文本（TMP）")]
    private TMP_Text goldText;

    [SerializeField, Tooltip("钻石奖励文本（TMP）")]
    private TMP_Text diamondText;

    [SerializeField, Tooltip("金条展示根节点（失败时隐藏）")]
    private GameObject goldRoot;

    [SerializeField, Tooltip("钻石展示根节点（失败时隐藏）")]
    private GameObject diamondRoot;

    [SerializeField, Tooltip("胜利翻倍广告位的场景覆盖，为空时使用 MenuData 的统一配置")]
    private string adUnitId;

    [SerializeField, Range(0.5f, 1f), Tooltip("按下时的缩放谷值（0.88 = 缩小到 88%），提供点按反馈")]
    private float pressedScale = 0.88f;

    private int _baseGold;          // 本次已发放的基础金条奖励。
    private int _baseDiamond;       // 本次已发放的基础钻石奖励。
    internal int BrassKeyReward { get; private set; }
    internal int CrystalKeyReward { get; private set; }
    internal bool FirstClearAlreadyClaimed { get; private set; }
    internal bool Doubled => _doubled;
    internal bool DoublePending => _adPending;
    private int _settlementVersion;
    private bool _doubled;
    private bool _showRewardPopup;
    private bool _adPending;
    private string _adRetryCaption;
    private string _doubleAdPlacement;
    private bool _rewardGranted;    // 本次结算是否已发放基础奖励（幂等）。
    private TMP_Text _legacyDoubleCaption;
    private Vector3 originalScale;
    private int pointerId;
    private bool pressing;
    private bool scaled;

    internal long GoldReward => (long)_baseGold * (_doubled ? 2 : 1);
    internal long DiamondReward => (long)_baseDiamond * (_doubled ? 2 : 1);
    internal string ChestKeyRewardLabel => BrassKeyReward > 0
        ? (CrystalKeyReward > 0 ? "木箱钥匙 +1    水晶钥匙 +1" : "木箱钥匙 +1")
        : (CrystalKeyReward > 0 ? "水晶钥匙 +1" : string.Empty);
    internal bool ShowDoubleOffer => !_doubled && (_baseGold > 0 || _baseDiamond > 0);
    internal bool CanRequestDouble => ShowDoubleOffer && !_adPending && !DouyinBattleRecorder.IsSharing
        && !string.IsNullOrEmpty(_doubleAdPlacement);
    internal string DoubleCaption => _doubled ? "奖励已翻倍"
        : string.IsNullOrEmpty(_doubleAdPlacement) ? "翻倍暂未开放"
        : _adPending ? "广告加载中…" : _adRetryCaption ?? "看广告翻倍";

    public void BeginSettlement(bool showRewardPopup = true)
    {
        _settlementVersion++;
        _showRewardPopup = showRewardPopup;
        _doubled = false;
        FirstClearAlreadyClaimed = false;
        _baseGold = 0;
        _baseDiamond = 0;
        BrassKeyReward = CrystalKeyReward = 0;
        _adPending = false;
        _adRetryCaption = null;
        _rewardGranted = false;
        _doubleAdPlacement = null;
        if (showRewardPopup && _legacyDoubleCaption == null)
            _legacyDoubleCaption = GetComponentInChildren<TMP_Text>(true);
        Refresh();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!pressing || eventData.pointerId != pointerId ||
            eventData.button != PointerEventData.InputButton.Left) return;

        RestoreScale();
        pressing = false;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!pressing || eventData.pointerId != pointerId) return;

        RestoreScale();
    }

    private void RestoreScale()
    {
        if (!scaled) return;
        transform.localScale = originalScale;
        scaled = false;
    }

    private void OnDisable()
    {
        if (pressing)
        {
            RestoreScale();
            pressing = false;
        }
    }

    /// <summary>按本局结果计算并发放奖励，刷新 Gold/Diamond 文本与各元素可见性。</summary>
    private void Refresh()
    {
        bool victory = GameOverManager.Instance != null && GameOverManager.Instance.IsVictory;
        if (!victory)
        {
            if (goldRoot != null) goldRoot.SetActive(false);
            if (diamondRoot != null) diamondRoot.SetActive(false);
            gameObject.SetActive(false);
            return;
        }

        GrantVictoryReward();
        if (_baseGold > 0 || _baseDiamond > 0) _doubleAdPlacement = ResolveDoubleAdPlacement();

        if (goldRoot != null) goldRoot.SetActive(_baseGold > 0);
        if (diamondRoot != null) diamondRoot.SetActive(_baseDiamond > 0);

        if (goldText != null) goldText.text = "+" + _baseGold;
        if (diamondText != null) diamondText.text = "+" + _baseDiamond;
        UpdateLegacyDoubleOffer();
    }

    /// <summary>
    /// 发放基础通关奖励（幂等）：
    /// · 普通模式：发关卡配置的「普通模式奖励」（默认 = 大师的一半，可在关卡里自定义）；
    /// · 大师模式：发「大师奖励 − 普通模式已领的部分」（普通没领过就是全额，不足 0 按 0）；
    /// 已通关的模式不再重复发放；奖励经受控入口写入 UserGlobalInfo。
    /// </summary>
    private void GrantVictoryReward()
    {
        if (_rewardGranted)
            return;
        _rewardGranted = true;
        if (LocalContentPreview.Active) return;

        UserGlobalInfo info = UserGlobalInfo.Instance;
        SceneFSM fsm = SceneFSM.Instance;
        StageConfig config = fsm != null ? fsm.CurrentStageConfig : null;
        if (info == null || config == null)
            return;

        bool master = GlobalRuleManager.IsMasterMode;
        bool normalCleared = info.IsStageCleared(config.stageId, false);
        bool masterCleared = info.IsStageCleared(config.stageId, true);
        // 必须在本局写入通关记录之前判断。大师首通仍可领取与普通模式的差额。
        FirstClearAlreadyClaimed = masterCleared || (!master && normalCleared);

        if (master)
        {
            if (!StageProgression.IsMasterUnlocked(info, config.stageId))
            {
                Debug.LogWarning($"[GameOverRewards] 普通模式第 {config.stageId} 关尚未通关，忽略非法的大师模式结算。", this);
                return;
            }

            if (!masterCleared)
            {
                // 大师难度：补发差额 —— 普通已领过就只补「大师值 − 普通实际发的量」，没领过就发全量。
                int paidGold = normalCleared ? config.NormalVictoryGoldBars : 0;
                int paidDiamond = normalCleared ? config.NormalVictoryDiamonds : 0;
                _baseGold = Mathf.Max(0, config.VictoryGoldBars - paidGold);
                _baseDiamond = Mathf.Max(0, config.VictoryDiamonds - paidDiamond);
                StageProgression.RecordVictory(info, config.stageId, true);
            }
        }
        else if (!normalCleared)
        {
            // 兼容旧存档：若历史上已记录大师通关但缺少普通通关，只补普通进度，不重复发奖励。
            if (!masterCleared)
            {
                _baseGold = config.NormalVictoryGoldBars;
                _baseDiamond = config.NormalVictoryDiamonds;
            }
            StageProgression.RecordVictory(info, config.stageId, false);
        }

        if (GameOverManager.Instance)
        {
            (BrassKeyReward, CrystalKeyReward) =
                GameOverManager.Instance.SettleVictoryChestKeys(info, config, master, master ? !masterCleared : !normalCleared);
        }
        ShopSecondaryDialogs.GrantCurrency(info, _baseGold, _baseDiamond, _showRewardPopup);
        if (_showRewardPopup && (BrassKeyReward > 0 || CrystalKeyReward > 0))
            ShopSecondaryDialogs.ItemReward(ChestKeyRewardLabel, null, icon =>
                icon.url = CrystalKeyReward > 0 ? "ui://cgshop01chmkey" : "ui://cgshop01chkey");
    }

    /// <summary>旧版结算按钮的点按反馈和广告入口。</summary>
    public void OnPointerDown(PointerEventData eventData)
    {
        if (!CanRequestDouble || eventData.button != PointerEventData.InputButton.Left || pressing)
            return;

        // 点按反馈：缩放回弹 + UI Click 音效（与结算面板其它按钮一致）。
        originalScale = transform.localScale;
        pointerId = eventData.pointerId;
        pressing = true;
        scaled = true;
        transform.localScale = originalScale * pressedScale;
        MenuClickFeedback.PlayUiClickSound(this);

        TryDouble();
    }

    private string ResolveDoubleAdPlacement()
    {
        string entryId = RewardedAdSettings.Current?.victoryAdUnitId;
        if (string.IsNullOrWhiteSpace(entryId))
            entryId = string.IsNullOrWhiteSpace(adUnitId)
                ? (FairyGuiMenuServices.Instance?.Data ?? Resources.Load<FairyGuiMenuData>("FairyGUI/MenuData"))?.victoryRewardAdUnitId
                : adUnitId;
        return RewardedAdSettings.Resolve(entryId);
    }

    internal void TryDouble()
    {
        if (!CanRequestDouble)
            return;
        string placement = _doubleAdPlacement;

        UserGlobalInfo info = UserGlobalInfo.Instance;
        if (info == null)
            return;

        var persistence = info.GetComponent<UserGlobalInfoPersistence>();
        if (persistence != null && !persistence.IsLoaded)
            return;

        _adPending = true;
        _adRetryCaption = null;
        RefreshDoubleOffer();

        int version = _settlementVersion;
        int goldBonus = _baseGold;
        int diamondBonus = _baseDiamond;
        bool showPopup = _showRewardPopup;
        DouyinRewardedVideoAd.ShowWithResult(placement.Trim(), completed =>
        {
            bool granted = completed && info != null && info == UserGlobalInfo.Instance;
            if (granted)
                ShopSecondaryDialogs.GrantCurrency(info, goldBonus, diamondBonus, showPopup);
            if (this == null || version != _settlementVersion)
                return;

            _adPending = false;
            _doubled = granted;
            _adRetryCaption = granted ? null : "广告重试";
            if (_baseGold > 0 && goldText != null) goldText.text = "+" + GoldReward;
            if (_baseDiamond > 0 && diamondText != null) diamondText.text = "+" + DiamondReward;
            RefreshDoubleOffer();
        });
    }

    private void RefreshDoubleOffer()
    {
        if (SceneFSM.Instance != null && SceneFSM.Instance.CurrentStateEnum == GameState.GameOver)
            UpdateLegacyDoubleOffer();
        BattleResultPresentation.RefreshRewards(this);
    }

    private void UpdateLegacyDoubleOffer()
    {
        if (_legacyDoubleCaption != null)
            _legacyDoubleCaption.text = DoubleCaption;
        gameObject.SetActive(_showRewardPopup && ShowDoubleOffer);
    }
}
