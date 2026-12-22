using System;
using System.Collections;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>FairyGUI presenter: uses domain services, never legacy scene UI objects.</summary>
[DefaultExecutionOrder(11000)]
public sealed class FairyGuiMenuBridge : MonoBehaviour
{
    const int WeaponPageIndex = 14;
    const float StageSelectLoadTimeout = 15f;
    static FairyGuiMenuBridge _instance;
    readonly MenuLessons tutorial = new MenuLessons();
    static SceneFSM _firstClearSpellGuideFlow;
    GComponent _view, _weaponPanel;
    GComponent _showcase, _idleActor;
    GObject _idleWeaponAnchor;
    int _weaponReturnPage;
    FairyGuiHomeLayout _homeLayout;
    FairyGuiCampRewards CampRewards => _homeLayout?.Camp.Rewards;
    FairyGuiLoadoutMotion LoadoutMotion => _homeLayout?.Camp.Loadout;
    FairyGuiWorkshopMotion WorkshopMotion => _homeLayout?.Camp.Workshop;
    Action _openWeaponPanel;
    readonly Dictionary<string,float> _leftEntryDesignX=new Dictionary<string,float>();
    FairyGuiMenuServices _services;
    bool _visible,_warned;
    bool _requestedMainPortraits, _requestedLoadoutCatalog, _requestedRaceArt;
    bool _openingStageSelect;
    float _retryAt,_refreshAt,_noticeUntil;
    GTextField _notice;
    DouyinSidebarRevisit _sidebar;
    bool _mineOpen;
    float _mineStartedAt;
    readonly Dictionary<string,int> _loadoutPages=new Dictionary<string,int>();
    readonly Dictionary<Sprite,NTexture> _textures=new Dictionary<Sprite,NTexture>();
    readonly Dictionary<Sprite,NTexture> _miningFrames=new Dictionary<Sprite,NTexture>();
    string _previewSpellId;
    string _viewedRaceId;
    int? _spellTargetSlot;
    FairyGuiSpellSelectionPreview _spellSelectionPreview;
    FairyGuiBookPresenter _bookPresenter;
    readonly FairyGuiBookArt.Opening _openingBook = new FairyGuiBookArt.Opening();
    FairyGuiEngineerRoster _engineerRoster;
    FairyGuiRaceRoster _raceRoster;
    PresentationMap _map;
    readonly FairyGuiEngineerIdle _engineerIdle = new FairyGuiEngineerIdle();
    static readonly string[] MenuPackages = { "Shop", "MenuPanels", "MainMenu" };
    Action _pendingPage;
    float _pageDeadline;

