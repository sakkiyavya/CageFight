using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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

    BattleRecordingShare fallbackRecording;
    RectTransform fallbackFrame;
    Canvas fallbackCanvas;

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

        OpenFallbackShare(victory ? nextButton : tryAgainButton);
        yield return null;
    }

    // The legacy canvas has its own raycaster. Keep its new action in the free upper
    // left corner, clear of the reward, double, back and restart targets at the bottom.
    void OpenFallbackShare(GameObject action)
    {
        long id = DouyinBattleRecorder.CurrentId;
        if (id == 0) return;
        fallbackCanvas = action ? action.GetComponentInParent<Canvas>() : null;
        if (!fallbackCanvas)
        {
            DouyinBattleRecorder.Release(id);
            return;
        }

        fallbackRecording = new BattleRecordingShare(id);
        fallbackFrame = new GameObject("RecordingSafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
        fallbackFrame.SetParent(fallbackCanvas.transform, false);
        fallbackFrame.sizeDelta = new Vector2(1920, 824);

        var button = new GameObject("ShareBattleRecording", typeof(RectTransform), typeof(RawImage), typeof(Button));
        button.layer = action.layer;
        var plate = button.GetComponent<RawImage>();
        plate.rectTransform.SetParent(fallbackFrame, false);
        plate.rectTransform.anchoredPosition = new Vector2(-704, 305);
        plate.rectTransform.sizeDelta = new Vector2(380, 96);
        plate.texture = Resources.Load<Texture2D>("FairyGUI/Victory/ActionPlate");
        plate.color = plate.texture ? new Color(.78f, .86f, 1f) : new Color(.23f, .14f, .09f);
        var fallbackShare = button.GetComponent<Button>();
        fallbackShare.targetGraphic = plate;
        fallbackShare.onClick.AddListener(() =>
        {
            if (!ShopSecondaryDialogs.IsOpen && SceneFSM.Instance && !SceneFSM.Instance.IsTransitioning)
                fallbackRecording?.Share();
        });

        var label = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.gameObject.layer = action.layer;
        label.rectTransform.SetParent(plate.rectTransform, false);
        label.rectTransform.sizeDelta = new Vector2(340, 80);
        label.raycastTarget = false;
        var font = FairyGuiMenuServices.Ensure().Data?.fontAsset;
        if (font) label.font = font;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(1f, .92f, .74f);
        label.enableAutoSizing = true;
        label.fontSizeMin = 24;
        label.fontSizeMax = 40;
        fallbackRecording.Watch(() =>
        {
            if (!fallbackShare) return;
            button.SetActive(fallbackRecording.Visible);
            label.text = fallbackRecording.Caption;
            fallbackShare.interactable = fallbackRecording.Enabled;
        });
    }

    void LateUpdate()
    {
        if (fallbackRecording == null || !fallbackFrame) return;
        bool visible = !ShopSecondaryDialogs.IsOpen;
        if (fallbackFrame.gameObject.activeSelf != visible) fallbackFrame.gameObject.SetActive(visible);
        FairyGuiViewport.FitCanvasPanel(fallbackFrame, fallbackCanvas, true);
    }

    void CloseFallbackShare()
    {
        fallbackRecording?.Dispose();
        fallbackRecording = null;
        if (fallbackFrame) Destroy(fallbackFrame.gameObject);
        fallbackFrame = null;
        fallbackCanvas = null;
    }

    void OnDestroy() => CloseFallbackShare();

    /// <summary>
    /// 退出结算流程，并预留释放本局资源的逻辑。
    /// </summary>
    /// <returns>结算状态的退出协程。</returns>
    public override IEnumerator Exit()
    {
        CloseFallbackShare();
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
