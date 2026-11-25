using System;
using System.Collections.Generic;
using FairyGUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using UIImage = UnityEngine.UI.Image;

/// <summary>
/// Battle presentation adapter. Native controls remain the input/model owners so
/// pointer IDs, UIStack, placement and world-space aiming retain their semantics.
/// Only the graphics successfully represented by the published package are hidden.
/// </summary>
[DefaultExecutionOrder(11500)]
public sealed class FairyGuiBattleBridge : MonoBehaviour
{
    [Serializable] public sealed class Catalog { public Page[] pages; }
    [Serializable] public sealed class Page { public string source, component; public Item[] items; }
    [Serializable] public sealed class Item { public string target, relativePath, kind, text; public bool liveSprite; public float fontSize; }
    sealed class Binding
    {
        public Graphic source;
        public GObject view;
        public float nativeAlpha;
        public string lastText;
        public Sprite lastSprite;
        public bool spriteInitialized;
        public Color authoredColor;
        public bool raycastTarget;
        public float fontMultiplier;
        public int authoredFontSize;
        public CanvasGroup[] groups;
        public string path;
        public int textChildCount=-1;
        public readonly Dictionary<CanvasRenderer,float> textRenderers=new Dictionary<CanvasRenderer,float>();
    }
    sealed class LivePage
    {
        public Transform source;
        public bool result;
        public RectTransform layout;
        public FairyGuiBattleHudLayout hud;
        public GComponent view;
        public readonly List<Binding> bindings = new List<Binding>();
    }
    static FairyGuiBattleBridge instance;
    readonly List<LivePage> pages = new List<LivePage>();
    readonly Dictionary<Sprite, NTexture> textures = new Dictionary<Sprite, NTexture>();
    readonly Vector3[] corners = new Vector3[4];
    Catalog catalog;
    float nextScan;
    bool active;
    Camera overlayBase, overlayCamera;
    CameraRenderType previousCameraType;
    bool addedToStack;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null) return;
        var host = new GameObject(nameof(FairyGuiBattleBridge));
        DontDestroyOnLoad(host);
        instance = host.AddComponent<FairyGuiBattleBridge>();
    }

    void OnEnable() { Canvas.willRenderCanvases += HideNativeGraphics; }
    void OnDisable() { Canvas.willRenderCanvases -= HideNativeGraphics; Clear(); }

    void LateUpdate()
    {
        var fsm = SceneFSM.Instance;
        bool wanted = fsm != null && (fsm.CurrentStateEnum == GameState.Gameplay || fsm.CurrentStateEnum == GameState.GameOver);
        if (!wanted) { if (active) Clear(); return; }
        if (!FairyGuiPackageLoader.EnsureReady("Battle")) return;
        if (catalog == null)
        {
            var data = Resources.Load<TextAsset>("FairyGUI/BattleBindings");
            if (data == null) return;
            catalog = JsonUtility.FromJson<Catalog>(data.text);
            var font = FairyGuiMenuServices.Ensure().Data?.fontAsset;
            if (font != null && !FontManager.sFontFactory.ContainsKey("CageFightMenuFont"))
                FontManager.RegisterFont(new TMPFont { name = "CageFightMenuFont", fontAsset = font, fontWeight = FontWeight.Bold }, "Noto Sans SC Medium");
        }
        active = true;
        EnsureCameraOverlay();
        for (int i = pages.Count - 1; i >= 0; i--)
            if (pages[i].source == null) { DisposePage(pages[i]); pages.RemoveAt(i); }
        if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + .25f; Scan(); }
        foreach (var page in pages) UpdatePage(page);
        if (pages.Count > 0) FairyGuiCameraVisibility.Refresh();
    }

    void EnsureCameraOverlay()
    {
        if (overlayCamera != null) return;
        var camera = StageCamera.main;
        var world = Camera.main;
        if (camera == null || world == null || camera == world) return;
        var worldData = world.GetUniversalAdditionalCameraData();
        var stack = worldData.cameraStack;
        if (stack == null) return;
        var data = camera.GetUniversalAdditionalCameraData();
        previousCameraType = data.renderType;
        data.renderType = CameraRenderType.Overlay;
        addedToStack = !stack.Contains(camera);
        if (addedToStack) stack.Add(camera);
        overlayBase = world; overlayCamera = camera;
    }

    void Scan()
    {
        Canvas[] canvases = null;
        foreach (var definition in catalog.pages)
        {
            Transform source = null;
            if (definition.source == "TrainingPanel") source = TroopTrainingPanel.Instance != null ? TroopTrainingPanel.Instance.transform : null;
            else
            {
                if (pages.Exists(p=>p.source != null && p.source.name == definition.source)) continue;
                if (canvases == null) canvases = Resources.FindObjectsOfTypeAll<Canvas>();
                foreach (var canvas in canvases)
                    if (canvas.gameObject.scene.IsValid() && canvas.name == definition.source) { source = canvas.transform; break; }
            }
            if (source == null || pages.Exists(p => p.source == source)) continue;
            var view = UIPackage.CreateObject("Battle", definition.component)?.asCom;
            if (view == null) { Debug.LogError("[Battle] Missing component: " + definition.component); continue; }
            view.touchable = false;
            var preview = view.GetController("BattlePreview");
            if (preview != null) preview.selectedIndex = 1;
            var page = new LivePage { source = source, view = view, result = definition.source == "GameOverCanvas" };
            foreach (var item in definition.items)
            {
                string relative = item.relativePath;
                if (definition.source == "TrainingPanel") relative = relative.Substring(relative.IndexOf('/') + 1);
                var node = source.Find(relative);
                var graphic = node != null ? node.GetComponent<Graphic>() : null;
                var child = view.GetChild(item.target);
                if (graphic == null || child == null) continue;
                page.bindings.Add(new Binding { source = graphic, view = child, nativeAlpha = graphic.canvasRenderer.GetAlpha(), lastText = item.text,
                    authoredColor = child is GImage art ? art.color : child is GTextField text ? text.color : Color.white, raycastTarget = graphic.raycastTarget,
                    spriteInitialized = !item.liveSprite, lastSprite = graphic is UIImage image ? image.overrideSprite : null,
                    fontMultiplier = child is GTextField label && item.fontSize > 0 ? label.textFormat.size / item.fontSize : 1,
                    authoredFontSize = child is GTextField authoredText ? authoredText.textFormat.size : 0,
                    groups = graphic.GetComponentsInParent<CanvasGroup>(true), path = item.relativePath });
            }
            // Attach only after bindings exist; a missing package never blanks native UI.
            if (page.bindings.Count == 0) { view.Dispose(); continue; }
            if(definition.component=="BattleHUD"&&view.GetChild("BuildMain")!=null)
                page.hud=new FairyGuiBattleHudLayout(source,view,definition.items);
            if (page.result)
            {
                // Legacy result art was authored on a 2400x1350 plate under a
                // scaled Canvas. Fit the input and presentation together.
                var children = new List<RectTransform>();
                foreach (Transform child in source) if (child is RectTransform rect) children.Add(rect);
                page.layout = new GameObject("BattleResultLayout", typeof(RectTransform)).GetComponent<RectTransform>();
                page.layout.SetParent(source,false);
                page.layout.anchorMin = page.layout.anchorMax = page.layout.pivot = new Vector2(.5f,.5f);
                page.layout.sizeDelta = new Vector2(2400,1350);
                foreach (var child in children)
                {
                    Vector2 anchored = child.anchoredPosition;
                    child.SetParent(page.layout,false); child.anchoredPosition = anchored;
                }
            }
            GRoot.inst.AddChild(view);
            pages.Add(page);
        }
        // The pooled training panel can appear after the result/HUD roots.
        pages.Sort((a,b) => Sorting(a.source).CompareTo(Sorting(b.source)));
        foreach (var page in pages) page.view.parent?.SetChildIndex(page.view, page.view.parent.numChildren - 1);
    }

    static int Sorting(Transform source)
    {
        var canvas = source.GetComponentInParent<Canvas>();
        return canvas != null ? canvas.sortingOrder : 100;
    }

    void UpdatePage(LivePage page)
    {
        bool result = SceneFSM.Instance != null && SceneFSM.Instance.CurrentStateEnum == GameState.GameOver;
        page.view.visible = page.source.gameObject.activeInHierarchy && page.result == result;
        if (page.layout != null)
        {
            float scale = Mathf.Min(Screen.width / 2400f,Screen.height / 1350f);
            float parentScale = Mathf.Max(.0001f,Mathf.Abs(page.source.lossyScale.x));
            page.layout.localScale = Vector3.one * (scale/parentScale);
        }
        page.view.SetSize(GRoot.inst.width, GRoot.inst.height);
        page.hud?.Update(page.view.visible);
        foreach (var binding in page.bindings)
        {
            var source = binding.source;
            var view = binding.view;
            if (source == null) { view.visible = false; continue; }
            bool hidden=page.hud!=null&&page.hud.Hidden(binding.path);
            source.raycastTarget = binding.raycastTarget && page.view.visible && !hidden && !(page.hud!=null&&page.hud.ProxyOwns(binding.path));
            view.visible = source.isActiveAndEnabled && page.view.visible && !hidden;
            if (!view.visible) continue;
            var canvas = source.canvas;
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            source.rectTransform.GetWorldCorners(corners);
            Vector2 tl = RectTransformUtility.WorldToScreenPoint(camera, corners[1]);
            Vector2 tr = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            Vector2 bl = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            float sx = GRoot.inst.width / Screen.width, sy = GRoot.inst.height / Screen.height;
            float width = Vector2.Distance(tl, tr) * sx, height = Vector2.Distance(tl, bl) * sy;
            view.SetXY(tl.x * sx, (Screen.height - tl.y) * sy);
            view.SetSize(width, height);
            view.rotation = -Mathf.Atan2(tr.y - tl.y, tr.x - tl.x) * Mathf.Rad2Deg;
            float alpha = source.color.a;
            foreach (var group in binding.groups)
            {
                if (group != null) { alpha *= group.alpha; if (group.ignoreParentGroups) break; }
            }
            view.alpha = alpha;
            if (source is UIImage image && view is GImage art)
            {
                Sprite sprite = image.overrideSprite != null ? image.overrideSprite : image.sprite;
                int spellSlot = -1;
                bool spellFill = false;
                bool isSpellLayer = page.hud != null &&
                    FairyGuiBattleHudLayout.TryGetSpellLayer(binding.path, out spellSlot, out spellFill);
                if (isSpellLayer)
                {
                    // Both layers use the same sprite and footprint. The dark base
                    // shows the unfilled portion while the native fill advances.
                    var replacement = page.hud.SpellTexture(binding.path);
                    SetMirroredSprite(art, sprite, replacement);
                    float aspect = sprite != null ? sprite.rect.width / Mathf.Max(1f, sprite.rect.height) : 1f;
                    Rect iconRect = page.hud.SpellIconRect(spellSlot, replacement != null, aspect);
                    view.SetXY(iconRect.x, iconRect.y);
                    view.SetSize(iconRect.width, iconRect.height);
                    view.rotation = 0f;
                    art.color = spellFill ? Color.white : new Color(.38f, .38f, .38f);
                    view.alpha = alpha;
                }
                else
                {
                    if (!binding.spriteInitialized || binding.lastSprite != sprite)
                    {
                        binding.spriteInitialized = true;
                        binding.lastSprite = sprite;
                        SetMirroredSprite(art, sprite, null);
                    }
                    art.color = binding.authoredColor * new Color(image.color.r, image.color.g, image.color.b, 1);
                    if (image.preserveAspect && sprite != null && width > 0 && height > 0)
                    {
                        float factor = Mathf.Min(width / sprite.rect.width, height / sprite.rect.height);
                        float w = sprite.rect.width * factor, h = sprite.rect.height * factor;
                        view.SetXY(view.x + (width - w) * source.rectTransform.pivot.x,
                            view.y + (height - h) * (1 - source.rectTransform.pivot.y));
                        view.SetSize(w, h);
                    }
                }
                art.fillMethod = image.type == UIImage.Type.Filled ? (FillMethod)((int)image.fillMethod + 1) : FillMethod.None;
                art.fillOrigin = ConvertFillOrigin(image.fillMethod, image.fillOrigin);
                art.fillClockwise = image.fillClockwise;
                art.fillAmount = image.fillAmount;

            }
            else if (view is GTextField text)
            {
                string value = source is TMP_Text tmp ? tmp.text : source is UnityEngine.UI.Text legacy ? legacy.text : "";
                if (Coins.Instance != null)
                {
                    if (binding.path == "Coins/CoinCount") value = Coins.Instance.CurrentCoins.ToString();
                    else if (binding.path == "Coins/CoinPerSecond") value = Coins.Instance.NetCoinPerSec.ToString();
                }
                if (binding.lastText != value) { text.text = value; binding.lastText = value; }
                bool authoredHudText=page.hud!=null&&binding.path.StartsWith("Coins/",StringComparison.Ordinal);
                text.color = authoredHudText ? binding.authoredColor : binding.authoredColor * new Color(source.color.r, source.color.g, source.color.b, 1);
                float fontSize = source is TMP_Text tmpFont ? tmpFont.fontSize : source is UnityEngine.UI.Text legacyFont ? legacyFont.fontSize : text.textFormat.size;
                if(authoredHudText)
                {
                    var format=text.textFormat;
                    int size=Mathf.Max(1,Mathf.RoundToInt(binding.authoredFontSize*page.hud.TextScale));
                    if(format.size!=size){format.size=size;text.textFormat=format;}
                }
                else if (source.rectTransform.rect.height > 0)
                {
                    var format = text.textFormat;
                    int size = Mathf.Max(1, Mathf.RoundToInt(fontSize * height / source.rectTransform.rect.height * binding.fontMultiplier));
                    if (format.size != size) { format.size = size; text.textFormat = format; }
                }
                if (source is TMP_Text aligned && !binding.path.StartsWith("Coins/",StringComparison.Ordinal))
                {
                    int horizontal = (int)aligned.alignment & 255;
                    text.align = horizontal == 2 ? AlignType.Center : horizontal == 4 ? AlignType.Right : AlignType.Left;
                    int vertical = (int)aligned.alignment & ~255;
                    text.verticalAlign = vertical == 256 ? VertAlignType.Top : vertical == 1024 ? VertAlignType.Bottom : VertAlignType.Middle;
                }
            }
        }
        page.hud?.Animate();
    }

    // Unity and FairyGUI use different origin enum orders, despite identical fill methods.
    void SetMirroredSprite(GImage art, Sprite sprite, NTexture replacement)
    {
        var texture = replacement;
        if (texture == null && sprite != null && !textures.TryGetValue(sprite, out texture))
        {
            texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            textures.Add(sprite, texture);
        }
        texture = texture ?? NTexture.Empty;
        if (art.texture != texture) art.texture = texture;
    }

    static int ConvertFillOrigin(UIImage.FillMethod method, int origin)
    {
        switch (method)
        {
            case UIImage.FillMethod.Vertical: return origin == 0 ? (int)OriginVertical.Bottom : (int)OriginVertical.Top;
            case UIImage.FillMethod.Radial90: return origin == 0 ? 2 : origin == 1 ? 0 : origin == 2 ? 1 : 3;
            case UIImage.FillMethod.Radial180: return origin == 0 ? 1 : origin == 1 ? 2 : origin == 2 ? 0 : 3;
            case UIImage.FillMethod.Radial360: return origin == 0 ? 1 : origin == 1 ? 3 : origin == 2 ? 0 : 2;
            default: return origin;
        }
    }

    void HideNativeGraphics()
    {
        if (!active) return;
        foreach (var page in pages)
        {
            page.hud?.HideNative();
            foreach (var binding in page.bindings)
            {
                if(binding.source==null)continue;
                binding.source.canvasRenderer.SetAlpha(0);
                if(!(binding.source is TMP_Text))continue;
                // TMP draws fallback-font glyphs through separate child renderers.
                // Hiding only the main renderer leaves duplicate CJK text visible.
                int childCount=binding.source.transform.childCount;
                if(binding.textChildCount!=childCount)
                {
                    binding.textChildCount=childCount;
                    foreach(var renderer in binding.source.GetComponentsInChildren<CanvasRenderer>(true))
                        if(renderer!=binding.source.canvasRenderer&&!binding.textRenderers.ContainsKey(renderer))
                            binding.textRenderers.Add(renderer,renderer.GetAlpha());
                }
                foreach(var renderer in binding.textRenderers.Keys)if(renderer)renderer.SetAlpha(0);
            }
        }
    }

    static void DisposePage(LivePage page)
    {
        page.hud?.Dispose();
        foreach (var binding in page.bindings)
        {
            if (binding.source != null) { binding.source.canvasRenderer.SetAlpha(binding.nativeAlpha); binding.source.raycastTarget = binding.raycastTarget; }
            foreach(var renderer in binding.textRenderers)if(renderer.Key)renderer.Key.SetAlpha(renderer.Value);
        }
        if (page.layout != null && page.source != null)
        {
            while (page.layout.childCount > 0)
            {
                var child = (RectTransform)page.layout.GetChild(0);
                Vector2 anchored = child.anchoredPosition;
                child.SetParent(page.source,false); child.anchoredPosition = anchored;
            }
            Destroy(page.layout.gameObject);
        }
        page.view.Dispose();
    }

    void Clear()
    {
        active = false;
        if (overlayCamera != null)
        {
            if (addedToStack && overlayBase != null) overlayBase.GetUniversalAdditionalCameraData().cameraStack?.Remove(overlayCamera);
            overlayCamera.GetUniversalAdditionalCameraData().renderType = previousCameraType;
        }
        overlayBase = overlayCamera = null; addedToStack = false;
        foreach (var page in pages) DisposePage(page);
        pages.Clear();
        foreach (var texture in textures.Values) texture.Dispose();
        textures.Clear();
        nextScan = 0;
    }
    void OnDestroy() { if (instance == this) instance = null; }
}
