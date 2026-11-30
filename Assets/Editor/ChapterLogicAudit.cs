using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Installs and audits chapter art in the shared battle entry scene.</summary>
[InitializeOnLoad]
public static class ChapterLogicAudit
{
    const string Request = "Temp/ChapterLogicAudit.request";
    const string Art = "Assets/RemoteResource/Map BackGround/";
    static ChapterLogicAudit() { EditorApplication.update += Poll; }
    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Request)) return;
        File.Delete(Request);
        try { RepairAndValidate(); }
        catch (Exception e) { Directory.CreateDirectory("output"); File.WriteAllText("output/ChapterLogicAudit.txt", e.ToString()); Debug.LogException(e); }
    }
    [MenuItem("Tools/CageFight/Repair and Audit Chapter Logic")]
    public static void RepairAndValidate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        var original = SceneManager.GetActiveScene();
        if (original.isDirty) throw new InvalidOperationException("Save the current scene before chapter repair.");
        string originalPath = original.path;
        var report = new System.Text.StringBuilder();
        try
        {
            foreach (string path in new[] { "Assets/Scenes/ToolTest 1.unity", "Assets/Scenes/Chapter2Battle.unity" })
            {
                var scene = EditorSceneManager.OpenScene(path);
                var road = scene.GetRootGameObjects().First(x => x.name == "Map-Lawn").GetComponent<SpriteRenderer>();
                var follow = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<EngineerCameraFollow>(true)).First();
                var env = road.GetComponent<ChapterBattleEnvironment>();
                if (env == null) env = road.gameObject.AddComponent<ChapterBattleEnvironment>();
                env.road = road; env.backdrop = follow.backgroundRenderer;
                if (!env.backdrop && follow.background) env.backdrop = follow.background.GetComponent<SpriteRenderer>();
                if (!env.backdrop) env.backdrop = scene.GetRootGameObjects().First(x => x.name.StartsWith("BackGround-")).GetComponent<SpriteRenderer>();
                env.mineRoad = AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Map-1-Lawn.png");
                env.mineBackdrop = AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Map-1-Backdrop.png");
                env.chapterTwoRoad = AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Map-2-Lawn.png");
                env.chapterTwoBackdrop = AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Map-2-Backdrop.png");
                if (!env.backdrop || !env.mineRoad || !env.mineBackdrop || !env.chapterTwoRoad || !env.chapterTwoBackdrop) throw new Exception("Missing map reference: " + path);
                var bounds = road.bounds;
                foreach (int chapter in new[] {1,2,1,2,1})
                {
                    env.Apply(chapter);
                    if (road.sprite != (chapter == 2 ? env.chapterTwoRoad : env.mineRoad)) throw new Exception("Wrong road");
                    if (env.backdrop.sprite != (chapter == 2 ? env.chapterTwoBackdrop : env.mineBackdrop)) throw new Exception("Wrong backdrop");
                    if (Vector3.Distance(bounds.size,road.bounds.size) > .01f || Vector3.Distance(bounds.center,road.bounds.center) > .01f) throw new Exception("Map bounds changed");
                }
                env.Apply(path.Contains("Chapter2") ? 2 : 1);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
                report.AppendLine("PASS " + path + ": chapter 1 mine, chapter 2 grass; repeated switches preserve bounds.");
            }
            var configs = AssetDatabase.FindAssets("t:StageConfig",new[]{"Assets/RemoteResource"}).Select(g => AssetDatabase.LoadAssetAtPath<StageConfig>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
            foreach (var duplicate in configs.GroupBy(c => c.stageId).Where(g => g.Count() > 1)) throw new Exception("Duplicate global stage ID: " + duplicate.Key);
            var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) throw new InvalidOperationException("Addressables settings are missing.");
            var stageGroup = settings.FindGroup("StageConfig");
            if (stageGroup != null)
                foreach (var entry in stageGroup.entries)
                    if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(entry.guid)))
                        report.AppendLine("WARN stale stage registration: " + entry.address + " GUID=" + entry.guid);
            foreach (var config in configs.Where(c => c.stageId > 0 && !StageProgression.IsLocalTestStage(c.stageId)).OrderBy(c => c.stageId))
            {
                var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(config)));
                if (entry == null || entry.address != "Stage" + config.stageId) throw new Exception("Stage not registered correctly: " + config.stageId);
                report.AppendLine("PASS global Stage" + config.stageId + " chapter=" + Mathf.Max(1,config.chapterId));
            }
            AssetDatabase.SaveAssets();
            report.AppendLine("PASS chapter IDs and Addressables registrations; no duplicate IDs.");
        }
        finally { if (!string.IsNullOrEmpty(originalPath)) EditorSceneManager.OpenScene(originalPath); }
        Directory.CreateDirectory("output"); File.WriteAllText("output/ChapterLogicAudit.txt",report.ToString());
        Debug.Log("CHAPTER_LOGIC_AUDIT_OK");
    }
}

