using System;
using FairyGUI;
using UnityEngine;

/// <summary>Suggest one relevant action at a time. These cues never run a transaction.</summary>
internal sealed class MenuLessons : IDisposable
{
    DoctorCue cue;
    string last;
    float since, nextPoll;
    GObject target;
    bool requestedPortrait, triedBook;
    int lastPage = -1;
    Lesson offered, current;

    internal static bool NewPlayer(UserGlobalInfo user) => user &&
        !user.IsStageCleared(1,false) && user.UnlockedStage <= 1;

    internal void Route(GObject mode, GObject next, bool ready)
    {
        var user = UserGlobalInfo.Instance;
        if (!user || user.IsStageCleared(8,false)) { Hide(); return; }
        if (!ready && RouteOnce(user, Lesson.Mode, mode,
                "点这里切换普通模式和大师模式。\n通关普通关，就能挑战对应的大师关。", 4.5f)) return;
        if (GlobalRuleManager.IsMasterMode || !NewPlayer(user) || user.Learned(Lesson.Entry)) { Hide(); return; }
        if (ready) Present("准备好了？点这里出战！",next,Lesson.Entry,lower:true);
        else if (!RouteOnce(user, Lesson.StagePick, next, "先从第一关开始，点这里选关。", 8f)) Hide();
    }

    // 第一次实际显示就记入存档。后续帧只更新当前气泡，翻转或切页打断后不重播。
    bool RouteOnce(UserGlobalInfo user, Lesson topic, GObject node, string text, float duration)
    {
        if (current == topic && target == node && Time.unscaledTime - since < duration)
            return Present(text, node, topic, lower:true);
        if (user.Learned(topic)) return false;
        if (!Present(text, node, topic, lower:true)) { Hide(); return false; }
        user.Learn(topic);
        return true;
    }

    void Skip()
    {
        if (current != 0) UserGlobalInfo.Instance?.Learn(current == Lesson.StagePick ? Lesson.Entry : current);
        Hide();
    }

    bool Present(string line, GObject node, Lesson topic, bool lower = false)
    {
        current = topic;
        if (last != line || node != target)
        {
            last = line;
            target = node;
            since = Time.unscaledTime;
        }
        if (Time.unscaledTime-since > 8 || node == null || node.isDisposed || !node.onStage || !node.visible)
        {
            cue?.Hide();
            return false;
        }
        var resources = ResourceManager.Instance;
        if (!requestedPortrait && resources)
        {
            requestedPortrait = true;
            if (!resources.GetSprite("Guide_8")) resources.StartCoroutine(resources.LoadPresentationSprite("Guide_8"));
        }
        cue ??= new DoctorCue(Skip);
        cue.Show(line,DoctorCue.Bounds(node),lower:lower || lastPage == 10 || lastPage == 5 || lastPage == 13);
        return true;
    }

    internal void Hide()
    {
        cue?.Hide();
        current = 0;
        last = null;
        target = null;
    }

