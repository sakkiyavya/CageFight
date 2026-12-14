using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>旧版侧边栏入口，和主菜单共用复访校验及每日领取记录。</summary>
[DisallowMultipleComponent]
public sealed class SidebarRevisitRewardButton : MonoBehaviour, IPointerClickHandler
{
    private DouyinSidebarRevisit _sidebar;

    private void Start()
    {
        _sidebar = DouyinSidebarRevisit.Instance;
        if (_sidebar != null)
            _sidebar.SidebarSupportChanged += RefreshVisibility;
        RefreshVisibility(_sidebar != null && _sidebar.IsSidebarSupported);
    }

    private void OnDestroy()
    {
        // 不在 OnDisable 退订：入口隐藏后仍需响应异步能力检测结果。
        if (_sidebar != null)
            _sidebar.SidebarSupportChanged -= RefreshVisibility;
    }

    private void RefreshVisibility(bool supported)
    {
#if UNITY_EDITOR
        // 编辑器保留入口用于布局检查，不模拟真实平台成功。
        gameObject.SetActive(true);
#else
        gameObject.SetActive(supported);
#endif
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        MenuClickFeedback.PlayUiClickSound(this);
        var user = UserGlobalInfo.Instance;
        if (!DailyRecruitment.Ready(user) || user.HasClaimedToday(UserGlobalInfo.DailyReward.Sidebar)) return;
        if (_sidebar != null && _sidebar.IsReturnedFromSidebar)
        {
            var config = Resources.Load<FairyGuiMenuData>("FairyGUI/MenuData");
            if (config && user.TryClaimDailyReward(UserGlobalInfo.DailyReward.Sidebar,
                    config.sidebarGoldReward, config.sidebarDiamondReward))
                ShopSecondaryDialogs.CurrencyReward(config.sidebarGoldReward, config.sidebarDiamondReward);
            return;
        }
#if UNITY_EDITOR
        Debug.Log("[Sidebar] 编辑器仅预览入口；请在抖音开发者工具或真机测试侧边栏跳转。", this);
#else
        if (_sidebar != null)
            _sidebar.NavigateToSidebarFromUserClick();
#endif
    }
}
