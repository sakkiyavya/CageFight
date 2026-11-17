using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Runs architecture checks against the saved game scene in a fresh batch Editor.</summary>
[InitializeOnLoad]
public static class ArchitectureIntegrationValidation
{
    const string PhaseKey="CageFight.Architecture.Phase";
    const string StartKey="CageFight.Architecture.Start";
    const string Scene="Assets/Scenes/ToolTest 1.unity";
    static ArchitectureIntegrationValidation(){EditorApplication.update+=Tick;}
    public static void RunBatch()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Use a fresh batch Editor for integration validation.");
        EditorSceneManager.OpenScene(Scene);
        SessionState.SetFloat(StartKey,(float)EditorApplication.timeSinceStartup);
        StartPhase("core");
    }
    static void StartPhase(string phase)
    {
        SessionState.SetString(PhaseKey,phase);
        string report=Report(phase);
        Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllText(report,"");
        if(phase=="core")File.WriteAllText("Temp/PoolArchitectureValidation.request","run");
        else if(phase=="chapters")File.WriteAllText("Temp/ChapterValidation.request","run");
        else
        {
            Directory.CreateDirectory("output/BattleUIExport");
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type=assembly.GetType("BattleUIValidation");if(type==null)continue;
                var field=type.GetField("Key",BindingFlags.NonPublic|BindingFlags.Static);
                SessionState.SetBool((string)field.GetRawConstantValue(),true);
                EditorApplication.EnterPlaymode();return;
            }
            throw new InvalidOperationException("BattleUIValidation is unavailable.");
        }
    }
    static string Report(string phase)=>phase=="core"?"output/Architecture/pool-validation.txt":phase=="chapters"?"output/ChapterValidation/results.txt":"output/BattleValidation/results.txt";
    static void Tick()
    {
        string phase=SessionState.GetString(PhaseKey,"");if(phase.Length==0)return;
        Application.runInBackground=true;
        EditorApplication.QueuePlayerLoopUpdate();
        if(EditorApplication.isCompiling||EditorApplication.isUpdating)return;
        if(EditorApplication.timeSinceStartup-SessionState.GetFloat(StartKey,0)>300)
        {Fail("Integration validation timed out in "+phase);return;}
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        string path=Report(phase);if(!File.Exists(path))return;
        string report=File.ReadAllText(path);if(report.Length==0)return;
        if(report.Contains("FAIL")){Fail("Failed integration phase: "+phase);return;}
        if(phase=="core"&&!report.Contains("precise cancellation restores"))return;
        if(phase=="chapters"&&!report.Contains("Chapter back preserves"))return;
        try
        {
            Debug.Log("ARCHITECTURE_PHASE_PASS "+phase);
            if(phase=="core")StartPhase("chapters");
            else if(phase=="chapters")StartPhase("battle");
            else {SessionState.SetString(PhaseKey,"");EditorApplication.Exit(0);}
        }
        catch(Exception error){Fail(error.ToString());}
    }
    static void Fail(string message)
    {
        Directory.CreateDirectory("output/Architecture");File.WriteAllText("output/Architecture/integration-error.txt",message);
        SessionState.SetString(PhaseKey,"");Debug.LogError(message);EditorApplication.Exit(1);
    }
}
