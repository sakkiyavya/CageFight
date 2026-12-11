using System;
using FairyGUI;
using UnityEngine;

/// <summary>Read-only match guidance. Never changes time, input, buildings, or battle rules.</summary>
internal sealed class BattleContextHints : IDisposable
{
    readonly GComponent host, banner;
    readonly GGraph plate, focus;
    readonly GTextField label;
    int seen;
    float started, nextCheck, tutorialUntil, heroUntil;
    Vector2 engineerStart;
    bool haveEngineerStart, moved;
    string tutorial, hero, anchor, rendered;
    bool renderedDanger;
    Vector2 renderedSize, focusSize;

    internal BattleContextHints(GComponent host)
    {
        this.host = host;
        focus = new GGraph { name = "ContextHintFocus", touchable = false, visible = false };
        banner = new GComponent { name = "BattleContextHint", touchable = false, visible = false };
        plate = new GGraph { touchable = false };
        label = new GTextField
        {
            touchable = false, singleLine = false, autoSize = AutoSizeType.Shrink,
            verticalAlign = VertAlignType.Middle,
            textFormat = new TextFormat { font = "Noto Sans SC Medium", align = AlignType.Center,
                outline = .07f, outlineColor = Color.black }
        };
        banner.AddChild(plate);
        banner.AddChild(label);
        host.AddChild(focus);
        host.AddChild(banner);
        started = Time.time;
    }

    internal void AnnounceEnemyHero(string name)
    {
        hero = $"敌方英雄登场：{name}";
        heroUntil = Time.unscaledTime + 5.3f;
    }

    internal bool ShowSpell(SpellDefinition spell)
    {
        int cost = EngineerWeaponEquipment.PlayerSpellCost(spell.GoldCost);
        string money = cost > 0 ? $"消耗 {cost} 局内金币" : "不消耗金币";
        return Show(1 << 12, $"「{spell.DisplayName}」{money}，用完要等冷却。");
    }

    bool Show(int flag, string text, string focusName = null)
    {
        if ((seen & flag) != 0 || Time.unscaledTime < heroUntil) return false;
        seen |= flag;
        tutorial = text;
        tutorialUntil = Time.unscaledTime + 5.5f;
        anchor = focusName;
        return true;
    }

    bool Unseen(int flag) => (seen & flag) == 0;

    internal void Tick(StageConfig stage, bool blocked, bool fanExpanded)
    {
        float now = Time.unscaledTime;
        bool danger = now < heroUntil;
        var user = UserGlobalInfo.Instance;
        if (!danger && !blocked && Time.timeScale > 0f && now >= nextCheck)
        {
            nextCheck = now + .35f;
            if (stage && stage.stageId >= 1 && stage.stageId <= 7 &&
                !GlobalRuleManager.IsMasterMode && user && !user.IsStageCleared(stage.stageId, false))
                Guide(stage.stageId, fanExpanded);
        }
        Render(danger ? hero : (!blocked && now < tutorialUntil ? tutorial : null), danger);
    }

