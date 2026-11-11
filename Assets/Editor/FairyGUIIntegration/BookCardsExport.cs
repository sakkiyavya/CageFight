using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class BookCardsExport
{
    private const string Key = "CageFight.BookCardsExport";
    private static double ready;
    static BookCardsExport() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        SessionState.SetInt(Key, 1);
        ready = EditorApplication.timeSinceStartup + 6;
        EditorApplication.EnterPlaymode();
    }
    private static void Tick()
    {
        int state = SessionState.GetInt(Key, 0);
        if (state == 0 || EditorApplication.isCompiling || !EditorApplication.isPlaying || EditorApplication.timeSinceStartup < ready) return;
        Application.runInBackground = true;
        if (SceneFSM.Instance == null || SceneFSM.Instance.IsTransitioning) return;
        try
        {
            var book = Resources.FindObjectsOfTypeAll<BookController>().First(b => b.gameObject.scene.IsValid());
            if (state == 1)
            {
                var so = new SerializedObject(book); so.FindProperty("debugShowAll").boolValue = true; so.ApplyModifiedPropertiesWithoutUndo();
                book.gameObject.SetActive(true); book.transform.localScale = Vector3.one;
                book.OpenCategory(0);
                SessionState.SetInt(Key, 2); ready = EditorApplication.timeSinceStartup + 4; return;
            }
            int slot = (state - 2) / 2;
            if (slot >= 12) { SessionState.SetInt(Key, 0); EditorApplication.Exit(0); return; }
            if (state % 2 == 0)
            {
                book.OnSlotClicked(slot);
                ready = EditorApplication.timeSinceStartup + 2;
            }
            else
            {
                Canvas.ForceUpdateCanvases();
                MainMenuExport.ExportCanvas(book.GetComponent<Canvas>(), Path.Combine(Application.dataPath, "../output/BookCardsExport/" + slot));
                ready = EditorApplication.timeSinceStartup + .1;
            }
            SessionState.SetInt(Key, state + 1);
        }
        catch (Exception error) { Debug.LogException(error); SessionState.SetInt(Key, 0); EditorApplication.Exit(1); }
    }
}
