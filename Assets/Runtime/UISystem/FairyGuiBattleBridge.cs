using System;
using System.Collections.Generic;
using FairyGUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using UIImage = UnityEngine.UI.Image;

/// <summary>
/// Hosts the FairyGUI battle HUD and renders the separate training and result panels.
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
        public CanvasGroup[] groups;
        public int textChildCount=-1;
        public readonly Dictionary<CanvasRenderer,float> textRenderers=new Dictionary<CanvasRenderer,float>();
    }
    sealed class LivePage
    {
        public Transform source;
        public bool result;
        public RectTransform layout;
        public Canvas canvas;
        public GComponent view;
        public readonly List<Binding> bindings = new List<Binding>();
    }
    static FairyGuiBattleBridge instance;
    readonly List<LivePage> pages = new List<LivePage>();
    readonly Dictionary<Sprite, NTexture> textures = new Dictionary<Sprite, NTexture>();
    readonly Vector3[] corners = new Vector3[4];
    Catalog catalog;
    FairyGuiBattleHudLayout hud;
    FairyGuiSettingsPanel settings;
    bool warnedMissingControls;
    bool entryGuideChecked;
    GuideDialoguePlayer entryGuide;
    BattleContextHints contextHints;
    string pendingHero;
    float pendingHeroUntil;

    internal static bool InMovementArea(Vector2 screenPoint) =>
        instance != null && instance.hud != null && instance.hud.InMovementArea(screenPoint);

    internal static bool IsCampTarget(BuildingTraining target) =>
        instance != null && !instance.EntryGuideOpen && instance.hud?.ModalOpen == false &&
        instance.contextHints?.IsCampTarget(target) == true;

    internal static bool BlocksWorldPointer(Vector2 screenPoint) =>
        instance != null && (instance.EntryGuideOpen || instance.contextHints?.BlocksWorld(screenPoint) == true || (instance.hud != null && instance.hud.BlocksWorldPoint(screenPoint)));

    internal static float FirstInterval(BuildingTraining source, float seconds) =>
        instance?.contextHints?.FirstInterval(source,seconds) ?? seconds;
    internal static bool AllowsBuilding(int index) => instance?.contextHints?.AllowsBuilding(index) ?? true;
    internal static bool AllowsSlot(TroopTrainingSlot slot) => instance?.contextHints?.AllowsSlot(slot) ?? true;

    internal static bool IsEntryGuideOpen => instance != null && instance.EntryGuideOpen;

    // 首战教学可能持有暂停。在设置记录原速前先释放它，避免下一帧提示隐藏时意外恢复战斗。
    internal static void SuspendHintsForSettings() => instance?.contextHints?.Suspend();

    private bool EntryGuideOpen => hud?.OpeningRuleVisible == true || (entryGuide && entryGuide.IsBattleGuidePlaying);

    internal static void CancelActiveInput()
    {
        if (instance != null) instance.hud?.CancelTouches();
    }
    float nextScan;
    TroopTrainingPanel boundTrainingPanel;
    bool active;
    Camera overlayBase, overlayCamera;
    CameraRenderType previousCameraType;
    CameraClearFlags previousClearFlags;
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

    void OnEnable() { Canvas.willRenderCanvases += HideNativeGraphics; MainBaseHeroSummoning.EnemyHeroSummoned += OnEnemyHeroSummoned; }
    void OnDisable() { Canvas.willRenderCanvases -= HideNativeGraphics; MainBaseHeroSummoning.EnemyHeroSummoned -= OnEnemyHeroSummoned; Clear(); }
    void OnApplicationFocus(bool focused) { if (!focused) hud?.CancelTouches(); }
    bool suspended;
    void OnApplicationPause(bool paused)
    {
        suspended = paused;
        if (!paused) return;
        hud?.CancelTouches();
        contextHints?.Suspend();
    }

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
        if (fsm.CurrentStateEnum == GameState.Gameplay && !fsm.IsTransitioning)
        {
            if (hud == null)
            {
                var controls = FindObjectOfType<FairyGuiBattleControls>();
                if (controls != null)
                {
                    if (!settings) settings = gameObject.AddComponent<FairyGuiSettingsPanel>();
                    hud = new FairyGuiBattleHudLayout(controls, settings, Texture);
                    contextHints = new BattleContextHints(hud);
                    if (!string.IsNullOrEmpty(pendingHero) && Time.unscaledTime < pendingHeroUntil)
                        contextHints.AnnounceEnemyHero(pendingHero);
                    pendingHero = null;
                }
                else if (!warnedMissingControls)
                {
                    Debug.LogError("[Battle] Missing FairyGuiBattleControls in the gameplay scene.");
                    warnedMissingControls = true;
                }
            }
            if (hud != null && !hud.TickRules(suspended)) ShowEntryGuide(fsm.CurrentStageConfig);
            hud?.Update();
        }
        else
        {
            ClearEntryGuide();
            // During loading, retain a just-arrived notification until the HUD is attached.
            if (hud != null || fsm.CurrentStateEnum == GameState.GameOver) ClearContextHints();
            hud?.Dispose();
            hud = null;
        }
        for (int i = pages.Count - 1; i >= 0; i--)
            if (pages[i].source == null) { DisposePage(pages[i]); pages.RemoveAt(i); }
        // 首次点击才会实例化训练面板。先同步显示，再计算高亮，避免出现指向空地的手势。
        if (Time.unscaledTime >= nextScan || boundTrainingPanel != TroopTrainingPanel.Instance)
        {
            boundTrainingPanel = TroopTrainingPanel.Instance;
            nextScan = Time.unscaledTime + .25f;
            Scan();
        }
        foreach (var page in pages) UpdatePage(page);
        if (hud != null)
            contextHints?.Tick(fsm.CurrentStageConfig, hud.ModalOpen || DialogueManager.IsInputBlocked || suspended);
        if (hud != null || pages.Count > 0) FairyGuiCameraVisibility.Refresh();
    }

    private void ShowEntryGuide(StageConfig stage)
    {
        if (entryGuideChecked || DialogueManager.IsInputBlocked || Time.timeScale <= 0f) return;
        entryGuideChecked = true;
        if (!stage || (stage.stageId >= 1 && stage.stageId <= 7) || !GuideDialoguePlayer.HasBattleGuide(stage)) return;
        entryGuide = FairyGuiMenuServices.Ensure().Guide;
        if (entryGuide.TryPlayBattle(stage))
            hud?.CancelTouches();
    }

    internal static void ShowFirstSpellHint(SpellDefinition spell)
    {
        var bridge = instance;
        var fsm = SceneFSM.Instance;
        var player = UserGlobalInfo.Instance;
        var stage = fsm ? fsm.CurrentStageConfig : null;
        if (!bridge || bridge.contextHints == null || !spell || !player || !stage ||
            stage.stageId < 1 || stage.stageId > 8 ||
            fsm.CurrentStateEnum != GameState.Gameplay || fsm.IsTransitioning ||
            GlobalRuleManager.IsMasterMode || player.IsStageCleared(stage.stageId,false) ||
            player.FirstSpellGuideSeen ||
            bridge.EntryGuideOpen || DialogueManager.IsInputBlocked || Time.timeScale <= 0f)
            return;

        if (bridge.contextHints.ShowSpell(spell)) player.MarkFirstSpellGuideSeen();
    }

    private void OnEnemyHeroSummoned(TroopDefinition hero)
    {
        var fsm = SceneFSM.Instance;
        if (!hero || !fsm || fsm.CurrentStateEnum != GameState.Gameplay ||
            (GameOverManager.Instance && GameOverManager.Instance.IsGameOver)) return;

        string name = string.IsNullOrWhiteSpace(hero.DisplayName) ? hero.Id : hero.DisplayName;
        if (contextHints != null) contextHints.AnnounceEnemyHero(name);
        else
        {
            pendingHero = name;
            pendingHeroUntil = Time.unscaledTime + 5.3f;
        }
    }

    private void ClearContextHints()
    {
        contextHints?.Dispose();
        contextHints = null;
        pendingHero = null;
        pendingHeroUntil = 0f;
    }
    private void ClearEntryGuide()
    {
        if (entryGuide) entryGuide.StopBattleGuide();
        entryGuide = null;
        entryGuideChecked = false;
    }

    void EnsureCameraOverlay()
    {
        if (overlayCamera != null) return;
        var camera = StageCamera.main;
        var world = Camera.main;
        if (camera == null || world == null || camera == world) return;
        var data = camera.GetUniversalAdditionalCameraData();
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.OpenGLES2)
        {
            // Render the two cameras directly to the backbuffer. A URP 2D stack
            // needs an intermediate color and depth target even without post effects.
            previousCameraType = data.renderType;
            previousClearFlags = camera.clearFlags;
            data.renderType = CameraRenderType.Base;
            camera.clearFlags = CameraClearFlags.Nothing;
            overlayBase = world;
            overlayCamera = camera;
            return;
        }

        var stack = world.GetUniversalAdditionalCameraData().cameraStack;
        if (stack == null) return;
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
            if (definition.component == "BattleHUD" || definition.component == "BattleJoystick") continue;
            // Current settlement owns its own presentation. Some catalogs still name its retired package item.
            if (definition.source == "GameOverCanvas" &&
                (BattleResultPresentation.IsOpen || SceneFSM.Instance.CurrentStateEnum != GameState.GameOver ||
                 UIPackage.GetByName("Battle")?.GetItemByName(definition.component) == null)) continue;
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
                    groups = graphic.GetComponentsInParent<CanvasGroup>(true) });
            }
            // Attach only after bindings exist; a missing package never blanks native UI.
            if (page.bindings.Count == 0) { view.Dispose(); continue; }
            if (page.result)
            {
                // Legacy result art was authored on a 2400x1350 plate under a
                // scaled Canvas. Fit the input and presentation together.
                var children = new List<RectTransform>();
                foreach (Transform child in source) if (child is RectTransform rect) children.Add(rect);
                page.layout = new GameObject("BattleResultLayout", typeof(RectTransform)).GetComponent<RectTransform>();
                page.canvas = source.GetComponentInParent<Canvas>();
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
        if (page.view.visible && page.layout != null)
            FairyGuiViewport.FitCanvasPanel(page.layout, page.canvas, true);
        page.view.SetSize(GRoot.inst.width, GRoot.inst.height);
        foreach (var binding in page.bindings)
        {
            var source = binding.source;
            var view = binding.view;
            if (source == null) { view.visible = false; continue; }
            source.raycastTarget = binding.raycastTarget && page.view.visible && (hud == null || !hud.ModalOpen);
            view.visible = source.isActiveAndEnabled && page.view.visible;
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
                if (!binding.spriteInitialized || binding.lastSprite != sprite)
                {
                    binding.spriteInitialized = true;
                    binding.lastSprite = sprite;
                    art.texture = Texture(sprite) ?? NTexture.Empty;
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
                art.fillMethod = image.type == UIImage.Type.Filled ? (FillMethod)((int)image.fillMethod + 1) : FillMethod.None;
                art.fillOrigin = ConvertFillOrigin(image.fillMethod, image.fillOrigin);
                art.fillClockwise = image.fillClockwise;
                art.fillAmount = image.fillAmount;

            }
            else if (view is GTextField text)
            {
                string value = source is TMP_Text tmp ? tmp.text : source is UnityEngine.UI.Text legacy ? legacy.text : "";
                if (binding.lastText != value) { text.text = value; binding.lastText = value; }
                text.color = binding.authoredColor * new Color(source.color.r, source.color.g, source.color.b, 1);
                float fontSize = source is TMP_Text tmpFont ? tmpFont.fontSize : source is UnityEngine.UI.Text legacyFont ? legacyFont.fontSize : text.textFormat.size;
                if (source.rectTransform.rect.height > 0)
                {
                    var format = text.textFormat;
                    int size = Mathf.Max(1, Mathf.RoundToInt(fontSize * height / source.rectTransform.rect.height * binding.fontMultiplier));
                    if (format.size != size) { format.size = size; text.textFormat = format; }
                }
                if (source is TMP_Text aligned)
                {
                    int horizontal = (int)aligned.alignment & 255;
                    text.align = horizontal == 2 ? AlignType.Center : horizontal == 4 ? AlignType.Right : AlignType.Left;
                    int vertical = (int)aligned.alignment & ~255;
                    text.verticalAlign = vertical == 256 ? VertAlignType.Top : vertical == 1024 ? VertAlignType.Bottom : VertAlignType.Middle;
                }
            }
        }
    }

    NTexture Texture(Sprite sprite)
    {
        if (!sprite) return null;
        if (!textures.TryGetValue(sprite, out var texture))
        {
            texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            textures.Add(sprite, texture);
        }
        return texture;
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
        ClearEntryGuide();
        ClearContextHints();
        hud?.Dispose();
        hud = null;
        warnedMissingControls = false;
        if (overlayCamera != null)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.OpenGLES2)
            {
                overlayCamera.clearFlags = previousClearFlags;
            }
            else if (addedToStack && overlayBase != null)
            {
                overlayBase.GetUniversalAdditionalCameraData().cameraStack?.Remove(overlayCamera);
            }
            overlayCamera.GetUniversalAdditionalCameraData().renderType = previousCameraType;
        }
        overlayBase = overlayCamera = null; addedToStack = false;
        foreach (var page in pages) DisposePage(page);
        pages.Clear();
        foreach (var texture in textures.Values) texture.Dispose();
        textures.Clear();
        nextScan = 0;
        boundTrainingPanel = null;
    }
    void OnDestroy()
    {
        if (active) Clear();
        if (instance == this) instance = null;
    }
}
