using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FairyGUI;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class MenuPublishedValidation
{
    const string Key = "CageFight.MenuPublishedValidation";
    static double next, deadline;
    static int step;
    static Vector3 motionButtonPosition;
    static Vector2 motionButtonScale;
    static bool watchHomeOpacity;
    static float minimumHomeOpacity=1;
    static int homeOpacitySamples;
    static int minePhase;
    static NTexture mineFirstFrame;
    static readonly List<string> results = new List<string>();
    public static void RunLayoutBatch()
    {
        var assembly=typeof(EditorWindow).Assembly;
        var sizesType=assembly.GetType("UnityEditor.GameViewSizes");
        var sizes=sizesType.BaseType.GetProperty("instance",BindingFlags.Public|BindingFlags.Static|BindingFlags.FlattenHierarchy).GetValue(null);
        var getGroup=sizesType.GetMethod("GetGroup");
        var group=getGroup.Invoke(sizes,new[]{Enum.ToObject(getGroup.GetParameters()[0].ParameterType,0)});
        var sizeType=assembly.GetType("UnityEditor.GameViewSize");
        var sizeEnum=assembly.GetType("UnityEditor.GameViewSizeType");
        var size=Activator.CreateInstance(sizeType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,
            new object[]{Enum.ToObject(sizeEnum,1),1620,748,"Menu layout validation"},null);
        group.GetType().GetMethod("AddCustomSize").Invoke(group,new[]{size});
        int count=(int)group.GetType().GetMethod("GetBuiltinCount").Invoke(group,null)+(int)group.GetType().GetMethod("GetCustomCount").Invoke(group,null);
        var viewType=assembly.GetType("UnityEditor.GameView");
        var view=EditorWindow.GetWindow(viewType);
        viewType.GetProperty("selectedSizeIndex",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,count-1);
        SessionState.SetBool("CageFight.MenuPublishedValidation.Landscape",true);
        RunDetachedBatch();
    }
    public static void RunDetachedBatch()
    {
        MenuDependenciesMigration.RefreshRaceDefaults();
        SessionState.SetBool("CageFight.MenuPublishedValidation.Detached",true);
        RunBatch();
    }
    static MenuPublishedValidation() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        if(SessionState.GetBool("CageFight.MenuPublishedValidation.Detached",false))
        {
            foreach(var root in MenuDependenciesMigration.LegacyRoots())UnityEngine.Object.DestroyImmediate(root);
        }
        SessionState.SetBool(Key,true); deadline=EditorApplication.timeSinceStartup+150;
        EditorApplication.EnterPlaymode();
    }
    static GComponent Menu()
    {
        var bridge=UnityEngine.Object.FindObjectOfType<FairyGuiMenuBridge>();
        return bridge == null ? null : (GComponent)typeof(FairyGuiMenuBridge).GetField("_view",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(bridge);
    }
    static void Check(bool condition,string message)
    { if(!condition) throw new InvalidOperationException(message);results.Add("PASS "+message);Debug.Log("[MenuValidation] PASS "+message); }
    static void Click(GObject target)
    {
        if(target==null)throw new InvalidOperationException("Click target missing");
        if(target is GButton b)b.FireClick(false);target.onClick.Call();
        var menu=Menu();if(menu==null)return;
        // Deterministically finish close tweens for the navigation assertions.
        // A separate timed check below verifies playback across real frames.
        foreach(var child in menu.GetChildren())
        {
            var tween=GTween.GetTween(child,TweenPropType.Alpha);
            if(tween==null||tween.endValue.x>.001f)continue;
            Check(!child.touchable,"Closing page blocks repeated actions");
            tween.Kill(true);
            Check(Mathf.Abs(child.alpha-1)<.001f&&child.touchable,"Closing page restores opacity and input for next opening");
        }
    }
    static void Back(GComponent menu)
    {
        string page=menu.GetController("MenuPage").selectedPage;
        var panel=menu.GetChild(page+"Page").asCom;
        var close=page=="Help" ? menu.GetChild("ReturnHelpAction0") : panel.GetChild("WorkshopFrame")?.asCom.GetChild("CloseButton")
            ?? menu.GetChild("Close"+page) ?? panel.GetChild("CloseButton");
        if (close==null) throw new InvalidOperationException("Missing close button on "+page);
        Click(close);
    }
    static void Finish(int code)
    {
        SessionState.SetBool(Key,false);
        string folder=Path.Combine(Application.dataPath,"../output/MenuValidation");Directory.CreateDirectory(folder);
        File.WriteAllLines(Path.Combine(folder,"results.txt"),results);
        EditorApplication.Exit(code);
    }
    static void CheckDataCommands(GComponent menu)
    {
        var info=UserGlobalInfo.Instance;
        var persistence=info.GetComponent<UserGlobalInfoPersistence>();
        string snapshot=info.SerializeToJson();bool enabled=persistence!=null&&persistence.enabled;
        if(persistence!=null)persistence.enabled=false;
        try
        {
            info.SetGoldBarCount(1000000);info.SetDiamondCount(1000000);
            int level=info.BarracksLevel,gold=info.GoldBarCount;
            Click(menu.GetChild("Grow_upButton"));Click(menu.GetChild("UpgradePage").asCom.GetChild("BarracksUpgradeButton"));
            Check(info.BarracksLevel==level+1&&info.GoldBarCount==gold-UpgradeLevelRules.GetUpgradeCost(level),"FairyGUI building upgrade directly updates level and cost");
            info.SetGoldBarCount(0);level=info.BarracksLevel;
            Click(menu.GetChild("UpgradePage").asCom.GetChild("BarracksUpgradeButton"));
            Check(info.BarracksLevel==level&&info.GoldBarCount==0,"Insufficient currency leaves upgrade data unchanged");
            Back(menu);Click(menu.GetChild("Daily_loginButton"));gold=info.GoldBarCount;int diamonds=info.DiamondCount;
            Click(menu.GetChild("DailyLoginPage").asCom.GetChild("ClaimButton"));
            var data=FairyGuiMenuServices.Instance.Data;
            Check(info.GoldBarCount==gold+data.loginGoldReward&&info.DiamondCount==diamonds+data.loginDiamondReward,"FairyGUI login claim directly grants configured rewards");
            Check(data.raceBases.Length==3,"All original race base mappings preserved outside scene UI");
            var bridge=UnityEngine.Object.FindObjectOfType<FairyGuiMenuBridge>();
            foreach(var race in ResourceManager.Instance.RaceDefinitions)
            {
                if(race==null)continue;
                bridge.SelectDefinition("Race",race.Id);
                Check(info.SelectedRaceId==race.Id,"Race selection updates domain ID: "+race.Id);
            }
        }
        finally
        {
            if(!info.TryDeserializeFromJson(snapshot,out string error))throw new InvalidOperationException("Unable to restore test data: "+error);
            if(persistence!=null)persistence.enabled=enabled;
            menu.GetController("MenuPage").selectedIndex=0;
        }
        Check(info.SerializeToJson()==snapshot,"Business command test restores original player data");
    }
    static void CheckBookToolChanges(GComponent menu)
    {
        var catalog=FairyGuiMenuServices.Instance.Data.bookCatalog;
        var list=(List<BookEntry>)typeof(BookCatalog).GetField("entries",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(catalog);
        int count=list.Count;var original=list.Find(entry => entry != null && entry.id == "Cat apprentice");string snapshot=JsonUtility.ToJson(original);
        var bridge=UnityEngine.Object.FindObjectOfType<FairyGuiMenuBridge>();
        var refresh=typeof(FairyGuiMenuBridge).GetMethod("RefreshBook",BindingFlags.NonPublic|BindingFlags.Instance);
        var presenter=(FairyGuiBookPresenter)typeof(FairyGuiMenuBridge).GetField("_bookPresenter",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(bridge);
        var book=menu.GetChild("BookPage").asCom;var spread=book.GetChild("CatSpread").asCom;
        var user=UserGlobalInfo.Instance;string userSnapshot=user.SerializeToJson();
        var persistence=user.GetComponent<UserGlobalInfoPersistence>();bool persistenceEnabled=persistence!=null&&persistence.enabled;
        if(persistence!=null)persistence.enabled=false;
        try
        {
            menu.GetController("MenuPage").selectedIndex=3;
            presenter.OpenCategory(original.categoryId);user.TryUnlockBookEntry(original.id);
            var hit=spread.GetChild("Slot0").asButton;var avatar=hit.GetChild("icon");
            var restingScale=avatar.scale;var restingPosition=avatar.position;var hitPosition=hit.position;var hitSize=hit.size;
            hit.onClick.Call();
            var avatarColor=((GLoader)avatar).color;
            Check(avatar.scale==restingScale&&avatar.position==restingPosition&&Mathf.Abs(avatarColor.r-avatarColor.g)<.001f&&Mathf.Abs(avatarColor.r-avatarColor.b)<.001f,"Avatar selection keeps its original scale and neutral color without yellow tint");
            for(int tap=0;tap<20;tap++)hit.onClick.Call();
            Check(avatar.scale==restingScale&&hit.position==hitPosition&&hit.size==hitSize,"Twenty repeated avatar clicks never stack scale or move the hit target");
            Check(avatar.scale==restingScale&&avatar.position==restingPosition,"Avatar feedback restores the exact authored scale and position");
            hit.onClick.Call();presenter.Turn(0);
            Check(avatar.scale==restingScale,"Paging clears in-flight avatar feedback");
            original.displayName="实时修改验证";original.repelText="987";original.explainText="保存数据后直接进入新版卡面";
            Click(hit);Click(spread.GetChild("ViewInfoButton"));refresh.Invoke(bridge,null);
            var card=book.GetChild("UnitDetail").asCom;
            Check(card.GetChild("Text__TMP_22").text==original.displayName&&card.GetChild("Text__TMP_8").text=="987"&&card.GetChild("Text__TMP_6").text==original.explainText,"Edited book name, numeric text and description reach published FairyGUI card without republishing");
            Check(card.GetChild("LiveRole") is GLoader&&card.GetChild("LiveStar") is GLoader&&card.GetChild("LiveRace") is GLoader,"Card artwork, star and race use live data overlays");
            string category=original.categoryId;
            int before=catalog.GetEntriesByCategory(category).Count;
            for(int i=0;i<13;i++)
            {
                var added=JsonUtility.FromJson<BookEntry>(snapshot);
                added.id="__compat_"+i;added.displayName="新增条目 "+i;added.categoryId=category;added.star=7;
                list.Add(added);user.TryUnlockBookEntry(added.id);
            }
            presenter.OpenCategory(category);
            presenter.Turn(presenter.PageCount-1);
            Check(presenter.PageCount==(before+13+5)/6,"Catalog additions extend the authored spread");
            Click(spread.GetChild("Slot"+((before+12)%6)));
            Click(spread.GetChild("ViewInfoButton"));
            Check(card.GetChild("Text__TMP_22").text.StartsWith("新增条目"),"Catalog additions use the authored unit detail");
            list.RemoveRange(count,list.Count-count);presenter.Refresh();
            Check(book.GetController("Layout").selectedPage=="Cat","Removing selected entry returns to the cat roster");
        }
        finally
        {
            if(list.Count>count)list.RemoveRange(count,list.Count-count);JsonUtility.FromJsonOverwrite(snapshot,original);
            presenter.OpenCategory(original.categoryId);menu.GetController("MenuPage").selectedIndex=0;
            user.TryDeserializeFromJson(userSnapshot,out _);if(persistence!=null)persistence.enabled=persistenceEnabled;
        }
        Check(list.Count==count&&JsonUtility.ToJson(original)==snapshot,"Book compatibility checks restore the original catalog without saving test data");
    }
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||EditorApplication.isCompiling||!EditorApplication.isPlaying)return;
        Application.runInBackground=true;
        EditorApplication.isPaused=false;
        if (deadline == 0) deadline=EditorApplication.timeSinceStartup+150;
        if(watchHomeOpacity)
        {
            var observed=Menu();
            if(observed!=null)
            {
                minimumHomeOpacity=Mathf.Min(minimumHomeOpacity,observed.alpha,observed.GetChild("Backdrop_0").alpha,observed.GetChild("SetButton").alpha);
                homeOpacitySamples++;
            }
        }
        if(EditorApplication.timeSinceStartup<next)return;
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Published menu validation timed out");
            var menu=Menu();if(menu==null||SceneFSM.Instance==null||SceneFSM.Instance.IsTransitioning)return;
            var pages=menu.GetController("MenuPage");
            string[] entries={"SetButton","Hand_bookButton","offline_incomeButton","Grow_upButton","Daily_loginButton","chebianlanButton","RaceButton","Magic_ChooseButton","EngineerButton"};
            int[] expected={1,3,4,5,6,7,9,10,11};
            if(step==0)
            {
                if(SessionState.GetBool("CageFight.MenuPublishedValidation.Landscape",false))
                    Check(Screen.width==1620&&Screen.height==748,"Validation renders at the user's landscape viewport ratio");
                Check(menu.parent==GRoot.inst,"Published MainMenu attaches to GRoot");
                var names = new[] { "Home", "Settings", "Shop", "Book", "Mine", "Upgrade", "DailyLogin",
                    "Sidebar", "StageSelect", "Race", "Spell", "Engineer", "Help", "MagicUpgrade", "Weapon" };
                Check(pages.pageCount==names.Length,"Menu navigation state count matches the published controller");
                for(int i=0;i<names.Length;i++) Check(pages.GetPageName(i)==names[i],"Menu page "+i+" is "+names[i]);
                var topBar = menu.GetChild("TopBar")?.asCom;
                Check(topBar?.GetChild("GoldBarCount") is GTextField && topBar.GetChild("DiamondCount") is GTextField,
                    "Top bar contains the gold and diamond balances");
                Check(FairyGuiMotion.ButtonCount(menu)>50,"Unified interaction motion binds all instantiated menu buttons");
                var background=menu.GetChild("Backdrop_0");
                Check(background.position==Vector3.zero&&Mathf.Abs(background.width-1920)<.01f&&Mathf.Abs(background.height-824)<.01f,"Authored gate background shares design coordinates with menu controls");
                Check(menu.GetChild("RuntimeBackgroundFill")==null,"No mirrored or duplicated background fill exists");
                Check(Mathf.Abs(menu.scaleX-menu.scaleY)<.001f&&menu.width*menu.scaleX>=GRoot.inst.width-.01f&&menu.height*menu.scaleY>=GRoot.inst.height-.01f,"Complete menu uniformly covers the viewport without safe-area shrink");
                if(SessionState.GetBool("CageFight.MenuPublishedValidation.Detached",false))
                    Check(MenuDependenciesMigration.LegacyRoots().Count==0,"All ten legacy menu Canvas hierarchies removed in test scene");
                string folder=Path.Combine(Application.dataPath,"../output/MenuValidation");Directory.CreateDirectory(folder);
                StageSelectValidation.CapturePanel(folder,"MainMenu-runtime.png");
            }
            if(step>=1&&step<=18)
            {
                int index=(step-1)/2;
                if(step%2==1)Click(menu.GetChild(entries[index]));
                else
                {
                    Check(pages.selectedIndex==expected[index],entries[index]+" opens expected page");
                    if(expected[index]==4&&minePhase<2)
                    {
                        var mine=menu.GetChild("MinePage").asCom;
                        var rat=mine.GetChild("LiveMiningRat")?.asLoader??mine.GetChild("MiningRat")?.asCom.GetChild("Frame")?.asLoader;
                        Check(rat!=null&&rat.texture!=null&&!rat.touchable,"Mining rat is visible without blocking mine controls");
                        if(minePhase==0)
                        {
                            Check(FairyGuiMenuServices.Instance.Data.mineRatFrames.Length==15,"All 15 original mining animation frames are retained");
                            if(mine.GetChild("LiveMiningRat")!=null)
                            {
                                var bridge=UnityEngine.Object.FindObjectOfType<FairyGuiMenuBridge>();
                                var started=typeof(FairyGuiMenuBridge).GetField("_mineStartedAt",BindingFlags.NonPublic|BindingFlags.Instance);
                                var update=typeof(FairyGuiMenuBridge).GetMethod("RefreshMiningRat",BindingFlags.NonPublic|BindingFlags.Instance);
                                var data=FairyGuiMenuServices.Instance.Data;
                                float saved=(float)started.GetValue(bridge);
                                var position=rat.position;var size=rat.size;bool stable=true;
                                var diagnostics=new List<string>();
                                try
                                {
                                    for(int frame=0;frame<data.mineRatFrames.Length;frame++)
                                    {
                                        var sprite=data.mineRatFrames[frame];
                                        started.SetValue(bridge,Time.unscaledTime-(frame+.25f)*data.mineRatFrameDuration);update.Invoke(bridge,null);
                                        stable&=!sprite.packed&&Mathf.Abs(rat.texture.width-sprite.rect.width)<1&&Mathf.Abs(rat.texture.height-sprite.rect.height)<1&&rat.position==position&&rat.size==size;
                                        diagnostics.Add(sprite.name+" cell="+sprite.rect+" tight="+sprite.textureRect+" displayed="+rat.texture.width+"x"+rat.texture.height);
                                    }
                                }
                                finally{started.SetValue(bridge,saved);update.Invoke(bridge,null);}
                                Check(stable,"All 15 mining poses use full sprite cells with fixed display size and position");
                                Directory.CreateDirectory(Path.Combine(Application.dataPath,"../output/MenuValidation"));
                                File.WriteAllLines(Path.Combine(Application.dataPath,"../output/MenuValidation/Mining-frame-dimensions.txt"),diagnostics);
                            }
                            mineFirstFrame=rat.texture;minePhase=1;
                        }
                        else
                        {
                            Check(rat.texture!=mineFirstFrame,"Mining rat advances animation frames while mine is open");minePhase=2;
                            StageSelectValidation.CapturePanel(Path.Combine(Application.dataPath,"../output/MenuValidation"),"Mine-runtime.png");
                        }
                        next=EditorApplication.timeSinceStartup+.2;return;
                    }
                    if(expected[index]==9 || expected[index]==10 || expected[index]==11)
                    {
                        string kind=expected[index]==9 ? "Race" : expected[index]==10 ? "Spell" : "Engineer";
                        bool ready=FairyGuiMenuServices.Instance!=null && FairyGuiMenuServices.Instance.Loadout!=null && FairyGuiMenuServices.Instance.Loadout.IsReady;
                        Check(ready,kind+" reads live loadout data");
                    }
                    Back(menu);Check(pages.selectedIndex==0,"Return restores Home");
                }
            }
            if(step==19){Click(menu.GetChild("SetButton"));Click(menu.GetChild("OpenHelpButton"));Check(pages.selectedIndex==12,"Help entry opens Help page");}
            if(step==20){
                Check(menu.GetChild("HelpPage").asCom.numChildren>0,"Help content loads");
                Back(menu);Back(menu);Click(menu.GetChild("Grow_upButton"));
                Click(menu.GetChild("UpgradePage").asCom.GetChild("WorkshopFrame").asCom.GetChild("MagicTabButton"));
                Check(pages.selectedIndex==13,"Magic upgrade opens");
            }
            if(step==21)
            {
                Back(menu);Click(menu.GetChild("Hand_bookButton"));
                var book=menu.GetChild("BookPage").asCom;
                var category=book.GetController("Category");
                Check(category.HasPage("magic") && category.HasPage("buff"),"Separate spell and status bookmarks are published");
            }
            if(step==22)
            {
                var rootBook=menu.GetChild("BookPage").asCom;
                rootBook.GetController("Category").selectedPage="magic";
                var book=menu.GetChild("BookPage").asCom;
                Check(book.GetController("Layout").selectedPage=="Grimoire","Spell bookmark opens the pop-up spellbook");
                Click(book.GetChild("SpellSpread").asCom.GetChild("ViewInfoButton"));
            }
            if(step==23)
            {
                var book=menu.GetChild("BookPage").asCom;
                Check(book.GetController("Layout").selectedPage=="GrimoireStats","Spell information opens the reference card");
                Click(book.GetChild("SpellSpread").asCom.GetChild("Tabbuff"));
                var status=book.GetChild("StatusSpread").asCom;
                Check(book.GetController("Layout").selectedPage=="StatusTheatre" && status.GetChild("Name").text=="寒冷",
                    "Status bookmark opens the six-slot puppet theatre on Cold");
                Click(status.GetChild("Slot1"));
                Click(status.GetChild("ViewInfoButton"));
                Check(book.GetController("Layout").selectedPage=="StatusTheatreStats"
                    && book.GetChild("ReferenceDetail").asCom.GetController("Kind").selectedPage=="Buff",
                    "Selected status opens its reference card");
                Click(book.GetChild("ReferenceDetail"));
                Check(book.GetController("Layout").selectedPage=="StatusTheatre","Closing status details returns to the puppet theatre");
                Back(menu);Click(menu.GetChild("ShooppingButton"));
            }
            if(step==24){Check(FairyGuiShopBridge.IsOpen,"Shop opens through existing business bridge");FairyGuiShopBridge.Close();Click(menu.GetChild("BeginButton"));}
            if(step==25)
            {
                Check(SceneFSM.Instance.CurrentStateEnum==GameState.StageSelect,"Start Game enters StageSelect FSM");
                Check(MenuDependenciesMigration.LegacyRoots().TrueForAll(root=>!root.activeInHierarchy),"Entering StageSelect never reactivates legacy menu Canvas roots");
                Check(FairyGuiMenuServices.Instance.Stages.LoadedConfigs.Count>0,"Stage configurations load without old stage buttons");
                Check(FairyGuiMenuServices.Instance.Guide.FairyGuiPresentation!=null,"Guide dialogue binds to FairyGUI on independent service host");
                SceneFSM.Instance.LoadState(GameState.Menu);
            }
            if(step==26)
            {
                Check(SceneFSM.Instance.CurrentStateEnum==GameState.Menu,"StageSelect returns to Menu");Check(Menu().parent==GRoot.inst,"MainMenu reattaches after return");
                if(SessionState.GetBool("CageFight.MenuPublishedValidation.Detached",false))CheckDataCommands(menu);
                if(SessionState.GetBool("CageFight.MenuPublishedValidation.Detached",false))CheckBookToolChanges(menu);
                var atlases=Directory.GetFiles("Assets/FairyGUI","*_atlas*.png");
                Check(atlases.Length>0,"Published Addressables atlases exist");
                foreach(string file in atlases)
                {
                    var importer=(TextureImporter)AssetImporter.GetAtPath(file.Replace('\\','/'));
                    Check(importer.maxTextureSize>=4096 && importer.alphaIsTransparency && !importer.mipmapEnabled,"Atlas import preserves UI resolution/alpha: "+Path.GetFileName(file));
                }
            }
            if(step==27)
            {
                FairyGuiMotion.Reset(menu);Click(menu.GetChild("SetButton"));
                motionButtonPosition=menu.GetChild("SetButton").position;motionButtonScale=menu.GetChild("SetButton").scale;
            }
            if(step==28)
            {
                var panel=menu.GetChild("SettingsPage").asCom;
                Check(Mathf.Abs(panel.alpha-1)<.01f,"Page entrance settles at full opacity across real frames");
                watchHomeOpacity=true;minimumHomeOpacity=1;homeOpacitySamples=0;
                var close=menu.GetChild("CloseSettings");close.onClick.Call();
                var tween=GTween.GetTween(panel,TweenPropType.Alpha);
                Check(tween!=null&&!panel.touchable&&pages.selectedIndex==1,"Close animation plays before navigation and blocks page input");
                close.onClick.Call();
                Check(ReferenceEquals(tween,GTween.GetTween(panel,TweenPropType.Alpha)),"Repeated close clicks reuse the pending exit instead of stacking animations");
            }
            if(step==29)
            {
                var panel=menu.GetChild("SettingsPage").asCom;
                Check(pages.selectedIndex==0&&Mathf.Abs(panel.alpha-1)<.01f&&panel.touchable,"Timed close returns Home and restores reusable page state");
                watchHomeOpacity=false;
                Check(homeOpacitySamples>2&&minimumHomeOpacity>=.999f,"Home background and controls remain fully opaque on every sampled frame while closing");
                var button=menu.GetChild("SetButton");
                for(int i=0;i<10;i++){button.onRollOver.Call();button.onRollOut.Call();button.onTouchBegin.Call();button.onTouchEnd.Call();}
            }
            if(step==30)
            {
                var button=menu.GetChild("SetButton");
                Check(button.position==motionButtonPosition&&button.scale==motionButtonScale&&Mathf.Abs(button.alpha-1)<.01f,"Ten rapid interaction cycles restore opacity and never change button position or scale");
                results.Add("COMPLETE; business tests restored player data; no ads, purchases or battle entered");Finish(0);return;
            }
            step++;next=EditorApplication.timeSinceStartup+.8;
        }
        catch(Exception error){results.Add("FAIL "+error);Debug.LogException(error);Finish(1);}
    }
}
