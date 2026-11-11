using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using FairyGUI;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class EngineerIdleDiagnostics
{
    static readonly StringBuilder output = new StringBuilder();
    static double until;
    static EngineerIdleDiagnostics() { EditorApplication.update += Tick; }
    static void Tick()
    {
        const string request = "output/EngineerIdleDiagnostics.request";
        if (File.Exists(request)) { File.Delete(request); output.Clear(); until = EditorApplication.timeSinceStartup + 6; }
        if (until == 0 || !EditorApplication.isPlaying || ResourceManager.Instance == null) return;
        var bridge = Object.FindObjectOfType<FairyGuiMenuBridge>();
        var view = bridge == null ? null : (GComponent)typeof(FairyGuiMenuBridge).GetField("_view", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(bridge);
        var button = view?.GetChild("EngineerButton")?.asCom;
        var image = button?.GetChild("EngineerIdlePortrait")?.asImage;
        if (image != null)
        {
            output.AppendLine($"{Time.unscaledTime:F3} image={image.position} size={image.size} button={button.position} parent={view.position} texture={image.texture?.uvRect}");
            foreach (var sprite in Enumerable.Range(0,12).Select(i=>ResourceManager.Instance.GetSprite("Mouse engineer-free_"+i)).Where(s=>s!=null))
                output.AppendLine($"{sprite.name}: rect={sprite.rect} trim={sprite.textureRect} offset={sprite.textureRectOffset} pivot={sprite.pivot}");
        }
        if (EditorApplication.timeSinceStartup >= until)
        { File.WriteAllText("output/EngineerIdleDiagnostics.txt", output.ToString()); until = 0; }
    }
}
