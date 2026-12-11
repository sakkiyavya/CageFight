using System;
using System.Collections.Generic;
using UnityEngine;

public enum BookCardKind { Unit, Buff, Spell, Engineer }

/// <summary>
/// 图鉴单条目：一个角色在图鉴格子（Example）与 Card 上展示所需的全部数据。
/// 在 BookCatalog.asset 的 Inspector 里填写。
/// </summary>
[Serializable]
public sealed class BookEntry
{
    [Tooltip("稳定 ID（唯一，解锁记录用）")]
    public string id = string.Empty;
    public BookCardKind cardKind;
    [Tooltip("敌方立体书的演出，对应 FairyGUI 舞台控制器和同名时间轴。")]
    public string enemyPerformance;
    public string theatreCaption;
    public string Bookmark
    {
        get
        {
            switch (cardKind)
            {
                case BookCardKind.Spell: return "magic";
                case BookCardKind.Buff: return "buff";
                case BookCardKind.Engineer: return "engineer";
                default: return categoryId;
            }
        }
    }
    [TextArea(3, 8)] public string detailText = string.Empty;
    [Tooltip("Buff 在战斗单位身上的效果图")] public Sprite statusPreview;
    public bool IsReferenceCard => cardKind != BookCardKind.Unit;
    public string UpperHeading => id == "status.building_damage_rule" ? "承伤倍率" : cardKind == BookCardKind.Buff ? "buff效果" : "数据";
    public string LowerHeading => id == "status.building_damage_rule" ? "规则说明" : cardKind == BookCardKind.Buff ? "备注" : cardKind == BookCardKind.Spell ? "效果描述" : "描述";
    [Tooltip("角色显示名")]
    public string displayName = string.Empty;
    [Tooltip("所属派系（对应 BookCatalog.categories 里的页签 ID）")]
    public string categoryId = string.Empty;
    [Tooltip("Card 种族图标（对应 Card 上 Race 子对象名，如 mouse/cat/chicken/goat/insect/rabbit/dog）")]
    public string raceId = string.Empty;
#if UNITY_EDITOR
    [Tooltip("图鉴格子头像（编辑器预览用，出包自动剔除，不占首包）")]
    public Sprite avatarSprite;

    [Tooltip("Card 立绘（编辑器预览用，出包自动剔除，不占首包）")]
    public Sprite roleSprite;
#endif

    [Tooltip("图鉴格子头像资源键（SpriteRegistry 键，运行时经框架加载；编辑器下留空则用拖拽预览图）")]
    public string avatarSpriteKey = string.Empty;

    [Tooltip("Card 立绘资源键（SpriteRegistry 键，运行时经框架加载）")]
    public string roleSpriteKey = string.Empty;
    [Tooltip("星级 1-7：Card 上点亮前 N 颗星")]
    [Range(1, 7)]
    public int star = 1;
    [Tooltip("对应单位预制体键：关卡内遇见该单位，或从任意途径获得该单位（商店/礼包/兵营训练等），即解锁（可空）")]
    public string prefabKey = string.Empty;
    [Tooltip("英雄的招募 ID。配置后，图鉴拥有状态使用存档中的英雄招募记录。")]
    public string heroTroopId = string.Empty;
    [Tooltip("无出战预制体的英雄可使用其规则画像。")]
    public GlobalRuleDefinition heroRule;
    [Tooltip("不在场英雄的图鉴特写；立体书沿用英雄规则的全身立绘。")] public Sprite heroPortrait;

    [Header("Card 数值文本（填什么显示什么）")]
    public string repelText = string.Empty;
    public string quantityText = string.Empty;
    public string scopeText = string.Empty;
    public string timeText = string.Empty;
    public string weightText = string.Empty;
    public string coinText = string.Empty;
    [Tooltip("由当前正式预制体读取的白板伤害，-1 表示此条目没有战斗单位。")]
    public int normalDamage = -1;
    [Tooltip("普通伤害的自定义显示名称（例如自爆兵种显示“爆炸伤害”）。")]
    public string normalDamageLabel;
    public int engineeringDamage;
    public bool buildingTrait;
    [Tooltip("卡牌简介只展示机制，不追加伤害和承伤数值。")] public bool mechanicsOnly;

    public string UnitDescription
    {
        get
        {
            if (cardKind != BookCardKind.Unit || mechanicsOnly || normalDamage < 0) return explainText;
            string type = buildingTrait ? "建筑承伤\n普通50% / 工程100%" : "兵种承伤\n普通100% / 工程0%";
            bool hasCustomLabel = !string.IsNullOrWhiteSpace(normalDamageLabel);
            string damageLine = $"{(hasCustomLabel ? normalDamageLabel : "普攻")} {normalDamage}";
            if (!hasCustomLabel || engineeringDamage > 0) damageLine += $" / 工程伤害 {engineeringDamage}";
            return $"{damageLine}\n{type}\n\n{explainText}";
        }
    }

