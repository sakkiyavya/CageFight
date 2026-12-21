using System;
using FairyGUI;
using UnityEngine;

// Persisted independently of lesson completion. Never reuse a bit for another suggestion.
[Flags]
internal enum BattleHint
{
    IdleCamp = 1 << 0, Repair = 1 << 1, Upkeep = 1 << 2, InvalidDrop = 1 << 3,
    DarkLocked = 1 << 4, SpellReady = 1 << 5, EnemyBase = 1 << 6,
    UpgradeCamp = 1 << 7, CampCoin = 1 << 8, UpgradeBase = 1 << 9, BaseCoin = 1 << 10,
    UpgradeDark = 1 << 11, DarkCoin = 1 << 12, ExitUpgrade = 1 << 13,
    OpenCamp = 1 << 14, TrainCamp = 1 << 15, OpenDark = 1 << 16, TrainDark = 1 << 17,
    OpenDarkTwo = 1 << 18, TrainDarkTwo = 1 << 19, OpenDarkThree = 1 << 20, TrainDarkThree = 1 << 21,
    OpenSwap = 1 << 22, Swap = 1 << 23, DarkUnlocked = 1 << 24, DragDark = 1 << 25,
    Income = 1 << 26, Guard = 1 << 27, Graduation = 1 << 28
}

/// <summary>First battle is action-driven. Later tips never pause or change the match.</summary>
internal sealed class BattleContextHints : IDisposable
{
    readonly FairyGuiBattleHudLayout hud;
    readonly DoctorCue cue;
    readonly FirstBattleLesson first;
    readonly float started = Time.time;
    float nextCheck, until, heroUntil, retryUntil, hurtAt;
    int invalid, darkDrops;
    string hero, text;
    GObject anchor;
    Component world;
    TroopTrainingSlot slot;
    BuildingHealth hurt;
    bool repairShown, contextual;
    BattleHint activeHint;
    (int home, int normal, int dark, bool upgrading, bool fan, BuildingTraining panel, TroopDefinition troop) context;

    internal BattleContextHints(FairyGuiBattleHudLayout hud)
    {
        this.hud = hud;
        cue = new DoctorCue(Skip);
        first = new FirstBattleLesson(hud,cue);
        EngineerController.PlayerRepaired += Repaired;
    }

    internal bool BlocksWorld(Vector2 point) => first.BlocksWorld(point);
    internal bool IsCampTarget(BuildingTraining target) => first.IsCampTarget(target);
    internal float FirstInterval(BuildingTraining source,float seconds) => first.FirstInterval(source,seconds);
    internal bool AllowsBuilding(int index) => first.AllowsBuilding(index);
    internal bool AllowsSlot(TroopTrainingSlot target) => first.AllowsSlot(target);

    void Skip()
    {
        var user = UserGlobalInfo.Instance;
        if (user && SceneFSM.Instance?.CurrentStageConfig?.stageId == 1 && !user.Learned(Lesson.FirstSquad))
            user.Learn(Lesson.SkipFirstBattle);
        first.DismissCelebration();
        Suspend();
    }

    internal void Suspend()
    {
        first.Release();
        until = 0;
        retryUntil = 0;
        cue.Hide();
    }

    internal void AnnounceEnemyHero(string name)
    {
        until = 0;
        hero = $"敌方英雄登场！  {name}";
        heroUntil = Time.unscaledTime + 5.3f;
    }

    internal bool ShowSpell(SpellDefinition spell)
    {
        if (Time.unscaledTime < heroUntil || first.Paused) return false;
        int cost = GlobalRuleManager.BattleSpellCost(spell);
        string aim = spell.DragAim ? "拖到目标处松手" : "点击释放";
        Tell($"「{spell.DisplayName}」{aim}。\n{(cost > 0 ? $"消耗 {cost} 金币" : "免金币")}，用完要等冷却。");
        return true;
    }

    void Tell(string line, GObject node = null, Component building = null, TroopTrainingSlot target = null)
    {
        activeHint = 0;
        contextual = false;
        text = line;
        anchor = node;
        world = building;
        slot = target;
        until = Time.unscaledTime + 5.5f;
    }

