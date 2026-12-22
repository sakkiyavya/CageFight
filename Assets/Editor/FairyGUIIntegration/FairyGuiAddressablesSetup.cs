#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

/// <summary>
/// Puts the published FairyGUI packages into a remote Addressables group so the
/// atlases never enter the first package. Re-run after republishing in FairyGUI.
/// </summary>
public static class FairyGuiAddressablesSetup
{
    private const string GroupName = "Remote FairyGUI";
    private const string AssetFolder = "Assets/FairyGUI";
    private const string RequestFile = "Temp/fgui-addressables.request";
    private const string ResultFile = "Temp/fgui-addressables.result.txt";
    private static readonly string[] Packages = { "Shop", "MenuPanels", "StageSelect", "MainMenu", "Battle" };

    [MenuItem("Tools/CageFight/FairyGUI 加入 Addressables 远程组")]
    public static void RunFromMenu() => Setup(true);

    [InitializeOnLoad]
    private static class AutoRun
    {
        private static double _next;

        static AutoRun() { EditorApplication.update += Tick; }

        // 轮询而不是只跑一次：Temp 可能在 Unity 重导入时被清理，请求随时投递都能被接住。
        private static void Tick()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + 2;
            TryRunRequested();
        }
    }

    private static void TryRunRequested()
    {
        try
        {
            if (!File.Exists(RequestFile)) return;
            File.Delete(RequestFile);
            Setup(true);
        }
        catch (Exception e) { WriteResult("EXCEPTION " + e); }
    }

    private static void Setup(bool log)
    {
        var sb = new StringBuilder();
        try
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) throw new InvalidOperationException("缺少 Addressables 设置。");

            AddressableAssetGroup group = settings.FindGroup(GroupName)
                ?? settings.CreateGroup(GroupName, false, false, false, null);

            BundledAssetGroupSchema bundle = group.GetSchema<BundledAssetGroupSchema>()
                ?? group.AddSchema<BundledAssetGroupSchema>();
            if (group.GetSchema<ContentUpdateGroupSchema>() == null)
                group.AddSchema<ContentUpdateGroupSchema>();

            bundle.BuildPath.SetVariableByName(settings, "Remote.BuildPath");
            bundle.LoadPath.SetVariableByName(settings, "Remote.LoadPath");
            bundle.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogetherByLabel;
            bundle.Timeout = 60;
            bundle.RetryCount = 2;
            EditorUtility.SetDirty(bundle);

            int added = 0;
            var motionPackages = Directory.Exists(AssetFolder)
                ? Directory.GetFiles(AssetFolder, "BookMotion*_fui.bytes")
                    .Select(Path.GetFileName).Select(n => n.Substring(0, n.Length - "_fui.bytes".Length))
                : Enumerable.Empty<string>();
            foreach (string package in Packages.Concat(motionPackages))
            {
                string label = "fgui_" + package;
                var files = Directory.Exists(AssetFolder)
                    ? Directory.GetFiles(AssetFolder)
                        .Select(p => p.Replace('\\', '/'))
                        .Where(p => Path.GetFileName(p).StartsWith(package + "_", StringComparison.Ordinal))
                        .Where(p => p.EndsWith("_fui.bytes", StringComparison.OrdinalIgnoreCase)
                                    || (p.Contains("_atlas") && p.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
                        .OrderBy(p => p)
                        .ToList()
                    : new List<string>();
                if (files.Count == 0)
                {
                    sb.AppendLine("MISSING " + package + " -> no assets in " + AssetFolder);
                    continue;
                }
                foreach (string path in files)
                {
                    string guid = AssetDatabase.AssetPathToGUID(path);
                    if (string.IsNullOrEmpty(guid))
                    {
                        sb.AppendLine("NO-GUID " + path);
                        continue;
                    }
                    AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, false, false);
                    if (entry == null)
                    {
                        sb.AppendLine("NO-ENTRY " + path);
                        continue;
                    }
                    entry.address = path;
                    entry.SetLabel(label, true, true, false);
                    // Home embeds Shop currency/weapon icons but no secondary panel artwork.
                    if (path == AssetFolder + "/Shop_atlas0.png" || path == AssetFolder + "/Shop_fui.bytes" ||
                        path == AssetFolder + "/MenuPanels_fui.bytes")
                        entry.SetLabel("home_" + package, true, true, false);
                    added++;
                    sb.AppendLine("ADD " + path + "  [" + label + "]");
                }
            }

            settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            AssetDatabase.SaveAssets();

            // 编辑器里用「Use Asset Database (fastest)」，无需先 Build Addressables 就能加载这些远程包。
            int fast = settings.DataBuilders.FindIndex(b =>
                b is UnityEditor.AddressableAssets.Build.DataBuilders.BuildScriptFastMode);
            if (fast >= 0 && settings.ActivePlayModeDataBuilderIndex != fast)
            {
                settings.ActivePlayModeDataBuilderIndex = fast;
                sb.AppendLine("PLAYMODE -> Use Asset Database (fastest)");
            }

            sb.AppendLine("DONE added=" + added + " group=" + GroupName);
        }
        catch (Exception e)
        {
            sb.AppendLine("EXCEPTION " + e);
        }

        WriteResult(sb.ToString());
        if (log) Debug.Log("[FairyGuiAddressables] " + Path.GetFullPath(ResultFile));
    }

    private static void WriteResult(string text)
    {
        Directory.CreateDirectory("Temp");
        File.WriteAllText(ResultFile, text, new UTF8Encoding(false));
    }
}
#endif