    internal void Tick(GComponent menu, FairyGuiBookPresenter book)
    {
        var user = UserGlobalInfo.Instance;
        if (!user || ShopSecondaryDialogs.IsOpen ||
            user.IsStageCleared(8,false) || (FairyGuiShopBridge.CoversMenu && !FairyGuiShopBridge.IsOpen))
        {
            Hide();
            return;
        }
        int page = FairyGuiShopBridge.IsOpen ? -2 : menu.GetController("MenuPage").selectedIndex;
        if (lastPage != page)
        {
            triedBook = false;
            offered = 0;
            Hide();
            nextPoll = 0;
            lastPage = page;
        }
        if (Time.unscaledTime < nextPoll)
        {
            if (last != null) Present(last,target,current);
            return;
        }
        nextPoll = Time.unscaledTime+.18f;
        var shop = FairyGuiShopBridge.TutorialShell;
        if (NewPlayer(user))
        {
            if (page == 0 && !user.Learned(Lesson.Entry))
                Present("指挥官，实验场准备好了！\n点这里，去守住第一座大本营。",menu.GetChild("BeginButton"),Lesson.Entry);
            else Hide();
            return;
        }
        if (!user.IsStageCleared(1,false)) { Hide(); return; }
        bool chest = !user.Learned(Lesson.Chest) && user.BrassKeyCount > 0;
        if (page == -2 && chest && shop != null)
        {
            if (shop.GetController("CategoryTabs").selectedIndex != 2)
                Present("黄铜钥匙能开木宝箱。点「宝箱」看看。",shop.GetChild("Category3"),Lesson.Chest);
            else Present("点开木宝箱查看奖励。\n确认开启才会消耗钥匙。",
                shop.GetChild("ChestPage")?.asCom?.GetChild("WoodChestOffer")?.asCom?.GetChild("OpenChest"),Lesson.Chest);
            return;
        }
        var product = user.TutorialTroop;
        if (page == 3 && product != null)
        {
            if (!triedBook && book?.FocusAcquisition(product) == true) user.Learn(Lesson.Recruit);
            triedBook = true;
            Hide();
            return;
        }
        var status = user.GetMineStatus();
        bool mine = !user.Learned(Lesson.Mine) && (status.GoldWhole > 0 || status.DiamondWhole > 0);
        if (page == 5 && user.BarracksLevel > 1 && !user.Learned(Lesson.Upgrade))
            user.Learn(Lesson.Upgrade);
        bool upgrade = user.BarracksLevel == 1 && !user.Learned(Lesson.Upgrade) && user.GoldBarCount >=
            UpgradeLevelRules.GetUpgradeCost(UpgradeBuildingKind.Barracks,user.BarracksLevel);
        var workshop = menu.GetChild("UpgradePage")?.asCom;
        var tab = workshop?.GetChild("WorkshopFrame")?.asCom?.GetChild("MagicTabButton") ??
                  workshop?.GetChild("MagicTabButton");
        var buff = BuffTarget(menu.GetChild("MagicUpgradePage")?.asCom, user, out string hint);
        if (page == 5 && upgrade)
            Present("点这里升级兵营，强化它训练的士兵。",workshop?.GetChild("BarracksUpgradeButton"),Lesson.Upgrade);
        else if (page == 5 && buff != null && tab?.touchable == true)
            Present("点这里，切到「增益升级」。",tab,Lesson.BuffUpgrade);
        else if (page == 13 && buff != null)
            Present(hint,buff,Lesson.BuffUpgrade);
        else if (page == 4 && mine)
            Present("矿洞有收成了。点这里把收益领走。",menu.GetChild("MinePage")?.asCom?.GetChild("HarvestButton"),Lesson.Mine);
        else if (page == 10 && !user.Learned(Lesson.Equipped))
            Present("先选一张法术卡，再点这里装备或卸下。",menu.GetChild("SpellPage")?.asCom?.GetChild("ConfirmSpell"),Lesson.Equipped);
        else if (page != 0) Hide();
        // 提示只展示一次。打开图鉴时仍可定位新兵，完成 Recruit 引导。
        else if (product != null && (!user.Learned(Lesson.RecruitPrompt) ||
                 (offered == Lesson.Recruit && last != null)))
        {
            offered = Lesson.Recruit;
            string building = product.chestTroopPool == ChestTroopPool.Dark ? "黑暗兵营" : "普通兵营";
            string source = product.chestTroopPool == ChestTroopPool.None || product.recruitTrainingLevel < 1 ?
                "新成员报到" : $"{product.recruitTrainingLevel} 级{building}可训练";
            string name = book?.FindAcquisition(product)?.displayName;
            if (string.IsNullOrWhiteSpace(name)) name = product.recruitName;
            Present($"「{name}」{source}。\n去图鉴看看它的属性！",menu.GetChild("Hand_bookButton"),Lesson.Recruit);
            user.Learn(Lesson.RecruitPrompt);
        }
        else if (chest && CanOffer(Lesson.Chest))
            Present("带上黄铜钥匙，去商店开木宝箱吧！",menu.GetChild("ShooppingButton"),Lesson.Chest);
        else if (upgrade && CanOffer(Lesson.Upgrade))
            Present("金条够了！去强化一次普通兵营吧。",menu.GetChild("Grow_upButton"),Lesson.Upgrade);
        else if (buff != null && tab?.touchable == true && CanOffer(Lesson.BuffUpgrade))
            Present("去工坊试试「增益升级」。",menu.GetChild("Grow_upButton"),Lesson.BuffUpgrade);
        else if (mine && CanOffer(Lesson.Mine))
            Present("矿洞攒下了收益。去领一趟吧！",menu.GetChild("offline_incomeButton"),Lesson.Mine);
        else Hide();
    }

    // The saved levels are the completion marker, including for profiles predating this cue.
    // Only the regular confirmation dialog can change a level or spend diamonds.
    static GObject BuffTarget(GComponent panel, UserGlobalInfo user, out string hint)
    {
        hint = null;
        if (panel == null || user.Learned(Lesson.BuffUpgrade) ||
            user.AttackMagicLevel > 0 || user.DefenseMagicLevel > 0) return null;
        var attack = panel.GetChild("AttackUpgradeButton");
        var defense = panel.GetChild("DefenseUpgradeButton");
        long a = UpgradeLevelRules.GetMagicUpgradeCost(UpgradeMagicKind.AttackMagic, 0);
        long d = UpgradeLevelRules.GetMagicUpgradeCost(UpgradeMagicKind.DefenseMagic, 0);
        if (attack?.touchable != true || !attack.visible) a = long.MaxValue;
        if (defense?.touchable != true || !defense.visible) d = long.MaxValue;
        long cost = Math.Min(a, d);
        if (cost > user.DiamondCount) return null;
        string name = a <= d ? "攻击魔法" : "防御魔法";
        hint = cost == 0 ? $"点这里，免费把{name}升到 1 级。" : $"点这里升级{name}，需 {cost} 钻石。";
        return a <= d ? attack : defense;
    }

    // Do not stack a queue of prompts on one visit to the home screen.
    bool CanOffer(Lesson lesson)
    {
        if (offered == 0) offered = lesson;
        return offered == lesson;
    }

    public void Dispose()
    {
        cue?.Dispose();
        lastPage = -1;
        nextPoll = 0;
        offered = 0;
        cue = null;
        Hide();
    }
}
