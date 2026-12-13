using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 局内全局规则图标组：仅在局内（FSM = Gameplay）显示，主菜单/选关不显示。
/// 图标行 = 已生效的英雄规则 + 本关规则 + 选关界面点亮的 Strengthen1/2，
/// 按槽位顺序向右侧依次排列延伸。
/// 点击图标弹出该规则的效果字幕（小半透明窗），再点任意区域（全屏透明关闭层）自动关闭。
/// 每帧对比局内状态、选中掩码与关卡规则签名，变化时刷新（整数比较，成本可忽略）。
/// </summary>
public class GlobalRuleIndicator : MonoBehaviour
{
    /// <summary>当前场景唯一的规则指示器（供图标点击脚本回调）。</summary>
    public static GlobalRuleIndicator Instance { get; private set; }

    [Serializable]
    internal sealed class DisplayEntry
    {
        public string id;
        public GlobalRuleCategory category;
        public Sprite icon;
        public string description;
        public bool isHero => category == GlobalRuleCategory.Hero;
    }

    [SerializeField, Tooltip("图标槽（顺序 = 从左到右的排列顺序）")]
    private Image[] icons = new Image[0];

    [SerializeField, Tooltip("Strengthen1（金币强化）图标：与选关按钮同素材")]
    private Sprite strengthen1Icon;

    [SerializeField, Tooltip("Strengthen2（建筑等级强化）图标：与选关按钮同素材")]
    private Sprite strengthen2Icon;

    [SerializeField, Tooltip("效果字幕弹窗（小半透明面板，含 TMP 文本）")]
    private GameObject popupRoot;

    [SerializeField, Tooltip("效果字幕文本（TMP）")]
    private TMP_Text popupText;

    [SerializeField, Tooltip("全屏透明点击关闭层：弹出字幕时启用，点击任意区域关闭")]
    private GameObject clickCatcher;

    private readonly List<DisplayEntry> _entries = new List<DisplayEntry>();
    internal IReadOnlyList<DisplayEntry> Entries => _entries;
    private int _shownMask = -1;
    private bool _shownInGame;
    private int _shownRulesSignature = -1;

    /// <summary>效果字幕当前是否弹出。</summary>
    public bool IsPopupOpen => popupRoot != null && popupRoot.activeSelf;

