using System.Collections;
using UnityEngine;

/// <summary>
/// 结束结算状态。
/// 胜负演出共用结算层，未创建演出时回退到 GameOverCanvas。
/// </summary>
public class GameOverState : SceneStateBase
{
    [SerializeField, Tooltip("胜利时显示的下一关按钮")]
    private GameObject nextButton;

    [SerializeField, Tooltip("失败时显示的重试按钮")]
    private GameObject tryAgainButton;

    #region 生命周期与回调
    /// <summary>
    /// 进入结算流程：按 GameOverManager 记录的胜负结果显示对应按钮。
    /// </summary>
    /// <returns>结算状态的进入协程。</returns>
    public override IEnumerator Enter()
    {
        if (BattleResultPresentation.IsOpen)
            yield return OnEnter();
        else
            yield return base.Enter();
    }

    protected override IEnumerator OnEnter()
    {
        bool useResultView = BattleResultPresentation.IsOpen;
        var info = UserGlobalInfo.Instance;
        int stageId = CurrentStageConfig ? CurrentStageConfig.stageId : 0;
        bool victory = GameOverManager.Instance != null && GameOverManager.Instance.IsVictory;
        bool firstStageOneClear = victory && info && stageId == 1 &&
            !GlobalRuleManager.IsMasterMode && !LocalContentPreview.Active && !info.IsStageCleared(stageId, false);

        GameOverRewards resultRewards = null;
        var settled = new System.Collections.Generic.HashSet<GameOverRewards>();
        foreach (var module in StateModules)
        {
            if (module == null) continue;
            foreach (var rewards in module.GetComponentsInChildren<GameOverRewards>(true))
            {
                if (!settled.Add(rewards)) continue;
                rewards.BeginSettlement(showRewardPopup: !useResultView && !firstStageOneClear);
                if (resultRewards == null || rewards.GoldReward > 0 || rewards.DiamondReward > 0 ||
                    ((resultRewards.GoldReward == 0 && resultRewards.DiamondReward == 0) &&
                    (rewards.BrassKeyReward > 0 || rewards.CrystalKeyReward > 0)))
                    resultRewards = rewards;
            }
        }

        bool recordedFirstClear = firstStageOneClear && info == UserGlobalInfo.Instance && info.IsStageCleared(stageId, false);
        if (recordedFirstClear && SceneFSM.Instance is SceneFSM fsm)
        {
            FairyGuiMenuBridge.QueueFirstClearSpellGuide(fsm, resultRewards);
            fsm.LoadState(GameState.Menu);
            yield break;
        }

        if (useResultView)
        {
            BattleResultPresentation.ShowSettlement(resultRewards);
            yield break;
        }

        if (nextButton != null)
            nextButton.SetActive(victory);
        if (tryAgainButton != null)
            tryAgainButton.SetActive(!victory);

        yield return null;
    }

    /// <summary>
    /// 退出结算流程，并预留释放本局资源的逻辑。
    /// </summary>
    /// <returns>结算状态的退出协程。</returns>
    public override IEnumerator Exit()
    {
        if (BattleResultPresentation.IsOpen)
        {
            BattleResultPresentation.Close();
            yield return null;
        }
        else
            yield return base.Exit();
    }
    #endregion
}
