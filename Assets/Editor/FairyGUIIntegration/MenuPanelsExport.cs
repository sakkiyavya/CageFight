using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

[InitializeOnLoad]
public static class MenuPanelsExport
{
    private const string Key = "CageFight.ExportMenuPanels";
    private static readonly string[] Names = { "Set Canvas", "Book Canvas", "Hang up Canvas", "Upgrade Canvas", "Daily login Canvas", "Cebianlan Canvas" };
    private static readonly string[] Buttons = { "Set", "Hand book", "offline income", "Grow up", "Daily login", "chebianlan" };
    private static readonly string[] Packages = { "Settings", "Book", "Mine", "Upgrade", "DailyLogin", "Sidebar" };
    private static double _next;
    private static Canvas _current;
    static MenuPanelsExport() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        StartInteractive();
    }
    public static void StartInteractive()
    {
        SessionState.SetInt(Key, 1);
        EditorApplication.delayCall += EditorApplication.EnterPlaymode;
    }
    private static void Tick()
    {
        string request = Path.Combine(Application.dataPath, "../output/MenuPanelsExport.request");
        if (File.Exists(request) && !EditorApplication.isCompiling)
        {
            File.Delete(request);
            SessionState.SetInt(Key, 1);
            Debug.Log("[MenuPanelsExport] Request accepted");
        }
        int state = SessionState.GetInt(Key, 0);
        if (state == 0 || EditorApplication.isCompiling) return;
        if (!EditorApplication.isPlaying)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorApplication.timeSinceStartup >= _next)
            {
                _next = EditorApplication.timeSinceStartup + 3;
                EditorApplication.delayCall += EditorApplication.EnterPlaymode;
            }
            return;
        }
        EditorApplication.isPaused = false;
        Application.runInBackground = true;
        if (SceneFSM.Instance == null || SceneFSM.Instance.IsTransitioning) return;
        if (EditorApplication.timeSinceStartup < _next) return;
        try
        {
            int index = (state - 1) / 2;
            if (index >= Names.Length)
            {
                SessionState.SetInt(Key, 0);
                Debug.Log("[MenuPanelsExport] COMPLETE");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                else EditorApplication.ExitPlaymode();
                return;
            }
            if (state % 2 == 1)
            {
                if (_current != null) _current.gameObject.SetActive(false);
                var menu = Resources.FindObjectsOfTypeAll<Canvas>().First(c => c.gameObject.scene.IsValid() &&
                    c.rootCanvas == c && c.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Shoopping"));
                var button = menu.GetComponentsInChildren<Transform>(true).First(t => t.name == Buttons[index]);
                var nativeButton = button.GetComponent<UnityEngine.UI.Button>();
                if (nativeButton != null) nativeButton.onClick.Invoke();
                else ExecuteEvents.Execute<IPointerClickHandler>(button.gameObject,
                    new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
                _current = Resources.FindObjectsOfTypeAll<Canvas>().First(c => c.gameObject.scene.IsValid() && c.name == Names[index]);
                _current.gameObject.SetActive(true);
                _current.transform.localScale = Vector3.one;
                foreach (var module in _current.GetComponentsInChildren<UISystemBase>(false)) module.UIMotionEffect(true);
                _next = EditorApplication.timeSinceStartup + 4;
                SessionState.SetInt(Key, state + 1);
            }
            else
            {
                Canvas.ForceUpdateCanvases();
                MainMenuExport.ExportCanvas(_current, Path.Combine(Application.dataPath, "../output/MenuPanelsExport/" + Packages[index]));
                Debug.Log("[MenuPanelsExport] Saved " + Packages[index]);
                SessionState.SetInt(Key, state + 1);
                _next = EditorApplication.timeSinceStartup + 0.2;
            }
        }
        catch (Exception error)
        {
            SessionState.SetInt(Key, 0);
            Debug.LogException(error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else EditorApplication.ExitPlaymode();
        }
    }
}