    internal static bool PrepareHome()
    {
        bool ready = true;
        foreach (var package in MenuPackages)
            if (!FairyGuiPackageLoader.EnsureHomeLayout(package)) ready = false;
        return ready;
    }
    [Serializable] sealed class PresentationMap { public Panel[] panels; }
    [Serializable] sealed class Panel { public string name; public Visual[] visuals; public Command[] actions; }
    [Serializable] sealed class Visual { public string target,path; }
    [Serializable] sealed class Command { public string target,path,nativeName; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics()
    {
        _instance = null;
        _firstClearSpellGuideFlow = null;
        firstRewards = null;
    }

    static FairyGuiFirstClearRewards firstRewards;
    internal static void QueueFirstClearSpellGuide(SceneFSM flow, GameOverRewards result)
    {
        _firstClearSpellGuideFlow = flow;
        firstRewards = new FairyGuiFirstClearRewards(result);
    }

    private void ShowFirstClearSpellGuide(SceneFSM flow)
    {
        if (_firstClearSpellGuideFlow != flow || ShopSecondaryDialogs.IsOpen || FairyGuiShopBridge.IsOpen) return;
        _firstClearSpellGuideFlow = null;
        SetPage(0);
        var user = UserGlobalInfo.Instance;
        if (user) user.Learn(Lesson.Rewards);
        var rewards = firstRewards;
        firstRewards = null;
        ShopSecondaryDialogs.Reveal(this, "首通奖励",
            (panel, motion) => rewards.Draw(panel, user, BindMenuSprite, motion),
            () =>
            {
                if (_visible && SceneFSM.Instance == flow && flow.CurrentStateEnum == GameState.Menu)
                    SetPage(10);
            }, videoAction: "查看法术");
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Bootstrap()
    {if(_instance!=null)return;var host=new GameObject(nameof(FairyGuiMenuBridge));DontDestroyOnLoad(host);_instance=host.AddComponent<FairyGuiMenuBridge>();}
    bool HomeShowcaseVisible => _view.GetController("MenuPage").selectedIndex == 0 &&
        _weaponPanel == null && !FairyGuiShopBridge.IsOpen && !ShopSecondaryDialogs.IsOpen;
    void LateUpdate()
    {
        var fsm = SceneFSM.Instance;
        if (fsm == null || fsm.CurrentStateEnum != GameState.Menu)
        {
            _pendingPage = null;
            RemoteStartup.Instance?.HideLoading(this);
            if (_visible) Hide();
            return;
        }

        if (_view == null)
        {
            RemoteStartup.GetForStageLoading()?.ShowLoading(this, immediate: true);
            if (!PrepareHome() || fsm.IsTransitioning || Time.unscaledTime < _retryAt) return;
            if (!EnsureView())
            {
                _retryAt = Time.unscaledTime + 1f;
                return;
            }
        }

        if (fsm.IsTransitioning) { _openingBook.Cancel(); tutorial.Hide(); return; }
        if (!_visible)
        {
            GRoot.inst.AddChild(_view);
            _visible = true;
            FairyGuiCameraVisibility.Refresh();
            RemoteStartup.Instance?.HideLoading(this);
        }
        if (_pendingPage != null)
        {
            bool ready = FairyGuiPackageLoader.EnsureMenuPages();
            if (!ready && Time.unscaledTime < _pageDeadline && !Input.GetKeyDown(KeyCode.Escape)) return;
            var open = _pendingPage;
            _pendingPage = null;
            RemoteStartup.Instance?.HideLoading(this);
            _view.touchable = true;
            if (ready) open();
            else if (Time.unscaledTime >= _pageDeadline) Notice("界面加载超时，请重试");
        }
        ShowFirstClearSpellGuide(fsm);
        if (_openingBook.Active)
        {
            if (HomeShowcaseVisible) _openingBook.Tick();
            else _openingBook.Cancel();
        }
        FitToScreen();RefreshMiningRat();if(_view.GetController("MenuPage").selectedIndex==4)RefreshMineIncome();
        _view.touchable = !FairyGuiShopBridge.CoversMenu;
        if (_view.touchable && !ShopSecondaryDialogs.IsOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            if (_weaponPanel != null) CloseWeaponPanel();
            else SetPage(0);
        }
        if(_notice!=null)_notice.visible=Time.unscaledTime<_noticeUntil;
        if(Time.unscaledTime>=_refreshAt){_refreshAt=Time.unscaledTime+.15f;Refresh();}
        bool home = HomeShowcaseVisible;
        if (_showcase != null) _showcase.visible = home;
        if (_idleActor != null && _services.Loadout != null && _services.Loadout.IsReady && UserGlobalInfo.Instance != null)
        {
            int weaponIndex = -1;
            bool showWeapon = false;
            if (home && _services.Loadout.TryGetSelectedEngineer(out var idleEngineer))
            {
                _engineerIdle.Update(_idleActor, idleEngineer, Texture, _idleWeaponAnchor != null);
                weaponIndex = UserGlobalInfo.Instance.EquippedEngineerWeaponIndex;
                showWeapon = true;
            }
            _engineerIdle.UpdateWeapon(_idleActor, weaponIndex, showWeapon, _openWeaponPanel, _idleWeaponAnchor);
        }
        if (home) _homeLayout?.FitActorBesideRail();
        tutorial.Tick(_view,_bookPresenter);
    }
    bool EnsureView()
    {
        try
        {
            _services=FairyGuiMenuServices.Ensure();
            if(_services.Data==null||_services.Data.bookCatalog==null)throw new InvalidOperationException("Missing FairyGUI/MenuData asset: run dependency migration");
            RegisterFont();GRoot.inst.SetContentScaleFactor(1920,824,UIContentScaler.ScreenMatchMode.MatchWidthOrHeight);
            _view=UIPackage.CreateObject("MainMenu","MenuMain")?.asCom;if(_view==null)throw new InvalidOperationException("Missing MainMenu/MenuMain");
            // Editor previews embed the shop and route. The live entries open separate presenters.
            _view.GetChild("ShopPage")?.Dispose();
            _view.GetChild("StageSelectPage")?.Dispose();
            _leftEntryDesignX.Clear();
            foreach(string name in new[]{"RaceButton","Magic_ChooseButton"})
            {var entry=_view.GetChild(name);if(entry!=null)_leftEntryDesignX[name]=entry.x;}
            var map=Resources.Load<TextAsset>("FairyGUI/MenuMigrationMap");if(map!=null)_map=JsonUtility.FromJson<PresentationMap>(map.text);
            BookProgress.RegisterCatalog(_services.Data.bookCatalog);
            Bind(_view,"BeginButton",OpenStageSelect);
            Bind(_view, "ShooppingButton", () => OpenWhenReady(() => { SetPage(0); FairyGuiShopBridge.Open(); }));
            _homeLayout = _view.GetChild("RaceHeader") == null ? null : new FairyGuiHomeLayout(_view);
            _showcase = _view.GetChild("HomeShowcase")?.asCom;
            _idleActor = _homeLayout == null ? _view.GetChild("EngineerButton")?.asCom : _showcase?.GetChild("Actor")?.asCom;
            _idleWeaponAnchor = _showcase?.GetChild("WeaponAnchor");
            Bind(_showcase, "Actor", () => { if (HomeShowcaseVisible) SetPage(11); });
            var topBar = _homeLayout != null ? _view.GetChild("TopBar").asCom : FairyGuiMenuTopBar.Install(_view);
            Bind(topBar, "Get_Coin_8", () => OpenWhenReady(() => RewardedAd(false)));
            Bind(topBar, "Get_Diamond_10", () => OpenWhenReady(() => RewardedAd(true)));
            _openWeaponPanel = () => { if (HomeShowcaseVisible) OpenWhenReady(OpenWeaponPanel); };
            Bind(_view, "OpenEngineerWeapons", () => OpenWhenReady(OpenWeaponPanel));
            BindCamp();BindUpgrades();BindLoadouts();BindBook();
            foreach(string name in new[]{"Book","Upgrade","Engineer","Race","Spell"})
            {Bind(Page(name),"CloseButton",()=>SetPage(0));Bind(Page(name),"ReturnToMenuButton",()=>SetPage(0));}
            FairyGuiMotion.Install(_view, true, _homeLayout?.Camp, SetPage);
            BindSidebar();
            return true;
        }
        catch(Exception e){UnbindSidebar();_view?.Dispose();_view=null;if(!_warned)Debug.LogError("[MainMenu] Initialization failed: "+e);_warned=true;return false;}
    }
    static void RegisterFont()
    {
        if(FontManager.sFontFactory.ContainsKey("CageFightMenuFont"))return;
        var configured=FairyGuiMenuServices.Ensure().Data?.fontAsset;
        if(configured!=null){FontManager.RegisterFont(new TMPFont{name="CageFightMenuFont",fontAsset=configured,fontWeight=TMPro.FontWeight.Bold},"Noto Sans SC Medium");return;}
        foreach(var asset in Resources.FindObjectsOfTypeAll<TMPro.TMP_FontAsset>())if(asset!=null&&asset.name=="SourceHanSansSC-Bold SDF")
        {FontManager.RegisterFont(new TMPFont{name="CageFightMenuFont",fontAsset=asset,fontWeight=TMPro.FontWeight.Bold},"Noto Sans SC Medium");return;}
        throw new InvalidOperationException("Chinese SDF font not loaded");
    }
    GComponent Page(string name)=>_view.GetChild(name+"Page")?.asCom;
    // Keep the original click while the heavy subpage atlases are still loading.
    // BeginButton only needs StageSelect and can bypass this wait.
    void OpenWhenReady(Action open)
    {
        if (_pendingPage != null) return;
        if (FairyGuiPackageLoader.EnsureMenuPages()) { open(); return; }
        _pendingPage = open;
        _pageDeadline = Time.unscaledTime + StageSelectLoadTimeout;
        _view.touchable = false;
        RemoteStartup.GetForStageLoading()?.ShowLoading(this, immediate: true);
    }

    void SetPage(int page)
    {
        void Open()
        {
            ReleaseWeaponPanel();
            FairyGuiMotion.NavigateMenu(_view, page);
            _refreshAt = 0;
        }
        if (page == 0) Open();
        else OpenWhenReady(Open);
    }
    void OpenStageSelect()
    {
        SetPage(0);
        if (!_openingStageSelect)
            StartCoroutine(OpenStageSelectWhenReady());
    }

    IEnumerator OpenStageSelectWhenReady()
    {
        _openingStageSelect = true;
        float deadline = Time.unscaledTime + StageSelectLoadTimeout;
        bool loadingShown = false;
        while (_visible && SceneFSM.Instance && SceneFSM.Instance.CurrentStateEnum == GameState.Menu)
        {
            if (_view.GetController("MenuPage").selectedIndex != 0 || FairyGuiShopBridge.IsOpen || _weaponPanel != null)
            {
                if (loadingShown) _noticeUntil = 0f;
                break;
            }
            if (FairyGuiPackageLoader.EnsureReady("StageSelect"))
            {
                if (loadingShown) _noticeUntil = 0f;
                // Battle settings, the book and reward popups use both packages.
                // Fetch their remaining art while the player selects a level.
                FairyGuiPackageLoader.EnsureMenuPages();
                SceneFSM.Instance.OpenStageSelect();
                break;
            }

            if (Time.unscaledTime >= deadline)
            {
                Notice("关卡界面加载超时，请重试");
                break;
            }

            if (!loadingShown)
            {
                Notice("正在加载关卡界面", StageSelectLoadTimeout);
                loadingShown = true;
            }
            yield return null;
        }
        _openingStageSelect = false;
    }

    void OpenWeaponPanel()
    {
        if (_weaponPanel != null || !_services.Loadout.TryGetSelectedEngineer(out _)) return;
        var user = UserGlobalInfo.Instance;
        if (user == null) return;
        var authoredPage = Page("Weapon");
        var panel = authoredPage ?? UIPackage.CreateObject("MenuPanels", "WeaponWorkbench")?.asCom;
        if (panel == null)
        {
            Notice("武器工作台未载入，请重新打开");
            return;
        }

        RenameWeaponHeading(panel);
        int selected = user.EquippedEngineerWeaponIndex;
        var catalog = panel.GetChild("Catalog").asCom;
        var scroll = catalog.scrollPane;
        var track = panel.GetChild("ScrollTrack");
        var thumb = panel.GetChild("ScrollThumb");
        var catalogFade = panel.GetChild("CatalogFade");
        var preview = panel.GetChild("WeaponPreview").asLoader;
        var weaponShadow = panel.GetChild("WeaponShadow");
        var description = panel.GetChild("WeaponDescription").asTextField;
        description.autoSize = AutoSizeType.Shrink;
        var equip = panel.GetChild("EquipWeapon").asButton;
        ApplyWeaponEquipPlate(equip);
        var weaponIndices = EngineerWeaponEquipment.SelectableIndices;
        int optionCount = weaponIndices.Length;
        if (catalog.numChildren < optionCount)
        {
            var first = catalog.GetChildAt(0);
            var second = catalog.GetChildAt(1);
            float rowHeight = catalog.GetChildAt(2).y - first.y;
            for (int i = catalog.numChildren; i < optionCount; i++)
            {
                if (!(UIPackage.CreateObjectFromURL(first.resourceURL) is GButton entry)) break;
                entry.name = "Weapon" + (i + 1);
                entry.SetXY(i % 2 == 0 ? first.x : second.x, first.y + i / 2 * rowHeight);
                catalog.AddChild(entry);
            }
        }
        while (catalog.numChildren > optionCount) catalog.RemoveChildAt(catalog.numChildren - 1, true);
        catalog.EnsureBoundsCorrect();
        var options = catalog.GetChildren();


        void RefreshSelection(bool renderArt = true)
        {
            for (int i = 0; i < options.Length; i++)
            {
                int index = weaponIndices[i];
                SetLoadoutMarker(options[i].asCom, "Focus", index == selected);
                SetLoadoutMarker(options[i].asCom, "FocusRule", index == selected);
                SetLoadoutMarker(options[i].asCom, "Equipped", index == user.EquippedEngineerWeaponIndex);
            }
            var artSize = renderArt ? _engineerIdle.SetWorkbenchArt(preview, selected) : Vector2.zero;
            if (renderArt && weaponShadow != null)
            {
                weaponShadow.visible = artSize.x > 0f && artSize.y > 0f;
                if (weaponShadow.visible)
                {
                    weaponShadow.width = Mathf.Clamp(artSize.x * .76f, 55f, 262f);
                    weaponShadow.x = preview.x + (preview.width - weaponShadow.width) * .5f;
                    weaponShadow.y = preview.y + (preview.height + artSize.y) * .5f -
                        weaponShadow.height * .72f;
                }
            }
            Text(panel, "WeaponName", EngineerWeaponEquipment.Names[selected]);
            description.text = EngineerWeaponEquipment.Description(selected);
            bool equipped = user.EquippedEngineerWeaponIndex == selected;
            bool owned = user.OwnsEngineerWeapon(selected);
            var gift = ShopGiftPackCatalog.WeaponGiftSource(selected);
            var type = panel.GetChild("WeaponType").asTextField;
            type.autoSize = AutoSizeType.Shrink;
            type.text = gift != null ? $"礼包「{gift.title}」" :
                !owned ? $"未解锁 · {EngineerWeaponEquipment.UnlockDiamondPrice(selected)} 钻石" :
                selected == EngineerWeaponEquipment.StarterCannonIndex ? "初始武器" : "通用武器";
            equip.title = equipped ? "已装备" : owned ? "装备武器" : gift != null ? "礼包获取" : "前往商店";
            equip.touchable = !equipped && (owned || gift == null);
            equip.grayed = !equip.touchable;
        }

        for (int i = 0; i < Mathf.Min(options.Length, optionCount); i++)
        {
            int option = weaponIndices[i];
            var button = options[i].asButton;
            button.title = EngineerWeaponEquipment.Names[option];
            if (button.GetChild("Equipped") is GTextField equippedLabel)
                equippedLabel.text = "✓ 已装备";
            var icon = button.GetChild("icon").asLoader;
            _engineerIdle.SetWorkbenchArt(icon, option);
            button.onClick.Set(() =>
            {
                selected = option;
                RefreshSelection();
                LoadoutMotion?.WeaponPreview(button);
            });
        }

        void RefreshScrollbar()
        {
            bool scrollable = scroll.contentHeight > scroll.viewHeight;
            track.visible = thumb.visible = scrollable;
            if (catalogFade != null)
                catalogFade.visible = scrollable && scroll.percY < .995f;
            if (!scrollable) return;
            thumb.height = Mathf.Max(28, track.height * scroll.viewHeight / scroll.contentHeight);
            thumb.y = track.y + (track.height - thumb.height) * scroll.percY;
        }
        scroll.onScroll.Set(RefreshScrollbar);
        equip.onClick.Set(() =>
        {
            if (UserGlobalInfo.Instance != user) return;
            if (!user.OwnsEngineerWeapon(selected))
            {
                if (ShopGiftPackCatalog.WeaponGiftSource(selected) == null &&
                    FairyGuiShopBridge.OpenWeaponOffer(selected)) CloseWeaponPanel();
                return;
            }
            int previous = user.EquippedEngineerWeaponIndex;
            user.SetEngineerWeapon(selected);
            RefreshSelection(false);
            if (previous != selected && user.EquippedEngineerWeaponIndex == selected)
                LoadoutMotion?.EquippedWeapon(equip);
        });
        panel.GetChild("CloseButton").onClick.Set(CloseWeaponPanel);
        _weaponReturnPage = _view.GetController("MenuPage").selectedIndex;
        _weaponPanel = panel;
        RefreshSelection();
        int selectedSlot = Array.IndexOf(weaponIndices, selected);
        if (selectedSlot >= 0 && selectedSlot < options.Length) scroll.ScrollToView(options[selectedSlot]);
        RefreshScrollbar();
        if (authoredPage != null)
            FairyGuiMotion.NavigateMenu(_view, WeaponPageIndex);
        else
            _view.AddChild(panel);
    }

    static void RenameWeaponHeading(GComponent panel)
    {
        foreach (var child in panel.GetChildren())
        {
            if (child is GTextField label && label.text == "工程师武器") label.text = "武器";
            else if (child is GComponent group) RenameWeaponHeading(group);
        }
    }

    void ApplyWeaponEquipPlate(GButton button)
    {
        // Older MenuPanels packages still have the flat Fill graph.
        var fill = button.GetChild("Fill");
        if (fill == null || button.GetChild("Plate") != null) return;
        var plateSprite = Resources.Load<Sprite>("FairyGUI/WeaponEquipPlate");
        if (!plateSprite) return;
        var plate = new GLoader
        {
            name = "Plate",
            touchable = false,
            fill = FillType.ScaleFree,
            texture = Texture(plateSprite)
        };
        plate.SetSize(button.width, button.height);
        button.AddChildAt(plate, button.GetChildIndex(fill));
        fill.visible = false;
        button.titleColor = new Color32(255, 240, 207, 255);
        button.SetPivot(.5f, .5f);
        button.onTouchBegin.Add(context =>
        {
            if (context.inputEvent.button == 0 && button.touchable)
                button.SetScale(.96f, .96f);
        });
        button.onTouchEnd.Add(() => button.SetScale(1f, 1f));
        button.onRemovedFromStage.Add(() => button.SetScale(1f, 1f));
    }

    void CloseWeaponPanel()
    {
        if (_weaponPanel != null && _weaponPanel == Page("Weapon"))
            SetPage(_weaponReturnPage);
        else
            ReleaseWeaponPanel();
    }

    void ReleaseWeaponPanel()
    {
        if (_weaponPanel != null && _weaponPanel != Page("Weapon"))
        {
            _weaponPanel.RemoveFromParent();
            _weaponPanel.Dispose();
        }
        _weaponPanel = null;
    }

    static void Bind(GComponent parent,string name,Action action){var obj=parent?.GetChild(name);if(obj!=null){obj.touchable=true;obj.onClick.Add(()=>action());}}
    static string Leaf(string path){int slash=(path??"").LastIndexOf('/');return slash<0?path:path.Substring(slash+1);}
    static GObject Deep(GComponent parent,string name)
    {if(parent==null)return null;var obj=parent.GetChild(name);if(obj!=null)return obj;foreach(var child in parent.GetChildren())if(child is GComponent nested){obj=Deep(nested,name);if(obj!=null)return obj;}return null;}
    static void Text(GComponent parent,string name,string text){if(Deep(parent,name) is GTextField field)field.text=text;}
    NTexture Texture(Sprite sprite){if(sprite==null)return null;if(!_textures.TryGetValue(sprite,out var value)){value=new NTexture(sprite){destroyMethod=DestroyMethod.None};_textures.Add(sprite,value);}return value;}
    Panel FindPanel(string name)=>_map==null?null:Array.Find(_map.panels,item=>item.name==name);
    void BindCamp()
    {
        foreach (string name in new[] { "Settings", "Mine", "DailyLogin", "Sidebar" })
            Bind(Page(name), "CloseButton", () => SetPage(0));
        Bind(Page("DailyLogin"), "ClaimButton", () => ClaimDaily(UserGlobalInfo.DailyReward.Login));
        CampRewards?.SetLoginAmounts(_services.Data.loginGoldReward, _services.Data.loginDiamondReward);
        var sidebar = Page("Sidebar");
        Text(sidebar, "Text__TMP___1__2", _services.Data.sidebarGoldReward.ToString());
        Text(sidebar, "Text__TMP__1", _services.Data.sidebarDiamondReward.ToString());
        Bind(sidebar, "OK_3", () => ClaimDaily(UserGlobalInfo.DailyReward.Sidebar));
        Bind(Page("Mine"), "HarvestButton", CollectMine);
        var settings = Page("Settings");
        Bind(settings, "ReturnToMenuButton", () => SetPage(0));
        Bind(settings,"HelpButton",()=>SetPage(12));
        if (_homeLayout != null) Bind(Page("Help"), "Action0", () => SetPage(1));
        FairyGuiSettingsPanel.BindAudioToggles(settings);
    }
    void BindUpgrades()
    {
        var workshop = Page("Upgrade");
        var buildingFrame = workshop?.GetChild("WorkshopFrame")?.asCom;
        if (buildingFrame != null)
        {
            SetLoadoutMarker(_view, "CloseUpgrade", false);
            BindWorkshopFrame(buildingFrame, false);
        }
        else
        {
            Bind(workshop, "BuildingTabButton", () => SetPage(5));
            Bind(workshop, "MagicTabButton", () => SetPage(13));
        }
        BindWorkshopItem(workshop, "Barracks", "提高兵营的生命上限。\n训练出的士兵生命和攻击更高。");
        BindWorkshopItem(workshop, "DarkBarracks", "提高黑暗兵营的生命上限。\n训练出的士兵生命和攻击更高。");
        BindWorkshopItem(workshop, "Sentry", "升级哨塔，提升它的\n生命上限和攻击伤害。");
        BindWorkshopItem(workshop, "Weapon", $"工程师武器每升一级，\n伤害加成提高 {EngineerWeaponEquipment.DamageBonusPercentPerLevel} 个百分点。");
        Bind(workshop, "BarracksUpgradeButton", () => Upgrade(UpgradeBuildingKind.Barracks));
        Bind(workshop, "DarkBarracksUpgradeButton", () => Upgrade(UpgradeBuildingKind.DarkBarracks));
        Bind(workshop, "SentryUpgradeButton", () => Upgrade(UpgradeBuildingKind.Sentry));
        Bind(workshop, "WeaponUpgradeButton", () => UpgradeLevelRules.ConfirmWeaponUpgrade(this,
            success => UpgradeFeedback("Weapon", success), InsufficientFunds("Weapon")));
        var magicUpgrade = Page("MagicUpgrade");
        if (magicUpgrade?.GetChild("DefenseUpgradeButton")?.asButton is GButton defenseButton)
        {
            SetLoadoutMarker(_view, "ReturnMagicUpgradeAction0", false);
            SetLoadoutMarker(_view, "ReturnMagicUpgradeAction4", false);
            defenseButton.GetController("Tone").selectedIndex = 1;
            var magicFrame = magicUpgrade.GetChild("WorkshopFrame")?.asCom;
            if (magicFrame != null)
                BindWorkshopFrame(magicFrame, true);
            else
            {
                Bind(magicUpgrade, "BuildingTabButton", () => SetPage(5));
                Bind(magicUpgrade, "CloseButton", () => SetPage(0));
            }
            Bind(magicUpgrade, "AttackUpgradeButton", () => UpgradeMagic(UpgradeMagicKind.AttackMagic));
            Bind(magicUpgrade, "DefenseUpgradeButton", () => UpgradeMagic(UpgradeMagicKind.DefenseMagic));
            BindStatue(magicUpgrade, "AttackStatue", "升级我，能让每层「狂暴」都更强。踏进扫帚猫的加速阵，你的兵就能跑得更快，出手也更快！");
            BindStatue(magicUpgrade, "DefenseStatue", "升级我，能让每层「勇气」多挡一点伤害。黑暗猫咪自带的四层「虚魇之力」，也能让它每次命中回更多血！");
            return;
        }

        var data=FindPanel("MagicUpgrade");if(data==null)return;
        foreach(var command in data.actions)switch(command.nativeName??Leaf(command.path)){
            case "Build UP":Bind(Page("MagicUpgrade"),command.target,()=>SetPage(5));break;
            case "PWUP":Bind(Page("MagicUpgrade"),command.target,()=>UpgradeMagic(UpgradeMagicKind.AttackMagic));break;
            case "GDUP":Bind(Page("MagicUpgrade"),command.target,()=>UpgradeMagic(UpgradeMagicKind.DefenseMagic));break;
            case "Exit":Bind(Page("MagicUpgrade"),command.target,()=>SetPage(0));break;}
    }

    void BindWorkshopItem(GComponent page, string key, string line)
    {
        var icon = page?.GetChild(key + "Icon")?.asImage;
        var medal = page?.GetChild(key + "Medallion");
        var title = page?.GetChild(key + "Title");
        if (icon == null || medal == null || title == null) return;
        // Include the level badge and title. Stop above the separate purchase button.
        var hit = new GComponent { name = key + "Info", opaque = true };
        hit.SetXY(Mathf.Min(medal.x, title.x), medal.y);
        hit.SetSize(Mathf.Max(medal.x + medal.width, title.x + title.width) - hit.x,
            title.y + title.height - hit.y);
        page.AddChildAt(hit, page.GetChildIndex(title) + 1);
        hit.onClick.Add(() => ShopSecondaryDialogs.StatueDialogue(this, icon.texture,
            Texture(_services.Data.dialogueBubble), line));
    }

    void BindStatue(GComponent page, string name, string line)
    {
        var statue = page.GetChild(name)?.asImage;
        if (statue == null) return;
        // FairyGUI images ignore touch. Cover only the artwork, leaving the upgrade button independent.
        var hit = new GComponent { name = name + "Hit", opaque = true };
        hit.SetXY(statue.x, statue.y);
        hit.SetSize(statue.width, statue.height);
        page.AddChildAt(hit, page.GetChildIndex(statue) + 1);
        hit.onClick.Add(() => ShopSecondaryDialogs.StatueDialogue(this, statue.texture,
            Texture(_services.Data.dialogueBubble), line));
    }

    void BindWorkshopFrame(GComponent frame, bool magic)
    {
        var badge = Page("Upgrade")?.GetChild("BarracksIcon")?.asImage;
        var total = frame.GetChild("TotalLevel");
        if (badge != null && total != null)
        {
            var hit = new GComponent { name = "TotalLevelInfo", opaque = true };
            hit.SetXY(total.x, total.y);
            hit.SetSize(total.width, total.height);
            frame.AddChild(hit);
            hit.onClick.Add(() => ShopSecondaryDialogs.StatueDialogue(this, badge.texture,
                Texture(_services.Data.dialogueBubble), "兵营、黑暗兵营、哨塔中，\n最低等级就是总等级。\n总等级提升后，工程师生命上限\n和法术直接伤害都会提高。"));
        }
        frame.GetController("Section").selectedIndex = magic ? 1 : 0;
        frame.GetChild(magic ? "MagicTabButton" : "BuildingTabButton").touchable = false;
        Bind(frame, magic ? "BuildingTabButton" : "MagicTabButton", () => SetPage(magic ? 5 : 13));
        Bind(frame, "CloseButton", () => SetPage(0));
    }

    void Upgrade(UpgradeBuildingKind kind)
    {
        string item = kind.ToString();
        UpgradeLevelRules.ConfirmUpgrade(this, kind, success => UpgradeFeedback(item, success), InsufficientFunds(item));
    }

    void UpgradeMagic(UpgradeMagicKind kind)
    {
        string item = kind == UpgradeMagicKind.AttackMagic ? "Attack" : "Defense";
        UpgradeLevelRules.ConfirmUpgrade(this, kind, success => UpgradeFeedback(item, success), InsufficientFunds(item));
    }

    Action InsufficientFunds(string item)
    {
        var motion = WorkshopMotion;
        if (motion == null || !motion.HasItem(item)) return null;
        return () =>
        {
            CurrencyFeedbackAudio.PlayWrong();
            motion.Insufficient(item);
            _refreshAt = 0;
        };
    }

    void UpgradeFeedback(string item, bool success)
    {
        if (!success) { CurrencyFeedbackAudio.PlayWrong(); Notice("升级未完成"); }
        else WorkshopMotion?.Upgraded(item);
        _refreshAt = 0;
    }
    void BindLoadouts()
    {
        _view.GetController("MenuPage").onChanged.Add(() => _refreshAt = 0);
        _engineerRoster = null;
        _raceRoster = null;
        if (Page("Spell")?.GetChild("SpellPreview") != null && _view.GetChild("CloseSpell") is GObject oldClose)
            oldClose.visible = false;
        foreach(string type in new[]{"Engineer","Race","Spell"}){
            string kind=type;_loadoutPages[kind]=0;
            if(kind=="Engineer"){
                var page = Page(kind);
                if (page?.GetChild("EngineerRoster") != null)
                {
                    SetLoadoutMarker(_view, "ReturnEngineerAction9", false);
                    _engineerRoster = new FairyGuiEngineerRoster(page, _services.Data.bookCatalog, Texture,
                        id => SelectDefinition("Engineer", id), LoadoutMotion);
                    continue;
                }
                var data=FindPanel(kind);if(data==null)continue;
                for(int i=0;i<5;i++){int slot=i;Bind(Page(kind),"Action"+i,()=>Select(kind,slot));}
                foreach(var action in data.actions){string name=action.nativeName??Leaf(action.path);
                    if(name=="R")Bind(Page(kind),action.target,()=>TurnOptions(kind,-1));if(name=="L")Bind(Page(kind),action.target,()=>TurnOptions(kind,1));
                    if(name=="R (1)")Bind(Page(kind),action.target,()=>SetPage(10));if(name=="L (1)")Bind(Page(kind),action.target,()=>SetPage(9));if(name=="Exit")Bind(Page(kind),action.target,()=>SetPage(0));}
                foreach(var visual in data.visuals)if(visual.path.Contains("/Engineer/")){var old=Page(kind).GetChild(visual.target);if(old!=null)old.visible=false;}
            }else{
                var page = Page(kind);
                if (kind == "Race" && page?.GetChild("RaceBoard") != null)
                {
                    SetLoadoutMarker(_view, "CloseRace", false);
                    _raceRoster = new FairyGuiRaceRoster(page, Texture, raceId =>
                    {
                        SelectDefinition("Race", raceId);
                        RefreshLoadout("Race");
                        _refreshAt = 0;
                    }, LoadoutMotion);
                    continue;
                }
                bool manuscript = kind == "Spell" && page?.GetChild("SpellPreview") != null;
                if (manuscript)
                {
                    EnsureBackpackSpellSlot(page);
                    for (int slot = 0; slot < 3; slot++)
                    {
                        int target = slot;
                        Bind(page, $"SpellSlot{slot + 1}", () =>
                        {
                            LoadoutMotion?.StopFlight();
                            _spellTargetSlot = target;
                            var loadout = _services.Loadout;
                            if (loadout) loadout.UnequipSpell(target);
                            _refreshAt = 0;
                        });
                    }
                    page.onRemovedFromStage.Add(() => _spellTargetSlot = null);
                    Bind(page, "ConfirmSpell", ConfirmPreviewSpell);
                    var catalog = page.GetChild("SpellCatalog")?.asCom;
                    if (catalog != null)
                    {
                        BindSpellGroup(catalog.GetChildAt(0).asCom, 0);
                        var pane = catalog.scrollPane;
                        void SyncSpellPage()
                        {
                            if (pane.isDragged || _loadoutPages["Spell"] == pane.currentPageX) return;
                            _loadoutPages["Spell"] = pane.currentPageX;
                            _refreshAt = 0;
                        }
                        pane.onScroll.Add(SyncSpellPage);
                        pane.onScrollEnd.Add(SyncSpellPage);
                        continue;
                    }
                }
                for(int i=0;i<Capacity(kind);i++){
                    int slot=i;
                    Bind(page,kind+"Option"+(i+1),()=>{
                        if (manuscript) PreviewSpell(_loadoutPages["Spell"] * Capacity("Spell") + slot);
                        else Select(kind,slot);
                    });
                }
                Bind(Page(kind),"PreviousOptionsButton",()=>TurnOptions(kind,-1));Bind(Page(kind),"NextOptionsButton",()=>TurnOptions(kind,1));
                Bind(Page(kind),"PreviousCategoryButton",()=>SetPage(kind=="Race"?11:9));Bind(Page(kind),"NextCategoryButton",()=>SetPage(kind=="Race"?10:11));}
        }
    }
    IEnumerator PreloadRaceArt()
    {
        var resources = ResourceManager.Instance;
        if (!resources || _raceRoster == null) yield break;
        yield return _raceRoster.PreloadArt(resources);
        _refreshAt = 0;
    }

    static int Capacity(string kind)=>kind=="Race"?3:kind=="Engineer"?5:6;
    List<string> DefinitionIds(string kind)
    {
        var ids=new List<string>();var resources=ResourceManager.Instance;if(resources==null)return ids;
        if (kind == "Engineer")
        {
            var user = UserGlobalInfo.Instance;
            if (user != null)
                foreach (var item in resources.EngineerDefinitions)
                    if (item && user.CanSelectEngineer(item.Id)) ids.Add(item.Id);
        }
        else if(kind=="Race"){foreach(var item in resources.RaceDefinitions)if(item!=null)ids.Add(item.Id);}
        else if (kind == "Spell")
        {
            var user = UserGlobalInfo.Instance;
            if (user != null)
                foreach (var item in resources.SpellDefinitions)
                    if (item && user.CanSelectSpell(item.Id)) ids.Add(item.Id);
        }
        return ids;
    }
    void TurnOptions(string kind,int delta){int max=Mathf.Max(0,(DefinitionIds(kind).Count-1)/Capacity(kind));_loadoutPages[kind]=Mathf.Clamp(_loadoutPages[kind]+delta,0,max);_refreshAt=0;}
    public bool SelectDefinition(string kind,string id)
    {
        var loadout=_services.Loadout;var resources=ResourceManager.Instance;if(loadout==null||!loadout.IsReady||resources==null)return false;
        if(kind=="Engineer"&&resources.TryGetEngineer(id,out var engineer))return loadout.SelectEngineer(engineer);
        if(kind=="Race"&&resources.TryGetRace(id,out var race))
        {
            _viewedRaceId = race.Id;
            if (race.PreviewOnly)
            {
                _refreshAt = 0;
                return false;
            }
            if (!UserGlobalInfo.Instance.CanSelectRace(id))
            {
                ShowCatRaceUnlock();
                return false;
            }
            return loadout.SelectRace(race, _services.Data.RaceBaseKey(id));
        }
        if(kind=="Spell"&&resources.TryGetSpell(id,out var spell))return loadout.SelectSpellSmart(spell);return false;
    }
    void Select(string kind,int slot){var ids=DefinitionIds(kind);int index=_loadoutPages[kind]*Capacity(kind)+slot;if(index<ids.Count)SelectDefinition(kind,ids[index]);_refreshAt=0;}
    static GLoader Loader(GComponent parent,string name,float x,float y,float width,float height)
    {var loader=parent.GetChild(name)?.asLoader;if(loader==null){loader=new GLoader{name=name,touchable=false,fill=FillType.Scale,align=AlignType.Center,verticalAlign=VertAlignType.Middle};parent.AddChild(loader);}loader.SetXY(x,y);loader.SetSize(width,height);return loader;}
    static void SetLoadoutMarker(GComponent card, string name, bool visible)
    {
        var marker = card.GetChild(name);
        if (marker != null) marker.visible = visible;
    }

    static void SetLoadoutArt(GLoader loader, NTexture texture)
    {
        if (loader != null && loader.texture != texture) loader.texture = texture;
    }

    void BindSpellGroup(GComponent group, int pageIndex)
    {
        int capacity = Capacity("Spell");
        for (int slot = 0; slot < capacity; slot++)
        {
            int index = pageIndex * capacity + slot;
            Bind(group, "SpellOption" + (slot + 1), () => PreviewSpell(index));
        }
    }

    void PreviewSpell(int index)
    {
        var ids = DefinitionIds("Spell");
        if (index >= ids.Count) return;
        if (_previewSpellId == ids[index]) _spellSelectionPreview?.Replay();
        _previewSpellId = ids[index];
        Page("Spell").GetChild("DescriptionScroll").asCom.scrollPane.ScrollTop();
        _refreshAt = 0;
    }

    void ConfirmPreviewSpell()
    {
        var info = UserGlobalInfo.Instance;
        var resources = ResourceManager.Instance;
        var loadout = _services.Loadout;
        if (info == null || resources == null || loadout == null || !loadout.IsReady ||
            string.IsNullOrEmpty(_previewSpellId) || !resources.TryGetSpell(_previewSpellId, out var spell))
            return;

        if (!info.CanSelectSpell(spell.Id))
        {
            _refreshAt = 0;
            return;
        }

        bool equipped = spell.Id == info.SelectedSpellSlot1Id || spell.Id == info.SelectedSpellSlot2Id || spell.Id == info.SelectedSpellSlot3Id;
        bool changed = equipped || !_spellTargetSlot.HasValue
            ? loadout.SelectSpellSmart(spell)
            : loadout.SelectSpell(_spellTargetSlot.Value, spell);
        if (changed)
        {
            _spellTargetSlot = null;
            info.Learn(Lesson.Equipped);
            LoadoutMotion?.StopFlight();
            RefreshLoadout("Spell");
            // Read the committed slot, including smart replacement and the optional backpack.
            for (int i = 0; !equipped && i < info.SelectableSpellCount; i++)
                if (info.EquippedSpellId(i) == spell.Id)
                {
                    LoadoutMotion?.FlySpell(Page("Spell").GetChild("EquippedSpell" + (i + 1)),
                        Texture(resources.GetSprite(spell.IconKey)));
                    break;
                }
        }
        _refreshAt = 0;
    }

    void RefreshSpellCards(GComponent group, int pageIndex, ResourceManager resources,
        List<string> ids, string firstEquipped, string secondEquipped, string thirdEquipped, int previewIndex)
    {
        int capacity = Capacity("Spell");
        for (int slot = 0; slot < capacity; slot++)
        {
            var button = group.GetChild("SpellOption" + (slot + 1)).asButton;
            int index = pageIndex * capacity + slot;
            if (index >= ids.Count || !resources.TryGetSpell(ids[index], out var spell))
            {
                button.visible = false;
                continue;
            }
            button.visible = true;
            bool equipped = spell.Id == firstEquipped || spell.Id == secondEquipped || spell.Id == thirdEquipped;
            SetLoadoutArt(button.GetChild("icon").asLoader, Texture(resources.GetSprite(spell.IconKey)));
            button.title = spell.DisplayName;
            Text(button, "Equipped", "✓ 已配置");
            SetLoadoutMarker(button, "Equipped", equipped);
            SetLoadoutMarker(button, "Focus", index == previewIndex);
            SetLoadoutMarker(button, "FocusHighlight", index == previewIndex);
        }
    }

    static void EnsureBackpackSpellSlot(GComponent page)
    {
        if (page.GetChild("SpellSlot3") != null) return;
        var template = page.GetChild("SpellSlot1").asButton;
        var packButton = UIPackage.CreateObjectFromURL(template.resourceURL).asButton;
        packButton.name = "SpellSlot3";
        packButton.title = "背包槽";
        page.AddChild(packButton);
        var packIcon = new GLoader { name = "EquippedSpell3", touchable = false,
            fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        packIcon.SetSize(111, 71);
        page.AddChild(packIcon);
    }

    static void LayoutSpellSlots(GComponent page, UserGlobalInfo info)
    {
        for (int i = 0; i < 3; i++)
        {
            var button = page.GetChild("SpellSlot" + (i + 1));
            var icon = page.GetChild("EquippedSpell" + (i + 1));
            bool visible = i < info.SelectableSpellCount;
            button.visible = icon.visible = visible;
            if (!visible) continue;
            float scale = info.HasMagicBackpack ? .70f : 1f;
            float x = info.HasMagicBackpack ? 416 + i * 271 : 416 + i * 408;
            button.SetXY(x, 154);
            button.SetScale(scale, scale);
            icon.SetXY(x + 27 * scale, 154 + 10 * scale);
            icon.SetScale(scale, scale);
        }
    }

    void RefreshSpellManuscript(GComponent page, ResourceManager resources, UserGlobalInfo info, List<string> ids)
    {
        int capacity = Capacity("Spell");
        int lastPage = Mathf.Max(0, (ids.Count - 1) / capacity);
        var catalog = page.GetChild("SpellCatalog")?.asCom;
        if (catalog != null)
        {
            while (catalog.numChildren <= lastPage)
            {
                var next = UIPackage.CreateObject("MenuPanels", "SpellCatalogGroup")?.asCom;
                if (next == null) break;
                int pageIndex = catalog.numChildren;
                next.x = pageIndex * catalog.width;
                BindSpellGroup(next, pageIndex);
                catalog.AddChild(next);
            }
            while (catalog.numChildren > lastPage + 1)
                catalog.RemoveChildAt(catalog.numChildren - 1, true);
            lastPage = Mathf.Min(lastPage, catalog.numChildren - 1);
        }
        int group = _loadoutPages["Spell"] = Mathf.Clamp(_loadoutPages["Spell"], 0, lastPage);
        int start = group * capacity;
        int end = Mathf.Min(start + capacity, ids.Count);
        int previewIndex = ids.IndexOf(_previewSpellId);
        string firstEquipped = info.SelectedSpellSlot1Id;
        string secondEquipped = info.SelectedSpellSlot2Id;
        string thirdEquipped = info.SelectedSpellSlot3Id;
        if (previewIndex < start || previewIndex >= end)
        {
            int equippedIndex = ids.IndexOf(firstEquipped);
            if (equippedIndex < start || equippedIndex >= end) equippedIndex = ids.IndexOf(secondEquipped);
            previewIndex = equippedIndex >= start && equippedIndex < end ? equippedIndex : start;
            _previewSpellId = previewIndex < end ? ids[previewIndex] : null;
            page.GetChild("DescriptionScroll").asCom.scrollPane.ScrollTop();
        }

        if (catalog != null)
        {
            for (int i = 0; i < catalog.numChildren; i++)
                RefreshSpellCards(catalog.GetChildAt(i).asCom, i, resources, ids, firstEquipped, secondEquipped, thirdEquipped, previewIndex);
        }
        else
        {
            RefreshSpellCards(page, group, resources, ids, firstEquipped, secondEquipped, thirdEquipped, previewIndex);
            page.GetChild("PreviousOptionsButton").visible = group > 0;
            page.GetChild("NextOptionsButton").visible = group < lastPage;
        }

        void RefreshEquippedSlot(int slot, string id)
        {
            var icon = page.GetChild("EquippedSpell" + slot).asLoader;
            SetLoadoutArt(icon, !string.IsNullOrEmpty(id) && resources.TryGetSpell(id, out var spell)
                ? Texture(resources.GetSprite(spell.IconKey)) : null);
        }
        LayoutSpellSlots(page, info);
        if (_spellTargetSlot >= info.SelectableSpellCount) _spellTargetSlot = null;
        RefreshEquippedSlot(3, thirdEquipped);
        RefreshEquippedSlot(1, firstEquipped);
        RefreshEquippedSlot(2, secondEquipped);
        int activeSlot = _spellTargetSlot ?? (
            !string.IsNullOrEmpty(_previewSpellId) && _previewSpellId == firstEquipped ? 0 :
            !string.IsNullOrEmpty(_previewSpellId) && _previewSpellId == secondEquipped ? 1 :
            !string.IsNullOrEmpty(_previewSpellId) && _previewSpellId == thirdEquipped ? 2 :
            string.IsNullOrEmpty(firstEquipped) ? 0 : !info.HasMagicBackpack || string.IsNullOrEmpty(secondEquipped) ? 1 : 2);
        for (int slot = 0; slot < info.SelectableSpellCount; slot++)
        {
            if (page.GetChild($"SpellSlot{slot + 1}") is GComponent button)
            {
                SetLoadoutMarker(button, "Focus", slot == activeSlot);
                SetLoadoutMarker(button, "FocusHighlight", slot == activeSlot);
            }
        }
        string pageNumber = $"{group + 1} / {lastPage + 1}";
        Text(page, "SpellPageIndex", lastPage == 0 ? string.Empty :
            catalog == null ? pageNumber : "左右滑动   ·   " + pageNumber);

        var confirm = page.GetChild("ConfirmSpell").asButton;
        bool ready = _services.Loadout != null && _services.Loadout.IsReady;
        _spellSelectionPreview ??= FairyGuiSpellSelectionPreview.Create(page, Texture);
        if (string.IsNullOrEmpty(_previewSpellId) || !resources.TryGetSpell(_previewSpellId, out var preview))
        {
            confirm.visible = false;
            Text(page, "SpellName", "暂无可配置法术");
            Text(page, "SpellCooldown", string.Empty);
            Text(page, "Description", "通关第 1 关可获得初始法术，也可以在商店购买法术。");
            if (_spellSelectionPreview != null) _spellSelectionPreview.Show(null, null, null, resources);
            else SetLoadoutArt(page.GetChild("SpellPreview").asLoader, null);
            return;
        }
        confirm.visible = true;
        Text(page, "SpellName", preview.DisplayName);
        Text(page, "SpellCooldown", $"冷却 {preview.Cooldown:0.#} 秒 · 局内 {EngineerWeaponEquipment.PlayerSpellCost(preview.GoldCost)} 金币");
        var entry = _services.Data?.bookCatalog?.GetSpellEntry(preview.Id);
        Text(page, "Description", string.IsNullOrWhiteSpace(entry?.explainText) ? preview.Description ?? string.Empty : entry.explainText);
        Sprite icon = resources.GetSprite(preview.IconKey);
        if (_spellSelectionPreview != null) _spellSelectionPreview.Show(preview.Id, entry, icon, resources);
        else SetLoadoutArt(page.GetChild("SpellPreview").asLoader, Texture(icon));
        var options = catalog == null ? page : catalog.GetChildAt(group).asCom;
        if (catalog != null) LoadoutMotion?.ShowGrid(options, "icon", .19f);
        LoadoutMotion?.Spell(page.GetChild("SpellBookPreview") ?? page.GetChild("SpellPreview"),
            options.GetChild("SpellOption" + (previewIndex - start + 1)));
        bool equipped = preview.Id == firstEquipped || preview.Id == secondEquipped || preview.Id == thirdEquipped;
        confirm.title = equipped ? "卸下法术" : "装备法术";
        var action = confirm.GetController("Action");
        if (action != null) action.selectedIndex = equipped ? 1 : 0;
        confirm.touchable = ready;
        confirm.grayed = !confirm.touchable;
    }

    void RefreshLoadout(string kind)
    {
        var resources=ResourceManager.Instance;var info=UserGlobalInfo.Instance;if(resources==null||info==null)return;
        if (kind == "Engineer" && _engineerRoster != null)
        {
            _engineerRoster.Refresh(resources, info, _services.Loadout?.IsReady == true);
            return;
        }
        var panel = Page(kind);
        if (kind == "Race" && _raceRoster != null)
        {
            _raceRoster.Refresh(resources, info, _viewedRaceId, _services.Loadout?.IsReady == true);
            return;
        }
        var ids=DefinitionIds(kind);
        if (kind == "Spell" && panel?.GetChild("SpellPreview") != null)
        {
            RefreshSpellManuscript(panel, resources, info, ids);
            return;
        }
        for(int slot=0;slot<Capacity(kind);slot++){
            var host=Page(kind);var hit=host?.GetChild(kind=="Engineer"?"Action"+slot:kind+"Option"+(slot+1));if(hit==null)continue;
            int index=_loadoutPages[kind]*Capacity(kind)+slot;bool valid=index<ids.Count;hit.visible=valid;var box=hit.asCom;if(box==null)continue;
            if(!valid){if(kind=="Engineer")foreach(var child in host.GetChildren())if(child.name.StartsWith("LiveEngineer"+slot,StringComparison.Ordinal))child.visible=false;continue;}
            string id=ids[index],key="";bool selected=false;
            // Selection cards use the framed portrait; IconKey is the full-body menu art.
            if(kind=="Engineer"&&resources.TryGetEngineer(id,out var engineer)){key=engineer.PortraitFrameKey;selected=id==info.SelectedEngineerId;}
            if(kind=="Race"&&resources.TryGetRace(id,out var race)){key=race.IconKey;selected=id==info.SelectedRaceId;}
            if(kind=="Spell"&&resources.TryGetSpell(id,out var spell)){key=spell.IconKey;selected=id==info.SelectedSpellSlot1Id||id==info.SelectedSpellSlot2Id||id==info.SelectedSpellSlot3Id;}
            var sprite=resources.GetSprite(key);
            if(kind!="Engineer"){
                if(hit is GButton button)button.selected=selected;var original=box.GetChildAt(0);original.visible=false;
                // Spell cards paginate, so fit to the slot rather than the original artwork's bounds.
                var icon = kind == "Spell"
                    ? Loader(box, "LiveIcon", 4f, 8f, box.width - 8f, box.height - 16f)
                    : Loader(box, "LiveIcon", original.x, original.y, original.width, original.height);
                icon.texture = Texture(sprite);
                icon.alpha = selected ? 1f : .35f;
                // AddChild appends the live icon above the authored selection marker.
                // Keep the original at index zero and the replacement directly above it.
                box.SetChildIndex(icon,1);
                var marker=box.GetChild("SelectedMarker");
                if(marker!=null)box.SetChildIndex(marker,box.numChildren-1);
            }else{
                var icon=Loader(host,"LiveEngineer"+slot,hit.x,hit.y,hit.width,hit.height);icon.visible=true;icon.texture=Texture(sprite);icon.alpha=selected?1:.35f;
                var check=Loader(host,"LiveEngineer"+slot+"Check",hit.x+hit.width-36,hit.y,36,36);check.url="ui://cgpanl01lr_sprite004";check.visible=selected;}
        }
    }
    void BindBook()
    {
        // The authored button otherwise changes MenuPage before the remote artwork is ready.
        var button = _view.GetChild("Hand_bookButton").asButton;
        button.relatedController = null;
        button.onClick.Add(() => OpenWhenReady(() => _openingBook.Begin(OpenBook)));
        _view.onRemovedFromStage.Add(_openingBook.Cancel);
        _bookPresenter = null;
    }

    void OpenBook()
    {
        _bookPresenter ??= BindBattleBook(Page("Book"), _services.Data, Texture);
        if (_bookPresenter != null) SetPage(3);
        else Notice("图鉴暂时无法打开，请重试");
    }

    internal static FairyGuiBookPresenter BindBattleBook(GComponent book, FairyGuiMenuData data, Func<Sprite,NTexture> texture)
    {
        if (book == null || data?.bookCatalog == null) return null;
        if (book.GetController("Category") == null || book.GetChild("EnemySpread") == null)
        {
            Debug.LogWarning("[图鉴] MenuPanels 版本过旧，请同步图鉴发布包。");
            return null;
        }
        return new FairyGuiBookPresenter(book, data, texture);
    }

    void RefreshBook()
    {
        _bookPresenter?.Refresh();
    }
    void Refresh()
    {
        var info=UserGlobalInfo.Instance;if(info==null)return;
        int page=_view.GetController("MenuPage").selectedIndex;
        string currentPage = _view.GetController("MenuPage").selectedPage;
        if (currentPage == "DailyLogin" || currentPage == "Sidebar") RefreshDailyClaim(info, currentPage == "Sidebar");
        if (_services.Loadout != null && _services.Loadout.IsReady)
        {
            if (!_requestedMainPortraits)
            {
                _requestedMainPortraits = true;
                StartCoroutine(_services.Loadout.PreloadPresentationResources(selectedOnly: true));
            }
            if (page == 9 && !_requestedRaceArt)
            {
                _requestedRaceArt = true;
                StartCoroutine(PreloadRaceArt());
            }
            if ((page == 10 || page == 11 || (page == 9 && Page("Race")?.GetChild("RaceBoard") == null)) && !_requestedLoadoutCatalog)
            {
                _requestedLoadoutCatalog = true;
                StartCoroutine(_services.Loadout.PreloadPresentationResources());
            }
        }
        if (CampRewards?.Playing != true && WorkshopMotion?.Counting != true)
        {
            Text(_view,"GoldBarCount",info.GoldBarCount.ToString("N0",System.Globalization.CultureInfo.InvariantCulture));
            Text(_view,"DiamondCount",info.DiamondCount.ToString("N0",System.Globalization.CultureInfo.InvariantCulture));
        }
        if(page==9||page==10||page==11)RefreshLoadout(page==9?"Race":page==10?"Spell":"Engineer");if(page==3)RefreshBook();
        if (page == 5) RefreshWorkshop(info);
        if (page == 13) RefreshMagicUpgrades(info);
        if(_services.Loadout!=null&&_services.Loadout.IsReady){
            if (_homeLayout != null) RefreshHomeLoadout();
            else if(_services.Loadout.TryGetSelectedRace(out var race))RefreshPortrait("RaceButton",race.IconKey);
        }
    }
    void RefreshHomeLoadout()
    {
        if (_services.Loadout.TryGetSelectedRace(out var race))
        {
            var header = _view.GetChild("RaceHeader").asCom;
            var avatar = header.GetChild("Avatar").asLoader;
            string label;
            switch (race.Id)
            {
                case "mouse_race_1":
                    label = "鼠族";
                    avatar.url = "ui://cgmenu01homeMouseAvatar";
                    break;
                case "Cat":
                    label = "猫族";
                    avatar.url = "ui://cgmenu01homeCatAvatar";
                    break;
                default:
                    label = race.DisplayName;
                    SetLoadoutArt(avatar, Texture(ResourceManager.Instance.GetSprite(race.IconKey)));
                    break;
            }
            header.GetChild("RaceName").asTextField.text = label;
        }
        if (_services.Loadout.TryGetSelectedEngineer(out var engineer))
        {
            var portrait = _view.GetChild("EngineerButton").asCom.GetChild("Portrait").asLoader;
            if (engineer.Id == "mouse_engineer_1")
                portrait.url = "ui://cgmenu01homeEngineerHead";
            else
                SetLoadoutArt(portrait, Texture(ResourceManager.Instance.GetSprite(engineer.PortraitFrameKey)));
        }
    }
    void RefreshMagicUpgrades(UserGlobalInfo info)
    {
        var panel = Page("MagicUpgrade");
        long attackCost = UpgradeLevelRules.GetMagicUpgradeCost(UpgradeMagicKind.AttackMagic, info.AttackMagicLevel);
        long defenseCost = UpgradeLevelRules.GetMagicUpgradeCost(UpgradeMagicKind.DefenseMagic, info.DefenseMagicLevel);
        string attackPrice = info.AttackMagicLevel == int.MaxValue || attackCost > int.MaxValue ? "满级" : attackCost.ToString();
        string defensePrice = info.DefenseMagicLevel == int.MaxValue || defenseCost > int.MaxValue ? "满级" : defenseCost.ToString();
        if (panel?.GetChild("DefenseUpgradeButton") == null)
        {
            Text(panel, "Visual4", info.TotalLevel.ToString());
            Text(panel, "Visual7", attackPrice);
            Text(panel, "Visual12", defensePrice);
            return;
        }

        Text(panel, "TotalLevel", $"总等级 {info.TotalLevel}");
        Text(panel, "AttackLevel", $"Lv. {info.AttackMagicLevel}");
        Text(panel, "DefenseLevel", $"Lv. {info.DefenseMagicLevel}");
        Text(panel.GetChild("AttackUpgradeButton")?.asCom, "Cost", attackPrice);
        Text(panel.GetChild("DefenseUpgradeButton")?.asCom, "Cost", defensePrice);
    }

    void RefreshWorkshop(UserGlobalInfo info)
    {
        var workshop = Page("Upgrade");
        Text(workshop, "TotalLevel", $"总等级 {info.TotalLevel}");
        SetWorkshopUpgrade(workshop, "Barracks", info.BarracksLevel, UpgradeLevelRules.GetUpgradeCost(UpgradeBuildingKind.Barracks, info.BarracksLevel));
        SetWorkshopUpgrade(workshop, "DarkBarracks", info.DarkBarracksLevel, UpgradeLevelRules.GetUpgradeCost(UpgradeBuildingKind.DarkBarracks, info.DarkBarracksLevel));
        SetWorkshopUpgrade(workshop, "Sentry", info.SentryTowerLevel, UpgradeLevelRules.GetUpgradeCost(UpgradeBuildingKind.Sentry, info.SentryTowerLevel));

        int level = info.EngineerWeaponLevel;
        long cost = UpgradeLevelRules.GetWeaponUpgradeCost(level);
        SetWorkshopUpgrade(workshop, "Weapon", level, cost);
        long bonus = EngineerWeaponEquipment.DamageBonusPercent(level);
        Text(workshop, "WeaponDamage", level < int.MaxValue && cost <= int.MaxValue
            ? $"伤害 +{bonus}% → +{bonus + EngineerWeaponEquipment.DamageBonusPercentPerLevel}%"
            : $"伤害 +{bonus}%");
    }

    static void SetWorkshopUpgrade(GComponent workshop, string item, int level, long cost)
    {
        Text(workshop, item + "Level", level.ToString());
        var button = workshop.GetChild(item + "UpgradeButton")?.asButton;
        if (button == null) return;

        if (level == int.MaxValue || cost > int.MaxValue)
        {
            Text(button, "Action", "满级");
            Text(button, "Cost", "");
            if (button.GetChild("Currency") is GObject currency) currency.visible = false;
            button.touchable = false;
        }
        else
        {
            Text(button, "Action", "升级");
            Text(button, "Cost", cost.ToString("N0"));
            if (button.GetChild("Currency") is GObject currency) currency.visible = true;
            button.touchable = true;
        }
    }

    void RefreshPortrait(string buttonName,string key)
    {var button=_view.GetChild(buttonName)?.asCom;if(button==null||button.numChildren==0)return;var sprite=ResourceManager.Instance.GetSprite(key);if(sprite==null)return;var old=button.GetChildAt(0);old.visible=false;Loader(button,"LivePortrait",old.x,old.y,old.width,old.height).texture=Texture(sprite);}
    void CollectMine()
    {
        if (CampRewards?.Playing == true) return;
        var info = UserGlobalInfo.Instance;
        if (!DailyRecruitment.Ready(info)) return;
        var (gold, diamond) = info.CollectMine();
        if (gold == 0 && diamond == 0) return;
        info.Learn(Lesson.Mine);
        if (CampRewards == null || !CampRewards.Play(Page("Mine"), gold, diamond))
            ShopSecondaryDialogs.CurrencyReward(gold, diamond);
        RefreshMineIncome();
    }
    void RefreshMineIncome()
    {
        var info=UserGlobalInfo.Instance;if(info==null)return;
        var mine=Page("Mine");if(mine==null)return;
        var status=info.GetMineStatus();
        SetMineRow(mine,"GoldResourceRow",UserGlobalInfo.MineGoldPerHour,status.GoldWhole,status.GoldCapacity,status.GoldProgress);
        SetMineRow(mine,"DiamondResourceRow",info.CurrentMineDiamondPerHour,status.DiamondWhole,status.DiamondCapacity,status.DiamondProgress);
    }
    void SetMineRow(GComponent mine,string rowName,float rate,float whole,double capacity,float progress)
    {
        var row=mine.GetChild(rowName)?.asCom;if(row==null)return;
        if (_homeLayout != null)
        {
            bool diamond = rowName == "DiamondResourceRow";
            float fill = _homeLayout.Camp.MineFill(diamond);
            CampRewards.AnimateStorage(diamond, fill, capacity, ref whole, ref progress);
        }
        if(row.GetChild("ProductionRate") is GTextField rateText)rateText.text=$"{rate:0} / 小时";
        if(row.GetChild("StorageValue") is GTextField valueText)valueText.text=$"库存 {whole} / {(int)capacity}";
        var bar=row.GetChild("StorageProgress")?.asProgress;if(bar!=null)bar.value=progress*100f;
    }
    void RefreshMiningRat()
    {
        if(_view.GetController("MenuPage").selectedIndex!=4){_mineOpen=false;return;}
        bool opening=!_mineOpen;
        if(opening){_mineOpen=true;_mineStartedAt=Time.unscaledTime;}
        var mine=Page("Mine");var data=_services.Data;
        if(mine==null)return;
        var authored=mine.GetChild("MiningRat")?.asCom;
        var authoredFrame=authored?.GetChild("Frame")?.asLoader;
        if(authored!=null)
        {
            var loop=authored.GetTransition("MiningLoop");
            if(opening||loop!=null&&!loop.playing)loop?.Play(-1,0,null);
            // A named component alone does not guarantee a usable published atlas.
            // Interrupted page exits can also leave the nested component transparent.
            if(authoredFrame?.texture!=null)
            {
                authored.visible=true;authored.alpha=1;
                authoredFrame.visible=true;authoredFrame.alpha=1;
                var fallback=mine.GetChild("LiveMiningRat");if(fallback!=null)fallback.visible=false;
                return;
            }
            authored.visible=false;
        }
        if(data.mineRatFrames==null||data.mineRatFrames.Length==0)return;
        var rat=mine.GetChild("LiveMiningRat")?.asLoader;
        if(rat==null)
        {
            rat=Loader(mine,"LiveMiningRat",data.mineRatPosition.x,data.mineRatPosition.y,data.mineRatSize.x,data.mineRatSize.y);
            var background=mine.GetChild("Hang_up_back_0");
            if(background!=null)mine.SetChildIndex(rat,mine.GetChildIndex(background)+1);
        }
        int frame=Mathf.FloorToInt((Time.unscaledTime-_mineStartedAt)/Mathf.Max(.01f,data.mineRatFrameDuration))%data.mineRatFrames.Length;
        var sprite=data.mineRatFrames[frame];
        if(sprite!=null)rat.texture=MiningTexture(sprite);
        rat.visible=rat.texture!=null;rat.alpha=1;
    }
    NTexture MiningTexture(Sprite sprite)
    {
        if(sprite==null)return null;
        if(_miningFrames.TryGetValue(sprite,out var texture))return texture;
        // The original sheet has equal-sized cells. textureRect only covers the
        // tight mesh's changing UV bounds; using it makes GLoader refit each pose.
        // Keep the transparent cell margins so scale and foot position stay fixed.
        Rect cell=sprite.rect;
        cell.y=sprite.texture.height-cell.yMax;
        texture=new NTexture(sprite.texture,cell){destroyMethod=DestroyMethod.None};
        _miningFrames.Add(sprite,texture);return texture;
    }
    void BindSidebar()
    {
        _sidebar = DouyinSidebarRevisit.Instance;
        if (_sidebar)
        {
            _sidebar.SidebarSupportChanged += SyncSidebarEntry;
            _sidebar.SidebarReturnStateChanged += RefreshSidebarReturn;
            _sidebar.SidebarRequestFailed += SidebarRequestFailed;
        }
        // 检测可能早于主菜单资源加载，也可能稍后才返回。
        SyncSidebarEntry(_sidebar && _sidebar.IsSidebarSupported);
    }

    void UnbindSidebar()
    {
        if (!_sidebar) return;
        _sidebar.SidebarSupportChanged -= SyncSidebarEntry;
        _sidebar.SidebarReturnStateChanged -= RefreshSidebarReturn;
        _sidebar.SidebarRequestFailed -= SidebarRequestFailed;
        _sidebar = null;
    }

    void SyncSidebarEntry(bool supported)
    {
        var entry = _view.GetChild("chebianlanButton");
        if (entry != null) entry.visible = entry.touchable = supported;
        if (!supported && _view.GetController("MenuPage").selectedPage == "Sidebar") SetPage(0);
        _refreshAt = 0;
    }

    void RefreshSidebarReturn(bool returned) => _refreshAt = 0;

    void SidebarRequestFailed(int code, string message)
    {
        if (_visible) Notice("暂时无法打开侧边栏，请重试", 2.5f);
    }

    void RefreshDailyClaim(UserGlobalInfo info, bool sidebar)
    {
        var page = Page(sidebar ? "Sidebar" : "DailyLogin");
        var button = page.GetChild(sidebar ? "OK_3" : "ClaimButton");
        bool claimed = info.HasClaimedToday(sidebar ? UserGlobalInfo.DailyReward.Sidebar : UserGlobalInfo.DailyReward.Login);
        button.touchable = !claimed && DailyRecruitment.Ready(info) && CampRewards?.Playing != true;
        FairyGuiCampRewards.SetClaimed(page, button, claimed);
        if (!sidebar) return;
        bool returned = _sidebar && _sidebar.IsReturnedFromSidebar;
        button.touchable &= _sidebar && _sidebar.IsSidebarSupported;
        var label = button.asCom?.GetChild("SidebarAction");
        if (label != null) label.text = returned ? "领取奖励" : "去首页侧边栏";
        var hint = page.GetChild("Text__TMP__4").asTextField;
        hint.visible = !claimed;
        hint.text = returned ? "已从侧边栏进入" : "在首页侧边栏点击本游戏返回";
    }

    void ClaimDaily(UserGlobalInfo.DailyReward reward)
    {
        var info = UserGlobalInfo.Instance;
        if (!DailyRecruitment.Ready(info) || CampRewards?.Playing == true || info.HasClaimedToday(reward)) return;
        bool sidebar = reward == UserGlobalInfo.DailyReward.Sidebar;
        if (sidebar && (!_sidebar || !_sidebar.IsSidebarSupported))
        {
            SyncSidebarEntry(false);
            Notice("当前环境暂不支持侧边栏");
            return;
        }
        if (sidebar && !_sidebar.IsReturnedFromSidebar)
        {
            SetPage(0);
            _sidebar.NavigateToSidebarFromUserClick();
            return;
        }
        var config = _services.Data;
        int gold = sidebar ? config.sidebarGoldReward : config.loginGoldReward;
        int diamond = sidebar ? config.sidebarDiamondReward : config.loginDiamondReward;
        if (!info.TryClaimDailyReward(reward, gold, diamond)) return;
        RefreshDailyClaim(info, sidebar);
        if (CampRewards != null && CampRewards.Play(Page(sidebar ? "Sidebar" : "DailyLogin"), gold, diamond)) return;
        SetPage(0);
        ShopSecondaryDialogs.CurrencyReward(gold, diamond);
    }
    void ShowCatStarters(UserGlobalInfo info)
    {
        var starters = new List<ShopProductDefinition>(7);
        foreach (string id in info.CatStarterTroopIds)
            if (ShopProductCatalog.TryGetProduct("troop/" + id, out var product))
                starters.Add(product);
        if (starters.Count != 7) return;
        ShopSecondaryDialogs.Reveal(this, "猫族初始阵容",
            (panel, motion) => FairyGuiCatUnlock.DrawStarters(panel, starters, BindStarter, motion));

        void BindStarter(GImage portrait, ShopProductDefinition product)
        {
            string key = product.recruitIcon;
            // 部分英雄没有招募头像，使用图鉴中的同一张兵种卡。
            if (string.IsNullOrEmpty(key))
                foreach (var entry in _services.Data.bookCatalog.Entries)
                    if (entry.id == product.bookEntryId)
                    {
                        key = entry.avatarSpriteKey;
                        break;
                    }
            if (!string.IsNullOrEmpty(key)) BindMenuSprite(portrait, key);
        }
    }

    void ShowCatRaceUnlock()
    {
        var info = UserGlobalInfo.Instance;
        if (info == null) return;
        string placement = RewardedAdSettings.Resolve(RewardedAdSettings.Current?.homeGoldAdUnitId, _services.Data.goldAdUnitId);
        int bars = _services.Data.goldAdReward;
        bool available = !string.IsNullOrEmpty(placement) && bars > 0;
        ShopSecondaryDialogs.Reveal(this, "解锁猫族", (panel, motion) =>
            FairyGuiCatUnlock.Draw(panel, info, BindMenuSprite,
                Texture(Resources.Load<Sprite>("FairyGUI/StageScrollCompass")), motion, available ? bars : 0,
                report => DouyinRewardedVideoAd.ShowWithResult(placement, completed =>
                {
                    // 发奖不依赖弹窗是否仍然打开。统一的广告回调已校验玩家并记录进度。
                    if (completed) ShopSecondaryDialogs.GrantCurrency(info, bars, 0, showRewardPopup: false);
                    if (!this || !_visible || !motion.Active || !info || info != UserGlobalInfo.Instance) return;
                    _refreshAt = 0;
                    report(completed);
                })),
            () =>
            {
                if (_visible && info && info == UserGlobalInfo.Instance && info.CatRaceUnlocked)
                    ShowCatStarters(info);
            }, available ? "观看广告" : "广告暂未开放", available);
    }

    void BindMenuSprite(GImage image, string key)
    {
        var resources = ResourceManager.Instance;
        if (!resources) return;
        var sprite = resources.GetSprite(key);
        if (sprite) image.texture = Texture(sprite);
        else StartCoroutine(LoadSprite());

        IEnumerator LoadSprite()
        {
            yield return resources.LoadPresentationSprite(key);
            if (resources && !image.isDisposed) image.texture = Texture(resources.GetSprite(key));
        }
    }

    void RewardedAd(bool diamond)
    {
        var data = _services.Data;
        var placements = RewardedAdSettings.Current;
        string placement = RewardedAdSettings.Resolve(diamond ? placements?.homeDiamondAdUnitId : placements?.homeGoldAdUnitId,
            diamond ? data.diamondAdUnitId : data.goldAdUnitId);
        ShopSecondaryDialogs.ConfirmCurrencyVideo(this, placement, diamond,
            diamond ? data.diamondAdReward : data.goldAdReward);
    }
    void Notice(string message, float duration = 1.5f)
    {if(_notice==null){_notice=new GTextField{name="MenuNotice",touchable=false,autoSize=AutoSizeType.None,align=AlignType.Center,verticalAlign=VertAlignType.Middle};_notice.SetXY(660,65);_notice.SetSize(600,60);var format=_notice.textFormat;format.font="Noto Sans SC Medium";format.size=30;format.color=new Color(1,.3f,.2f);_notice.textFormat=format;_view.AddChild(_notice);}_notice.text=message;_notice.visible=true;_noticeUntil=Time.unscaledTime+duration;}
    void FitToScreen()
    {
        // Scale the complete authored composition once. Screen.safeArea must not
        // shrink this full-screen scene and leave an artificial border around it.
        var root=GRoot.inst;
        float scale=Mathf.Max(root.width/1920f,root.height/824f);
        _view.SetScale(scale,scale);
        _view.SetXY((root.width-1920*scale)/2,(root.height-824*scale)/2);
        if (_homeLayout != null)
        {
            if (scale > 0)
                _homeLayout.Fit(new Rect(-_view.x / scale, -_view.y / scale, root.width / scale, root.height / scale));
            FitLocalOverlays(root);
            return;
        }
        // Protect the two left-side entry targets without scaling the entire
        // scene into the safe area or moving the gate/start composition.
        Rect safe = FairyGuiViewport.RootSafe;
        float safeLeft = safe.xMin;
        float entryLeft=_view.GlobalToLocal(root.LocalToGlobal(new Vector2(safeLeft,0))).x+12;
        foreach(var entry in _leftEntryDesignX)_view.GetChild(entry.Key).x=Mathf.Max(entry.Value,entryLeft);
        var topBar=_view.GetChild("TopBar");
        if(topBar!=null)
        {
            float safeTop = safe.yMin;
            float safeRight = safe.xMax;
            var topLeft=_view.GlobalToLocal(root.LocalToGlobal(new Vector2(safeLeft,safeTop)));
            float right=_view.GlobalToLocal(root.LocalToGlobal(new Vector2(safeRight,0))).x;
            float left=Mathf.Max(40,topLeft.x+12);
            float headerScale=Mathf.Min(1,Mathf.Max(1,right-left-12)/FairyGuiMenuTopBar.Width);
            topBar.SetScale(headerScale,headerScale);
            topBar.SetXY(left,Mathf.Max(8,topLeft.y+8));
        }
        var background=_view.GetChild("Backdrop_0");
        if(background!=null){background.SetXY(0,0);background.SetSize(1920,824);}
        FitLocalOverlays(root);
    }

    void FitLocalOverlays(GRoot root)
    {
        bool fallbackWeapon = _weaponPanel != null && _weaponPanel != Page("Weapon");
        if (!fallbackWeapon && (_notice == null || !_notice.visible)) return;
        Rect safe = FairyGuiViewport.RootSafe;
        Vector2 min = _view.GlobalToLocal(root.LocalToGlobal(safe.min));
        Vector2 max = _view.GlobalToLocal(root.LocalToGlobal(safe.max));
        var local = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        if (fallbackWeapon) FairyGuiViewport.FitCentered(_weaponPanel, local, 1f);
        if (_notice != null && _notice.visible)
        {
            float scale = Mathf.Min(1f, local.width / (_notice.width + 32f));
            _notice.SetScale(scale, scale);
            _notice.SetXY(local.center.x - _notice.width * scale * .5f, local.yMin + 65f * scale);
        }
    }
#if !UNITY_EDITOR && (UNITY_WEBGL || UNITY_ANDROID || UNITY_IOS)
    void OnApplicationFocus(bool focused)
    {
        if (focused) FairyGuiViewport.InvalidateHostGeometry();
    }
#endif
    void Hide(){tutorial.Dispose();ReleaseWeaponPanel();ShopSecondaryDialogs.CloseOwnedBy(this);FairyGuiMotion.Reset(_view);_view?.RemoveFromParent();if(_view!=null)_view.GetController("MenuPage").selectedIndex=0;_visible=false;FairyGuiShopBridge.Close();FairyGuiCameraVisibility.Refresh();}
    void OnDestroy(){UnbindSidebar();RemoteStartup.Instance?.HideLoading(this);Hide();_view?.Dispose();_engineerIdle.Dispose();foreach(var texture in _miningFrames.Values)texture.Dispose();foreach(var texture in _textures.Values)texture.Dispose();if(_instance==this)_instance=null;}
}