    void Once(BattleHint hint, string line, GObject node = null, Component building = null,
        TroopTrainingSlot target = null, bool dismissOnAction = true)
    {
        if (UserGlobalInfo.Instance.HasSeenHint(hint)) return;
        Tell(line,node,building,target);
        activeHint = hint;
        contextual = dismissOnAction;
    }

    internal void Tick(StageConfig stage, bool blocked)
    {
        float now = Time.unscaledTime;
        var user = UserGlobalInfo.Instance;
        if (blocked || (!first.Paused && Time.timeScale <= 0))
        {
            Suspend();
            return;
        }
        if (now < heroUntil)
        {
            first.Release();
            cue.Show(hero, skippable:false, urgent:true);
            return;
        }
        if (!stage || !user || stage.stageId < 1 || stage.stageId > 8 || GlobalRuleManager.IsMasterMode ||
            (stage.stageId == 1 && user.Learned(Lesson.SkipFirstBattle)) || user.IsStageCleared(stage.stageId,false))
        {
            Suspend();
            return;
        }
        var place = BuildingPlace.Instance;
        bool dragging = place && place.IsPlacing;
        if (dragging && user.HasSeenHint(BattleHint.InvalidDrop)) retryUntil = 0;
        if (place && place.InvalidDrops >= invalid + 2)
        {
            if (!user.HasSeenHint(BattleHint.InvalidDrop)) retryUntil = now+6;
            invalid = place.InvalidDrops;
        }
        if (stage.stageId == 1 && user.UnlockedStage <= 1 && (!user.Learned(Lesson.FirstSquad) || first.Celebrating))
        {
            BuildingTraining camp = null;
            bool constructing = false;
            foreach (var up in BuildingUpgradeButton.RegisteredBuildingsForHints)
            {
                if (!PlayerBuilding(up,out var built) || !up.TryGetComponent(out BuildingTraining train)) continue;
                if (!built.IsCompleted) constructing = true;
                else if (!camp || train.IsTraining || train == TroopTrainingPanel.ActiveBuilding) camp = train;
            }
            if (first.Tick(stage,Time.time-started,user,camp,constructing,dragging,now < retryUntil))
            {
                nextCheck = now + .25f;
                return;
            }
        }
        first.Release();
        if (dragging) { until = 0; cue.Hide(); return; }
        if (now >= nextCheck)
        {
            nextCheck = now + .22f;
            if (place && darkDrops < place.LockedDarkDrops)
            {
                darkDrops = place.LockedDarkDrops;
                Once(BattleHint.DarkLocked,"黑暗兵营还没解锁。先把大本营升到二级！",Button("BuildUpgrade_10"));
            }
            else if (now < retryUntil)
            {
                retryUntil = 0;
                Once(BattleHint.InvalidDrop,"红色的地方盖不了。换块己方空地再松手！",dismissOnAction:false);
            }
            else if (hud.OpeningComplete)
                Guide(stage.stageId,user,now);
        }
        if (now >= until) { cue.Hide(); return; }
        Rect r = slot && slot.isActiveAndEnabled ? DoctorCue.Slot(slot) :
            world is SpriteRenderer mark && mark ? DoctorCue.World(mark.bounds) :
            world ? FirstBattleLesson.Building(world) : DoctorCue.Bounds(anchor);
        cue.Show(text,r);
        if (activeHint != 0) user.MarkHintSeen(activeHint);
    }

    GObject Button(string key) => hud.HintRoot.GetChild(key);

    static bool PlayerBuilding(BuildUP up, out BuildingBase building)
    {
        building = null;
        return up && up.IsPlayerTeam && up.TryGetComponent(out building) && !building.IsPlacementPreview;
    }

    void Repaired(BuildingHealth target)
    {
        if (!repairShown || target != hurt || !UserGlobalInfo.Instance) return;
        UserGlobalInfo.Instance.Learn(Lesson.Repair);
        repairShown = false;
        Tell("血量涨回来了！\n这才是工程师的本职工作。",building:target);
    }

