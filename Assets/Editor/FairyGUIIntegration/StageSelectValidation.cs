using System;
using System.IO;
using System.Reflection;
using FairyGUI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Checks the published package against the real selection flow, without starting a battle.</summary>
[InitializeOnLoad]
public static class StageSelectValidation
{
    private const string Running = "CageFight.StageSelectValidation.Running";
    private const string Step = "CageFight.StageSelectValidation.Step";
    private const string StartTime = "CageFight.StageSelectValidation.Start";
    private static double _next;

    static StageSelectValidation()
    {
        EditorApplication.update += Tick;
    }

    [MenuItem("Tools/CageFight/Validate Published StageSelect")]
    public static void ValidatePackage()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before validating the published package.");
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        AssetDatabase.ImportAsset("Assets/Resources/FairyGUI/StageSelect_atlas0.png",
            ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/FairyGUI/StageSelect_atlas0.png");
        Require(atlas != null && atlas.width == 4096 && atlas.height == 4096,
            "Published atlas imports at its original 4096 x 4096 resolution");
        var fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
            "Assets/Resource/LocalResource/Font/SourceHanSansSC-Bold SDF.asset");
        Require(fontAsset != null, "Chinese SDF font exists");
        if (!FontManager.sFontFactory.ContainsKey("CageFightStageFont"))
            FontManager.RegisterFont(new TMPFont { name = "CageFightStageFont", fontAsset = fontAsset,
                fontWeight = FontWeight.Bold }, "Noto Sans SC Medium");
        bool added = UIPackage.GetByName("StageSelect") == null;
        GComponent view = null;
        try
        {
            if (added) UIPackage.AddPackage("FairyGUI/StageSelect");
            view = UIPackage.CreateObject("StageSelect", "MainRoute")?.asCom;
            Require(view != null, "MainRoute loads from published package");
            foreach (string name in new[] { "Back", "ModeButton" })
                Require(view.GetChild(name)?.asButton != null, name + " native button exists");
            Require(view.GetChild("ModeButton").asCom.GetChild("YellowLantern") != null ||
                view.GetChild("ModeButton").asCom.numChildren > 1, "Lantern resources exist");
            for (int i = 0; i < 7; i++)
            {
                GComponent slot = view.GetChild("StageTrack").asCom.GetChild("StageSlot" + i)?.asCom;
                Require(slot != null && slot.GetController("Progress")?.pageCount == 3,
                    "StageSlot" + i + " has locked/available/cleared states");
                SessionState.SetFloat("CageFight.StageSelectValidation.Y" + i, slot.y);
                foreach (string name in new[] { "icon", "lockedIcon", "goldIcon", "plate" })
                    Require(slot.GetChild(name)?.asLoader?.component != null,
                        "StageSlot" + i + "." + name + " resolves its published resource");
            }
            Require(view.GetChild("DetailPanel")?.asCom.GetChild("Start")?.asButton != null,
                "Detail panel and battle button exist");
            Debug.Log("[StageSelectValidation] PACKAGE PASS");
        }
        finally
        {
            view?.Dispose();
            if (added) UIPackage.RemovePackage("StageSelect");
        }
    }

    /// <summary>Unity -batchmode -executeMethod StageSelectValidation.RunBatch (without -quit).</summary>
    public static void RunBatch()
    {
        try
        {
            ValidatePackage();
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != "Assets/Scenes/ToolTest 1.unity")
                EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
            SessionState.SetBool(Running, true);
            SessionState.SetInt(Step, 0);
            SessionState.SetFloat(StartTime, (float)EditorApplication.timeSinceStartup);
            EditorApplication.delayCall += EditorApplication.EnterPlaymode;
        }
        catch (Exception error) { Finish(error); }
    }

    [MenuItem("Tools/CageFight/Validate StageSelect Through Battle")]
    public static void RunBattle()
    {
        SessionState.SetBool("CageFight.StageSelectValidation.Battle", true);
        RunBatch();
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartTime, 0) > 180)
        { Finish(new TimeoutException("Timed out in selection smoke test step " + SessionState.GetInt(Step, 0))); return; }
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.timeSinceStartup < _next) return;
        Application.runInBackground = true;
        _next = EditorApplication.timeSinceStartup + 0.3;
        try
        {
            SceneFSM fsm = SceneFSM.Instance;
            if (fsm == null || fsm.IsTransitioning) return;
            int step = SessionState.GetInt(Step, 0);
            if (step == 0)
            {
                if (fsm.CurrentStateEnum != GameState.Menu) return;
                fsm.OpenStageSelect();
                Advance(1);
                return;
            }
            var bridge = UnityEngine.Object.FindObjectOfType<FairyGuiStageSelectBridge>();
            GComponent view = bridge == null ? null : typeof(FairyGuiStageSelectBridge)
                .GetField("_view", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(bridge) as GComponent;
            if (step == 6)
            {
                Require(fsm.CurrentStateEnum == GameState.Menu, "Close returns to menu");
                Require(view == null || view.parent == null, "New selection view is removed on return");
                CheckGuideStopped();
                Require(StageCamera.main != null && !StageCamera.main.enabled,
                    "Empty FairyGUI camera cannot clear the menu or battle scene");
                if (SessionState.GetBool("CageFight.StageSelectValidation.Battle", false))
                {
                    fsm.OpenStageSelect();
                    Advance(7);
                    return;
                }
                Debug.Log("[StageSelectValidation] PLAY MODE PASS");
                Finish(null);
                return;
            }
            if (step == 8)
            {
                if (fsm.CurrentStateEnum == GameState.Loading) return;
                Require(fsm.CurrentStateEnum == GameState.Gameplay, "Start battle reaches gameplay");
                Require(view == null || view.parent == null, "Selection view is removed during gameplay");
                CheckGuideStopped();
                Require(StageCamera.main != null && !StageCamera.main.enabled,
                    "FairyGUI camera stays disabled after starting battle");
                Require(Camera.main != null && Camera.main.isActiveAndEnabled, "Gameplay camera remains active");
                CaptureStage("battle.png", Camera.main);
                Debug.Log("[StageSelectValidation] BATTLE PASS");
                Finish(null);
                return;
            }
            if (view == null || view.parent == null) return;
            StageConfigLoader loader = UnityEngine.Object.FindObjectOfType<StageConfigLoader>();
            if (loader == null || loader.LoadedConfigs.Count == 0) return;
            if (step == 7)
            {
                if (loader.CurrentPage != 0)
                {
                    while (loader.CanTurnPage(false)) loader.TurnPage(false);
                    return;
                }
                Require(StageCamera.main.enabled, "Reopening selection re-enables the UI camera");
                view.GetChild("StageTrack").asCom.GetChild("StageSlot0").displayObject.onClick.Call();
                view.GetChild("DetailPanel").asCom.GetChild("Start").displayObject.onClick.Call();
                Require(fsm.CurrentStageConfig == loader.LoadedConfigs[0], "Start passes the selected configuration to loading");
                Advance(8);
                return;
            }
            if (step == 1)
            {
                // Wait for Addressables enumeration to finish, so every page can be checked.
                bool allLoaded = (bool)typeof(StageConfigLoader).GetField("_allLoaded",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(loader);
                if (!allLoaded) return;
                Require(view.GetController("StageSelection").selectedIndex == 0, "No preview selection leaks into runtime");
                Require(view.GetChild("DetailPanel").displayObject.parent == null,
                    "Detail panel stays hidden before a stage is selected");
                // At the design aspect ratio, the published slot positions must survive runtime adaptation.
                if (Mathf.Abs((float)Screen.width / Screen.height - 1920f / 824) < 0.01f)
                    for (int i = 0; i < 7; i++)
                        Require(Mathf.Abs(view.GetChild("StageTrack").asCom.GetChild("StageSlot" + i).y -
                            SessionState.GetFloat("CageFight.StageSelectValidation.Y" + i, 0)) < 1,
                            "Authored slot " + i + " position preserved");
                view.GetChild("StageTrack").asCom.GetChild("StageSlot0").displayObject.onClick.Call();
                Require(view.GetController("StageSelection").selectedIndex == 1, "Click selects first stage");
                Require(view.GetChild("DetailPanel").asCom.GetChild("StageTitle").asTextField.text.Contains(
                    loader.LoadedConfigs[0].stageId.ToString()), "Detail title uses real stage configuration");
                SessionState.SetBool("CageFight.StageSelectValidation.Master", GlobalRuleManager.IsMasterMode);
                view.GetChild("ModeButton").displayObject.onClick.Call();
                Advance(2);
            }
            else if (step == 2)
            {
                GuideDialoguePlayer guide = UnityEngine.Object.FindObjectOfType<GuideDialoguePlayer>();
                StageConfig first = loader.LoadedConfigs[0];
                if (first.guideDialogues != null && first.guideDialogues.Count > 0)
                {
                    Require(guide != null && guide.IsPlaying, "Native stage click starts existing guide dialogue");
                    GComponent guideView = guide.FairyGuiPresentation;
                    Require(guideView != null && guideView.visible,
                        "Guide is hosted by the StageSelect FairyGUI package");
                    GComponent bubble = guideView.GetChild("DialogueBubble")?.asCom;
                    GTextField text = bubble?.GetChild("Text")?.asTextField;
                    Require(bubble != null && bubble.visible && text != null &&
                        text.text == first.guideDialogues[0].text,
                        "FairyGUI guide subtitle is visible");
                    GLoader avatar = guideView.GetChild("Avatar")?.asLoader;
                    Require(avatar != null && avatar.visible && avatar.texture != null,
                        "FairyGUI guide avatar appears");
                    Require(!guideView.touchable && !bubble.touchable && !avatar.touchable,
                        "Guide cannot block stage or battle button taps");
                    CaptureStage("guide.png");
                }
                Require(view.GetChild("DetailPanel").displayObject.parent != null,
                    "Stage click reveals detail panel");
                Require(view.GetChild("StageTrack").asCom.GetChild("SelectedStageFrame").displayObject.parent != null,
                    "Stage click reveals gold selection contour");
                CheckLayouts(bridge, view);
                CaptureStage("selected.png");
                bool original = SessionState.GetBool("CageFight.StageSelectValidation.Master", false);
                Require(GlobalRuleManager.IsMasterMode != original, "Lantern click switches gameplay difficulty");
                Require(view.GetChild("ModeButton").asButton.selected == GlobalRuleManager.IsMasterMode,
                    "Red lantern selection matches gameplay difficulty");
                view.GetChild("ModeButton").displayObject.onClick.Call();
                Require(GlobalRuleManager.IsMasterMode == original, "Difficulty restored after check");
                if (loader.PageCount > 1)
                {
                    SwipeMap(view, true);
                    Advance(3);
                }
                else Advance(4);
            }
            else if (step == 3)
            {
                var track = view.GetChild("StageTrack").asCom;
                Require(track.scrollPane.posX > 0 && track.scrollPane.hzScrollBar != null,
                    "Map drag moves the continuous stage track");
                Require(track.GetChild("StageSlot7").asCom.GetChild("title").text == loader.CurrentChapter + "-8",
                    "Eighth stage has its own slot");
                Require(view.GetController("StageSelection").selectedIndex == 1, "Dragging preserves selection");
                SwipeMap(view, false);
                Advance(4);
            }
            else if (step == 4)
            {
                var track = view.GetChild("StageTrack").asCom;
                Require(track.scrollPane.posX < 2, "Dragging back returns to the first stages");
                Require(view.GetChild("Next") == null && view.GetChild("Previous") == null, "Route has no arrow buttons");
                Advance(5);
            }
            else if (step == 5)
            {
                CaptureStage("selection.png");
                view.GetChild("Back").displayObject.onClick.Call();
                Advance(6);
            }
        }
        catch (Exception error) { Finish(error); }
    }

    private static void SwipeMap(GComponent view, bool next)
    {
        var map = view.GetChild("StageTrack");
        var stage = FairyGUI.Stage.inst;
        var update = typeof(FairyGUI.Stage).GetMethod("InternalUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
        void Pointer(float x, bool down)
        {
            var point = map.LocalToGlobal(new Vector2(map.width * x, map.height * .6f));
            stage.SetCustomInput(new Vector2(point.x, Screen.height - point.y), down);
            update.Invoke(stage, null);
        }
        Pointer(next ? .7f : .3f, true);
        Pointer(next ? .3f : .7f, true);
        Pointer(next ? .3f : .7f, false);
    }

    private static void Advance(int step)
    {
        SessionState.SetInt(Step, step);
        Debug.Log("[StageSelectValidation] Step " + step);
        _next = EditorApplication.timeSinceStartup + 1;
    }

    private static void CheckGuideStopped()
    {
        var guide = UnityEngine.Object.FindObjectOfType<GuideDialoguePlayer>();
        Require(guide == null || (!guide.IsPlaying &&
            (guide.FairyGuiPresentation == null || !guide.FairyGuiPresentation.visible)),
            "Guide stops and its FairyGUI component hides after leaving selection");
    }

    private static void CheckLayouts(FairyGuiStageSelectBridge bridge, GComponent view)
    {
        GRoot root = GRoot.inst;
        Vector2 original = root.size;
        Vector2 panelPosition = view.GetChild("DetailPanel").position;
        MethodInfo fit = typeof(FairyGuiStageSelectBridge).GetMethod("FitToScreen",
            BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (Vector2 size in new[] { new Vector2(1920, 824), new Vector2(1920, 1080), new Vector2(1920, 1440) })
        {
            root.SetSize(size.x, size.y);
            fit.Invoke(bridge, null);
            Require(Vector2.Distance(view.GetChild("DetailPanel").position, panelPosition) < 1,
                "Detail panel stays anchored when aspect ratio changes to " + size);
            for (int i = 0; i < 7; i++)
            {
                GObject slot = view.GetChild("StageTrack").asCom.GetChild("StageSlot" + i);
                if (size.y == 824 && Screen.safeArea == new Rect(0, 0, Screen.width, Screen.height))
                    Require(Mathf.Abs(slot.y - SessionState.GetFloat("CageFight.StageSelectValidation.Y" + i, 0)) < 1,
                        "Published slot " + i + " position preserved at design ratio");
                Vector2 corner = root.GlobalToLocal(slot.LocalToGlobal(slot.size));
                Require(corner.x <= root.width && corner.y <= root.height,
                    "Slot " + i + " remains within " + size);
            }
            GObject bg = view.GetChild("Background");
            Vector2 top = root.GlobalToLocal(bg.LocalToGlobal(Vector2.zero));
            Vector2 bottom = root.GlobalToLocal(bg.LocalToGlobal(bg.size));
            Require(top.x <= 0 && top.y <= 0 && bottom.x >= root.width && bottom.y >= root.height,
                "Background covers " + size);
        }
        root.SetSize(original.x, original.y);
        fit.Invoke(bridge, null);
    }

    private static void CaptureStage(string name, Camera renderCamera = null)
        => CapturePanel(Path.Combine(Application.dataPath, "../Temp/StageSelectValidation"), name, renderCamera);

    // Batch mode may never present a Game view frame. Render synchronously before changing the panel.
    internal static void CapturePanel(string folder, string name, Camera renderCamera = null)
    {
        Camera camera = renderCamera != null ? renderCamera : StageCamera.main;
        Require(camera != null, "FairyGUI rendering camera exists");
        RenderTexture target = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        Texture2D pixels = null;
        try
        {
            FairyGUI.Stage.inst.ForceUpdate();
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name), pixels.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[StageSelectValidation] FAIL: " + message);
        Debug.Log("[StageSelectValidation] OK: " + message);
    }

    private static void Finish(Exception error)
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool("CageFight.StageSelectValidation.Battle", false);
        if (error != null) Debug.LogException(error);
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
