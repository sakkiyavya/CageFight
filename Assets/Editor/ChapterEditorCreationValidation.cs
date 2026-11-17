using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using CageFightStageTool;

[InitializeOnLoad]
public static class ChapterEditorCreationValidation
{
    const string Request = "Temp/ChapterEditorCreationValidation.request";
    const string Report = "output/ChapterValidation/editor-creation.txt";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static ChapterEditorCreationValidation() { EditorApplication.update += Tick; }
    static void Tick()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Request);
        Run();
    }
    static void Check(bool ok, string text)
    {
        File.AppendAllText(Report, (ok ? "PASS " : "FAIL ") + text + "\n");
        if (!ok) throw new Exception(text);
    }
    static object Call(object obj,string name,params object[] args) => obj.GetType().GetMethod(name,Flags).Invoke(obj,args);
    static void Set(object obj,string name,object value) => obj.GetType().GetField(name,Flags).SetValue(obj,value);
    public static void Run()
    {
        Directory.CreateDirectory("output/ChapterValidation"); File.WriteAllText(Report,"");
        string folder="Assets/__ChapterEditorValidation_"+Guid.NewGuid().ToString("N");
        string oldLast=LevelEditorPrefs.LastStagePath;
        LevelEditorNewStageWindow create=null; LevelEditorWindow editor=null;
        var before=StageEditorData.DiscoverStages();
        var source=before.First(s=>s.Path==StageEditorData.DefaultStagesFolder+"/Stage1.asset");
        string original=File.ReadAllText(source.Path);
        try
        {
            AssetDatabase.CreateFolder("Assets",Path.GetFileName(folder));
            var ids=new HashSet<int>(before.Select(s=>s.StageId));
            int id=800;while(ids.Contains(id)||ids.Contains(id+1))id+=2;
            create=ScriptableObject.CreateInstance<LevelEditorNewStageWindow>();
            Set(create,"_targetFolder",folder);Set(create,"_stageId",source.StageId);
            Check((bool)Call(create,"RefreshOccupied",true),"existing ID is blocked even in another output folder");
            Set(create,"_stageId",id);Set(create,"_chapterId",2);Set(create,"_duplicateSource",source.Config);
            Check(!(bool)Call(create,"RefreshOccupied",true),"unused ID and path can be created");
            Call(create,"CreateByDuplicate",folder+"/Stage"+id+".asset");
            var copy=AssetDatabase.LoadAssetAtPath<StageConfig>(folder+"/Stage"+id+".asset");
            Check(copy!=null && copy.chapterId==2 && copy.stageId==id,"duplicate creates a separate chapter two asset");
            Check(File.ReadAllText(source.Path)==original && source.Config.chapterId<=1,"chapter one source remains unchanged");
            Check((bool)Call(create,"RefreshOccupied",true),"created ID is immediately occupied");
            bool rejected=false;
            try { Call(create,"CreateByDuplicate",folder+"/Other.asset"); }
            catch(TargetInvocationException e) { rejected=e.InnerException is InvalidOperationException; }
            Check(rejected && !File.Exists(folder+"/Other.asset"),"duplicate creation rejects reused global ID without overwriting");
            var collision=UnityEngine.Object.Instantiate(copy);collision.chapterId=3;
            AssetDatabase.CreateAsset(collision,folder+"/Collision.asset");AssetDatabase.SaveAssetIfDirty(collision);
            Check(StageEditorData.DiscoverStages().Count(s=>s.StageId==id)==2,"cross-chapter duplicate assets remain visible for diagnosis");
            string registerMessage;
            Check(!StageResourceIndex.RegisterStage(folder+"/Stage"+id+".asset",id,out registerMessage) && registerMessage.Contains("冲突"),"publishing rejects IDs shared across chapters");
            AssetDatabase.DeleteAsset(folder+"/Collision.asset");
            editor=ScriptableObject.CreateInstance<LevelEditorWindow>();
            var data=(StageEditorData)typeof(LevelEditorWindow).GetField("_data",Flags).GetValue(editor);
            data.Load(source.Path);
            Call(editor,"SwitchChapter",2);
            Check(data.IsLoaded && data.Stage.chapterId==2,"chapter switch loads chapter two rather than chapter one");
            var stages=StageEditorData.DiscoverStages();int empty=stages.Max(s=>Mathf.Max(1,s.Config.chapterId))+1;
            Call(editor,"SwitchChapter",empty);
            Check(!data.IsLoaded,"switching to empty chapter clears previous chapter inspector");
            Check((int)typeof(LevelEditorWindow).GetField("_chapterFilter",Flags).GetValue(editor)==empty,"empty chapter keeps its own creation context");
            Call(editor,"SwitchChapter",1);
            Check(data.IsLoaded && Mathf.Max(1,data.Stage.chapterId)==1,"switching back restores chapter one selection");
            var info=StageEditorData.DiscoverStages().First(s=>s.Path==folder+"/Stage"+id+".asset");
            string label=(string)Call(editor,"ChapterStageLabel",info);
            Check(label.StartsWith("第2章 第1关"),"chapter numbering restarts at one independently of global ID");
            Check(File.ReadAllText(source.Path)==original,"all validation leaves chapter one file unchanged");
        }
        catch(Exception e){File.AppendAllText(Report,"FAIL "+e+"\n");Debug.LogException(e);}
        finally
        {
            if(editor!=null)UnityEngine.Object.DestroyImmediate(editor);
            if(create!=null)UnityEngine.Object.DestroyImmediate(create);
            AssetDatabase.DeleteAsset(folder);LevelEditorPrefs.LastStagePath=oldLast;
            File.AppendAllText(Report,"CLEANUP temporary assets removed\n");
        }
        Debug.Log("Chapter editor creation validation finished: "+Report);
    }
}
