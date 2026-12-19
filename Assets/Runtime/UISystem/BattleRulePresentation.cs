using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using Entry = GlobalRuleIndicator.DisplayEntry;

/// <summary>每局按实际生效顺序依次展示。英雄插入首槽时，已展示的规则跟随 ID 而不是槽号。</summary>
internal sealed class BattleRulePresentation : IDisposable
{
    internal readonly struct Card
    {
        internal readonly int tile;
        internal readonly string caption, value, note;

        internal Card(int tile, string caption, string value, string note)
        {
            this.tile = tile;
            this.caption = caption;
            this.value = value;
            this.note = note;
        }
    }

    // 仅用于横幅的短文案。完整说明仍取自规则定义，战斗数值只由 GlobalRuleManager 处理。
    static readonly Dictionary<string, Card> Cards = new Dictionary<string, Card>(StringComparer.Ordinal)
    {
        ["fullFirepower"] = new Card(0, "双方工程师法术冷却", "-35%", "多次充能法术每层恢复时间同步缩短"),
        ["arenaBell"] = new Card(1, "中央四列兵种攻速", "+20%", "每 25 秒亮起 6 秒，双方兵种离开即失效"),
        ["duelEtiquette"] = new Card(2, "落单的普通兵种伤害", "+15%", "双方普通兵种周围 2 格内无同阵营普通兵种时生效"),
        ["supplyDiscount"] = new Card(3, "双方工程师武器攻速", "+75%", "攻击循环速度变为原来的 1.75 倍"),
        ["victoryMedal"] = new Card(4, "击杀回复生命", "+20%", "生命低于 25% 时击杀，按最大生命回复，每条命限一次"),
        ["allRunSpeed"] = new Card(5, "双方单位移速", "+0.5", "双方所有角色均获得固定移速加成"),
        ["mixedTroopSize"] = new Card(6, "双方新兵体型", "随机变化", "出兵时随机缩小、保持原样或巨化"),
        ["trainingShuffle"] = new Card(7, "后续每批训练时间", "±25%", "双方首批照常，之后每批缩短或延长各占一半"),
        ["enemyAtk"] = new Card(8, "敌方物理与魔法攻击", "+10%", "敌方兵种的两种攻击力同时提高"),
        ["enemyHpBoost"] = new Card(9, "敌方最大生命", "+30%", "敌方单位和建筑均获得生命加成"),
        ["enemyStartingIncome"] = new Card(10, "敌方每队每秒金币", "+60", "每支敌方队伍的基础收入独立增加"),
        ["blackMarket"] = new Card(11, "我方连续施法费用", "+20%", "8 秒内手动连放同一法术时加价，换法术重置"),
        ["ironVanguard"] = new Card(12, "敌军先锋获得坚毅", "1 层", "敌方每座兵营每批首名兵种获得，触发后消耗"),
        ["strengthen1"] = new Card(13, "我方每秒金币", "+80", "从开局起生效，持续整场战斗"),
        ["strengthen2"] = new Card(14, "我方建筑局外等级", "+2", "本局兵营、暗兵营、哨塔和大本营均生效"),
        ["spaceMouseIncome"] = new Card(15, "我方每秒金币", "+100", "选择后生效，持续至本局结束"),
        ["w73AngelFormula"] = new Card(16, "新兵自带妄业之力", "3 层", "我方兵营后续生产的单位获得，保留至触发"),
        ["guluBirthBuffs"] = new Card(17, "新兵获得狂暴和巨化", "各 1 层", "我方后续生产的兵种永久获得这两种效果"),
        ["nianGaoSpellEcho"] = new Card(18, "免费复放间隔", "0.5 秒", "我方工程师每次施法均会触发，第二次不消耗金币"),
    };

    // Use the same values on the selection card and on the subsequent rule banner.
    internal static string HeroChoiceSummary(GlobalRuleDefinition rule)
    {
        if (string.IsNullOrEmpty(rule.RuleId) || !Cards.TryGetValue(rule.RuleId, out var card))
            return rule.Description;
        // The interval alone does not explain which action repeats.
        if (rule.RuleId == "nianGaoSpellEcho") return "工程师施法后 " + card.value + " 免费复放一次";
        return card.caption + " " + card.value;
    }

