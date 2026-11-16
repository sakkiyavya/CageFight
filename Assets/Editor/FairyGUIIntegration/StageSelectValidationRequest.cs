using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Runs the integration check requested by local tooling in an already-open editor.</summary>
[InitializeOnLoad]
public static class StageSelectValidationRequest
{
    private const string Pending = "CageFight.StageSelectValidation.Requested";
    private static double _readyAt;

    static StageSelectValidationRequest() { EditorApplication.update += Tick; }

    private static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string path = Path.Combine(Application.dataPath, "../Temp/StageSelectValidation.request");
        if (File.Exists(path))
        {
            string command = File.ReadAllText(path).Trim();
            File.Delete(path);
            if (command == "export-menu") { MainMenuExport.Start(); return; }
            if (command != "battle" && command != "panels" && command != "chapters" && command != "battle-ui") return;
            SessionState.SetString("CageFight.ValidationCommand", command);
            SessionState.SetBool(Pending, true);
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            _readyAt = EditorApplication.timeSinceStartup + 2;
            return;
        }
        if (!SessionState.GetBool(Pending, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            _readyAt = EditorApplication.timeSinceStartup + 2;
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            return;
        }
        if (EditorApplication.timeSinceStartup < _readyAt) return;
        SessionState.SetBool(Pending, false);
        string requested=SessionState.GetString("CageFight.ValidationCommand", "battle");
        if(requested=="battle-ui")BattleUIValidation.RunInteractive();
        else if(requested=="chapters")
            File.WriteAllText(Path.Combine(Application.dataPath,"../Temp/ChapterValidation.request"),"");
        else if(requested=="panels")MenuPanelsExport.StartInteractive();
        else StageSelectValidation.RunBattle();
    }
}
