using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RestoreMineRat
{
    public static void RunBatch()
    {
        try{Restore();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Restore()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        var old=Resources.FindObjectsOfTypeAll<HangUpRatSlideshow>().First(c=>c.gameObject.scene.IsValid());
        var serialized=new SerializedObject(old);var frames=serialized.FindProperty("frames");
        var data=AssetDatabase.LoadAssetAtPath<FairyGuiMenuData>("Assets/Resources/FairyGUI/MenuData.asset");
        data.mineRatFrames=Enumerable.Range(0,frames.arraySize).Select(i=>(Sprite)frames.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
        data.mineRatFrameDuration=serialized.FindProperty("frameDuration").floatValue;
        data.mineRatPosition=new Vector2(904,367);data.mineRatSize=new Vector2(183.76f,179.31f);
        if(data.mineRatFrames.Length!=15||data.mineRatFrames.Any(s=>s==null))throw new InvalidOperationException("Original mining animation must have 15 frames");
        string project=Directory.GetParent(Application.dataPath).FullName;
        // Assets is a junction in validation projects: resolve the source project
        // from this stable adjacent export path supplied to the batch process.
        string source=Environment.GetEnvironmentVariable("CAGEFIGHT_SOURCE_PROJECT")??project;
        string root=Path.Combine(source,"FairyGUIProject/assets/MenuPanels");
        if(!Directory.Exists(root))root=Path.GetFullPath(Path.Combine(source,"../UI/assets/MenuPanels"));
        if(!File.Exists(Path.Combine(root,"Mine/MinePanel.xml")))throw new DirectoryNotFoundException(root);
        string backup=Path.Combine(source,"Backups/Mine-rat-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backup);File.Copy(Path.Combine(root,"Mine/MinePanel.xml"),Path.Combine(backup,"MinePanel.xml"));File.Copy(Path.Combine(root,"package.xml"),Path.Combine(backup,"package.xml"));
        string sheetPath=AssetDatabase.GetAssetPath(data.mineRatFrames[0]);
        if(data.mineRatFrames.Any(s=>AssetDatabase.GetAssetPath(s)!=sheetPath || s.packed))
            throw new InvalidOperationException("Mining frames must reference the same unpacked source sheet");
        var package=XDocument.Load(Path.Combine(root,"package.xml"));var resources=package.Root.Element("resources");
        string artDir=Path.Combine(root,"Mine/Art/MiningRat");Directory.CreateDirectory(artDir);
        var sheet=new Texture2D(2,2,TextureFormat.RGBA32,false);
        try
        {
            if(!sheet.LoadImage(File.ReadAllBytes(sheetPath)))throw new InvalidDataException(sheetPath);
            for(int i=0;i<data.mineRatFrames.Length;i++)
            {
                // Map imported sprite edges back to original PNG pixels when the platform downsizes the sheet.
                var frame=data.mineRatFrames[i];
                var rect=frame.rect;
                float sx=(float)sheet.width/frame.texture.width, sy=(float)sheet.height/frame.texture.height;
                int x=Mathf.RoundToInt(rect.xMin*sx), y=Mathf.RoundToInt(rect.yMin*sy);
                int w=Mathf.RoundToInt(rect.xMax*sx)-x, h=Mathf.RoundToInt(rect.yMax*sy)-y;
                var image=new Texture2D(w,h,TextureFormat.RGBA32,false);
                try
                {
                    image.SetPixels(sheet.GetPixels(x,y,w,h));
                    File.WriteAllBytes(Path.Combine(artDir,"Frame"+i+".png"),image.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(image); }
                string id="mineRatFrame"+i;resources.Elements().Where(e=>(string)e.Attribute("id")==id).Remove();
                resources.Add(new XElement("image",new XAttribute("id",id),new XAttribute("name","Frame"+i+".png"),new XAttribute("path","/Mine/Art/MiningRat/")));
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(sheet); }
        var transition=new XElement("transition",new XAttribute("name","MiningLoop"),new XAttribute("frameRate","60"),new XAttribute("autoPlay","true"),new XAttribute("autoPlayRepeat","-1"));
        for(int i=0;i<=15;i++)transition.Add(new XElement("item",new XAttribute("time",i*5),new XAttribute("type","Icon"),new XAttribute("target","frame"),new XAttribute("value","ui://cgpanl01mineRatFrame"+(i%15))));
        var animation=new XDocument(new XElement("component",new XAttribute("size","183.76,179.31"),
            new XElement("displayList",new XElement("loader",new XAttribute("id","frame"),new XAttribute("name","Frame"),new XAttribute("xy","0,0"),new XAttribute("size","183.76,179.31"),new XAttribute("url","ui://cgpanl01mineRatFrame0"),new XAttribute("fill","scale"),new XAttribute("touchable","false"))),transition));
        animation.Save(Path.Combine(root,"Mine/Components/MiningRat.xml"));
        resources.Elements().Where(e=>(string)e.Attribute("id")=="miningRat").Remove();
        resources.Add(new XElement("component",new XAttribute("id","miningRat"),new XAttribute("name","MiningRat.xml"),new XAttribute("path","/Mine/Components/"),new XAttribute("exported","true")));package.Save(Path.Combine(root,"package.xml"));
        var panel=XDocument.Load(Path.Combine(root,"Mine/MinePanel.xml"));
        panel.Descendants().Where(e=>(string)e.Attribute("name")=="MiningRat").Remove();
        panel.Root.Element("displayList").Elements().First().AddAfterSelf(new XElement("component",new XAttribute("id","miningRatInstance"),new XAttribute("name","MiningRat"),new XAttribute("src","miningRat"),new XAttribute("fileName","Mine/Components/MiningRat.xml"),new XAttribute("xy","904,367"),new XAttribute("touchable","false")));
        panel.Save(Path.Combine(root,"Mine/MinePanel.xml"));EditorUtility.SetDirty(data);AssetDatabase.SaveAssets();
        Debug.Log("[MineRat] Restored 15 original frames at 12 fps to FairyGUI source and independent runtime data. Backup: "+backup);
    }
}