    readonly GlobalRuleIndicator indicator;
    readonly Func<Sprite, NTexture> texture;
    readonly NTexture coin;
    readonly HashSet<string> shown = new HashSet<string>(StringComparer.Ordinal);
    NTexture bell, swords, medal;
    bool bellLoaded, badgesLoaded;
    BattleRuleBanner banner;
    string current;
    float previousSpeed;
    internal bool Blocking { get; private set; }
    internal bool Playing => banner != null;

    internal BattleRulePresentation(GlobalRuleIndicator indicator, Func<Sprite, NTexture> texture, NTexture coin)
    {
        this.indicator = indicator;
        this.texture = texture;
        this.coin = coin;
    }

    internal bool IsRevealed(Entry entry) => string.IsNullOrEmpty(entry.id) || shown.Contains(entry.id) || !Cards.ContainsKey(entry.id);

    NTexture Prop(string id)
    {
        switch (id)
        {
            case "blackMarket": return coin;
            case "arenaBell":
                if (!bellLoaded)
                {
                    bellLoaded = true;
                    var art = EngineerWeaponPreview.Current.BodyTexture(EngineerWeaponEquipment.EchoBellIndex);
                    if (art) bell = new NTexture(art) { destroyMethod = DestroyMethod.None };
                }
                return bell;
            case "duelEtiquette":
            case "victoryMedal":
                if (!badgesLoaded && FairyGuiPackageLoader.EnsureReady("StageSelect"))
                {
                    badgesLoaded = true;
                    if (!(UIPackage.GetByName("StageSelect")?.GetItem("sheet1")?.Load() is NTexture sheet)) return null;
                    swords = new NTexture(sheet, new Rect(10, 400, 148, 170), false);
                    medal = new NTexture(sheet, new Rect(329, 403, 154, 175), false);
                }
                return id == "duelEtiquette" ? swords : medal;
            default: return null;
        }
    }

    internal void FitProp(GImage image, string id, float width)
    {
        var prop = Prop(id);
        image.visible = prop != null;
        if (prop == null) return;
        if (image.texture != prop) image.texture = prop;
        float scale = width * (id == "blackMarket" ? .34f : .52f) / Mathf.Max(prop.width, prop.height);
        image.SetSize(prop.width * scale, prop.height * scale);
        image.SetXY(width * .76f, width * .72f);
    }

    internal void Tick(Rect area, GLoader[] slots, bool blocked)
    {
        if (blocked || area.width <= 0 || area.height <= 0) return;
        var entries = indicator.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (current != null ? entry.id != current : IsRevealed(entry)) continue;
            if (banner == null)
            {
                if (Time.timeScale <= 0f && !Blocking) return;
                current = entry.id;
                banner = new BattleRuleBanner(entry, Cards[current], texture(entry.icon), Prop(current), coin, indicator);
                if (!entry.isHero && !Blocking)
                {
                    previousSpeed = Time.timeScale;
                    Blocking = true;
                    Time.timeScale = 0;
                }
            }
            GComponent slot = slots[Mathf.Min(i, slots.Length - 1)].parent;
            if (!banner.Tick(area, slot, Mathf.Min(.1f, Time.unscaledDeltaTime))) return;
            shown.Add(current);
            EndCard();
            // 在同一个 LateUpdate 接棒，连续规则之间保持暂停和触摸遮罩。
        }
        if (banner != null) EndCard(); // 关卡重置时当前规则可能已经被移除
        Resume();
    }

    void EndCard()
    {
        banner.Dispose();
        banner = null;
        current = null;
    }

    void Resume()
    {
        if (Blocking && Time.timeScale == 0) Time.timeScale = previousSpeed;
        Blocking = false;
    }

    public void Dispose()
    {
        if (Playing) EndCard();
        Resume();
        bell?.Dispose();
        swords?.Dispose();
        medal?.Dispose();
    }
}