    void Guide(int stage, UserGlobalInfo user, float now)
    {
        var current = TroopTrainingPanel.ActiveBuilding;
        BuildingTraining normal = null, dark = null, idle = null;
        BuildingHealth damaged = null;
        bool checkDamage = !user.Learned(Lesson.Repair) && (!user.HasSeenHint(BattleHint.Repair) || repairShown);
        foreach (var up in BuildingUpgradeButton.RegisteredBuildingsForHints)
        {
            if (!PlayerBuilding(up,out var built) || !built.IsCompleted) continue;
            if (checkDamage && up.TryGetComponent(out BuildingHealth hp) && hp.HP > 0 &&
                up.TryGetComponent(out GameObjectProperty prop) && hp.HP < prop.maxHp && (!damaged || hp == hurt))
                damaged = hp;
            if (!up.TryGetComponent(out BuildingTraining train)) continue;
            if (!train.IsTraining) idle = train;
            if (train.IsDarkBarracks)
            {
                if (!dark || train.Level > dark.Level) dark = train;
            }
            else if (!normal || train.Level > normal.Level) normal = train;
        }
        // Cancel a stale instruction as soon as the player acts. Preserve spell and repair feedback.
        var home = StageObjectInstantiator.LastFriendlyMainBase;
        var main = home ? home.GetComponent<BuildingBase>() : null;
        var state = (main ? main.Level : 0, normal ? normal.Level : 0, dark ? dark.Level : 0,
            BuildingUpgradeButton.Active,hud.Expanded,current,current ? current.CurrentTroop : null);
        if (contextual && !context.Equals(state) && stage <= 5) until = 0;
        if (activeHint == BattleHint.IdleCamp && (!(world is BuildingTraining camp) || !camp ||
            camp.IsTraining || current || BuildingUpgradeButton.Active)) until = 0;
        context = state;
        if (damaged && !current && !user.HasSeenHint(BattleHint.Repair))
        {
            hurt = damaged;
            hurtAt = now;
            repairShown = true;
            Once(BattleHint.Repair,"建筑受伤了！按住左半屏拖动，\n让工程师靠近它就能自动维修。",building:damaged,dismissOnAction:false);
            return;
        }
        if (repairShown && !hurt) repairShown = false;
        if (activeHint == BattleHint.Repair && repairShown && damaged == hurt && now-hurtAt < 2.3f) return;
        if (stage == 7 && StageGoalTracker.LastEnemyMainBase is GameObject enemy && enemy &&
            enemy.TryGetComponent(out BuildingBase b) && b.Level == 2 && !user.HasSeenHint(BattleHint.EnemyBase))
        {
            Once(BattleHint.EnemyBase,"敌营二级了！再升一级，晶化巨兽就可能登场。");
            return;
        }
        if (current && !user.HasSeenHint(BattleHint.Upkeep) && current.TroopUpkeepBlocksAvailableUnit())
        {
            Once(BattleHint.Upkeep,"维护费占用每秒收入。\n停一处训练，或换个维护费更低的兵。",Button("CoinPerSecond_27"));
            return;
        }
        if (now < until) return;
        switch(stage)
        {
            case 2 when normal:
                TeachUpgrade(normal,2);
                break;
            case 3 when current && current.IsTraining:
                var other = TroopTrainingPanel.Instance?.FirstAvailable();
                if (other) Once(BattleHint.Swap,"不用重盖！点另一个头像就能换兵。",target:other);
                break;
            case 3 when normal && normal.IsTraining:
                Once(BattleHint.OpenSwap,"想换阵容？再点一下正在出兵的兵营。",building:normal);
                break;
            case 4 when dark:
                Recommend(dark,1);
                break;
            case 4:
                if (!main) break;
                if (main.Level >= 2)
                    Once(hud.Expanded ? BattleHint.DragDark : BattleHint.DarkUnlocked,hud.Expanded ? "拖出黑暗兵营，试试新兵种！" : "二级大本营解锁了黑暗兵营。点开「建造」。",
                        Button(hud.Expanded ? "DarkCampButton_1" : "BuildMain"));
                else if (Affordable(main)) UpgradeHint(main,"大本营",BattleHint.UpgradeBase,BattleHint.BaseCoin);
                break;
            case 5 when dark:
                if (dark.Level >= 2) Recommend(dark,dark.Level);
                if (dark.Level < 3 && now >= until) TeachUpgrade(dark,dark.Level+1);
                break;
            case 7:
                Once(BattleHint.Guard,"两座哨塔已经就位。先出兵，吃紧就往塔下守！");
                break;
            case 8 when !user.Learned(Lesson.Graduate):
                if (!user.HasSeenHint(BattleHint.Graduation)) Once(BattleHint.Graduation,"恭喜毕业，指挥官！\n你已经能守住这堆破烂了。");
                else
                {
                    Tell("现在，去把别人的拆了！\n倒计时结束前，攻破敌方大本营。",Button("BattleTimer"));
                    user.Learn(Lesson.Graduate);
                }
                break;
        }
        if (now < until) return;
        if (!user.FirstSpellGuideSeen && !user.HasSeenHint(BattleHint.SpellReady) && hud.FirstSpell() is GObject spell)
            Once(BattleHint.SpellReady,"法术准备好了！按下图标，看看怎么用。",spell);
        else if (stage <= 6 && idle && !current && !BuildingUpgradeButton.Active)
            Once(BattleHint.IdleCamp,"兵营盖得挺快，兵呢？点它选个兵种！",building:idle);
    }