    [Header("Card 简介")]
    [TextArea(3, 8)]
    public string explainText = string.Empty;

    public bool IsHeroEntry => heroRule || heroPortrait || !string.IsNullOrEmpty(heroTroopId);

    /// <summary>The sprite explicitly picked for the book slot, not the theatre figure.</summary>
#if UNITY_EDITOR
    public Sprite ConfiguredEditorAvatar => avatarSprite;
#else
    public Sprite ConfiguredEditorAvatar => null;
#endif

    public Sprite AvatarEditorFallback => ConfiguredEditorAvatar ? ConfiguredEditorAvatar :
        heroPortrait ? heroPortrait : heroRule ? heroRule.Icon : null;

    internal Sprite ResolveHeroAvatar()
    {
        if (ConfiguredEditorAvatar) return ConfiguredEditorAvatar;
        var resources = ResourceManager.Instance;
        var portrait = resources ? resources.GetSprite(avatarSpriteKey) : null;
        return portrait ? portrait : AvatarEditorFallback;
    }

    /// <summary>使用编辑器预览立绘，或在构建中使用不在场英雄的规则画像。</summary>
#if UNITY_EDITOR
    public Sprite RoleEditorFallback => roleSprite ? roleSprite : heroRule ? heroRule.Icon : null;
#else
    public Sprite RoleEditorFallback => heroRule ? heroRule.Icon : null;
#endif
}

/// <summary>
/// 图鉴目录资产：派系页签顺序、Card 种族选项与全部条目。
/// 在 Inspector 里点“+ 新增条目”逐条填写。
/// </summary>
[CreateAssetMenu(fileName = "BookCatalog", menuName = "Book/Catalog")]
public sealed class BookCatalog : ScriptableObject
{
    [Tooltip("派系页签 ID 顺序（与场景里页签按钮一一对应，可增删）")]
    public List<string> categories = new List<string> { "magic", "buff", "en", "engineer", "mouse", "cat", "chicken", "goat", "summon" };

    [Tooltip("Card 种族图标选项（与 Card 上 Race 子对象名一一对应）")]
    public List<string> raceOptions = new List<string> { "mouse", "cat", "chicken", "goat", "insect", "rabbit", "dog" };

    [SerializeField] private List<BookEntry> entries = new List<BookEntry>();

    public IReadOnlyList<BookEntry> Entries => entries;

    /// <summary>按派系 ID 取出全部条目（页签切换用）。</summary>
    public List<BookEntry> GetEntriesByCategory(string categoryId)
    {
        var result = new List<BookEntry>();
        if (string.IsNullOrEmpty(categoryId))
            return result;

        for (int i = 0; i < entries.Count; i++)
        {
            BookEntry entry = entries[i];
            if (entry != null && entry.Bookmark == categoryId)
                result.Add(entry);
        }
        return result;
    }

    public string GetEngineerDescription(string engineerId)
    {
        string entryId = "engineer." + engineerId;
        foreach (BookEntry entry in entries)
            if (entry != null && entry.cardKind == BookCardKind.Engineer && entry.id == entryId)
                return entry.explainText;
        return string.Empty;
    }

    public BookEntry GetSpellEntry(string spellId)
    {
        if (string.IsNullOrEmpty(spellId))
            return null;
        string entryId = "spell." + spellId;
        foreach (BookEntry entry in entries)
            if (entry != null && entry.cardKind == BookCardKind.Spell && entry.id == entryId)
                return entry;
        return null;
    }

    /// <summary>按单位预制体键取条目（“遇见”解锁判定用）。</summary>
    public BookEntry GetEntryByPrefabKey(string prefabKey)
    {
        if (string.IsNullOrEmpty(prefabKey))
            return null;

        for (int i = 0; i < entries.Count; i++)
        {
            BookEntry entry = entries[i];
            if (entry != null && entry.prefabKey == prefabKey)
                return entry;
        }
        return null;
    }
}

/// <summary>
/// 图鉴解锁进度服务（静态）。
/// 解锁规则：关卡内遇见该兵种（按 prefabKey 标记）或从任意途径获得该兵种
/// （兵营训练产出、商店购买、礼包发放等，获得即视为拥有），任一满足即解锁，
/// 并把结果持久化到 UserGlobalInfo。解锁与兵营等级等成长需求无关。
/// 拥有状态独立记录：已解锁但尚未拥有的条目，图鉴头像显示为灰白色。
/// </summary>
public static class BookProgress
{
    private static BookCatalog _catalog;
    private static readonly HashSet<string> _unlockedPrefabKeys = new HashSet<string>();
    private static readonly HashSet<string> _ownedPrefabKeys = new HashSet<string>();

