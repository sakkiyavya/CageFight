using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Exports battle presentation without changing or saving the source scene.</summary>
public static class BattleUIExport
{
    public static void RunBatch()
    {
        try
        {
            EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
            var assembly = typeof(EditorWindow).Assembly;
            var sizesType = assembly.GetType("UnityEditor.GameViewSizes");
            var sizes = sizesType.BaseType.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy).GetValue(null);
            var getGroup = sizesType.GetMethod("GetGroup");
            var group = getGroup.Invoke(sizes, new[] { Enum.ToObject(getGroup.GetParameters()[0].ParameterType, 0) });
            var size = Activator.CreateInstance(assembly.GetType("UnityEditor.GameViewSize"), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null,
                new object[] { Enum.ToObject(assembly.GetType("UnityEditor.GameViewSizeType"), 1), 1920, 824, "Battle export" }, null);
            group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
            int count = (int)group.GetType().GetMethod("GetBuiltinCount").Invoke(group, null) + (int)group.GetType().GetMethod("GetCustomCount").Invoke(group, null);
            var viewType = assembly.GetType("UnityEditor.GameView");
            viewType.GetProperty("selectedSizeIndex", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(EditorWindow.GetWindow(viewType), count - 1);
            foreach (string name in new[] { "GamePlayCanvas", "JoyStickCanvas", "GameOverCanvas" })
            {
                var canvas = Resources.FindObjectsOfTypeAll<Canvas>().First(c => c.gameObject.scene.IsValid() && c.name == name);
                Export(canvas, name);
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RemoteResource/Prefabricated body/UI/TroopTrainingPanel.prefab");
            var instance = UnityEngine.Object.Instantiate(prefab);
            instance.name = "TroopTrainingPanel";
            var root = new GameObject("TrainingExport", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            var trainingCanvas = root.GetComponent<Canvas>();
            trainingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 824);
            instance.transform.SetParent(root.transform, false);
            Export(trainingCanvas, "TrainingPanel");
            Debug.Log("[BattleUIExport] COMPLETE");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    private static void Export(Canvas canvas, string name)
    {
        // Export hidden pages too; their runtime active state is preserved by the bridge.
        foreach (Transform child in canvas.GetComponentsInChildren<Transform>(true)) child.gameObject.SetActive(true);
        canvas.gameObject.SetActive(true);
        canvas.enabled = true;
        foreach (var motion in canvas.GetComponentsInChildren<UISystemBase>(true))
        {
            var rect = motion.GetComponent<RectTransform>();
            rect.anchoredPosition3D = motion.endPos;
            rect.sizeDelta = motion.endSize;
            rect.localEulerAngles = motion.endRot;
            rect.localScale = motion.endScale;
        }
        foreach (var graphic in canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
        {
            graphic.enabled = true;
            var color = graphic.color; color.a = 1; graphic.color = color;
        }
        Canvas.ForceUpdateCanvases();
        MainMenuExport.ExportCanvas(canvas, Path.Combine(Application.dataPath, "../output/BattleUIExport/" + name), true);
    }
}
