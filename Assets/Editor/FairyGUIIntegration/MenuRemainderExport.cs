using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class MenuRemainderExport
{
    const string Key = "CageFight.MenuRemainderExport";
    static double ready;
    static int step;
    static readonly string[] Categories = { "mouse", "cat", "chicken", "goat", "magic", "en" };
    static List<BookEntry> entries;
    static MenuRemainderExport() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        SessionState.SetBool(Key, true); ready = EditorApplication.timeSinceStartup + 6;
        EditorApplication.EnterPlaymode();
    }
    static void Save(Canvas canvas, string name)
    {
        Canvas.ForceUpdateCanvases();
        MainMenuExport.ExportCanvas(canvas, Path.Combine(Application.dataPath, "../output/MenuRemainderExport/" + name));
    }
    static Canvas Find(string name) => Resources.FindObjectsOfTypeAll<Canvas>().First(c => c.gameObject.scene.IsValid() && c.name == name);
    static void Tick()
    {
        if (!SessionState.GetBool(Key, false) || EditorApplication.isCompiling || !EditorApplication.isPlaying || EditorApplication.timeSinceStartup < ready) return;
        if (SceneFSM.Instance == null || SceneFSM.Instance.IsTransitioning) return;
        Application.runInBackground = true;
        try
        {
            if (step == 0) { Resources.FindObjectsOfTypeAll<LoadoutConfigurationCanvas>().First(c => c.gameObject.scene.IsValid()).OpenEngineer(); }
            if (step == 1) { Save(Find("Select the configuration Canvas"), "Engineer"); var set = Find("Set Canvas"); set.gameObject.SetActive(true); set.transform.localScale = Vector3.one;
                var help = set.GetComponentsInChildren<Transform>(true).First(t => t.name == "Help"); help.GetComponent<UnityEngine.UI.Button>().onClick.Invoke(); }
            if (step == 2) { Save(Find("Set Canvas"), "Help"); var up = Find("Upgrade Canvas"); up.gameObject.SetActive(true); up.transform.localScale = Vector3.one;
                up.GetComponentsInChildren<UpgradeTabButton>(true).First(t => t.name == "Magic UP").Switch(); }
            if (step == 3) { Save(Find("Upgrade Canvas"), "MagicUpgrade"); }
            var book = Resources.FindObjectsOfTypeAll<BookController>().First(b => b.gameObject.scene.IsValid());
            var so = new SerializedObject(book);
            var catalog = (BookCatalog)so.FindProperty("catalog").objectReferenceValue;
            if (step == 4)
            {
                so.FindProperty("debugShowAll").boolValue = true; so.ApplyModifiedPropertiesWithoutUndo();
                book.gameObject.SetActive(true); book.transform.localScale = Vector3.one;
                entries = new List<BookEntry>();
                foreach (string cat in Categories) { var list = catalog.GetEntriesByCategory(cat).ToList(); list.Sort((a,b) => a.star.CompareTo(b.star)); entries.AddRange(list); }
                Directory.CreateDirectory(Path.Combine(Application.dataPath, "../output/MenuRemainderExport"));
                File.WriteAllText(Path.Combine(Application.dataPath, "../output/MenuRemainderExport/catalog.json"), JsonUtility.ToJson(new CatalogData { entries = entries.ToArray() }, true));
            }
            // Export all configured category/page states, including empty categories.
            int pageStates = Categories.Sum(c => Math.Max(1, (catalog.GetEntriesByCategory(c).Count() + 11) / 12));
            if (step >= 5 && step < 5 + pageStates * 2)
            {
                int state = (step - 5) / 2, catIndex = 0, page = state;
                while (page >= Math.Max(1, (catalog.GetEntriesByCategory(Categories[catIndex]).Count()+11)/12)) { page -= Math.Max(1,(catalog.GetEntriesByCategory(Categories[catIndex]).Count()+11)/12); catIndex++; }
                if ((step-5)%2 == 0) { book.OpenCategory(catIndex); for(int i=0;i<page;i++) book.FlipRight(); }
                else Save(book.GetComponent<Canvas>(), "BookPage"+state);
            }
            int cardStep = step - 5 - pageStates * 2;
            if (cardStep >= 0 && cardStep < entries.Count * 2)
            {
                int index = cardStep / 2;
                if (cardStep % 2 == 0)
                {
                    var root = (Transform)new SerializedObject(book).FindProperty("detailCardRoot").objectReferenceValue;
                    root.gameObject.SetActive(true);
                    root.GetComponentInChildren<CardView>(true).PlayEnter(entries[index]);
                }
                else Save(book.GetComponent<Canvas>(), "Card"+index);
            }
            if (entries != null && cardStep >= entries.Count * 2) { SessionState.SetBool(Key,false); EditorApplication.Exit(0); return; }
            step++; ready = EditorApplication.timeSinceStartup + (step < 5 ? 3 : 1.1);
        }
        catch(Exception e) { Debug.LogException(e); SessionState.SetBool(Key,false); EditorApplication.Exit(1); }
    }
    [Serializable] class CatalogData { public BookEntry[] entries; }
}
