using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 训练面板的单个兵种槽位：显示兵种头像，训练条件未满足时整体暗淡并禁止点击。
/// 点击可用兵种时转发给所属面板开始训练。
/// </summary>
[DisallowMultipleComponent]
public sealed class TroopTrainingSlot : MonoBehaviour, IPointerClickHandler
{
    [SerializeField, Range(1, 3)] private int row = 1;
    [SerializeField] private Image icon;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField, Range(0f, 1f)] private float dimmedAlpha = .35f;
    [SerializeField, Range(0f, 1f)] private float trainingAlpha = .55f;

    /// <summary>未到兵营等级解锁的兵种头像颜色（80% 黑）。</summary>
    private static readonly Color LevelLockedColor = new Color(0.2f, 0.2f, 0.2f, 1f);

    private TroopTrainingPanel panel;
    private TroopDefinition troop;

    /// <summary>槽位所在排（1/2/3 对应一/二/三阶）。</summary>
    public int Row => row;
    public TroopDefinition Troop => troop;

    public void SetPanel(TroopTrainingPanel value) => panel = value;

    private void Awake()
    {
        if (icon) icon.preserveAspect = true;
    }

    /// <summary>刷新头像与可用状态；troop 为空时隐藏槽位。levelLocked = 未到兵营等级解锁（头像 80% 黑）。</summary>
    public void SetPresentation(TroopDefinition value, bool canTrain, bool isTraining, bool levelLocked)
    {
        troop = value;
        gameObject.SetActive(value != null);
        if (!value) return;

        Sprite sprite = ResourceManager.Instance
            ? ResourceManager.Instance.GetSprite(value.IconKey)
            : null;
        if (icon)
        {
            icon.sprite = sprite;
            icon.color = sprite ? (levelLocked ? LevelLockedColor : Color.white) : Color.clear;
        }

        if (canvasGroup)
        {
            canvasGroup.alpha = isTraining ? trainingAlpha : (canTrain ? 1f : dimmedAlpha);
            canvasGroup.interactable = canTrain;
            canvasGroup.blocksRaycasts = canTrain;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (panel && troop && FairyGuiBattleBridge.AllowsSlot(this))
        {
            UIClickFeedback.Play(this, transform, cue: ClickCue.Train);
            panel.SelectTroop(troop);
        }
    }
}
