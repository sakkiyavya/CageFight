using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Captures the live race and spell pages using the shared menu exporter.</summary>
[InitializeOnLoad]
public static class LoadoutPanelsExport
{
    [Serializable] private class Bindings
    {
        public System.Collections.Generic.List<Binding> items = new System.Collections.Generic.List<Binding>();
    }
    [Serializable] private class Binding
    {
        public string path, definitionId, prefabKey, navigation;
        public float rotation, alpha;
        public bool flipX, flipY;
    }
    private const string Key = "CageFight.LoadoutPanelsExport";
    private static double ready;
    static LoadoutPanelsExport() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        SessionState.SetInt(Key, 1);
        ready = EditorApplication.timeSinceStartup + 5;
        EditorApplication.EnterPlaymode();
    }
    private static void Tick()
    {
        int step = SessionState.GetInt(Key, 0);
        if (step == 0 || EditorApplication.isCompiling || !EditorApplication.isPlaying) return;
        Application.runInBackground = true;
        if (EditorApplication.timeSinceStartup < ready || SceneFSM.Instance == null || SceneFSM.Instance.IsTransitioning) return;
        try
        {
            if (step == 5)
            {
                SessionState.SetInt(Key, 0);
                EditorApplication.Exit(0);
                return;
            }
            var configuration = Resources.FindObjectsOfTypeAll<LoadoutConfigurationCanvas>()
                .First(c => c.gameObject.scene.IsValid());
            if (step == 1 || step == 3)
            {
                if (step == 1) configuration.OpenRace(); else configuration.OpenSpell();
                ready = EditorApplication.timeSinceStartup + 4;
                SessionState.SetInt(Key, step + 1);
                return;
            }
            Canvas.ForceUpdateCanvases();
            string name = step == 2 ? "Race" : "Spell";
            string folder = Path.Combine(Application.dataPath, "../output/LoadoutPanelsExport/" + name);
            MainMenuExport.ExportCanvas(configuration.GetComponent<Canvas>(), folder);
            var bindings = new Bindings();
            foreach (Transform child in configuration.GetComponentsInChildren<Transform>(false))
            {
                string relative = AnimationUtility.CalculateTransformPath(child, configuration.transform);
                var binding = new Binding { path = relative, rotation = -child.eulerAngles.z,
                    flipX = child.lossyScale.x < 0, flipY = child.lossyScale.y < 0, alpha = 1 };
                foreach (CanvasGroup group in child.GetComponentsInParent<CanvasGroup>()) binding.alpha *= group.alpha;
                var option = child.GetComponent<LoadoutSelectionOption>();
                if (option != null) { binding.definitionId = option.DefinitionId; binding.prefabKey = option.prefabKey; }
                var navigation = child.GetComponent<LoadoutConfigurationPageButton>();
                if (navigation != null) binding.navigation = new SerializedObject(navigation).FindProperty("page").enumNames[
                    new SerializedObject(navigation).FindProperty("page").enumValueIndex];
                bindings.items.Add(binding);
            }
            File.WriteAllText(Path.Combine(folder, "bindings.json"), JsonUtility.ToJson(bindings, true));
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, "UnityPreview.png"));
            if (step == 2)
            {
                SessionState.SetInt(Key, 3);
                ready = EditorApplication.timeSinceStartup + 1;
            }
            else
            {
                SessionState.SetInt(Key, 5);
                ready = EditorApplication.timeSinceStartup + 2;
            }
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            SessionState.SetInt(Key, 0);
            EditorApplication.Exit(1);
        }
    }
}