    private void Awake()
    {
        Instance = this;

        // 关闭层只负责“点击任意区域关闭”。
        GlobalRuleIconClick catcher = clickCatcher != null
            ? clickCatcher.GetComponent<GlobalRuleIconClick>()
            : null;
        catcher?.Setup(this, null);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnEnable()
    {
        _shownMask = -1;
        _shownRulesSignature = -1;
    }

    private void Update() => SyncEntries();

    internal void SyncEntries()
    {
        SceneFSM fsm = SceneFSM.Instance;
        bool inGame = fsm != null && fsm.CurrentStateEnum == GameState.Gameplay;
        int mask = GlobalRuleManager.SelectedMask;
        int signature = GlobalRuleManager.Revision;

        if (inGame == _shownInGame && mask == _shownMask && signature == _shownRulesSignature)
            return;

        _shownInGame = inGame;
        _shownMask = mask;
        _shownRulesSignature = signature;
        Refresh(inGame);
    }

    /// <summary>按局内状态刷新图标行与字幕弹窗。</summary>
    public void Refresh(bool inGame)
    {
        BuildEntries();

        if (inGame)
        {
            // 状态变化才走到这里（Update 门控），打印一行便于定位图标缺失问题。
            var names = new System.Text.StringBuilder();
            for (int i = 0; i < _entries.Count; i++)
            {
                if (i > 0)
                    names.Append("、");
                names.Append(_entries[i].description.Split('\n')[0]);
            }
            Debug.Log($"[GlobalRuleIndicator] 刷新图标行：共 {_entries.Count} 条（{names}）。", this);
        }

        for (int i = 0; i < icons.Length; i++)
        {
            Image slot = icons[i];
            if (slot == null)
            {
                Debug.LogWarning($"[GlobalRuleIndicator] 图标槽 {i} 未配置 Image，已跳过。", this);
                continue;
            }

            bool show = inGame && i < _entries.Count;
            slot.gameObject.SetActive(show);
            if (!show)
                continue;

            DisplayEntry entry = _entries[i];
            slot.sprite = entry.icon;

            GlobalRuleIconClick click = slot.GetComponent<GlobalRuleIconClick>();
            click?.Setup(this, entry.description);
        }

        // 离开局内时收起字幕（并停用关闭层）。
        if (!inGame)
            ClosePopup();
    }

    /// <summary>弹出该规则的效果字幕（小半透明窗 + 全屏点击关闭层）。</summary>
    public void ShowPopup(string description)
    {
        if (popupRoot == null)
            return;

        if (popupText != null)
            popupText.text = string.IsNullOrEmpty(description) ? string.Empty : description;

        popupRoot.SetActive(true);
        if (clickCatcher != null)
            clickCatcher.SetActive(true);
    }

    /// <summary>关闭效果字幕（同时停用全屏点击关闭层）。</summary>
    public void ClosePopup()
    {
        if (popupRoot != null)
            popupRoot.SetActive(false);

        if (clickCatcher != null)
            clickCatcher.SetActive(false);
    }

    /// <summary>英雄规则优先占用可见槽位，其余规则保留原本顺序。</summary>
    private void BuildEntries()
    {
        _entries.Clear();

        foreach (var rule in GlobalRuleManager.ActiveRules)
            if (rule && rule.Category == GlobalRuleCategory.Hero) AddRuleEntry(rule);
        foreach (var rule in GlobalRuleManager.ActiveRules)
            if (rule && rule.Category != GlobalRuleCategory.Hero) AddRuleEntry(rule);

        if (strengthen1Icon && GlobalRuleManager.IsEnabled(GlobalRuleId.Strengthen1))
        {
            _entries.Add(new DisplayEntry
            {
                id = "strengthen1", category = GlobalRuleCategory.Friendly,
                icon = strengthen1Icon,
                description = "【友好】金币强化\n" + GlobalRuleManager.Strengthen1Description
            });
        }

        if (strengthen2Icon && GlobalRuleManager.IsEnabled(GlobalRuleId.Strengthen2))
        {
            _entries.Add(new DisplayEntry
            {
                id = "strengthen2", category = GlobalRuleCategory.Friendly,
                icon = strengthen2Icon,
                description = "【友好】建筑等级强化\n" + GlobalRuleManager.Strengthen2Description
            });
        }
    }

    /// <summary>把一条规则定义转成图标行条目（图标未拖入时只告警不显示）。</summary>
    private void AddRuleEntry(GlobalRuleDefinition rule)
    {
        if (rule == null)
            return;

        bool isHero = rule.Category == GlobalRuleCategory.Hero;
        Sprite icon = rule.Icon;
        if (!icon && isHero) icon = BookProgress.FindHeroEntry(ruleId: rule.RuleId)?.ResolveHeroAvatar();
        if (!icon)
        {
            Debug.LogWarning($"[GlobalRuleIndicator] 全局规则 '{rule.DisplayName}' 未拖入渲染图，局内不显示图标。", this);
            return;
        }

        _entries.Add(new DisplayEntry
        {
            icon = icon,
            id = rule.RuleId, category = rule.Category,
            description = string.IsNullOrEmpty(rule.DisplayName)
                ? rule.Description
                : RuleTitle(rule) + "\n" + rule.Description
        });
    }

    private static string RuleTitle(GlobalRuleDefinition rule)
    {
        string category;
        switch (rule.Category)
        {
            case GlobalRuleCategory.Friendly: category = "友好"; break;
            case GlobalRuleCategory.Negative: category = "负面"; break;
            case GlobalRuleCategory.Hero: category = "英雄"; break;
            default: category = "中立"; break;
        }
        return $"【{category}】{rule.DisplayName}";
    }
}
