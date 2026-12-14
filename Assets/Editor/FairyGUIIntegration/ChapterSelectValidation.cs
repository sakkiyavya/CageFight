using System;
using System.IO;
using System.Reflection;
using FairyGUI;
using UnityEditor;
using UnityEngine;

/// <summary>Opt-in smoke test in the already-open editor; never saves or closes scenes.</summary>
[InitializeOnLoad]
public static class ChapterSelectValidation
{
    const string Key="CageFight.ChapterTest";
    static int step;
    static double started;
    static double captureAfter;
    static string Folder=>Path.Combine(Application.dataPath,"../output/ChapterValidation");
    static ChapterSelectValidation(){EditorApplication.update+=Tick;}
    static void Check(bool value,string message){if(!value)throw new Exception(message);File.AppendAllText(Path.Combine(Folder,"results.txt"),"PASS "+message+"\n");}
    static void Click(GObject obj){obj.displayObject.onClick.Call();}
    static void Tick()
    {
        if(EditorApplication.isCompiling||EditorApplication.isUpdating)return;
        string request=Path.Combine(Application.dataPath,"../Temp/ChapterValidation.request");
        if(File.Exists(request))
        {
            File.Delete(request);Directory.CreateDirectory(Folder);File.WriteAllText(Path.Combine(Folder,"results.txt"),"");
            if(EditorApplication.isPlayingOrWillChangePlaymode){File.AppendAllText(Path.Combine(Folder,"results.txt"),"BLOCKED Editor already in Play mode\n");return;}
            SessionState.SetBool(Key,true);started=EditorApplication.timeSinceStartup;step=0;EditorApplication.EnterPlaymode();return;
        }
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying)return;
        Application.runInBackground=true;
        try
        {
            if(started==0)started=EditorApplication.timeSinceStartup;
            if(EditorApplication.timeSinceStartup-started>120)throw new TimeoutException("Chapter validation timeout");
            var fsm=SceneFSM.Instance;if(fsm==null||fsm.IsTransitioning)return;
            if(step==0){if(fsm.CurrentStateEnum!=GameState.Menu)return;fsm.OpenStageSelect();step=1;return;}
            var bridge=UnityEngine.Object.FindObjectOfType<FairyGuiStageSelectBridge>();
            var view=bridge==null?null:typeof(FairyGuiStageSelectBridge).GetField("_view",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(bridge) as GComponent;
            if(view==null||view.parent==null)return;
            var panel=view.GetChild("ChapterSelection")?.asCom;
            if(step==1)
            {
                var stageData=FairyGuiMenuServices.Ensure().Stages;
                if(!(bool)typeof(StageConfigLoader).GetField("_allLoaded",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(stageData))return;
                if(stageData.LoadedConfigs.Count==0)return;
                if(view.GetTransition("UiEnter")?.playing==true)return;
                CheckAuthoredLayout(bridge,view);
                Check(view.GetChild("ChooseChapter")!=null,"Chapter entry exists");Click(view.GetChild("ChooseChapter"));
                Check(panel.visible&&panel.opaque,"Entry opens a modal chapter page");Click(panel.GetChild("Chapter2"));step=2;return;
            }
            if(step==2)
            {
                var loader=FairyGuiMenuServices.Ensure().Stages;
                int chapterTwoCount=CountChapter(loader,2);
                bool unlocked=LocalContentPreview.Active || StageProgression.IsChapterOpen(UserGlobalInfo.Instance,StageProgression.CatChapter);
                Check(panel.GetChild("EnterChapter").touchable==(chapterTwoCount>0 && unlocked),
                    "Chapter two availability matches the catalog and player progression");
                if(chapterTwoCount>0 && unlocked)
                {
                    Click(panel.GetChild("EnterChapter"));
                    Check(loader.CurrentChapter==2 && loader.LoadedConfigs.Count==chapterTwoCount,"Chapter two enters with its current stage count");
                    foreach(var config in loader.LoadedConfigs)Check(Mathf.Max(1,config.chapterId)==2,"Chapter two excludes stages from other chapters");
                    Click(view.GetChild("ChooseChapter"));
                }
                else if(chapterTwoCount==0) Check(panel.GetChild("ChapterStatus").text=="暂无关卡","Empty chapter explains why it cannot enter");
                else
                {
                    Check(panel.GetChild("ChapterStatus").text.Contains($"第{StageProgression.CatUnlockStage}关"),"Locked chapter explains the required clear");
                    Click(panel.GetChild("EnterChapter"));
                    Check(panel.visible && loader.CurrentChapter==1,"Direct click cannot bypass a locked chapter");
                }
                Click(panel.GetChild("Chapter1"));captureAfter=EditorApplication.timeSinceStartup+1;step=3;return;
            }
            if(step==3)
            {
                if(EditorApplication.timeSinceStartup<captureAfter)return;
                Check(panel.GetChild("EnterChapter").touchable,"Existing chapter is available");
                StageSelectValidation.CapturePanel(Folder,"ChapterSelection.png");
                Click(panel.GetChild("EnterChapter"));Check(!panel.visible,"Enter chapter returns to the existing route");
                Check(FairyGuiMenuServices.Ensure().Stages.CurrentPage==0,"Chapter one starts at its first page");
                Check(FairyGuiMenuServices.Ensure().Stages.CurrentChapter==1&&FairyGuiMenuServices.Ensure().Stages.LoadedConfigs.Count==CountChapter(FairyGuiMenuServices.Ensure().Stages,1),"Chapter one restores its current stage list");
                Click(view.GetChild("ChooseChapter"));Click(panel.GetChild("CloseChapters"));Check(!panel.visible,"Close restores stage selection");
                Click(view.GetChild("ChooseChapter"));Click(view.GetChild("Back"));Check(!panel.visible,"Back first closes chapters");
                Check(fsm.CurrentStateEnum==GameState.StageSelect,"Chapter back preserves the stage selection state");
                SessionState.SetBool(Key,false);EditorApplication.ExitPlaymode();
            }
        }
        catch(Exception error){Directory.CreateDirectory(Folder);File.AppendAllText(Path.Combine(Folder,"results.txt"),"FAIL "+error+"\n");SessionState.SetBool(Key,false);EditorApplication.ExitPlaymode();}
    }
    static int CountChapter(StageConfigLoader loader,int chapter)
    {
        int count=0;
        foreach(var config in loader.AllConfigs)if(Mathf.Max(1,config.chapterId)==chapter)count++;
        return count;
    }
    static void CheckAuthoredLayout(FairyGuiStageSelectBridge bridge,GComponent view)
    {
        var authored=UIPackage.CreateObject("StageSelect","MainRoute").asCom;
        Vector2 originalSize=GRoot.inst.size;
        try
        {
            var fit=typeof(FairyGuiStageSelectBridge).GetMethod("FitToScreen",BindingFlags.NonPublic|BindingFlags.Instance);
            foreach(var size in new[]{new Vector2(1920,824),new Vector2(1920,1080),new Vector2(2360,1080)})
            {
                GRoot.inst.SetSize(size.x,size.y);fit.Invoke(bridge,null);
                foreach(string name in new[]{"Map","ChooseChapter","StageTrack"})
                {
                    var actual=view.GetChild(name);var expected=authored.GetChild(name);
                    Check(Vector2.Distance(actual.position,expected.position)<.1f&&Vector2.Distance(actual.size,expected.size)<.1f,
                        name+" keeps authored rectangle at "+size);
                }
                var detail=view.GetChild("DetailPanel").asCom;var reference=authored.GetChild("DetailPanel").asCom;
                Check(Vector2.Distance(detail.size,reference.size)<.1f,"Detail panel keeps authored size at "+size);
                foreach(string name in new[]{"Details","Start","StageTitle","EnemyTitle","Hint"})
                    Check(Vector2.Distance(detail.GetChild(name).position,reference.GetChild(name).position)<.1f&&
                        Vector2.Distance(detail.GetChild(name).size,reference.GetChild(name).size)<.1f,name+" keeps authored detail rectangle at "+size);
                Check(Mathf.Abs(view.scaleX-view.scaleY)<.0001f,"Page scales uniformly at "+size);
                var background=view.GetChild("Background");
                Vector2 viewportMin=view.GlobalToLocal(GRoot.inst.LocalToGlobal(Vector2.zero));
                Vector2 viewportMax=view.GlobalToLocal(GRoot.inst.LocalToGlobal(GRoot.inst.size));
                Check(background.x<=viewportMin.x&&background.y<=viewportMin.y&&
                    background.x+background.width>=viewportMax.x&&background.y+background.height>=viewportMax.y,
                    "Background covers the full viewport at "+size);
            }
        }
        finally
        {
            GRoot.inst.SetSize(originalSize.x,originalSize.y);
            typeof(FairyGuiStageSelectBridge).GetMethod("FitToScreen",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(bridge,null);
            authored.Dispose();
        }
    }
}