    void Guide(int stage, bool fanExpanded)
    {
        var current = TroopTrainingPanel.ActiveBuilding;
        if (stage == 6)
        {
            if (!Unseen(1) || !current || !current.TroopUpkeepBlocksAvailableUnit()) return;
            Show(1, "维护费不够，暂时练不了这个兵。停一处训练，或换个维护费更低的。");
            return;
        }

        if (stage == 7)
        {
            var b = StageGoalTracker.LastEnemyMainBase;
            if (b && b.TryGetComponent(out BuildingBase enemyBase) && enemyBase.Level == 2 && Unseen(2))
                Show(2, "对面大本营已到二级。再升一级，晶化巨兽就可能登场。");
            else if (Time.time - started >= 5f && Unseen(3))
                Show(1, "两座哨塔已就位。让兵营先开工，兵线吃紧就往塔下守。");
            return;
        }

        if (stage == 1 && !moved)
        {
            var engineer = EngineerController.Active;
            if (engineer && !haveEngineerStart)
            {
                engineerStart = engineer.SpawnPoint;
                haveEngineerStart = true;
            }
            if (engineer && haveEngineerStart && ((Vector2)engineer.transform.position - engineerStart).sqrMagnitude >= .30f)
                moved = true;
        }
        if (Time.time - started < 3.6f) return;

        var coins = Coins.Instance;
        var buildings = BuildingUpgradeButton.RegisteredBuildingsForHints;
        BuildingTraining standard = null, dark = null;
        BuildUP standardUpgrade = null, darkUpgrade = null;
        bool training = false, anyBarracks = false, anyDark = false;
        for (int i = 0; i < buildings.Count; i++)
        {
            var upgrade = buildings[i];
            if (!upgrade || !upgrade.IsPlayerTeam || !upgrade.TryGetComponent(out BuildingTraining train) ||
                !train.TryGetComponent(out BuildingBase built) || built.IsPlacementPreview) continue;
            anyBarracks = true;
            if (train.IsDarkBarracks) anyDark = true;
            if (!built.IsCompleted) continue;
            training |= train.IsTraining;
            if (train.IsDarkBarracks)
            {
                if (!dark || train.Level > dark.Level) { dark = train; darkUpgrade = upgrade; }
            }
            else if (!standard || train.Level > standard.Level) { standard = train; standardUpgrade = upgrade; }
        }

        bool IsAffordable(BuildUP upgrade) => upgrade && upgrade.CanUpgrade && coins && coins.CurrentCoins >= upgrade.Cost;

        switch (stage)
        {
            case 1:
                if (training) { seen |= 7; break; }
                if (standard || dark)
                {
                    seen |= 3;
                    Show(4, "兵营建好了，点它选你的炮灰！维护费由军需费负责。");
                }
                else if (!anyBarracks && moved)
                {
                    seen |= 1;
                    Show(2, fanExpanded ? "从「建造」拖一个兵营到能放的位置。" : "点右下角「建造」，先造一座兵营。",
                        fanExpanded ? "CampButton_4" : "BuildMain");
                }
                else if (!anyBarracks && !moved) Show(1, "用左下角摇杆，先让工程师动起来。");
                break;

            case 2:
                if (!standard) break;
                if (standard.Level >= 2)
                {
                    seen |= 1;
                    var troop = standard.GetOwnedTroop(2, 0);
                    if (standard.Level == 2 && troop && standard.CurrentTroop != troop)
                        Show(2, $"二级兵营可以训练「{troop.DisplayName}」。点兵营，在训练面板里选它。");
                }
                else if (IsAffordable(standardUpgrade))
                    Show(1, BuildingUpgradeButton.Active ? "点普通兵营上方的金币，升到二级。" :
                        "钱够了。点「升级」，再点普通兵营上方的金币。", "BuildUpgrade_10");
                break;

            case 3:
                if (current && current.IsTraining)
                    Show(1, "兵营不用重盖。想换兵，直接在同一座兵营里选另一个。");
                break;

            case 4:
                if (dark)
                {
                    seen |= 3;
                    var troop = dark.GetOwnedTroop(1, 0);
                    if (troop && !dark.IsTraining)
                        Show(4, $"黑暗兵营建好了。点它就能试训「{troop.DisplayName}」。");
                }
                else if (!anyDark)
                {
                    var home = StageObjectInstantiator.LastFriendlyMainBase;
                    if (home && home.TryGetComponent(out BuildingBase baseBuilding))
                    {
                        if (baseBuilding.Level >= 2)
                        {
                            seen |= 1;
                            Show(2, "二级大本营已解锁黑暗兵营，在「建造」里就能选。",
                                fanExpanded ? "DarkCampButton_1" : "BuildMain");
                        }
                        else if (home.TryGetComponent(out BuildUP baseUpgrade) && IsAffordable(baseUpgrade))
                            Show(1, BuildingUpgradeButton.Active ? "点大本营上方的金币，升到二级。" :
                                "钱够了。点「升级」，把大本营升到二级，就能造黑暗兵营。", "BuildUpgrade_10");
                    }
                }
                break;

            case 5:
                if (!dark) break;
                var second = dark.GetOwnedTroop(2, 0);
                var third = dark.GetOwnedTroop(3, 0);
                if (dark.Level >= 3)
                {
                    seen |= 3;
                    if (third && dark.CurrentTroop != third)
                        Show(4, $"「{third.DisplayName}」现在可以在黑暗兵营试训。维护费照常。");
                }
                else if (dark.Level == 2)
                {
                    seen |= 1;
                    if (second && dark.CurrentTroop != second)
                        Show(2, $"现在可试训「{second.DisplayName}」。" +
                            (third ? $"三级还能试训「{third.DisplayName}」。" : ""));
                }
                else if (IsAffordable(darkUpgrade) && second)
                    Show(1, $"黑暗兵营升二级能试训「{second.DisplayName}」。" +
                        (third ? $"三级能试训「{third.DisplayName}」。" : ""), "BuildUpgrade_10");
                break;
        }
    }

    void Render(string text, bool danger)
    {
        banner.visible = !string.IsNullOrEmpty(text);
        focus.visible = false;
        if (!banner.visible) return;
        var safe = FairyGuiViewport.RootSafe;
        float scale = Mathf.Clamp(Mathf.Min(safe.width / 1100f, safe.height / 700f), .45f, 1.35f);
        float width = Mathf.Min(safe.width * .84f, 805f * scale), height = 64f * scale;
        var size = new Vector2(width, height);
        banner.SetXY(safe.center.x - width * .5f, safe.yMin + 115f * scale);
        if (rendered != text || renderedDanger != danger || renderedSize != size)
        {
            rendered = text;
            renderedDanger = danger;
            renderedSize = size;
            banner.SetSize(width, height);
            Color stroke = danger ? new Color(.95f, .37f, .28f, .96f) : new Color(.88f, .68f, .39f, .91f);
            Color fill = danger ? new Color(.22f, .056f, .048f, .96f) : new Color(.16f, .106f, .070f, .94f);
            plate.DrawRect(width, height, 2, stroke, fill);
            label.SetXY(12f * scale, 0);
            label.SetSize(width - 24f * scale, height);
            var style = label.textFormat;
            style.size = Mathf.RoundToInt((danger ? 30 : 24) * scale);
            style.color = danger ? new Color(1f, .84f, .73f) : new Color(1f, .91f, .73f);
            label.textFormat = style;
            label.text = text;
        }
        if (!danger && !string.IsNullOrEmpty(anchor))
        {
            var node = host.GetChild(anchor);
            if (node == null || !node.visible || node.displayObject?.parent == null) return;
            float padding = 3f * scale;
            focus.SetXY(node.x - padding, node.y - padding);
            var outlineSize = new Vector2(node.width + 2f * padding, node.height + 2f * padding);
            if (focusSize != outlineSize)
            {
                focusSize = outlineSize;
                focus.DrawRect(outlineSize.x, outlineSize.y, 2, new Color(1f, .77f, .39f, .84f), Color.clear);
            }
            focus.visible = true;
        }
    }

    public void Dispose() { focus.Dispose(); banner.Dispose(); }
}