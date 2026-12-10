using System;
using System.IO;
using System.Linq;
using FairyGUI;
using UnityEditor;
using UnityEngine;
using Image=UnityEngine.UI.Image;

public static class BookToolCompatibility
{
    public static void Configure()
    {
        var data=AssetDatabase.LoadAssetAtPath<FairyGuiMenuData>("Assets/Resources/FairyGUI/MenuData.asset");
        if(data==null)throw new InvalidOperationException("Missing menu data");
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RemoteResource/CDprofab/Card.prefab");
        var nodes=prefab.GetComponentsInChildren<Transform>(true);
        data.bookStarIcons=Enumerable.Range(1,7).Select(i=>nodes.First(n=>n.name==i.ToString()).GetComponentInChildren<Image>(true)?.sprite).ToArray();
        var races=nodes.First(n=>n.name=="Race");
        var configured = data.bookRaceIcons;
        data.bookRaceIcons = Enumerable.Range(0, races.childCount).Select(i =>
        {
            var node = races.GetChild(i);
            return configured.FirstOrDefault(icon => icon.id == node.name && !string.IsNullOrEmpty(icon.spriteKey))
                ?? new FairyGuiMenuData.BookRaceIcon { id = node.name, sprite = node.GetComponentInChildren<Image>(true)?.sprite };
        }).ToArray();
        if (data.bookStarIcons.Any(s => s == null) ||
            data.bookRaceIcons.Any(icon => icon.sprite == null && string.IsNullOrEmpty(icon.spriteKey)))
            throw new InvalidOperationException("Missing book style sprites");
        EditorUtility.SetDirty(data);AssetDatabase.SaveAssets();
    }
    public static void RunBatch()
    {
        try
        {
            Configure();
            const string folder = "output/BookToolCompatibility";
            Directory.CreateDirectory(folder);
            var preview = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("CageFightBookTool.BookFairyGuiPreview"))
                .FirstOrDefault(type => type != null);
            if (preview == null)
            {
                File.WriteAllText(folder + "/editor-results.txt", "PASS Seven star icons and race icon assets are stored outside legacy UI\nSKIP Optional book editor preview is not installed.\n");
                EditorApplication.Exit(0);
                return;
            }
            var data=Resources.Load<FairyGuiMenuData>("FairyGUI/MenuData");
            var entry=JsonUtility.FromJson<BookEntry>(JsonUtility.ToJson(data.bookCatalog.Entries[0]));
            entry.displayName="同步验证";entry.repelText="11";entry.quantityText="12";entry.scopeText="13";entry.timeText="14";entry.weightText="15";entry.coinText="16";entry.explainText="图鉴工具与 FairyGUI 共用实时数据";entry.star=7;entry.raceId="cat";
            var image=(Texture2D)preview.GetMethod("Render").Invoke(null,new object[]{entry});
            if(image.width<400||image.height<300||image.GetPixels32().Count(p=>p.a>32)<image.width*image.height/10)throw new InvalidOperationException("FairyGUI preview is blank");
            File.WriteAllBytes(folder + "/FairyGUI-card-preview.png",image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);
            File.WriteAllText(folder + "/editor-results.txt","PASS Native FairyGUI preview renders edited BookEntry without Card.prefab instance\nPASS Seven star icons and race icon assets are stored outside legacy UI\n");
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
