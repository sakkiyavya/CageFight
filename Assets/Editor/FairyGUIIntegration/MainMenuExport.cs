using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

[InitializeOnLoad]
public static class MainMenuExport
{
    [Serializable] public class Layout
    {
        public float width = 1920, height;
        public string root;
        public List<Element> elements = new List<Element>();
        public List<Action> actions = new List<Action>();
    }
    [Serializable] public class Element
    {
        public string name, path, sprite, asset, text, kind;
        public float x, y, width, height, fontSize;
        public Color color;
        public int order;
    }
    [Serializable] public class Action
    {
        public string name, path, types;
        public float x, y, width, height;
    }
    private const string Pending = "CageFight.MainMenuExport";
    private static double _ready;

    static MainMenuExport() { EditorApplication.update += Tick; }

    public static void RunBatch()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        Start();
    }

    public static void Start()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            SessionState.SetInt(Pending, 1);
            EditorApplication.ExitPlaymode();
        }
        else
        {
            SessionState.SetInt(Pending, 2);
            EditorApplication.delayCall += EditorApplication.EnterPlaymode;
        }
        _ready = EditorApplication.timeSinceStartup + 4;
    }

    private static void Tick()
    {
        int state = SessionState.GetInt(Pending, 0);
        if (state == 0 || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (state == 1)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { _ready = EditorApplication.timeSinceStartup + 2; return; }
            if (EditorApplication.timeSinceStartup < _ready) return;
            SessionState.SetInt(Pending, 2);
            EditorApplication.delayCall += EditorApplication.EnterPlaymode;
            return;
        }
        if (!EditorApplication.isPlaying)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorApplication.timeSinceStartup >= _ready)
            {
                _ready = EditorApplication.timeSinceStartup + 4;
                EditorApplication.delayCall += EditorApplication.EnterPlaymode;
            }
            return;
        }
        Application.runInBackground = true;
        if (SceneFSM.Instance == null || SceneFSM.Instance.IsTransitioning ||
            SceneFSM.Instance.CurrentStateEnum != GameState.Menu) return;
        if (_ready == 0) _ready = EditorApplication.timeSinceStartup + 5;
        if (EditorApplication.timeSinceStartup < _ready) return;
        SessionState.SetInt(Pending, 0);
        try { Export(); }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) { EditorApplication.Exit(1); return; }
        }
        if (Application.isBatchMode) { EditorApplication.Exit(0); return; }
        EditorApplication.ExitPlaymode();
    }

    private static string PathOf(Transform obj)
    {
        return obj.parent == null ? obj.name : PathOf(obj.parent) + "/" + obj.name;
    }

    private static Rect Bounds(RectTransform rect, Canvas canvas, Layout layout)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 a = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 b = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        float scale = layout.width / Screen.width;
        return new Rect(Mathf.Min(a.x, b.x) * scale, (Screen.height - Mathf.Max(a.y, b.y)) * scale,
            Mathf.Abs(b.x-a.x)*scale, Mathf.Abs(b.y-a.y)*scale);
    }

    private static void Export()
    {
        var start = UnityEngine.Object.FindObjectOfType<SwitchStageSelectState>();
        if (start == null) throw new InvalidOperationException("Main menu start button was not found.");
        Canvas root = UnityEngine.Object.FindObjectsOfType<Canvas>().FirstOrDefault(canvas =>
            canvas.rootCanvas == canvas && canvas.GetComponentsInChildren<Transform>(true)
                .Any(child => child.name == "Shoopping"));
        if (root == null) throw new InvalidOperationException("Main menu canvas containing Shoopping was not found.");
        string folder = Path.Combine(Application.dataPath, "../output/MainMenuExport");
        ExportCanvas(root, folder);
    }

    public static void ExportCanvas(Canvas root, string folder, bool includeHidden = false)
    {
        var layout = new Layout { height = 1920f * Screen.height / Screen.width, root = PathOf(root.transform) };
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.Combine(folder, "Art"));
        var exported = new Dictionary<Sprite, string>();
        foreach (var graphic in root.GetComponentsInChildren<UnityEngine.UI.Graphic>(includeHidden))
        {
            if (!includeHidden && (!graphic.enabled || graphic.color.a <= 0.001f)) continue;
            Rect bounds = Bounds(graphic.rectTransform, root, layout);
            if (!includeHidden && (bounds.width <= 0 || bounds.height <= 0)) continue;
            var element = new Element {name = graphic.name, path = PathOf(graphic.transform), x=bounds.x,y=bounds.y,
                width=bounds.width,height=bounds.height,color=graphic.color,order=graphic.depth};
            if (graphic is UnityEngine.UI.Image image && image.sprite != null)
            {
                Sprite sprite = image.sprite;
                if (!exported.TryGetValue(sprite, out string file))
                {
                    file = "sprite" + exported.Count.ToString("D3") + ".png";
                    ExportSprite(sprite, Path.Combine(folder, "Art", file));
                    exported.Add(sprite, file);
                }
                element.kind="image"; element.sprite=file; element.asset=AssetDatabase.GetAssetPath(sprite);
                if (image.preserveAspect)
                {
                    float factor = Mathf.Min(bounds.width/sprite.rect.width, bounds.height/sprite.rect.height);
                    element.width=sprite.rect.width*factor; element.height=sprite.rect.height*factor;
                    element.x+=(bounds.width-element.width)*image.rectTransform.pivot.x;
                    element.y+=(bounds.height-element.height)*(1-image.rectTransform.pivot.y);
                }
            }
            else if (graphic is TMP_Text text)
            {
                element.kind="text"; element.text=text.text;
                element.fontSize=text.fontSize*graphic.rectTransform.lossyScale.y*1920/Screen.width;
            }
            else if (graphic is UnityEngine.UI.Text legacyText)
            {
                element.kind="text"; element.text=legacyText.text;
                element.fontSize=legacyText.fontSize*graphic.rectTransform.lossyScale.y*1920/Screen.width;
            }
            else if (graphic is UnityEngine.UI.Image) element.kind = "shape";
            else continue;
            element.width = Mathf.Max(1, element.width); element.height = Mathf.Max(1, element.height);
            layout.elements.Add(element);
        }
        foreach (var rect in root.GetComponentsInChildren<RectTransform>(false))
        {
            Component[] components=rect.GetComponents<Component>();
            bool clickable=components.Any(c => c is IPointerClickHandler || c is IPointerUpHandler || c is IPointerDownHandler);
            if (!clickable || components.All(c => !(c is UnityEngine.UI.Button) &&
                (!(c is IPointerClickHandler || c is IPointerUpHandler || c is IPointerDownHandler) || c is MenuClickFeedback))) continue;
            Rect b=Bounds(rect,root,layout);
            if(b.width<=0 || b.height<=0) continue;
            layout.actions.Add(new Action{name=rect.name,path=PathOf(rect),types=string.Join(",",components.Select(c=>c.GetType().Name)),
                x=b.x,y=b.y,width=b.width,height=b.height});
        }
        File.WriteAllText(Path.Combine(folder,"layout.json"),JsonUtility.ToJson(layout,true));
        Debug.Log("[MainMenuExport] Exported " + layout.elements.Count + " graphics and " + layout.actions.Count + " actions to " + folder);
    }

    private static void ExportSprite(Sprite sprite, string file)
    {
        Texture2D source=sprite.texture;
        RenderTexture temp=RenderTexture.GetTemporary(source.width,source.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        RenderTexture previous=RenderTexture.active;
        Texture2D output=null;
        try
        {
            Graphics.Blit(source,temp);
            RenderTexture.active=temp;
            Rect rect=sprite.textureRect;
            output=new Texture2D((int)rect.width,(int)rect.height,TextureFormat.RGBA32,false);
            output.ReadPixels(rect,0,0); output.Apply();
            File.WriteAllBytes(file,output.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active=previous; RenderTexture.ReleaseTemporary(temp);
            if(output!=null) UnityEngine.Object.DestroyImmediate(output);
        }
    }
}
