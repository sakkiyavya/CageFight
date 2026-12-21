using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using FairyGUI;
using UnityEditor;
using UnityEngine;
using TMPro;

[InitializeOnLoad]
public static class BattleUIValidation
{
    const string Key = "CageFight.BattleUIValidation";
    static double deadline, next;
    static int step;
    static int frame;
    static TroopTrainingPanel training;
    static int expectedCoins;
    static float runningScale, pausedAt, pausedRemaining;
    static bool firstClear;
    static BuildingBase barracks, sentry;
    static readonly List<string> results = new List<string>();
    static string Folder => Path.Combine(Application.dataPath, "../output/BattleValidation");
    static BattleUIValidation() { EditorApplication.update += Tick; }
    public static void RunInteractive()
    {
        if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
            throw new InvalidOperationException("Save the current scene before battle validation.");
        RunBatch();
    }

    public static void RunBatch()
    {
        var placeholder = new Texture2D(2,2);
        Check(placeholder.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,"../../UI/assets/Battle/Art/White.png"))),
            "Unity decodes the editor placeholder PNG");
        UnityEngine.Object.DestroyImmediate(placeholder);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Startup.unity");
        RunCurrentScene();
    }

    public static void RunCurrentScene()
    {
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory("output/BattleUIExport");
        results.Clear();step=0;deadline=0;next=0;
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static GComponent View(string name, string package = "Battle")
    {
        string url = UIPackage.GetItemURL(package, name);
        return url == null ? null : GRoot.inst.GetChildren().OfType<GComponent>()
            .FirstOrDefault(component => component.resourceURL == url);
    }

    static GComponent CheckStagePortraits(string exit)
    {
        var route = View("MainRoute", "StageSelect");
        var stages = FairyGuiMenuServices.Instance.Stages;
        if (route == null || stages.LoadedConfigs.Count == 0) return null;
        Click(route.GetChild("StageTrack").asCom.GetChild("StageSlot0"));
        var details = route.GetChild("DetailPanel").asCom;
        int portraits = 0;
        var icons = stages.LoadedConfigs[0].displayIcons;
        for (int i = 0; i < icons.Count && i < 4; i++)
        {
            if (!icons[i]) continue;
            var image = details.GetChild("EnemyIcon" + i).asLoader;
            Check(image.texture?.nativeTexture == icons[i].texture, exit + " restores enemy portrait " + (i + 1));
            portraits++;
        }
        Check(portraits > 0 && route.GetController("StageSelection").selectedIndex == 1 &&
            details.visible && details.GetChild("Start").touchable,
            exit + " reopens a usable stage selection and detail panel");
        return details;
    }

    static readonly MethodInfo UpdateFairyGuiStage = typeof(FairyGUI.Stage)
        .GetMethod("InternalUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

    static void SendPointer(GObject target, bool down, float x = .5f, float y = .5f)
    {
        Vector2 position = target.LocalToGlobal(new Vector2(target.width * x, target.height * y));
        SendScreenPointer(new Vector2(position.x, Screen.height - position.y), down);
    }

    static void SendScreenPointer(Vector2 position, bool down)
    {
        var stage = FairyGUI.Stage.inst;
        stage.SetCustomInput(position, down);
        UpdateFairyGuiStage.Invoke(stage, null);
    }

    static void CheckHeader(GComponent hud)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var bridge = UnityEngine.Object.FindObjectOfType<FairyGuiBattleBridge>();
        var layout = typeof(FairyGuiBattleBridge).GetField("hud", flags).GetValue(bridge);
        var fit = layout.GetType().GetMethod("LayoutViewport", flags);
        var update = layout.GetType().GetMethod("Update", flags);
        var opening = layout.GetType().GetField("opening", flags).GetValue(layout);
        var clock = (GComponent)opening.GetType().GetField("clock", flags).GetValue(opening);
        var badge = (GComponent)opening.GetType().GetField("enemy", flags).GetValue(opening);
        if (!(bool)opening.GetType().GetField("settled", flags).GetValue(opening))
            throw new InvalidOperationException("Wait for the opening animation before checking the docked HUD");
        foreach (var safe in new[] { new Rect(82,0,996,505), new Rect(0,0,852,393), new Rect(0,16,1280,684) })
        {
            var capsule = new Rect(safe.xMax-110, safe.yMin+8, 108, 49);
            void Fit(Rect host)
            {
                fit.Invoke(layout, new object[] { safe, host });
                update.Invoke(layout, null);
            }
            Fit(default);
            var coin = hud.GetChild("CoinCount_26");
            float coinY = coin.y, clockY = clock.y, badgeY = badge.y;
            var bottom = hud.GetChild("BuildMain").xy;
            Fit(capsule);
            Check(Mathf.Approximately(coinY,coin.y) && Mathf.Approximately(clockY,clock.y) &&
                Mathf.Approximately(badgeY,badge.y) && Mathf.Abs(clock.x-safe.center.x)<1 &&
                clock.y < safe.yMin + safe.height * .12f && hud.GetChild("BuildMain").xy == bottom,
                "Capsule preserves top anchors and bottom controls at "+safe);
            Check(badge.visible && badge.x+495*badge.scaleX<=capsule.xMin &&
                hud.GetChild("RemoveInput").y == hud.GetChild("RemoveBuild_11").y &&
                hud.GetChild("RemoveInput").y >= capsule.yMax,
                "Level badge and demolition hit target clear the capsule at "+safe);
            CheckBottomControls(hud, safe);
        }
        // 20:9 host reports its menu row as a full-width top inset.
        var phone = new Rect(0,106,2400,942);
        fit.Invoke(layout, new object[] { phone, new Rect(2177,52,202,84) });
        update.Invoke(layout, null);
        Check(hud.GetChild("BG_25").y < 50 && clock.y < 106 && Mathf.Abs(clock.x - 1200) < 1 &&
            badge.visible && badge.x + 495 * badge.scaleX < 2072 && hud.GetChild("RemoveInput").y >= 136,
            "20:9 header docks above the inset and clears the host controls");
        CheckBottomControls(hud, phone);
        // TickRules re-reads the actual device geometry on the next frame.
    }

    static void CheckBottomControls(GComponent hud, Rect safe)
    {
        var joystick = View("BattleJoystick");
        var stick = joystick.GetChild("JoystickInput");
        var build = hud.GetChild("BuildToggleInput");
        var art = hud.GetChild("BuildMain");
        var plate = joystick.GetChild("BackGround_0");
        float scale = hud.GetChild("BG_25").width / 552f;
        Check(stick.xy == safe.min && stick.size == new Vector2(safe.width * .5f, safe.height) &&
            !plate.visible && plate.width >= 287f * scale &&
            Vector2.Distance(build.xy, art.xy) < .1f && build.size == art.size && build.width >= 196f * scale,
            "Idle joystick covers only the left half of the safe area at " + safe);
        Check(build.y + build.height < safe.yMax && build.x + build.width < hud.GetChild("SpellFrame3").x,
            "Thumb targets clear the gesture inset and spell slots at " + safe);
    }

    static void CheckFloatingJoystick(GComponent hud, JoyStick model)
    {
        var root = View("BattleJoystick");
        var stick = root.GetChild("JoystickInput");
        var plate = root.GetChild("BackGround_0");
        var handle = root.GetChild("Handle_1");
        Vector2 Center(GObject node) => node.xy + node.size * .5f;
        bool Centered() => Vector2.Distance(Center(handle), Center(plate)) < .1f;
        bool Idle() => !plate.visible && !handle.visible && model.InputDir == Vector2.zero;
        float radius = (plate.width - handle.width) * .5f;
        const float originX = .6f;
        Check(Idle(), "Joystick hidden before input");
        SendPointer(stick, true, originX);
        Vector2 origin = Center(plate);
        Check(plate.visible && handle.visible && Centered() && model.InputDir == Vector2.zero &&
            Vector2.Distance(origin, stick.xy + new Vector2(stick.width * originX, stick.height * .5f)) < 1f,
            "Press summons the joystick at the finger without moving the engineer");
        SendPointer(stick, true, originX + .5f * radius / stick.width);
        Check(model.InputDir.x > .9f && Center(plate) == origin &&
            Vector2.Distance(Center(handle), origin + Vector2.right * radius * .5f) < 1f,
            "Within radius only the thumb moves by the actual drag distance");
        SendPointer(stick, true, 1.8f);
        Check(Center(plate) == origin && model.InputDir.x > .9f &&
            Vector2.Distance(Center(handle), origin + Vector2.right * radius) < .1f,
            "Long drag crossing the midpoint leaves the base fixed and clamps only the thumb");
        foreach (var name in new[] { "BuildToggleInput", "SpellInput0" })
        {
            var button = hud.GetChild(name);
            Check(button.visible && FairyGUI.Stage.inst.HitTest(button.LocalToGlobal(button.size * .5f), true) == button.displayObject,
                name + " remains hittable while moving");
        }
        var otherFinger = new FairyGUI.InputEvent();
        typeof(FairyGUI.InputEvent).GetProperty("touchId").SetValue(otherFinger, 23);
        stick.onTouchBegin.Call(otherFinger);
        stick.onTouchMove.Call(otherFinger);
        stick.onTouchEnd.Call(otherFinger);
        Check(plate.visible && Center(plate) == origin && model.InputDir.x > .9f &&
            Vector2.Distance(Center(handle), origin + Vector2.right * radius) < .1f,
            "Second finger cannot steal, move or release the joystick");
        SendPointer(stick, true, .8f);
        Check(Center(plate) == origin && model.InputDir.x > .9f,
            "Pulling back on the same side does not reverse movement");
        SendPointer(stick, true, originX);
        Check(Centered() && Center(plate) == origin && model.InputDir == Vector2.zero,
            "Returning to the original press stops without releasing");
        SendPointer(stick, true, .05f);
        Check(Center(plate) == origin && model.InputDir.x < -.9f &&
            Vector2.Distance(Center(handle), origin - Vector2.right * radius) < .1f,
            "Crossing the original press reverses movement with the base fixed");
        SendPointer(stick, false, .05f);
        Check(Idle() && Centered(), "Release recenters the thumb, hides both sprites and stops movement");
        SendPointer(stick,true,1.25f);
        SendPointer(stick,true,.55f);
        Check(Idle(), "Drag starting on the right cannot acquire movement");
        SendPointer(stick,false,.55f);
        SendPointer(stick,true,.01f);
        Vector2 edge = Center(plate);
        Check(plate.visible && plate.x >= stick.x - .01f && model.InputDir == Vector2.zero,
            "Edge press keeps neutral input and visible artwork");
        SendPointer(stick,true,.26f);
        Check(model.InputDir.x > .9f && Center(plate) == edge && edge != origin, "Edge press creates a new fixed origin");
        SendPointer(stick, true, .01f);
        Check(Centered() && Center(plate) == edge && model.InputDir == Vector2.zero,
            "Edge dead zone stays at the actual touch even with inset art");
        SendPointer(stick, true, .26f);
        var bridge = UnityEngine.Object.FindObjectOfType<FairyGuiBattleBridge>();
        typeof(FairyGuiBattleBridge).GetMethod("OnApplicationFocus", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(bridge, new object[]{ false });
        Check(Idle() && Centered(), "Focus loss cancels the active finger");
        SendPointer(stick,false,.26f);
        // Keep the captured thumb clear of the opening countdown.
        SendPointer(stick, true, .28f, .86f);
        Vector2 nextOrigin = Center(plate);
        Vector2 expected = stick.xy + Vector2.Scale(stick.size, new Vector2(.28f,.86f));
        expected.y = Mathf.Min(expected.y, stick.y + stick.height - plate.height * .5f);
        Check(Centered() && Vector2.Distance(nextOrigin, expected) < 1f,
            "New press places the base at the new finger position within the safe area");
        Capture("Battle-Press.png");
        SendPointer(stick, true, 1.8f, .86f);
        Check(Center(plate) == nextOrigin && model.InputDir.x > .9f,
            "New base stays fixed through a second long drag");
        Capture("Battle-LongDrag.png");
        SendPointer(stick, true, .01f, .86f);
        Check(Center(plate) == nextOrigin && model.InputDir.x < -.9f,
            "Same press can reverse without moving the new base");
        Capture("Battle-Reverse.png");
        SendPointer(stick, true, .28f, .77f);
        Check(model.InputDir.y > .9f && Center(plate) == nextOrigin, "Upward drag moves up in world space");
        Capture("Battle-Joystick.png");
        SendPointer(stick, false, .28f, .77f);
        Check(Idle(), "Lower-left release returns to neutral");
        Capture("Battle-Released.png");
        SendPointer(stick, true, .32f, .88f);
        SendPointer(stick, true, .32f, .995f);
        Check(model.InputDir.y < -.9f && handle.y + handle.height <= stick.y + stick.height + .01f,
            "Downward drag keeps the thumb above the bottom gesture inset");
        SendPointer(stick, false, .32f, .995f);
        foreach (var name in new[]{"SettingsInput","BookInput"})
        {
            var button = hud.GetChild(name);
            Check(FairyGUI.Stage.inst.HitTest(button.LocalToGlobal(button.size * .5f),true) == button.displayObject,
                name + " takes priority over movement");
        }
    }

    static void CheckTrainingGesture(BuildingBase barracks)
    {
        var camera = Camera.main;
        var original = camera.transform.position;
        var camp = barracks.GetComponent<BuildingTraining>();
        var stick = View("BattleJoystick");
        var plate = stick.GetChild("BackGround_0");
        var model = JoyStick.Instance;
        try
        {
            // Put the actual collider under the movement surface, regardless of the
            // first vacant grid cell found by PlaceBuilding. No game logic is moved.
            var center = camp.GetComponent<BoxCollider2D>().bounds.center;
            var target = new Vector3(.31f, .54f, camera.WorldToViewportPoint(center).z);
            camera.transform.position += center - camera.ViewportToWorldPoint(target);
            Vector2 p = camera.WorldToScreenPoint(center);
            var far = Vector2.right * (.24f * Screen.width);
            SendScreenPointer(p, true);
            SendScreenPointer(p + Vector2.right * 3, true);
            Check(!camp.Selected && !plate.visible && model.InputDir == Vector2.zero,
                "A press and minor jitter over a barracks defer training");
            SendScreenPointer(p + far, true);
            var origin = plate.xy;
            Check(plate.visible && !camp.Selected && model.InputDir.x > .9f,
                "Dragging over a barracks takes movement ownership");
            SendScreenPointer(p - far, true);
            Check(plate.xy == origin && model.InputDir.x < -.9f, "Reversal keeps the camp press origin");
            SendScreenPointer(p, true);
            SendScreenPointer(p, false);
            Check(!camp.Selected && !plate.visible && model.InputDir == Vector2.zero,
                "Dragging back to the barracks before release cannot open training");
            SendScreenPointer(p, true);
            Check(!camp.Selected, "A new tap still waits for release");
            SendScreenPointer(p + Vector2.right * 3, false);
            training = UnityEngine.Object.FindObjectOfType<TroopTrainingPanel>();
            Check(camp.Selected && training, "Short tap selects the original building on release");
        }
        finally { camera.transform.position = original; }
    }

    static BuildingBase PlaceBuilding(GComponent hud, int slot, string name)
    {
        var coins = Coins.Instance;
        int before = coins.CurrentCoins;
        var button = hud.GetChild("BuildingInput" + slot);
        SendPointer(button, true);
        var preview = typeof(BuildingPlace).GetField("currentBuilding", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(BuildingPlace.Instance) as BuildingBase;
        Check(preview && preview.IsPlacementPreview, name + " pointer creates a placement preview");

        var safeArea = Screen.safeArea;
        Vector2? drop = null;
        for (int y = 3; y <= 7 && !drop.HasValue; y++)
        {
            for (int x = 2; x <= 7 && !drop.HasValue; x++)
            {
                var point = safeArea.position + new Vector2(safeArea.width * x / 10, safeArea.height * y / 10);
                SendScreenPointer(point, true);
                if (preview.ChechValid()) drop = point;
            }
        }
        Check(drop.HasValue, name + " can be dragged to a legal position");
        Check(coins.CurrentCoins == before, name + " preview leaves the balance unchanged");
        int cost = preview.GetComponent<BuildUP>().levels[0].cost;
        Check(cost > 0 && before >= cost, name + " has an affordable nonzero construction cost (" + cost + ")");
        var cells = preview.GetOccupyCells();
        Check(cells.Count > 0 && MapCells.Instance.GetOccupiers(cells).Count == 0,
            name + " preview leaves the target cells free");

        int charges = 0, chargedCoins = 0;
        void OnCharge(int amount) { charges++; chargedCoins += amount; }
        coins.OnConsumeCoins += OnCharge;
        try { SendScreenPointer(drop.Value, false); }
        finally { coins.OnConsumeCoins -= OnCharge; }

        Check(charges == 1 && chargedCoins == cost && coins.CurrentCoins == before - cost,
            name + " charges " + cost + " exactly once (" + before + " -> " + coins.CurrentCoins + ")");
        Check(preview.gameObject.activeInHierarchy && !preview.IsPlacementPreview &&
            !BuildingPlace.Instance.IsBuildingInPreview(preview) &&
            cells.All(cell => MapCells.Instance.GetOccupiers(cell.x, cell.y).Contains(preview.gameObject)),
            name + " is placed in every occupied map cell");
        return preview;
    }

    static void Click(GObject target)
    {
        SendPointer(target, true);
        SendPointer(target, false);
    }
    static void Check(bool condition, string message)
    {
        results.Add((condition ? "PASS " : "FAIL ") + message);
        if (!condition) throw new Exception(message);
    }
    static void Capture(string name)
    {
        var state = SceneFSM.Instance.CurrentStateEnum;
        bool battle = state == GameState.Gameplay || state == GameState.GameOver;
        if (Application.isBatchMode) StageSelectValidation.CapturePanel(Folder, name, battle ? Camera.main : null);
        else ScreenCapture.CaptureScreenshot(Path.Combine(Folder, name));
    }
    static GComponent FirstClearPanel(GComponent parent)
    {
        if (parent.name == "FirstClearRewards") return parent;
        foreach (var child in parent.GetChildren().OfType<GComponent>())
        {
            var match = FirstClearPanel(child);
            if (match != null) return match;
        }
        return null;
    }
    [Serializable] sealed class Preview { public List<PreviewItem> items = new List<PreviewItem>(); }
    [Serializable] sealed class PreviewItem
    {
        public string target, text;
        public float x,y,width,height,alpha,fontSize,rotation;
        public bool visible;
    }
    static void ExportPreview(string component)
    {
        var preview = new Preview();
        foreach (var child in View(component).GetChildren())
            preview.items.Add(new PreviewItem { target=child.name,
                x=child.x*1920/GRoot.inst.width,y=child.y*824/GRoot.inst.height,
                width=child.width*1920/GRoot.inst.width,height=child.height*824/GRoot.inst.height,
                visible=child.visible,alpha=child.alpha,
                rotation=child.rotation,
                text=child is GTextField label ? label.text : null,
                fontSize=child is GTextField text ? text.textFormat.size*824/GRoot.inst.height : 0 });
        File.WriteAllText(Path.Combine(Application.dataPath,"../output/BattleUIExport/"+component+".preview.json"),JsonUtility.ToJson(preview,true));
    }
    static void Tick()
    {
        if(SessionState.GetBool(Key,false)&&!EditorApplication.isPlayingOrWillChangePlaymode&&
            !EditorApplication.isCompiling&&!EditorApplication.isUpdating)
        {
            // EnterPlaymode can be rejected by unrelated compilation errors.
            // Do not leave a request armed for the user's next manual Play run.
            SessionState.SetBool(Key,false);
            return;
        }
        if (!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying || EditorApplication.isCompiling) return;
        Application.runInBackground = true;
        if (deadline == 0) deadline = EditorApplication.timeSinceStartup + 180;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Battle validation timed out at step " + step);
            if (EditorApplication.timeSinceStartup < next) return;
            var fsm = SceneFSM.Instance;
            if (fsm == null || fsm.IsTransitioning) return;
            if (step == 0)
            {
                var stages = FairyGuiMenuServices.Ensure().Stages;
                if (fsm.CurrentStateEnum != GameState.Menu || stages.LoadedConfigs.Count == 0 || UIPackage.GetByName("MainMenu") == null) return;
                var saves = UserGlobalInfo.Instance?.GetComponent<UserGlobalInfoPersistence>();
                if (!saves || !saves.IsLoaded) return;
                // This run can skip the tutorial and trigger a real victory. Keep both in Play Mode only.
                saves.enabled = false;
                fsm.BeginStageLoad(stages.LoadedConfigs[0]);
                step = 1; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 1)
            {
                if (fsm.CurrentStateEnum != GameState.Gameplay || View("BattleHUD") == null) return;
                Check(View("BattleJoystick") != null, "Published joystick attaches during gameplay");
                foreach (var name in new[] { "CampButton_4", "DarkCampButton_1", "Tower_7", "BuildMain", "FanPlate",
                    "SpellFrame1", "SpellFrame2", "SpellFrame3", "CooldownText1", "CooldownText2", "CooldownText3" })
                    Check(View("BattleHUD").GetChild(name) != null, name + " is present in the battle HUD");
                Check(View("BattleHUD").GetChildren().OfType<GImage>().All(g=>g.texture != null), "Every published HUD image resolves its package resource");
                Check(UIPackage.GetByName("Battle").GetItem("designSpellAtlas")!=null,"Spell sheet is exported for runtime icon replacement");
                var preview = UIPackage.CreateObject("Battle","BattleHUD").asCom;
                Check(preview.GetController("BattlePreview").selectedIndex == 0, "Editor opens the clean Default preview state");
                Check(!preview.GetChildren().Any(c => c.name.StartsWith("GlobalRuleClickCatcher_")),
                    "Editor preview excludes the retired full-screen input catcher");
                preview.Dispose();
                Check(View("BattleHUD").touchable, "The published HUD owns its controls");
                float safeWidth=Screen.safeArea.width*GRoot.inst.width/Screen.width;
                float safeHeight=Screen.safeArea.height*GRoot.inst.height/Screen.height;
                float inset=12f*Mathf.Min(safeWidth/1500f,safeHeight/824f);
                float textScale=Mathf.Min((safeWidth-2*inset)/1500f,(safeHeight-2*inset)/824f);
                foreach (var counter in new[] { (Name: "CoinCount_26", FontSize: 37), (Name: "CoinPerSecond_27", FontSize: 28) })
                {
                    var label = View("BattleHUD").GetChild(counter.Name).asTextField;
                    Check(label.textFormat.size == Mathf.Max(1, Mathf.RoundToInt(counter.FontSize * textScale)),
                        counter.Name + " uses the authored font size");
                    Check(label.align == AlignType.Left && label.verticalAlign == VertAlignType.Middle,
                        counter.Name + " stays aligned with the resource bar");
                }
                foreach(string name in new[]{"Text__TMP__29","Text__TMP__31"})
                    Check(View("BattleHUD").GetChild(name).asTextField.textFormat.size==Mathf.Max(1,Mathf.RoundToInt(18*textScale)),name+" keeps a single-line caption font size");
                foreach(string name in new[]{"BattleTimer","ResourceLabel1","ResourceLabel2"})
                    Check(View("BattleHUD").GetChild(name).asTextField.textFormat.outline<=.12f,name+" uses a safe TMP outline width");
                Check(View("BattleHUD").GetChild("SettingsInput") != null &&
                    View("BattleHUD").GetChild("BookInput") != null, "Settings and book use FairyGUI hit targets");
                var fillOrigin = typeof(FairyGuiBattleBridge).GetMethod("ConvertFillOrigin",BindingFlags.NonPublic|BindingFlags.Static);
                Check((int)fillOrigin.Invoke(null,new object[]{UnityEngine.UI.Image.FillMethod.Vertical,0}) == (int)OriginVertical.Bottom,
                    "Bottom-up cooldown fill preserves its origin across UI frameworks");
                Check((int)fillOrigin.Invoke(null,new object[]{UnityEngine.UI.Image.FillMethod.Radial360,0}) == (int)Origin360.Bottom,
                    "Radial cooldown fill preserves its bottom origin");
                frame = Time.frameCount;
                ExportPreview("BattleHUD"); ExportPreview("BattleJoystick");
                Capture("Battle.png");
                step = 2; next = EditorApplication.timeSinceStartup + 1; return;
            }
            if (step == 2 || step == 19)
            {
                var lesson = GRoot.inst.GetChild("DoctorLesson")?.asCom;
                var skip = lesson?.GetChild("SkipLesson");
                if (lesson != null && lesson.visible && skip != null && skip.visible && skip.touchable)
                {
                    Click(skip);
                    Check(!lesson.visible || !skip.visible, "Skip lesson releases the first-stage construction restriction");
                    next = EditorApplication.timeSinceStartup + .2;
                    return;
                }
            }
            if (step == 2)
            {
                Check(Time.frameCount > frame + 2, "Gameplay advances across frames");
                var joystick = JoyStick.Instance;
                Check(joystick != null && joystick.isActiveAndEnabled && joystick.GetComponentInParent<Canvas>() == null,
                    "Joystick input model is independent of a Canvas");
                var hud=View("BattleHUD");
                CheckFloatingJoystick(hud, joystick);
                Check(hud.GetController("BuildFan").selectedIndex==0,"Building fan starts folded");
                hud.GetChild("BuildToggleInput").onClick.Call();
                Check(hud.GetController("BuildFan").selectedIndex==1,"Build button opens the three-sector fan");
                Check(Enumerable.Range(0,3).All(i=>hud.GetChild("BuildingInput"+i).visible), "Fan exposes three FairyGUI hit targets");
                hud.GetChild("UpgradeInput").onClick.Call();
                Check(BuildingUpgradeButton.Active&&!BuildingRemoveButton.Active,"Right-side upgrade action enters upgrade mode");
                hud.GetChild("RemoveInput").onClick.Call();
                Check(BuildingRemoveButton.Active&&!BuildingUpgradeButton.Active,"Demolition keeps upgrade and removal mutually exclusive");
                BuildingRemoveButton.CloseAll();
                Check(hud.GetChild("BattleTimer").text.Contains(":"),"Timer is presented at the top center");
                step = 19; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 19)
            {
                var hud=View("BattleHUD");
                Check(hud.GetChild("FanPlate").onStage,"Expanded fan plate reaches the rendered stage");
                var plate = hud.GetChild("FanPlate");
                Check(plate.x + plate.width < hud.GetChild("SpellFrame3").x, "Expanded construction fan clears spells");
                var camp = hud.GetChild("BuildingInput0");
                Check(FairyGUI.Stage.inst.HitTest(camp.LocalToGlobal(camp.size * .5f),true) == camp.displayObject,
                    "Leftmost construction sector takes priority over movement");
                Capture("Battle-FanOpen.png");
                barracks = PlaceBuilding(hud, 0, "Barracks");
                sentry = PlaceBuilding(hud, 2, "Sentry");
                expectedCoins = Coins.Instance.CurrentCoins;
                step = 23; next = EditorApplication.timeSinceStartup + .2; return;
            }
            if (step == 23)
            {
                var hud = View("BattleHUD");
                if (!barracks.IsCompleted || !sentry.IsCompleted) return;
                Check(int.TryParse(hud.GetChild("CoinCount_26").text, NumberStyles.Number,
                    CultureInfo.InvariantCulture, out int shownCoins) &&
                    shownCoins == Coins.Instance.CurrentCoins && shownCoins >= expectedCoins,
                    "HUD balance reflects construction charges and subsequent income");
                Check(barracks.gameObject.activeInHierarchy && sentry.gameObject.activeInHierarchy,
                    "Both placed buildings complete construction and stay active");
                Capture("Battle-BuildingsPlaced.png");
                hud.GetChild("BuildToggleInput").onClick.Call();
                Check(Enumerable.Range(0,3).All(i=>!hud.GetChild("BuildingInput"+i).visible),
                    "Fold immediately disables the FairyGUI building targets");
                Coins.Instance.GainCoins(7); expectedCoins = Coins.Instance.CurrentCoins;
                CheckTrainingGesture(barracks);
                step = 20; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 20)
            {
                Check(View("BattleHUD").GetController("BuildFan").selectedIndex==0,"Fold animation finishes with the fan hidden");
                Check(int.TryParse(View("BattleHUD").GetChild("CoinCount_26").text, NumberStyles.Number,
                    CultureInfo.InvariantCulture, out int amount) && amount == Coins.Instance.CurrentCoins && amount >= expectedCoins,
                    "Coin income reaches the published HUD text");
                Check(View("BattleTraining") != null && View("BattleTraining").numChildren == 30, "Pooled training prefab binds all 30 graphics");
                ExportPreview("BattleTraining");
                training.Close();
                step = 21; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 21)
            {
                Check(!View("BattleTraining").visible, "Training presentation hides when its native controller closes");
                training = null;
                step = 28; next = EditorApplication.timeSinceStartup + 3; return;
            }
            if (step == 28)
            {
                CheckHeader(View("BattleHUD"));
                firstClear = fsm.CurrentStageConfig.stageId == 1 && !GlobalRuleManager.IsMasterMode &&
                    !LocalContentPreview.Active && !UserGlobalInfo.Instance.IsStageCleared(1, false);
                GameOverManager.Instance.TriggerGameOver(true);
                step = 3; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 3)
            {
                if (firstClear)
                {
                    if (fsm.CurrentStateEnum != GameState.Menu) return;
                    var panel = FirstClearPanel(GRoot.inst);
                    if (panel == null || !panel.touchable || !panel.visible) return;
                    Check(panel.onStage && UserGlobalInfo.Instance.IsStageCleared(1, false) &&
                        panel.GetChild("GoldName") != null && panel.GetChild("DiamondName") != null,
                        "First clear returns to the menu with the gold and diamond payout");
                    Capture("FirstClear.png");
                    Click(panel.GetChild("Cancel"));
                    step = 4; next = EditorApplication.timeSinceStartup + 1; return;
                }
                if (fsm.CurrentStateEnum != GameState.GameOver) return;
                var result = GRoot.inst.GetChild("VictoryResult")?.asCom;
                if (result == null || !result.visible) return;
                Check(result.onStage, "Victory presentation activates on GameOver");
                Check(View("BattleHUD") == null, "HUD disappears after gameplay exit");
                Check(Mathf.Abs(result.width-GRoot.inst.width)<1 && Mathf.Abs(result.height-GRoot.inst.height)<1,
                    "Victory viewport matches the screen");
                Capture("Result.png");
                fsm.LoadState(GameState.Menu);
                step = 4; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 4)
            {
                Check(View("BattleHUD") == null && GRoot.inst.GetChild("VictoryResult") == null, "Returning to menu disposes battle presentation");
                Check(JoyStick.Instance && JoyStick.Instance.InputDir == Vector2.zero, "Joystick input resets on teardown");
                var menu = View("MenuMain", "MainMenu");
                Check(menu != null && menu.visible, "Result exit restores the published main menu");
                Click(menu.GetChild("BeginButton"));
                step = 24; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 24)
            {
                var details = CheckStagePortraits("Result exit");
                if (details == null) return;
                Click(details.GetChild("Start"));
                step = 5; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 5)
            {
                if (fsm.CurrentStateEnum != GameState.Gameplay || View("BattleHUD") == null || Time.timeScale <= 0f) return;
                Check(GRoot.inst.GetChildren().Count(c=>c.resourceURL == UIPackage.GetItemURL("Battle","BattleHUD")) == 1, "Second battle creates exactly one HUD");
                runningScale = Time.timeScale;
                Click(View("BattleHUD").GetChild("SettingsInput"));
                step = 22; next = EditorApplication.timeSinceStartup + .3; return;
            }
            if (step == 22 || (step >= 30 && step <= 36))
            {
                var settings = GRoot.inst.GetChild("BattleSettings")?.asCom;
                if (step == 34)
                {
                    if (settings != null) return;
                    Check(Time.timeScale == runningScale && Time.time > pausedAt &&
                        UnityEngine.Object.FindObjectOfType<StageGoalTracker>().RemainingSeconds < pausedRemaining,
                        "Closing settings resumes the battle clock at the previous speed");
                    Click(View("BattleHUD").GetChild("SettingsInput"));
                    step = 35; next = EditorApplication.timeSinceStartup + .4; return;
                }
                if (settings == null || settings.numChildren != 1) return;
                var page = settings.GetChildAt(0).asCom;
                Check(Time.timeScale == 0f && fsm.CurrentStateEnum == GameState.Gameplay,
                    "Settings flow remains paused at step " + step);
                if (step == 22)
                {
                    pausedAt = Time.time;
                    pausedRemaining = UnityEngine.Object.FindObjectOfType<StageGoalTracker>().RemainingSeconds;
                    expectedCoins = Coins.Instance.CurrentCoins;
                    Capture("Settings-Paused.png");
                    Click(page.GetChild("HelpButton"));
                    step = 30; next = EditorApplication.timeSinceStartup + 1.3; return;
                }
                if (step <= 33)
                {
                    Check(Time.time == pausedAt && Coins.Instance.CurrentCoins == expectedCoins &&
                        UnityEngine.Object.FindObjectOfType<StageGoalTracker>().RemainingSeconds == pausedRemaining,
                        "Settings, help and exit prompt freeze battle time and income at step " + step);
                }
                if (step == 32 || step == 36)
                    Check(page.name == "ExitConfirmation" && page.GetChild("ConfirmExit") != null &&
                        page.GetChild("CancelExit") != null, "Returning to the menu needs an explicit second click");
                if (step == 32) Capture("Settings-Confirm.png");
                Click(page.GetChild(step switch
                {
                    30 => "Action0",
                    32 => "CancelExit",
                    33 => "CloseButton",
                    36 => "ConfirmExit",
                    _ => "ReturnToMenuButton"
                }));
                if (step != 36)
                {
                    step++; next = EditorApplication.timeSinceStartup + .5; return;
                }
                step = 6; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 6)
            {
                Check(fsm.CurrentStateEnum == GameState.Menu && View("BattleHUD") == null &&
                    GRoot.inst.GetChild("BattleSettings") == null && Time.timeScale == runningScale,
                    "Confirmed exit tears down the second battle and releases pause");
                var menu = View("MenuMain", "MainMenu");
                Check(menu != null && menu.visible, "Settings exit restores the published main menu");
                Click(menu.GetChild("BeginButton"));
                step = 25; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 25)
            {
                if (CheckStagePortraits("Settings exit") == null) return;
                step = 26; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 26)
            {
                Capture("StageSelect-AfterSettingsExit.png");
                step = 27; next = EditorApplication.timeSinceStartup + .3; return;
            }
            if (step == 27)
            {
                File.WriteAllLines(Path.Combine(Folder,"results.txt"), results);
                SessionState.SetBool(Key,false);
                if(Application.isBatchMode)EditorApplication.Exit(0);else EditorApplication.ExitPlaymode();
            }
        }
        catch (Exception error)
        {
            results.Add(error.ToString());
            File.WriteAllLines(Path.Combine(Folder,"results.txt"),results);
            Debug.LogException(error);
            SessionState.SetBool(Key,false);
            if(Application.isBatchMode)EditorApplication.Exit(1);else EditorApplication.ExitPlaymode();
        }
    }
}
