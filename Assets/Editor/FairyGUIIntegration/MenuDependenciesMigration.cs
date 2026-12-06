using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MenuDependenciesMigration
{
    public static readonly string[] RetiredNames={"Shop Canvas","Set Canvas","Book Canvas","Hang up Canvas","Upgrade Canvas","Daily login Canvas","Cebianlan Canvas","Select the configuration Canvas","StageSelectCanvas"};
    [Serializable] class OldBindings { public OldBinding[] items; }
    [Serializable] class OldBinding { public string definitionId,prefabKey; }
    public static List<GameObject> LegacyRoots()
    {
        return Resources.FindObjectsOfTypeAll<Canvas>().Where(c=>c.gameObject.scene.IsValid() &&
            (RetiredNames.Contains(c.name) || (c.name=="MenuCanvas" && c.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Shoopping"))))
            .Select(c=>c.gameObject).Distinct().ToList();
    }
    public static void RunBatch()
    {
        try{Migrate();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void RefreshRaceDefaults()
    {
        var data=AssetDatabase.LoadAssetAtPath<FairyGuiMenuData>("Assets/Resources/FairyGUI/MenuData.asset");
        if(data==null)throw new InvalidOperationException("MenuData missing");
        var bindings=JsonUtility.FromJson<OldBindings>(File.ReadAllText("Assets/Editor/FairyGUIIntegration/MenuRaceDefaults.json"));
        data.raceBases=bindings.items.Where(x=>!string.IsNullOrEmpty(x.definitionId)).Select(x=>new FairyGuiMenuData.RaceBase{id=x.definitionId,prefabKey=x.prefabKey}).ToArray();
        EditorUtility.SetDirty(data);AssetDatabase.SaveAssets();
    }
    [MenuItem("Tools/CageFight/Migrate Menu Dependencies To FairyGUI")]
    public static void Migrate()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play mode before migration");
        string scene="Assets/Scenes/ToolTest 1.unity";
        string backup="Backups/Menu-dependency-migration-"+DateTime.Now.ToString("yyyyMMdd-HHmmss");
        Directory.CreateDirectory(backup);File.Copy(scene,Path.Combine(backup,"ToolTest 1.unity"));
        var current=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(current.path==scene)EditorSceneManager.SaveScene(current,Path.Combine(backup,"Open-scene-unsaved-copy.unity"),true);
        else EditorSceneManager.OpenScene(scene);
        const string configPath="Assets/Resources/FairyGUI/MenuData.asset";
        var data=AssetDatabase.LoadAssetAtPath<FairyGuiMenuData>(configPath);
        if(data==null){data=ScriptableObject.CreateInstance<FairyGuiMenuData>();AssetDatabase.CreateAsset(data,configPath);}
        data.bookCatalog=AssetDatabase.LoadAssetAtPath<BookCatalog>("Assets/Resource/LocalResource/Book/BookCatalog.asset");
        data.fontAsset=AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Resource/LocalResource/Font/SourceHanSansSC-Bold SDF.asset");
        data.dialogueBubble = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resource/LocalResource/UIImage/Guide Dialogue.png");
        var login=Resources.FindObjectsOfTypeAll<DailyLoginClaimButton>().FirstOrDefault(c=>c.gameObject.scene.IsValid());
        if(login!=null){var so=new SerializedObject(login);data.loginGoldReward=so.FindProperty("goldBarReward").intValue;data.loginDiamondReward=so.FindProperty("diamondReward").intValue;}
        var gold=Resources.FindObjectsOfTypeAll<RewardedGoldButton>().FirstOrDefault(c=>c.gameObject.scene.IsValid());
        var diamond=Resources.FindObjectsOfTypeAll<RewardedDiamondButton>().FirstOrDefault(c=>c.gameObject.scene.IsValid());
        if(gold!=null)data.goldAdUnitId=new SerializedObject(gold).FindProperty("adUnitId").stringValue;
        if(diamond!=null)data.diamondAdUnitId=new SerializedObject(diamond).FindProperty("adUnitId").stringValue;
        var guide=Resources.FindObjectsOfTypeAll<GuideDialoguePlayer>().FirstOrDefault(c=>c.gameObject.scene.IsValid());
        if(guide!=null)
        {
            var so=new SerializedObject(guide);data.avatarPopDuration=so.FindProperty("avatarPopDuration").floatValue;data.avatarHoldDelay=so.FindProperty("avatarHoldDelay").floatValue;
            data.lineDuration=so.FindProperty("lineDuration").floatValue;data.riseDistance=so.FindProperty("riseDistance").floatValue;data.fadeStart=so.FindProperty("fadeStart").floatValue;data.lineInterval=so.FindProperty("lineInterval").floatValue;
        }
        string raceBindings="Assets/Editor/FairyGUIIntegration/MenuRaceDefaults.json";
        if(File.Exists(raceBindings))data.raceBases=JsonUtility.FromJson<OldBindings>(File.ReadAllText(raceBindings)).items.Where(x=>!string.IsNullOrEmpty(x.definitionId)).Select(x=>new FairyGuiMenuData.RaceBase{id=x.definitionId,prefabKey=x.prefabKey}).ToArray();
        if(data.bookCatalog==null||data.fontAsset==null)throw new InvalidOperationException("Menu catalog or font missing");
        EditorUtility.SetDirty(data);
        foreach(var state in Resources.FindObjectsOfTypeAll<SceneStateBase>())
        {
            if(!state.gameObject.scene.IsValid() || (state.GetType().Name!="MenuState" && state.GetType().Name!="StageSelectState"))continue;
            var so=new SerializedObject(state);var modules=so.FindProperty("stateModules");modules.ClearArray();so.ApplyModifiedPropertiesWithoutUndo();
        }
        var roots=LegacyRoots();foreach(var root in roots){root.SetActive(false);EditorUtility.SetDirty(root);}
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Directory.CreateDirectory("output/MenuDependencyValidation");File.WriteAllLines("output/MenuDependencyValidation/migration.txt",roots.Select(r=>"Retired (kept inactive): "+r.name));
        Debug.Log("[MenuMigration] COMPLETE: "+roots.Count+" legacy menu Canvas roots retired. Backup: "+backup);
    }
}

[InitializeOnLoad]
static class MenuDependencyMigrationRequest
{
    static double ready;
    static MenuDependencyMigrationRequest(){EditorApplication.update+=Tick;}
    static void Tick()
    {
        if(EditorApplication.isCompiling||EditorApplication.isUpdating)return;
        const string request="output/MenuDependencyMigration.request";
        if(!File.Exists(request))return;
        if(EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.ExitPlaymode();ready=EditorApplication.timeSinceStartup+2;return;}
        if(EditorApplication.timeSinceStartup<ready)return;
        File.Delete(request);
        try{MenuDependenciesMigration.Migrate();}catch(Exception e){Debug.LogException(e);Directory.CreateDirectory("output/MenuDependencyValidation");File.WriteAllText("output/MenuDependencyValidation/error.txt",e.ToString());}
    }
}