    public static void RegisterCatalog(BookCatalog catalog)
    {
        if (catalog != null)
            _catalog = catalog;
    }

    internal static BookEntry FindHeroEntry(string troopId = null, string ruleId = null)
    {
        if (!_catalog) return null;
        foreach (var entry in _catalog.Entries)
        {
            if (entry == null) continue;
            if (!string.IsNullOrEmpty(troopId) && entry.heroTroopId == troopId) return entry;
            if (!string.IsNullOrEmpty(ruleId) && entry.heroRule && entry.heroRule.RuleId == ruleId) return entry;
        }
        return null;
    }

    /// <summary>标记“遇见”：关卡实例化出该预制体键时调用（仅解锁，不视为拥有）。</summary>
    public static void MarkEncountered(string prefabKey)
    {
        UnlockByPrefabKey(prefabKey);
    }

    /// <summary>
    /// 标记“获得/拥有”：玩家从任意途径获得该兵种时调用
    /// （兵营训练产出、商店购买、礼包发放等）：解锁图鉴并记为“已拥有”。
    /// </summary>
    public static void MarkOwned(string prefabKey)
    {
        if (string.IsNullOrEmpty(prefabKey))
            return;

        _ownedPrefabKeys.Add(prefabKey);

        if (_catalog != null)
        {
            BookEntry entry = _catalog.GetEntryByPrefabKey(prefabKey);
            if (entry != null)
            {
                PersistOwned(entry.id);
            }
        }

        UnlockByPrefabKey(prefabKey);
    }

    /// <summary>按预制体键解锁对应图鉴条目并持久化（幂等）。</summary>
    private static void UnlockByPrefabKey(string prefabKey)
    {
        if (string.IsNullOrEmpty(prefabKey) || _unlockedPrefabKeys.Contains(prefabKey))
            return;

        _unlockedPrefabKeys.Add(prefabKey);

        if (_catalog != null)
        {
            BookEntry entry = _catalog.GetEntryByPrefabKey(prefabKey);
            if (entry != null)
                PersistUnlock(entry.id);
        }
    }

    /// <summary>条目是否已解锁（遇见 或 获得该兵种；评估到解锁时结果已持久化）。</summary>
    public static bool IsUnlocked(BookEntry entry)
    {
        if (entry == null || string.IsNullOrEmpty(entry.id))
            return false;

        if (entry.IsReferenceCard || LocalContentPreview.Active) return true;
        if (UserGlobalInfo.Instance != null && UserGlobalInfo.Instance.IsBookEntryUnlocked(entry.id))
            return true;

        if ((!string.IsNullOrEmpty(entry.heroTroopId) || entry.raceId == "cat") && IsOwned(entry)) return true;

        if (!string.IsNullOrEmpty(entry.prefabKey) && _unlockedPrefabKeys.Contains(entry.prefabKey))
            return PersistUnlock(entry.id);

        return false;
    }

    /// <summary>
    /// 条目对应兵种是否已被玩家拥有（任意途径获得过）。
    /// 已解锁但未拥有的条目在图鉴中头像显示为灰白色。
    /// </summary>
    public static bool IsOwned(BookEntry entry)
    {
        if (entry == null || string.IsNullOrEmpty(entry.id))
            return false;

        if (entry.IsReferenceCard) return true;
        if (!string.IsNullOrEmpty(entry.heroTroopId))
            return UserGlobalInfo.Instance && UserGlobalInfo.Instance.IsTroopOwned(entry.heroTroopId);
        if (entry.raceId == "cat" && ShopProductCatalog.TryGetCatBookProduct(entry.id, out var cat))
            return UserGlobalInfo.Instance && UserGlobalInfo.Instance.IsTroopOwned(cat.contentId);
        if (UserGlobalInfo.Instance != null && UserGlobalInfo.Instance.IsBookEntryOwned(entry.id))
            return true;

        return !string.IsNullOrEmpty(entry.prefabKey) && _ownedPrefabKeys.Contains(entry.prefabKey);
    }

    private static bool PersistUnlock(string entryId)
    {
        if (string.IsNullOrEmpty(entryId) || UserGlobalInfo.Instance == null)
            return false;

        UserGlobalInfo.Instance.TryUnlockBookEntry(entryId);
        return true;
    }

    private static bool PersistOwned(string entryId)
    {
        if (string.IsNullOrEmpty(entryId) || UserGlobalInfo.Instance == null)
            return false;

        UserGlobalInfo.Instance.TryOwnBookEntry(entryId);
        return true;
    }
}
