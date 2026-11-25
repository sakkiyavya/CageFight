using System;
using System.Collections;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>FairyGUI presenter: uses domain services, never legacy scene UI objects.</summary>
[DefaultExecutionOrder(11000)]
public sealed class FairyGuiMenuBridge : MonoBehaviour
{
    static FairyGuiMenuBridge _instance;
    GComponent _view, _weaponPanel;
    Action _openWeaponPanel;
    readonly Dictionary<string,float> _leftEntryDesignX=new Dictionary<string,float>();
    FairyGuiMenuServices _services;
    bool _visible,_warned,_preloading;
    float _retryAt,_refreshAt,_noticeUntil;
    int _page=-1,_bookState=-1;
    GTextField _notice;
    bool _mineOpen;
    float _mineStartedAt;
    readonly Dictionary<string,int> _loadoutPages=new Dictionary<string,int>();
    readonly Dictionary<Sprite,NTexture> _textures=new Dictionary<Sprite,NTexture>();
    readonly Dictionary<Sprite,NTexture> _miningFrames=new Dictionary<Sprite,NTexture>();
    readonly List<BookEntry> _entries=new List<BookEntry>();
    FairyGuiBookPresenter _bookPresenter;
    PresentationMap _map;
    readonly FairyGuiEngineerIdle _engineerIdle = new FairyGuiEngineerIdle();
    static readonly string[] Categories={"mouse","cat","chicken","goat","magic","en"};
    [Serializable] sealed class PresentationMap { public Panel[] panels; }
    [Serializable] sealed class Panel { public string name; public Visual[] visuals; public Command[] actions; }
    [Serializable] sealed class Visual { public string target,path; }
    [Serializable] sealed class Command { public string target,path,nativeName; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics(){_instance=null;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Bootstrap()
    {if(_instance!=null)return;var host=new GameObject(nameof(FairyGuiMenuBridge));DontDestroyOnLoad(host);_instance=host.AddComponent<FairyGuiMenuBridge>();}
    void LateUpdate()
    {
        bool wanted=SceneFSM.Instance!=null&&SceneFSM.Instance.CurrentStateEnum==GameState.Menu&&!SceneFSM.Instance.IsTransitioning;
        if(!wanted){if(_visible)Hide();return;}
        if(_view==null){if(Time.unscaledTime<_retryAt)return;_retryAt=Time.unscaledTime+1;if(!EnsureView())return;}
        if(!_visible){GRoot.inst.AddChild(_view);_visible=true;FairyGuiCameraVisibility.Refresh();}
        FitToScreen();RefreshMiningRat();if(_view.GetController("MenuPage").selectedIndex==4)RefreshMineIncome();if(!ShopSecondaryDialogs.IsOpen&&Input.GetKeyDown(KeyCode.Escape))SetPage(0);
        if(_notice!=null)_notice.visible=Time.unscaledTime<_noticeUntil;
        if(Time.unscaledTime>=_refreshAt){_refreshAt=Time.unscaledTime+.15f;Refresh();}
        if (_services.Loadout != null && _services.Loadout.IsReady && UserGlobalInfo.Instance != null)
        {
            var button = _view.GetChild("EngineerButton")?.asCom;
            int weaponIndex = -1;
            if (_services.Loadout.TryGetSelectedEngineer(out var idleEngineer))
            {
                _engineerIdle.Update(button, idleEngineer, Texture);
                int equipped = UserGlobalInfo.Instance.EquippedEngineerWeaponIndex;
                weaponIndex = equipped != 0
                    ? equipped
                    : EngineerWeaponEquipment.StarterIndex(idleEngineer.Id);
            }

            bool weaponVisible = button != null && _view.GetController("MenuPage").selectedIndex == 0 &&
                !FairyGuiShopBridge.IsOpen;
            _engineerIdle.UpdateWeapon(button, weaponIndex, weaponVisible, _openWeaponPanel);
        }
    }
    bool EnsureView()
    {
        try
        {
            _services=FairyGuiMenuServices.Ensure();
            if(_services.Data==null||_services.Data.bookCatalog==null)throw new InvalidOperationException("Missing FairyGUI/MenuData asset: run dependency migration");
            RegisterFont();GRoot.inst.SetContentScaleFactor(1920,824,UIContentScaler.ScreenMatchMode.MatchWidthOrHeight);
            foreach(string name in new[]{"Shop","MenuPanels","StageSelect","MainMenu"})if(!FairyGuiPackageLoader.EnsureReady(name))return false;
            _view=UIPackage.CreateObject("MainMenu","MenuMain")?.asCom;if(_view==null)throw new InvalidOperationException("Missing MainMenu/MenuMain");
            _leftEntryDesignX.Clear();
            foreach(string name in new[]{"RaceButton","Magic_ChooseButton"})
            {var entry=_view.GetChild(name);if(entry!=null)_leftEntryDesignX[name]=entry.x;}
            var map=Resources.Load<TextAsset>("FairyGUI/MenuMigrationMap");if(map!=null)_map=JsonUtility.FromJson<PresentationMap>(map.text);
            BookProgress.RegisterCatalog(_services.Data.bookCatalog);
            foreach(string cat in Categories){var list=_services.Data.bookCatalog.GetEntriesByCategory(cat);list.Sort((a,b)=>a.star.CompareTo(b.star));_entries.AddRange(list);}
            Bind(_view,"BeginButton",()=>{SetPage(0);SceneFSM.Instance.OpenStageSelect();});
            Bind(_view,"ShooppingButton",()=>{SetPage(0);FairyGuiShopBridge.Open();});
            var topBar = FairyGuiMenuTopBar.Install(_view);
            Bind(topBar,"Get_Coin_8",()=>RewardedAd(false));Bind(topBar,"Get_Diamond_10",()=>RewardedAd(true));
            _openWeaponPanel = OpenWeaponPanel;
            BindSettings();BindUpgrades();BindLoadouts();BindBook();
            Bind(Page("DailyLogin"),"ClaimButton",ClaimLogin);Bind(Page("Sidebar"),"OK_3",()=>DouyinSidebarRevisit.Instance?.NavigateToSidebarFromUserClick());
            Bind(Page("Mine"),"HarvestButton",CollectMine);
            foreach(string name in new[]{"Settings","Book","Mine","Upgrade","DailyLogin","Sidebar","Engineer","Race","Spell"})
            {Bind(Page(name),"CloseButton",()=>SetPage(0));Bind(Page(name),"ReturnToMenuButton",()=>SetPage(0));}
            FairyGuiMotion.Install(_view,true);
            return true;
        }
        catch(Exception e){_view?.Dispose();_view=null;_entries.Clear();if(!_warned)Debug.LogError("[MainMenu] Initialization failed: "+e);_warned=true;return false;}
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
    void SetPage(int page){CloseWeaponPanel();FairyGuiMotion.NavigateMenu(_view,page);_refreshAt=0;}
    void OpenWeaponPanel()
    {
        if (_weaponPanel != null || !_services.Loadout.TryGetSelectedEngineer(out var engineer)) return;
        int weaponIndex = EngineerWeaponEquipment.StarterIndex(engineer.Id);
        if (UserGlobalInfo.Instance == null) return;
        var panel = UIPackage.CreateObject("MenuPanels", "SpellSelectionPanel")?.asCom;
        if (panel == null) return;

        _weaponPanel = panel;
        panel.opaque = true;
        Text(panel, "Text (TMP)", "选择工程师武器");
        const int slotsPerPage = 6;
        int optionCount = 1 + EngineerWeaponEquipment.Names.Length - EngineerWeaponEquipment.EchoBellIndex;
        int pageCount = (optionCount + slotsPerPage - 1) / slotsPerPage;
        int equipped = UserGlobalInfo.Instance.EquippedEngineerWeaponIndex;
        int page = equipped == 0 ? 0 : (equipped - EngineerWeaponEquipment.EchoBellIndex + 1) / slotsPerPage;
        var previous = panel.GetChild("PreviousOptionsButton");
        var next = panel.GetChild("NextOptionsButton");
        panel.GetChild("PreviousCategoryButton").visible = false;
        panel.GetChild("NextCategoryButton").visible = false;
        var pageNumber = new GTextField { touchable = false, align = AlignType.Center, autoSize = AutoSizeType.None };
        var pageFormat = pageNumber.textFormat;
        pageFormat.font = "Noto Sans SC Medium";
        pageFormat.size = 19;
        pageFormat.color = new Color32(65, 38, 18, 255);
        pageNumber.textFormat = pageFormat;
        pageNumber.SetXY((panel.width - 100) * .5f, 652);
        pageNumber.SetSize(100, 30);
        pageNumber.visible = pageCount > 1;
        panel.AddChild(pageNumber);

        var refreshSlots = new Action[slotsPerPage];
        int SelectionAt(int slot)
        {
            int option = page * slotsPerPage + slot;
            return option == 0 ? 0 : EngineerWeaponEquipment.EchoBellIndex + option - 1;
        }
        void RefreshPage()
        {
            foreach (var refresh in refreshSlots) refresh();
            previous.visible = page > 0;
            next.visible = page < pageCount - 1;
            pageNumber.text = $"{page + 1} / {pageCount}";
        }

        for (int i = 0; i < slotsPerPage; i++)
        {
            int slot = i;
            var button = panel.GetChild("SpellOption" + (i + 1)).asButton;
            button.GetChildAt(0).visible = false;
            button.touchable = true;
            // The original full-slot check covers the icon. Use a compact status label instead.
            button.changeStateOnClick = false;
            button.selected = false;
            var icon = Loader(button, "WeaponIcon", 15, 33, 116, 82);
            var title = new GTextField { touchable = false };
            var format = title.textFormat;
            format.font = "Noto Sans SC Medium";
            format.size = 24;
            format.color = new Color32(65, 38, 18, 255);
            title.textFormat = format;
            title.autoSize = AutoSizeType.None;
            title.align = AlignType.Center;
            title.SetXY(0, 121);
            title.SetSize(button.width, 35);
            button.AddChild(title);
            var status = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center
            };
            format.size = 18;
            status.textFormat = format;
            status.SetXY(0, 151);
            status.SetSize(button.width, 26);
            button.AddChild(status);
            refreshSlots[i] = () =>
            {
                int selection = SelectionAt(slot);
                button.visible = selection < EngineerWeaponEquipment.Names.Length;
                if (!button.visible) return;
                int index = selection == 0 ? weaponIndex : selection;
                icon.texture = _engineerIdle.WeaponIcon(index);
                title.text = index < 0 ? "默认武器" : EngineerWeaponEquipment.Names[index];
                status.text = UserGlobalInfo.Instance.EquippedEngineerWeaponIndex == selection
                    ? "已装备" : selection != 0 ? "通用武器" : "初始武器";
            };
            button.onClick.Add(() =>
            {
                UserGlobalInfo.Instance.SetEngineerWeapon(SelectionAt(slot));
                RefreshPage();
            });
        }
        Bind(panel, "PreviousOptionsButton", () => { if (page > 0) { page--; RefreshPage(); } });
        Bind(panel, "NextOptionsButton", () => { if (page < pageCount - 1) { page++; RefreshPage(); } });
        RefreshPage();
        Bind(panel, "CloseButton", CloseWeaponPanel);
        _view.AddChild(panel);
    }

    void CloseWeaponPanel()
    {
        _weaponPanel?.RemoveFromParent();
        _weaponPanel?.Dispose();
        _weaponPanel = null;
    }

    static void Bind(GComponent parent,string name,Action action){var obj=parent?.GetChild(name);if(obj!=null){obj.touchable=true;obj.onClick.Add(()=>action());}}
    static string Leaf(string path){int slash=(path??"").LastIndexOf('/');return slash<0?path:path.Substring(slash+1);}
    static GObject Deep(GComponent parent,string name)
    {if(parent==null)return null;var obj=parent.GetChild(name);if(obj!=null)return obj;foreach(var child in parent.GetChildren())if(child is GComponent nested){obj=Deep(nested,name);if(obj!=null)return obj;}return null;}
    static void Text(GComponent parent,string name,string text){if(Deep(parent,name) is GTextField field)field.text=text;}
    NTexture Texture(Sprite sprite){if(sprite==null)return null;if(!_textures.TryGetValue(sprite,out var value)){value=new NTexture(sprite){destroyMethod=DestroyMethod.None};_textures.Add(sprite,value);}return value;}
    Panel FindPanel(string name)=>_map==null?null:Array.Find(_map.panels,item=>item.name==name);
    void BindSettings()
    {
        Bind(Page("Settings"),"HelpButton",()=>SetPage(12));
        foreach(string setting in new[]{"Sound","Music"}){string key=setting;var toggle=Page("Settings")?.GetChild(key+"Toggle")?.asButton;if(toggle==null)continue;
            toggle.selected=PlayerPrefs.GetInt("CageFight."+key+"Enabled",1)!=0;
            toggle.onClick.Add(()=>{PlayerPrefs.SetInt("CageFight."+key+"Enabled",toggle.selected?1:0);PlayerPrefs.Save();ApplyAudio();});}
    }
    void ApplyAudio(){if(AudioManager.Instance!=null)foreach(var source in AudioManager.Instance.GetComponentsInChildren<AudioSource>(true))source.mute=PlayerPrefs.GetInt("CageFight."+(source.name=="MusicChannel"?"Music":"Sound")+"Enabled",1)==0;}
    void BindUpgrades()
    {
        Bind(Page("Upgrade"),"BuildingTabButton",()=>SetPage(5));Bind(Page("Upgrade"),"MagicTabButton",()=>SetPage(13));
        Bind(Page("Upgrade"),"BarracksUpgradeButton",()=>Upgrade(UpgradeBuildingKind.Barracks));Bind(Page("Upgrade"),"DarkBarracksUpgradeButton",()=>Upgrade(UpgradeBuildingKind.DarkBarracks));Bind(Page("Upgrade"),"SentryUpgradeButton",()=>Upgrade(UpgradeBuildingKind.Sentry));
        var data=FindPanel("MagicUpgrade");if(data==null)return;
        foreach(var command in data.actions)switch(command.nativeName??Leaf(command.path)){
            case "Build UP":Bind(Page("MagicUpgrade"),command.target,()=>SetPage(5));break;
            case "PWUP":Bind(Page("MagicUpgrade"),command.target,()=>UpgradeMagic(UpgradeMagicKind.AttackMagic));break;
            case "GDUP":Bind(Page("MagicUpgrade"),command.target,()=>UpgradeMagic(UpgradeMagicKind.DefenseMagic));break;
            case "Exit":Bind(Page("MagicUpgrade"),command.target,()=>SetPage(0));break;}
    }
    void Upgrade(UpgradeBuildingKind kind) => UpgradeLevelRules.ConfirmUpgrade(this, kind, UpgradeFeedback);
    void UpgradeMagic(UpgradeMagicKind kind) => UpgradeLevelRules.ConfirmUpgrade(this, kind, UpgradeFeedback);
    void UpgradeFeedback(bool success)
    {
        if (!success) { CurrencyFeedbackAudio.PlayWrong(); Notice("升级未完成"); }
        _refreshAt = 0;
    }
    void BindLoadouts()
    {
        foreach(string type in new[]{"Engineer","Race","Spell"}){
            string kind=type;_loadoutPages[kind]=0;
            if(kind=="Engineer"){
                var data=FindPanel(kind);if(data==null)continue;
                for(int i=0;i<5;i++){int slot=i;Bind(Page(kind),"Action"+i,()=>Select(kind,slot));}
                foreach(var action in data.actions){string name=action.nativeName??Leaf(action.path);
                    if(name=="R")Bind(Page(kind),action.target,()=>TurnOptions(kind,-1));if(name=="L")Bind(Page(kind),action.target,()=>TurnOptions(kind,1));
                    if(name=="R (1)")Bind(Page(kind),action.target,()=>SetPage(10));if(name=="L (1)")Bind(Page(kind),action.target,()=>SetPage(9));if(name=="Exit")Bind(Page(kind),action.target,()=>SetPage(0));}
                foreach(var visual in data.visuals)if(visual.path.Contains("/Engineer/")){var old=Page(kind).GetChild(visual.target);if(old!=null)old.visible=false;}
            }else{
                for(int i=0;i<Capacity(kind);i++){int slot=i;Bind(Page(kind),kind+"Option"+(i+1),()=>Select(kind,slot));}
                Bind(Page(kind),"PreviousOptionsButton",()=>TurnOptions(kind,-1));Bind(Page(kind),"NextOptionsButton",()=>TurnOptions(kind,1));
                Bind(Page(kind),"PreviousCategoryButton",()=>SetPage(kind=="Race"?11:9));Bind(Page(kind),"NextCategoryButton",()=>SetPage(kind=="Race"?10:11));}
        }
    }
    static int Capacity(string kind)=>kind=="Race"?3:kind=="Engineer"?5:6;
    List<string> DefinitionIds(string kind)
    {
        var ids=new List<string>();var resources=ResourceManager.Instance;if(resources==null)return ids;
        if(kind=="Engineer"){foreach(var item in resources.EngineerDefinitions)if(item!=null)ids.Add(item.Id);}
        else if(kind=="Race"){foreach(var item in resources.RaceDefinitions)if(item!=null)ids.Add(item.Id);}
        else{var innate=new HashSet<string>();foreach(var item in resources.EngineerDefinitions)if(item!=null)innate.Add(item.InnateSpellId);foreach(var item in resources.SpellDefinitions)if(item!=null&&!innate.Contains(item.Id))ids.Add(item.Id);}return ids;
    }
    void TurnOptions(string kind,int delta){int max=Mathf.Max(0,(DefinitionIds(kind).Count-1)/Capacity(kind));_loadoutPages[kind]=Mathf.Clamp(_loadoutPages[kind]+delta,0,max);_refreshAt=0;}
    public bool SelectDefinition(string kind,string id)
    {
        var loadout=_services.Loadout;var resources=ResourceManager.Instance;if(loadout==null||!loadout.IsReady||resources==null)return false;
        if(kind=="Engineer"&&resources.TryGetEngineer(id,out var engineer))return loadout.SelectEngineer(engineer);
        if(kind=="Race"&&resources.TryGetRace(id,out var race))return loadout.SelectRace(race,_services.Data.RaceBaseKey(id));
        if(kind=="Spell"&&resources.TryGetSpell(id,out var spell))return loadout.SelectSpellSmart(spell);return false;
    }
    void Select(string kind,int slot){var ids=DefinitionIds(kind);int index=_loadoutPages[kind]*Capacity(kind)+slot;if(index<ids.Count)SelectDefinition(kind,ids[index]);_refreshAt=0;}
    static GLoader Loader(GComponent parent,string name,float x,float y,float width,float height)
    {var loader=parent.GetChild(name)?.asLoader;if(loader==null){loader=new GLoader{name=name,touchable=false,fill=FillType.Scale,align=AlignType.Center,verticalAlign=VertAlignType.Middle};parent.AddChild(loader);}loader.SetXY(x,y);loader.SetSize(width,height);return loader;}
    void RefreshLoadout(string kind)
    {
        var resources=ResourceManager.Instance;var info=UserGlobalInfo.Instance;if(resources==null||info==null)return;var ids=DefinitionIds(kind);
        for(int slot=0;slot<Capacity(kind);slot++){
            var host=Page(kind);var hit=host?.GetChild(kind=="Engineer"?"Action"+slot:kind+"Option"+(slot+1));if(hit==null)continue;
            int index=_loadoutPages[kind]*Capacity(kind)+slot;bool valid=index<ids.Count;hit.visible=valid;var box=hit.asCom;if(box==null)continue;
            if(!valid){if(kind=="Engineer")foreach(var child in host.GetChildren())if(child.name.StartsWith("LiveEngineer"+slot,StringComparison.Ordinal))child.visible=false;continue;}
            string id=ids[index],key="";bool selected=false;
            // Selection cards use the framed portrait; IconKey is the full-body menu art.
            if(kind=="Engineer"&&resources.TryGetEngineer(id,out var engineer)){key=engineer.PortraitFrameKey;selected=id==info.SelectedEngineerId;}
            if(kind=="Race"&&resources.TryGetRace(id,out var race)){key=race.IconKey;selected=id==info.SelectedRaceId;}
            if(kind=="Spell"&&resources.TryGetSpell(id,out var spell)){key=spell.IconKey;selected=id==info.SelectedSpellSlot1Id||id==info.SelectedSpellSlot2Id;}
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
        var book=Page("Book");if(book==null||_map==null)return;
        var layout=FindPanel("BookPage0");var grid=book.GetChild("BookPage0").asCom;
        var slots=new Dictionary<int,GObject>();var hits=new Dictionary<int,GButton>();
        foreach(var visual in layout.visuals){string name=Leaf(visual.path);if(name.StartsWith("Example",StringComparison.Ordinal)&&int.TryParse(name.Substring(7),out int slot))slots[slot-1]=grid.GetChild(visual.target);}
        foreach(var action in layout.actions){string name=action.nativeName??Leaf(action.path);if(name.StartsWith("Example",StringComparison.Ordinal)&&int.TryParse(name.Substring(7),out int slot))hits[slot-1]=book.GetChild("Page0"+action.target).asButton;}
        _bookPresenter=new FairyGuiBookPresenter(book,_services.Data,Texture,slots,hits);
        foreach(var action in layout.actions)
        {
            string name=action.nativeName??Leaf(action.path);var hit=book.GetChild("Page0"+action.target)?.asButton;if(hit==null)continue;
            if(name.EndsWith(" label",StringComparison.Ordinal))
            {
                string category=name.Substring(0,name.Length-6).ToLowerInvariant();
                hit.relatedController=null;
                hit.touchable=true;
                hit.opaque=true;
                // Let the authored button animate the flag and its icon together.
                foreach(var visual in layout.visuals)
                {
                    if(visual.path!=action.path && !visual.path.StartsWith(action.path+"/",StringComparison.Ordinal))continue;
                    var art=grid.GetChild(visual.target);
                    if(art==null)continue;
                    var position=grid.position+art.position-hit.position;
                    hit.AddChild(art);
                    art.position=position;
                }
                hit.onClick.Add(()=>_bookPresenter.OpenCategory(category));
            }
            if(name=="R"||name=="L"){int delta=hit.x<780?-1:1;hit.relatedController=null;hit.onClick.Add(()=>_bookPresenter.Turn(delta));}
        }
    }
    BookEntry BookEntryAt(int state,int slot)
    {int page=state;foreach(string cat in Categories){var list=_entries.FindAll(entry=>entry.categoryId==cat);int pages=Mathf.Max(1,(list.Count+11)/12);if(page<pages){int index=page*12+slot;return index<list.Count?list[index]:null;}page-=pages;}return null;}
    void RefreshBook()
    {
        _bookPresenter?.Refresh();
    }
    IEnumerator Preload(){_preloading=true;yield return _services.Loadout.PreloadPresentationResources();foreach(var entry in _entries)if(!string.IsNullOrEmpty(entry.avatarSpriteKey))yield return ResourceManager.Instance.LoadRegisteredSprite(entry.avatarSpriteKey);}
    void Refresh()
    {
        var info=UserGlobalInfo.Instance;if(info==null)return;
        if(!_preloading&&_services.Loadout!=null&&_services.Loadout.IsReady)StartCoroutine(Preload());
        int page=_view.GetController("MenuPage").selectedIndex;if(page!=_page){_page=page;_bookState=-1;}
        Text(_view,"GoldBarCount",info.GoldBarCount.ToString("N0",System.Globalization.CultureInfo.InvariantCulture));Text(_view,"DiamondCount",info.DiamondCount.ToString("N0",System.Globalization.CultureInfo.InvariantCulture));ApplyAudio();
        if(page==9||page==10||page==11)RefreshLoadout(page==9?"Race":page==10?"Spell":"Engineer");if(page==3)RefreshBook();
        if(page==5){string[] names={"Text__TMP__4","Text__TMP__10","Text__TMP__16","Text__TMP__22","Text__TMP__8","Text__TMP__14","Text__TMP__20"};
            int[] values={info.TotalLevel,info.BarracksLevel,info.DarkBarracksLevel,info.SentryTowerLevel,UpgradeLevelRules.GetUpgradeCost(info.BarracksLevel),UpgradeLevelRules.GetUpgradeCost(info.DarkBarracksLevel),UpgradeLevelRules.GetUpgradeCost(info.SentryTowerLevel)};
            for(int i=0;i<names.Length;i++)Text(Page("Upgrade"),names[i],values[i].ToString());}
        if(page==13){Text(Page("MagicUpgrade"),"Visual4",info.TotalLevel.ToString());Text(Page("MagicUpgrade"),"Visual7",UpgradeLevelRules.GetMagicUpgradeCost(info.AttackMagicLevel).ToString());Text(Page("MagicUpgrade"),"Visual12",UpgradeLevelRules.GetMagicUpgradeCost(info.DefenseMagicLevel).ToString());}
        if(_services.Loadout!=null&&_services.Loadout.IsReady){
            if(_services.Loadout.TryGetSelectedRace(out var race))RefreshPortrait("RaceButton",race.IconKey);
        }
    }
    void RefreshPortrait(string buttonName,string key)
    {var button=_view.GetChild(buttonName)?.asCom;if(button==null||button.numChildren==0)return;var sprite=ResourceManager.Instance.GetSprite(key);if(sprite==null)return;var old=button.GetChildAt(0);old.visible=false;Loader(button,"LivePortrait",old.x,old.y,old.width,old.height).texture=Texture(sprite);}
    void CollectMine()
    {
        var info=UserGlobalInfo.Instance;if(info==null)return;
        int oldGold=info.GoldBarCount, oldDiamond=info.DiamondCount;
        info.CollectMine();
        ShopSecondaryDialogs.CurrencyReward(info.GoldBarCount-oldGold,info.DiamondCount-oldDiamond);
        RefreshMineIncome();
    }
    void RefreshMineIncome()
    {
        var info=UserGlobalInfo.Instance;if(info==null)return;
        var mine=Page("Mine");if(mine==null)return;
        var status=info.GetMineStatus();
        SetMineRow(mine,"GoldResourceRow",UserGlobalInfo.MineGoldPerHour,status.GoldWhole,status.GoldCapacity,status.GoldProgress);
        SetMineRow(mine,"DiamondResourceRow",UserGlobalInfo.MineDiamondPerHour,status.DiamondWhole,status.DiamondCapacity,status.DiamondProgress);
    }
    static void SetMineRow(GComponent mine,string rowName,float rate,float whole,double capacity,float progress)
    {
        var row=mine.GetChild(rowName)?.asCom;if(row==null)return;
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
    void ClaimLogin()
    {
        var info = UserGlobalInfo.Instance;
        if (info == null) return;
        SetPage(0);
        ShopSecondaryDialogs.GrantCurrency(info, _services.Data.loginGoldReward, _services.Data.loginDiamondReward);
    }
    void RewardedAd(bool diamond)
    {
        var info=UserGlobalInfo.Instance;if(info==null)return;var persistence=info.GetComponent<UserGlobalInfoPersistence>();if(persistence!=null&&!persistence.IsLoaded)return;var data=_services.Data;
        DouyinRewardedVideoAd.Show(diamond?data.diamondAdUnitId:data.goldAdUnitId,()=>
            ShopSecondaryDialogs.GrantCurrency(info, diamond ? 0 : data.goldAdReward, diamond ? data.diamondAdReward : 0));
    }
    void Notice(string message)
    {if(_notice==null){_notice=new GTextField{name="MenuNotice",touchable=false,autoSize=AutoSizeType.None,align=AlignType.Center,verticalAlign=VertAlignType.Middle};_notice.SetXY(660,65);_notice.SetSize(600,60);var format=_notice.textFormat;format.font="Noto Sans SC Medium";format.size=30;format.color=new Color(1,.3f,.2f);_notice.textFormat=format;_view.AddChild(_notice);}_notice.text=message;_notice.visible=true;_noticeUntil=Time.unscaledTime+1.5f;}
    void FitToScreen()
    {
        // Scale the complete authored composition once. Screen.safeArea must not
        // shrink this full-screen scene and leave an artificial border around it.
        var root=GRoot.inst;
        float scale=Mathf.Max(root.width/1920f,root.height/824f);
        _view.SetScale(scale,scale);
        _view.SetXY((root.width-1920*scale)/2,(root.height-824*scale)/2);
        // Protect the two left-side entry targets without scaling the entire
        // scene into the safe area or moving the gate/start composition.
        float safeLeft=Screen.safeArea.x*root.width/Mathf.Max(1,Screen.width);
        float entryLeft=_view.GlobalToLocal(root.LocalToGlobal(new Vector2(safeLeft,0))).x+12;
        foreach(var entry in _leftEntryDesignX)_view.GetChild(entry.Key).x=Mathf.Max(entry.Value,entryLeft);
        var topBar=_view.GetChild("TopBar");
        if(topBar!=null)
        {
            float safeTop=(Screen.height-Screen.safeArea.yMax)*root.height/Mathf.Max(1,Screen.height);
            float safeRight=Screen.safeArea.xMax*root.width/Mathf.Max(1,Screen.width);
            var topLeft=_view.GlobalToLocal(root.LocalToGlobal(new Vector2(safeLeft,safeTop)));
            float right=_view.GlobalToLocal(root.LocalToGlobal(new Vector2(safeRight,0))).x;
            float left=Mathf.Max(40,topLeft.x+12);
            float headerScale=Mathf.Min(1,Mathf.Max(1,right-left-12)/FairyGuiMenuTopBar.Width);
            topBar.SetScale(headerScale,headerScale);
            topBar.SetXY(left,Mathf.Max(8,topLeft.y+8));
        }
        var background=_view.GetChild("Backdrop_0");
        if(background!=null){background.SetXY(0,0);background.SetSize(1920,824);}
    }
    void Hide(){CloseWeaponPanel();ShopSecondaryDialogs.CloseOwnedBy(this);FairyGuiMotion.Reset(_view);_view?.RemoveFromParent();if(_view!=null)_view.GetController("MenuPage").selectedIndex=0;_visible=false;_page=-1;FairyGuiShopBridge.Close();FairyGuiCameraVisibility.Refresh();}
    void OnDestroy(){Hide();_view?.Dispose();_engineerIdle.Dispose();foreach(var texture in _miningFrames.Values)texture.Dispose();foreach(var texture in _textures.Values)texture.Dispose();if(_instance==this)_instance=null;}
}
