using UnityEngine;

public enum BattleDefeatReason
{
    None,
    AttackTimedOut,
    FriendlyMainBaseDestroyed
}

/// <summary>
/// 统一接收局内结束信号，并切换到游戏结算流程。
/// </summary>
[DisallowMultipleComponent]
public sealed class GameOverManager : MonoBehaviour
{
    public static GameOverManager Instance { get; private set; }

    /// <summary>本局是否已经触发结束，避免重复切换流程。</summary>
    public bool IsGameOver { get; private set; }

    /// <summary>本局结束时玩家是否获胜。</summary>
    public bool IsVictory { get; private set; }
    public BattleDefeatReason DefeatReason { get; private set; }
    internal BuildingHealth DefeatFocus { get; private set; }
    private bool chestKeysSettled;
    private (int brass, int crystal) chestKeyAwards;

    /// <summary>每关每个难度首胜只抽一次木钥匙；Boss 首胜额外发一把水晶钥匙。</summary>
    internal (int brass, int crystal) SettleVictoryChestKeys(UserGlobalInfo info, StageConfig stage,
        bool master, bool firstInMode)
    {
        if (!IsGameOver || !IsVictory || !info || !stage || LocalContentPreview.Active ||
            !StageProgression.IsPlayableStage(stage.stageId) || StageProgression.IsLocalTestStage(stage.stageId) ||
            (master && !StageProgression.IsMasterUnlocked(info, stage.stageId))) return default;
        if (chestKeysSettled) return chestKeyAwards;
        chestKeysSettled = true;
        chestKeyAwards = info.GrantVictoryChestKeys(
            firstInMode && UnityEngine.Random.Range(0, master ? 3 : 4) == 0,
            firstInMode && stage.stageType == UserGlobalInfo.StageType.Boss);
        return chestKeyAwards;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            BattleResultPresentation.Close();
            Instance = null;
        }
    }

    /// <summary>
    /// 标记本局胜负并进入结算流程。
    /// </summary>
    public void TriggerGameOver(bool isVictory)
    {
        if (isVictory) Finish(true, BattleDefeatReason.None);
    }

    internal void TriggerDefeat(BattleDefeatReason reason, BuildingHealth focus)
    {
        if (reason == BattleDefeatReason.AttackTimedOut || reason == BattleDefeatReason.FriendlyMainBaseDestroyed)
            Finish(false, reason, focus);
    }

    private void Finish(bool victory, BattleDefeatReason reason, BuildingHealth focus = null)
    {
        if (IsGameOver) return;

        IsGameOver = true;
        IsVictory = victory;
        DefeatReason = reason;
        DefeatFocus = focus;
        if (SceneFSM.Instance != null)
            SceneFSM.Instance.LoadState(GameState.GameOver);
    }

    /// <summary>
    /// 新一局开始时清除上一局的结算状态。
    /// </summary>
    public void ResetGameOverState()
    {
        IsGameOver = false;
        IsVictory = false;
        DefeatReason = BattleDefeatReason.None;
        DefeatFocus = null;
        chestKeysSettled = false;
        chestKeyAwards = default;
    }
}
