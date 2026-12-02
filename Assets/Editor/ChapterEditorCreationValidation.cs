using System;
using System.IO;
using System.Reflection;
using UnityEditor;

[InitializeOnLoad]
public static class ChapterEditorCreationValidation
{
    const string Request = "Temp/ChapterEditorCreationValidation.request";
    const string Report = "output/ChapterValidation/editor-creation.txt";

    static ChapterEditorCreationValidation() { EditorApplication.update += Tick; }

    static void Tick()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Request);
        Run();
    }

    public static void Run()
    {
        // The visual editor supplies these checks when installed. A game-only checkout has no tool assembly dependency.
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var checks = assembly.GetType("CageFightStageTool.ChapterCreationChecks");
            if (checks == null) continue;

            var run = checks.GetMethod("Run", BindingFlags.Static | BindingFlags.Public);
            if (run == null) throw new MissingMethodException(checks.FullName, "Run");
            run.Invoke(null, null);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Report));
        File.WriteAllText(Report, "SKIP Optional chapter editor validation is not installed.\n");
    }
}
