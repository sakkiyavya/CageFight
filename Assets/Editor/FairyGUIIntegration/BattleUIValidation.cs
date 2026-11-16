using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FairyGUI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;

[InitializeOnLoad]
public static class BattleUIValidation
{
    const string Key = "CageFight.BattleUIValidation";
    static double deadline, next;
    static int step;
    static int frame;
    static GameObject training;
    static int expectedCoins;
    static readonly List<CanvasRenderer> captionRenderers=new List<CanvasRenderer>();
    static readonly List<string> results = new List<string>();
    static string Folder => Path.Combine(Application.dataPath, "../output/BattleValidation");
    static BattleUIValidation() { EditorApplication.update += Tick; }
    public static void RunInteractive()
    {
        if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
            throw new InvalidOperationException("Save the current scene before battle validation.");
        results.Clear();captionRenderers.Clear();step=0;deadline=0;next=0;
        RunBatch();
    }

    public static void RunBatch()
    {
        Directory.CreateDirectory(Folder);
        var placeholder = new Texture2D(2,2);
        Check(placeholder.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,"../../UI/assets/Battle/Art/White.png"))),
            "Unity decodes the editor placeholder PNG");
        UnityEngine.Object.DestroyImmediate(placeholder);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        FairyGuiAddressablesSetup.RunFromMenu();
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        var assembly = typeof(EditorWindow).Assembly;
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var sizesType = assembly.GetType("UnityEditor.GameViewSizes");
        var sizes = sizesType.BaseType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
        var group = sizesType.GetProperty("currentGroup", flags).GetValue(sizes);
        var size = Activator.CreateInstance(assembly.GetType("UnityEditor.GameViewSize"), flags, null,
            new object[] { Enum.ToObject(assembly.GetType("UnityEditor.GameViewSizeType"), 1), 1920, 824, "Battle validation" }, null);
        group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
        int count = (int)group.GetType().GetMethod("GetBuiltinCount").Invoke(group,null) + (int)group.GetType().GetMethod("GetCustomCount").Invoke(group,null);
        var viewType = assembly.GetType("UnityEditor.GameView");
        viewType.GetProperty("selectedSizeIndex", flags).SetValue(EditorWindow.GetWindow(viewType),count-1);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static GComponent View(string name) => GRoot.inst.GetChildren().OfType<GComponent>().FirstOrDefault(c => c.resourceURL == UIPackage.GetItemURL("Battle", name));
    static void Check(bool condition, string message)
    {
        results.Add((condition ? "PASS " : "FAIL ") + message);
        if (!condition) throw new Exception(message);
    }
    static void Capture(string name)
    {
        var target = RenderTexture.GetTemporary(Screen.width,Screen.height,24);
        var previous = RenderTexture.active;
        try
        {
            foreach (var camera in Camera.allCameras.OrderBy(c=>c.depth))
            {
                var data = camera.GetComponents<Component>().FirstOrDefault(c=>c.GetType().Name == "UniversalAdditionalCameraData");
                if (data != null && data.GetType().GetProperty("renderType").GetValue(data).ToString() == "Overlay") continue;
                var old = camera.targetTexture;
                try { camera.targetTexture = target; camera.Render(); }
                finally { camera.targetTexture = old; }
            }
            RenderTexture.active = target;
            var image = new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            image.ReadPixels(new Rect(0,0,target.width,target.height),0,0); image.Apply();
            File.WriteAllBytes(Path.Combine(Folder,name),image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
        }
        finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); }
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
                if (fsm.CurrentStateEnum != GameState.Menu || stages.LoadedConfigs.Count == 0) return;
                fsm.BeginStageLoad(stages.LoadedConfigs[0]);
                step = 1; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 1)
            {
                if (fsm.CurrentStateEnum != GameState.Gameplay || View("BattleHUD") == null) return;
                Check(View("BattleJoystick") != null, "Published joystick attaches during gameplay");
                Check(View("BattleHUD").numChildren > 40, "Published HUD retains battle controls and cost labels");
                Check(View("BattleHUD").numChildren >= 48, "HUD retains migrated graphics alongside the new fan controls");
                Check(View("BattleHUD").GetChildren().OfType<GImage>().All(g=>g.texture != null), "Every published HUD image resolves its package resource");
                Check(UIPackage.GetByName("Battle").GetItem("designSpellAtlas")!=null,"Spell sheet is exported for runtime icon replacement");
                var preview = UIPackage.CreateObject("Battle","BattleHUD").asCom;
                Check(preview.GetController("BattlePreview").selectedIndex == 0, "Editor opens the clean Default preview state");
                var catcher = preview.GetChildren().First(c=>c.name.StartsWith("GlobalRuleClickCatcher_"));
                Check(catcher.alpha == 0, "Hidden full-screen input catcher does not cover the editor preview");
                preview.Dispose();
                Check(!View("BattleHUD").touchable, "Presentation does not intercept native multi-pointer input");
                float textScale=Mathf.Min(Screen.safeArea.width*GRoot.inst.width/Screen.width/1920f,
                    Screen.safeArea.height*GRoot.inst.height/Screen.height/824f);
                foreach(string name in new[]{"CoinCount_26","CoinPerSecond_27"})
                {
                    var label=View("BattleHUD").GetChild(name).asTextField;
                    Check(label.textFormat.size==Mathf.Max(1,Mathf.RoundToInt(26*textScale)),name+" uses the authored font size");
                    Check(label.align==AlignType.Center&&label.verticalAlign==VertAlignType.Middle,name+" stays centered");
                }
                foreach(string name in new[]{"Text__TMP__29","Text__TMP__31"})
                    Check(View("BattleHUD").GetChild(name).asTextField.textFormat.size==Mathf.Max(1,Mathf.RoundToInt(18*textScale)),name+" keeps a single-line caption font size");
                foreach(string name in new[]{"BattleTimer","ResourceLabel1","ResourceLabel2"})
                    Check(View("BattleHUD").GetChild(name).asTextField.textFormat.outline<=.12f,name+" uses a safe TMP outline width");
                var gameplayCanvas=UnityEngine.Object.FindObjectsOfType<Canvas>().First(c=>c.name=="GamePlayCanvas");
                foreach(string path in new[]{"Coins/Set/Text (TMP)","Coins/Hand book/Text (TMP)"})
                {
                    var legacyLabel=gameplayCanvas.transform.Find(path).GetComponent<TMP_Text>();
                    legacyLabel.ForceMeshUpdate();
                    Canvas.ForceUpdateCanvases();
                    var renderers=legacyLabel.GetComponentsInChildren<CanvasRenderer>(true);
                    captionRenderers.AddRange(renderers);
                    Check(renderers.Length>0&&renderers.All(r=>r.GetAlpha()==0),path+" hides every native font renderer after mesh rebuild");
                }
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
            if (step == 2)
            {
                Check(Time.frameCount > frame + 2, "Gameplay advances across frames");
                var joystick = JoyStick.Instance;
                Check(joystick != null && joystick.isActiveAndEnabled, "Native joystick input/model stays enabled");
                var canvas = joystick.GetComponentInParent<Canvas>();
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                Vector2 center = RectTransformUtility.WorldToScreenPoint(camera, joystick.background.position);
                var input = new PointerEventData(EventSystem.current) { pointerId = 17, position = center + Vector2.right * 60 };
                ExecuteEvents.Execute(joystick.gameObject,input,ExecuteEvents.pointerDownHandler);
                Check(joystick.InputDir.x > .5f, "Pointer-down updates joystick direction");
                var other = new PointerEventData(EventSystem.current) { pointerId = 18, position = center - Vector2.right * 60 };
                ExecuteEvents.Execute(joystick.gameObject,other,ExecuteEvents.dragHandler);
                Check(joystick.InputDir.x > .5f, "Second pointer cannot steal joystick drag");
                ExecuteEvents.Execute(joystick.gameObject,input,ExecuteEvents.pointerUpHandler);
                Check(joystick.InputDir == Vector2.zero, "Pointer-up clears joystick input");
                var hud=View("BattleHUD");
                Check(hud.GetController("BuildFan").selectedIndex==0,"Building fan starts folded");
                var toggle=UnityEngine.Object.FindObjectsOfType<BattleHudPointerTarget>().First(p=>p.IsToggle);
                ExecuteEvents.Execute(toggle.gameObject,new PointerEventData(EventSystem.current){pointerId=30},ExecuteEvents.pointerClickHandler);
                Check(hud.GetController("BuildFan").selectedIndex==1,"Build button opens the three-sector fan");
                Check( UnityEngine.Object.FindObjectsOfType<BattleHudPointerTarget>().Count(p=>p.IsBuilding)==3,"Expanded fan exposes three native building targets");
                var upgrade=UnityEngine.Object.FindObjectOfType<BuildingUpgradeButton>();
                upgrade.ToggleUpgrade();
                Check(BuildingUpgradeButton.Active&&!BuildingRemoveButton.Active,"Right-side upgrade action enters upgrade mode");
                BuildingRemoveButton.Instance.ToggleRemove();
                Check(BuildingRemoveButton.Active&&!BuildingUpgradeButton.Active,"Demolition keeps upgrade and removal mutually exclusive");
                BuildingRemoveButton.CloseAll();
                Check(hud.GetChild("BattleTimer").text.Contains(":"),"Timer is presented at the top center");
                var raycast = new List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = center }, raycast);
                Check(raycast.Any(r=>r.gameObject.transform.IsChildOf(joystick.transform)), "Invisible native joystick remains raycastable");
                var graphic = joystick.background.GetComponent<UnityEngine.UI.Graphic>();
                Check(graphic.canvasRenderer.GetAlpha() == 0, "Native joystick artwork is suppressed after presentation binds");
                step = 19; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 19)
            {
                var hud=View("BattleHUD");
                Check(hud.GetChild("FanPlate").onStage,"Expanded fan plate reaches the rendered stage");
                Capture("Battle-FanOpen.png");
                var toggle=UnityEngine.Object.FindObjectsOfType<BattleHudPointerTarget>().First(p=>p.IsToggle);
                ExecuteEvents.Execute(toggle.gameObject,new PointerEventData(EventSystem.current){pointerId=31},ExecuteEvents.pointerClickHandler);
                Check(!UnityEngine.Object.FindObjectsOfType<BattleHudPointerTarget>().Any(p=>p.IsBuilding),"Fold immediately disables building input while its artwork animates out");
                Coins.Instance.GainCoins(7); expectedCoins = Coins.Instance.CurrentCoins;
                training = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RemoteResource/Prefabricated body/UI/TroopTrainingPanel.prefab"));
                training.SetActive(true);
                step = 20; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 20)
            {
                Check(View("BattleHUD").GetController("BuildFan").selectedIndex==0,"Fold animation finishes with the fan hidden");
                Check(View("BattleHUD").GetChildren().OfType<GTextField>().Any(t=>t.name.StartsWith("CoinCount_") && int.TryParse(t.text,out int amount) && amount >= expectedCoins), "Coin income reaches the published HUD text");
                Check(View("BattleTraining") != null && View("BattleTraining").numChildren == 30, "Pooled training prefab binds all 30 graphics");
                ExportPreview("BattleTraining");
                training.SetActive(false);
                step = 21; next = EditorApplication.timeSinceStartup + .5; return;
            }
            if (step == 21)
            {
                Check(!View("BattleTraining").visible, "Training presentation hides when its native controller closes");
                UnityEngine.Object.Destroy(training);
                fsm.LoadState(GameState.GameOver);
                step = 3; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 3)
            {
                if (fsm.CurrentStateEnum != GameState.GameOver) return;
                Check(View("BattleResult") != null && View("BattleResult").visible, "Result presentation activates on GameOver");
                Check(!View("BattleHUD").visible, "HUD disappears after gameplay exit");
                var resultArt = View("BattleResult").GetChildren().OfType<GImage>().First();
                Check(resultArt.width <= GRoot.inst.width + 1 && resultArt.height <= GRoot.inst.height + 1, "Result plate fits the viewport together with native hit targets");
                Capture("Result.png");
                ExportPreview("BattleResult");
                fsm.LoadState(GameState.Menu);
                step = 4; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 4)
            {
                Check(View("BattleHUD") == null && View("BattleResult") == null, "Returning to menu disposes battle presentation");
                var joystick = Resources.FindObjectsOfTypeAll<JoyStick>().First(j=>j.gameObject.scene.IsValid());
                Check(joystick.background.GetComponent<UnityEngine.UI.Graphic>().canvasRenderer.GetAlpha() > .99f, "Native artwork alpha restores on teardown");
                Check(captionRenderers.All(r=>!r||r.GetAlpha()>.99f),"Native caption and font submesh alpha restores on teardown");
                fsm.BeginStageLoad(FairyGuiMenuServices.Instance.Stages.LoadedConfigs[0]);
                step = 5; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 5)
            {
                if (fsm.CurrentStateEnum != GameState.Gameplay || View("BattleHUD") == null) return;
                Check(GRoot.inst.GetChildren().Count(c=>c.resourceURL == UIPackage.GetItemURL("Battle","BattleHUD")) == 1, "Second battle creates exactly one HUD");
                fsm.LoadState(GameState.Menu);
                step = 6; next = EditorApplication.timeSinceStartup + 2; return;
            }
            if (step == 6)
            {
                Check(View("BattleHUD") == null, "Second battle also tears down cleanly");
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