    static bool Affordable(Component building) => building.TryGetComponent(out BuildUP up) &&
        up.CanUpgrade && Coins.Instance && Coins.Instance.CurrentCoins >= up.Cost;

    void UpgradeHint(Component building, string name, BattleHint entry, BattleHint confirm)
    {
        if (BuildingUpgradeButton.Active)
        {
            var coin = building.GetComponent<BuildUP>()?.coinIcon;
            Once(confirm,$"点{name}上方的金币，完成升级。",building:coin && coin.isVisible ? coin : building);
        }
        else Once(entry,$"钱够了！点「升级」，\n再点{name}上方的金币。",Button("BuildUpgrade_10"));
    }

    void TeachUpgrade(BuildingTraining camp, int row)
    {
        if (camp.Level >= row) Recommend(camp,row);
        else if (camp.GetOwnedTroop(row,0) && Affordable(camp))
        {
            if (camp.IsDarkBarracks) UpgradeHint(camp,"黑暗兵营",BattleHint.UpgradeDark,BattleHint.DarkCoin);
            else UpgradeHint(camp,"普通兵营",BattleHint.UpgradeCamp,BattleHint.CampCoin);
        }
    }

    void Recommend(BuildingTraining camp, int row)
    {
        var troop = camp.GetOwnedTroop(row,0);
        if (!troop || camp.CurrentTroop == troop || !camp.CanTrain(troop)) return;
        var (open,select) = !camp.IsDarkBarracks ? (BattleHint.OpenCamp, BattleHint.TrainCamp) :
            row == 1 ? (BattleHint.OpenDark, BattleHint.TrainDark) :
            row == 2 ? (BattleHint.OpenDarkTwo, BattleHint.TrainDarkTwo) :
            (BattleHint.OpenDarkThree, BattleHint.TrainDarkThree);
        if (BuildingUpgradeButton.Active)
            Once(BattleHint.ExitUpgrade,"升好了！再点「升级」退出升级模式。",Button("BuildUpgrade_10"));
        else if (TroopTrainingPanel.ActiveBuilding == camp)
        {
            var target = TroopTrainingPanel.Instance.FirstAvailable(row);
            if (target && !UserGlobalInfo.Instance.HasSeenHint(select))
                Once(select,$"点头像，试试「{DoctorCue.TroopName(target.Troop)}」！",target:target);
        }
        else if (!UserGlobalInfo.Instance.HasSeenHint(open))
            Once(open,$"点这座兵营，试试「{DoctorCue.TroopName(troop)}」！",building:camp);
    }

    public void Dispose()
    {
        EngineerController.PlayerRepaired -= Repaired;
        first.Release();
        cue.Dispose();
    }
}
