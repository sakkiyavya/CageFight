using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>完整观看激励广告后，增加玩家全局钻石。</summary>
[DisallowMultipleComponent]
public sealed class RewardedDiamondButton : MonoBehaviour, IPointerClickHandler
{
    [SerializeField, Tooltip("抖音后台的激励视频广告位 ID")]
    private string adUnitId;

    public void OnPointerClick(PointerEventData eventData)
    {
        ShopSecondaryDialogs.ConfirmCurrencyVideo(this, adUnitId, true, ShopGiftPackCatalog.VideoSupplyAmount(diamond: true));
    }
}
