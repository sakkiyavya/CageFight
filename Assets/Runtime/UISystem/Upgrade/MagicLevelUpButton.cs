using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 升级面板 Magic 页的 UP 按钮（PWUP = 攻击魔法，GDUP = 防御魔法）：
/// 点击后消耗钻石把对应魔法等级 +1；钻石不足时弹出“钻石不足”提示。
/// 走 EventSystem（IPointerDownHandler），显示刷新由 UpgradePanelView 订阅 Changed 完成。
/// </summary>
public class MagicLevelUpButton : MonoBehaviour, IPointerDownHandler
{
    [SerializeField] private UpgradeMagicKind kind = UpgradeMagicKind.AttackMagic;

    public void OnPointerDown(PointerEventData eventData)
    {
        UserGlobalInfo info = UserGlobalInfo.Instance;
        if (info == null)
        {
            Debug.LogError("[MagicLevelUpButton] UserGlobalInfo 缺失。", this);
            return;
        }

        UpgradeLevelRules.ConfirmUpgrade(this, kind, success =>
        {
            if (success) return;
            CurrencyFeedbackAudio.PlayWrong();
            UpgradeNoticeText.Show("升级未完成");
        });
    }

    private void OnDisable() => ShopSecondaryDialogs.CloseOwnedBy(this);
}
