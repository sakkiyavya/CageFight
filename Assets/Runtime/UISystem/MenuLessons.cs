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
    Lesson offered;
    int entryLevel;

    internal static bool NewPlayer(UserGlobalInfo user) => user && !user.Learned(Lesson.Skip) &&
        !user.IsStageCleared(1,false) && user.UnlockedStage <= 1;

    internal void Route(GObject target, bool ready)
    {
        if (target == null || !NewPlayer(UserGlobalInfo.Instance)) { Hide(); return; }
        Present(ready ? "准备好了？点这里出战！" : "先从第一关开始，点这里选关。",target);
    }

    void Skip()
    {
        UserGlobalInfo.Instance?.Learn(Lesson.Skip);
        Hide();
    }

    void Present(string line, GObject node)
    {
        if (last != line || node != target)
        {
            last = line;
            target = node;
            since = Time.unscaledTime;
        }
        if (Time.unscaledTime-since > 8 || node == null || node.isDisposed || !node.onStage || !node.visible)
        {
            cue?.Hide();
            return;
        }
        var resources = ResourceManager.Instance;
        if (!requestedPortrait && resources)
        {
            requestedPortrait = true;
            if (!resources.GetSprite("Guide_8")) resources.StartCoroutine(resources.LoadPresentationSprite("Guide_8"));
        }
        cue ??= new DoctorCue(Skip);
        cue.Show(line,DoctorCue.Bounds(node),lower:lastPage == 10 || lastPage == 5);
    }

    internal void Hide()
    {
        cue?.Hide();
        last = null;
        target = null;
    }

    internal void Tick(GComponent menu, FairyGuiBookPresenter book)
    {
        var user = UserGlobalInfo.Instance;
        if (!user || user.Learned(Lesson.Skip) || ShopSecondaryDialogs.IsOpen ||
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
            if (page == 5) entryLevel = user.BarracksLevel;
        }
        if (Time.unscaledTime < nextPoll)
        {
            if (last != null) Present(last,target);
            return;
        }
        nextPoll = Time.unscaledTime+.18f;
        var shop = FairyGuiShopBridge.TutorialShell;
        if (NewPlayer(user))
        {
            if (page == 0) Present("指挥官，实验场准备好了！\n点这里，去守住第一座大本营。",menu.GetChild("BeginButton"));
            else Hide();
            return;
        }
        if (!user.IsStageCleared(1,false)) { Hide(); return; }
        bool chest = !user.Learned(Lesson.Chest) && user.BrassKeyCount > 0;
        if (page == -2 && chest && shop != null)
        {
            if (shop.GetController("CategoryTabs").selectedIndex != 2)
                Present("黄铜钥匙能开木宝箱。点「宝箱」看看。",shop.GetChild("Category3"));
            else Present("点开木宝箱查看奖励。\n确认开启才会消耗钥匙。",
                shop.GetChild("ChestPage")?.asCom?.GetChild("WoodChestOffer")?.asCom?.GetChild("OpenChest"));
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
        bool upgrade = !user.Learned(Lesson.Upgrade) && user.GoldBarCount >=
            UpgradeLevelRules.GetUpgradeCost(UpgradeBuildingKind.Barracks,user.BarracksLevel);
        if (page == 5 && entryLevel < user.BarracksLevel) user.Learn(Lesson.Upgrade);
        if (page == 5 && upgrade)
            Present("金条够了！点普通兵营强化，\n提升以后每局的兵营实力。",menu.GetChild("UpgradePage")?.asCom?.GetChild("BarracksUpgradeButton"));
        else if (page == 4 && mine)
            Present("矿洞有收成了。点这里把收益领走。",menu.GetChild("MinePage")?.asCom?.GetChild("HarvestButton"));
        else if (page == 10 && !user.Learned(Lesson.Equipped))
            Present("先选一张法术卡，再点这里装备或卸下。",menu.GetChild("SpellPage")?.asCom?.GetChild("ConfirmSpell"));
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
            Present($"「{name}」{source}。\n去图鉴看看它的属性！",menu.GetChild("Hand_bookButton"));
            user.Learn(Lesson.RecruitPrompt);
        }
        else if (chest && CanOffer(Lesson.Chest))
            Present("带上黄铜钥匙，去商店开木宝箱吧！",menu.GetChild("ShooppingButton"));
        else if (upgrade && CanOffer(Lesson.Upgrade))
            Present("金条够了！去强化一次普通兵营吧。",menu.GetChild("Grow_upButton"));
        else if (mine && CanOffer(Lesson.Mine))
            Present("矿洞攒下了收益。去领一趟吧！",menu.GetChild("offline_incomeButton"));
        else Hide();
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
