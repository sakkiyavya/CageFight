using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>Local startup cover, then remote assets before menu Awake/Start; animations for stage loading.</summary>
public sealed class RemoteStartup : MonoBehaviour
{
    public static RemoteStartup Instance { get; private set; }
    public const string PreloadLabel = "StartupPreload";
    public const string MenuAddress = "StartupMenuScene";
    public const string StartupCoverPath = "Assets/Plugins/ByteGame/com.bytedance.starksdk/DefaultTemplate/backgroundlandscape.png";
    public const string StartupCoverShaderPath = "Assets/Runtime/GameManager/StartupCover.shader";
    public const string StageAnimationPath = "Assets/Resource/LocalResource/Animation/Load Anime AP.png";
    private const string Art = "Assets/Resource/LocalResource/Startup/";
    public const string LogoPath = Art + "CageFightLogo.png";
    public const string FontPath = Art + "CageFightStartup.otf";
    public const string ProgressRimPath = Art + "ProgressRim.png";
    public const string ProgressAmberPath = Art + "ProgressAmber.png";
    [SerializeField] private Texture2D startupCover;
    [SerializeField] private Shader startupCoverShader;
    [SerializeField] private Texture2D startupLogo;
    [SerializeField] private Font startupFont;
    [SerializeField] private Sprite progressRim;
    [SerializeField] private Sprite progressAmber;
    [SerializeField] private Sprite[] frames;
    [SerializeField, Min(1)] private float framesPerSecond = 12;

    private Image animationImage;
    private RawImage coverImage;
    private RawImage title;
    private StartupGlint titleGlint, progressGlint;
    private float openingTime;
    private Material coverMaterial;
    private float coverTime;
    private const float CoverLoopSeconds = 6f;
    private static readonly int CoverPhase = Shader.PropertyToID("_CoverPhase");
    private static readonly int MotionWeight = Shader.PropertyToID("_MotionWeight");
    private GameObject overlay;
    private float elapsed;
    private enum StartupLabel { Loading, Initializing, Downloading, Opening, Failed, Retry }
    private bool failed;
    private bool complete;
    private Texture2D chineseLabels;
    private RawImage statusText;
    private Text progressText;
    private Image progressTrack;
    private RectTransform progressFill;
    private RectTransform startupNotice;
    private int lastPercent = -1;
    private StartupLabel shownLabel = StartupLabel.Loading;
    private Button retryButton;
    private GameObject retryEvents;
    private AsyncOperationHandle<EngineerWeaponPreview> previewHandle;
    internal EngineerWeaponPreview WeaponPreview { get; private set; }
    private AsyncOperationHandle<SceneInstance> menu;
    private readonly HashSet<object> loadingOwners = new HashSet<object>();
    private const float LoadingOverlayDelay = 0.18f;
    private double loadingStartedAt;

    /// <summary>正式包复用启动对象；编辑器直开菜单场景时，仅创建本地动画，不执行远程首包流程。</summary>
    public static RemoteStartup GetForStageLoading()
    {
#if UNITY_EDITOR
        if (Instance == null)
        {
            var sprites = new List<Sprite>();
            foreach (var asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(
                         StageAnimationPath))
                if (asset is Sprite sprite) sprites.Add(sprite);
            // 按数字帧号排序，避免第 10 帧排在第 2 帧之前。
            sprites.Sort((a, b) => GetFrameNumber(a).CompareTo(GetFrameNumber(b)));
            if (sprites.Count == 0)
                Debug.LogWarning("[RemoteStartup] 未找到本地加载动画帧。");
            var preview = new GameObject("Stage loading preview").AddComponent<RemoteStartup>();
            preview.frames = sprites.ToArray();
            preview.complete = true;
            preview.CreateOverlay();
            preview.overlay.SetActive(false);
        }
#endif
        return Instance;
    }

#if UNITY_EDITOR
    private static int GetFrameNumber(Sprite sprite)
    {
        string suffix = sprite.name.Substring(sprite.name.LastIndexOf('_') + 1);
        return int.TryParse(suffix, out int number) ? number : 0;
    }
#endif

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>复用首包内置动画；多个加载流程全部结束后才隐藏遮罩。</summary>
    public void ShowLoading(object owner, bool immediate = false)
    {
        if (owner == null || !loadingOwners.Add(owner)) return;
        if (loadingOwners.Count == 1) loadingStartedAt = Time.realtimeSinceStartupAsDouble;
        if (immediate) loadingStartedAt = Time.realtimeSinceStartupAsDouble - LoadingOverlayDelay;
        if (!overlay) return;
        if (!overlay.activeSelf)
        {
            elapsed = 0;
            if (frames != null && frames.Length > 0) animationImage.sprite = frames[0];
        }
        if (complete && immediate) overlay.SetActive(true);
    }

    public void HideLoading(object owner)
    {
        if (owner != null) loadingOwners.Remove(owner);
        if (complete && loadingOwners.Count == 0 && overlay)
            overlay.SetActive(false);
    }

    private IEnumerator Start()
    {
        if (complete) yield break; // 编辑器直开场景只复用动画，不下载或切换菜单。
        CreateOverlay();
        if (!startupCover)
        {
            Fail("Startup cover is missing. Reconfigure the startup scene.");
            yield break;
        }
        if (frames == null || frames.Length == 0)
        {
            Fail("Loading animation has no frames. Reconfigure the startup scene.");
            yield break;
        }
        // Give the local loading screen a frame before starting any network work.
        yield return null;
        yield return LoadMenu();
    }

    private Canvas loadingCanvas;
    private RectTransform loadingContent;

    private void CreateOverlay()
    {
        if (overlay) return;
        var canvasObject = new GameObject("Startup loading", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        overlay = canvasObject;
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        loadingCanvas = canvas;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        var background = new GameObject("Background", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        background.transform.SetParent(canvasObject.transform, false);
        background.color = new Color(0.06f, 0.07f, 0.09f);
        background.rectTransform.anchorMin = Vector2.zero;
        background.rectTransform.anchorMax = Vector2.one;
        background.rectTransform.sizeDelta = Vector2.zero;
        coverImage = new GameObject("Startup cover", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        coverImage.transform.SetParent(canvasObject.transform, false);
        coverImage.texture = startupCover;
        coverImage.raycastTarget = false;
        if (startupCover)
        {
            var fitter = coverImage.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectRatio = (float)startupCover.width / startupCover.height;
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            if (startupCoverShader && startupCoverShader.isSupported)
            {
                coverMaterial = new Material(startupCoverShader);
                coverMaterial.SetFloat(MotionWeight, 0f);
                coverImage.material = coverMaterial;
            }
        }
        loadingContent = new GameObject("Loading controls", typeof(RectTransform)).GetComponent<RectTransform>();
        loadingContent.SetParent(canvasObject.transform, false);
        loadingContent.sizeDelta = scaler.referenceResolution;
        animationImage = new GameObject("Loading animation", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        animationImage.transform.SetParent(loadingContent, false);
        animationImage.rectTransform.sizeDelta = new Vector2(300, 300);
        animationImage.preserveAspect = true;
        chineseLabels = Resources.Load<Texture2D>("StartupTextCn");
        statusText = CreateLabel("Startup status", loadingContent, new Vector2(0, -210), StartupLabel.Loading);
        if (!complete) CreateStartupBranding();
        retryButton = new GameObject("Retry", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
        retryButton.transform.SetParent(loadingContent, false);
        var retryRect = (RectTransform)retryButton.transform;
        retryRect.sizeDelta = new Vector2(180, 55);
        retryRect.anchoredPosition = new Vector2(0, -171);
        retryButton.targetGraphic = retryButton.GetComponent<Image>();
        var retryText = CreateLabel("Retry label", retryButton.transform, Vector2.zero, StartupLabel.Retry);
        retryText.color = Color.black;
        retryButton.onClick.AddListener(() => { if (failed) StartCoroutine(LoadMenu()); });
        retryButton.gameObject.SetActive(false);
        canvasObject.AddComponent<GraphicRaycaster>();
        if (frames != null && frames.Length > 0) animationImage.sprite = frames[0];
        ApplyLoadingVisuals();
    }

    private void CreateStartupBranding()
    {
        // Keep the title in the gap between the boulder and fireball as the cover crops.
        if (startupLogo && startupCover)
        {
            title = new GameObject("笼斗", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            title.transform.SetParent(coverImage.transform, false);
            title.texture = startupLogo;
            title.raycastTarget = false;
            const float width = .279f;
            float height = width * startupLogo.height / startupLogo.width * startupCover.width / startupCover.height;
            var center = new Vector2(.565f, .574f);
            var half = new Vector2(width, height) * .5f;
            title.rectTransform.anchorMin = center - half;
            title.rectTransform.anchorMax = center + half;
            title.rectTransform.sizeDelta = Vector2.zero;
            title.rectTransform.anchoredPosition = Vector2.zero;
            titleGlint = StartupGlint.Create(title.rectTransform, true);
            AnimateBranding(0);
        }

        progressText = CreateText("Download progress", loadingContent, new Vector2(86, -143), new Vector2(86, 36));
        if (startupFont) progressText.font = startupFont;
        progressText.color = statusText.color = new Color32(255, 239, 199, 255);
        foreach (var graphic in new Graphic[] { statusText, progressText })
        {
            var outline = graphic.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color32(22, 11, 6, 255);
            outline.effectDistance = new Vector2(2, -2);
        }
        SetStartupLabel(StartupLabel.Initializing);

        progressTrack = ProgressImage("Progress track", loadingContent, progressRim);
        progressTrack.rectTransform.sizeDelta = new Vector2(510, 30);
        progressTrack.rectTransform.anchoredPosition = new Vector2(0, -184);
        progressFill = ProgressImage("Progress fill", progressTrack.transform, progressAmber).rectTransform;
        progressFill.pivot = new Vector2(0, .5f);
        progressFill.anchorMin = progressFill.anchorMax = new Vector2(0, .5f);
        progressFill.anchoredPosition = new Vector2(8, 0);
        progressFill.sizeDelta = new Vector2(0, 14);
        progressGlint = StartupGlint.Create(progressFill, false);
        progressGlint.enabled = false;
        CreateStartupNotice();
    }

    // This screen is drawn before Addressables is available. Use only the bundled
    // startup font and age mark, including when the connection fails.
    private void CreateStartupNotice()
    {
        var panel = ProgressImage("Startup notice", loadingContent, null);
        startupNotice = panel.rectTransform;
        startupNotice.sizeDelta = new Vector2(872, 132);
        startupNotice.anchoredPosition = new Vector2(0, -279);
        panel.color = new Color32(19, 13, 15, 218);

        void Rule(float x, float y, float width)
        {
            var line = ProgressImage("Gold rule", startupNotice, null);
            line.color = new Color32(197, 144, 76, 185);
            line.rectTransform.sizeDelta = new Vector2(width, 2);
            line.rectTransform.anchoredPosition = new Vector2(x, y);
        }

        void NoticeText(string id, string value, float x, float y, int size, Color32 color)
        {
            var text = CreateText(id, startupNotice, new Vector2(x, y), new Vector2(718, 40));
            text.font = startupFont;
            text.fontSize = size;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = value;
        }

        Rule(0, 65, 872);
        Rule(0, -65, 872);
        var badge = new GameObject("12+ 适龄提示", typeof(RectTransform), typeof(UnityEngine.UI.RawImage))
            .GetComponent<UnityEngine.UI.RawImage>();
        badge.transform.SetParent(startupNotice, false);
        badge.raycastTarget = false;
        badge.texture = Resources.Load<Texture2D>("StartupAge12");
        badge.rectTransform.anchoredPosition = new Vector2(-374, 0);
        if (badge.texture)
            badge.rectTransform.sizeDelta = new Vector2(116f * badge.texture.width / badge.texture.height, 116);
        else
        {
            badge.enabled = false;
            NoticeText("Age fallback", "12+", -374, 0, 42, Color.white);
        }

        const float center = 54;
        Rule(center - 208, 39, 215);
        Rule(center + 208, 39, 215);
        NoticeText("Advice heading", "健康游戏忠告", center, 39, 26, new Color32(255, 211, 137, 255));
        var ivory = new Color32(255, 245, 219, 255);
        NoticeText("Advice line 1", "抵制不良游戏，拒绝盗版游戏。　注意自我保护，谨防受骗上当。", center, 1, 24, ivory);
        NoticeText("Advice line 2", "适度游戏益脑，沉迷游戏伤身。　合理安排时间，享受健康生活。", center, -36, 24, ivory);
    }

    private static UnityEngine.UI.Image ProgressImage(string name, Transform parent, Sprite sprite)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
        image.transform.SetParent(parent, false);
        image.sprite = sprite;
        image.type = UnityEngine.UI.Image.Type.Sliced;
        image.raycastTarget = false;
        return image;
    }

    private void SetStartupLabel(StartupLabel label)
    {
        if (shownLabel == label) return;
        shownLabel = label;
        bool showPercent = !complete && (label == StartupLabel.Downloading || label == StartupLabel.Loading);
        statusText.uvRect = LabelUv(label);
        statusText.rectTransform.anchoredPosition = new Vector2(showPercent ? -36 : 0, complete ? -210 : failed ? -117 : -143);
        if (progressText) progressText.gameObject.SetActive(showPercent);
    }

    private void SetStartupProgress(StartupLabel label, float progress)
    {
        SetStartupLabel(label);
        int percent = Mathf.FloorToInt(Mathf.Clamp01(progress) * 100);
        if (lastPercent == percent) return;
        lastPercent = percent;
        float width = progressTrack.rectTransform.rect.width - 2 * progressFill.anchoredPosition.x;
        progressFill.sizeDelta = new Vector2(width * percent / 100f, progressFill.sizeDelta.y);
        progressGlint.enabled = percent > 0;
        progressText.text = percent + "%";
    }

    private void ApplyLoadingVisuals()
    {
        coverImage.gameObject.SetActive(!complete);
        animationImage.gameObject.SetActive(complete && frames != null && frames.Length > 0);
        if (progressTrack) progressTrack.gameObject.SetActive(!complete && !failed);
        if (complete || failed) SetStartupLabel(failed ? StartupLabel.Failed : StartupLabel.Loading);
    }

    private void Update()
    {
        if (complete && overlay && !overlay.activeSelf && loadingOwners.Count > 0 &&
            Time.realtimeSinceStartupAsDouble - loadingStartedAt >= LoadingOverlayDelay)
            overlay.SetActive(true);
        if (overlay && overlay.activeInHierarchy)
            FairyGuiViewport.FitCanvasPanel(loadingContent, loadingCanvas, false);
        if (!complete && coverImage)
        {
            coverTime += Time.unscaledDeltaTime;
            if (coverMaterial)
            {
                coverMaterial.SetFloat(CoverPhase, Mathf.Repeat(coverTime / CoverLoopSeconds, 1f));
                coverMaterial.SetFloat(MotionWeight, Mathf.Clamp01(coverTime / .35f));
            }
            AnimateBranding(coverTime);
            if (progressGlint && progressGlint.isActiveAndEnabled) progressGlint.Draw(coverTime);
        }
        if (!complete || !overlay || !overlay.activeInHierarchy || !animationImage || frames == null || frames.Length == 0) return;
        elapsed += Time.unscaledDeltaTime;
        animationImage.sprite = frames[(int)(elapsed * framesPerSecond) % frames.Length];
    }

    // Run alongside Addressables. Never hold a completed load for a cosmetic tween.
    private void AnimateBranding(float t)
    {
        if (!title) return;
        float u = Mathf.Clamp01(t / .57f) - 1;
        float spring = u * u * (2.6f * u + 1.6f);
        float leaving = shownLabel == StartupLabel.Opening ? Mathf.SmoothStep(0, 1, (t - openingTime) / .36f) : 0;
        var rect = title.rectTransform;
        rect.localScale = Vector3.one * ((1 + .56f * spring) * (1 - .24f * leaving));
        rect.localRotation = Quaternion.Euler(0, 0, 3.5f * spring);
        rect.anchoredPosition = new Vector2(0, 36 * leaving);
        title.color = new Color(1, 1, 1, Mathf.Clamp01(t / .19f) * (1 - .42f * leaving));
        titleGlint.enabled = t >= .32f && t < 1.42f && leaving == 0;
        if (titleGlint.enabled) titleGlint.Draw(t);
    }

    private IEnumerator LoadMenu()
    {
        failed = false;
        ApplyLoadingVisuals();
        retryButton.gameObject.SetActive(false);
        if (retryEvents) Destroy(retryEvents);
        SetStartupProgress(StartupLabel.Initializing, 0f);
        var initialize = Addressables.InitializeAsync(false);
        yield return initialize;
        bool initialized = initialize.Status == AsyncOperationStatus.Succeeded;
        string error = initialize.OperationException?.Message;
        Addressables.Release(initialize);
        if (!initialized) { Fail(error); yield break; }

        // StartupPreload is also the published level index. Loading every object
        // with that label eagerly decoded the two campaigns and unused legacy art.
        // Fetch only the visible weapon preview and the FairyGUI home layout here.
        previewHandle = Addressables.LoadAssetAsync<EngineerWeaponPreview>("EngineerWeaponPreview");
        FairyGuiMenuBridge.PrepareHome();
        while (!previewHandle.IsDone)
        {
            ShowOperationProgress(previewHandle, .03f, .17f);
            yield return null;
        }
        WeaponPreview = previewHandle.Status == AsyncOperationStatus.Succeeded ? previewHandle.Result : null;
        if (!WeaponPreview || !WeaponPreview.IsComplete())
        {
            error = previewHandle.OperationException?.Message ?? "工程师武器预览资源不完整，请检查 EngineerWeaponPreview。";
            WeaponPreview = null;
            Addressables.Release(previewHandle);
            previewHandle = default;
            Fail(error);
            yield break;
        }

        // Activate only after the preview is valid: menu Awake can query it.
        menu = Addressables.LoadSceneAsync(MenuAddress, LoadSceneMode.Single, true);
        while (!menu.IsDone)
        {
            ShowOperationProgress(menu, .20f, .73f);
            yield return null;
        }
        if (menu.Status != AsyncOperationStatus.Succeeded)
        {
            WeaponPreview = null;
            error = menu.OperationException?.Message;
            Addressables.Release(menu);
            menu = default;
            Addressables.Release(previewHandle);
            previewHandle = default;
            Fail(error);
            yield break;
        }
        openingTime = coverTime;
        SetStartupProgress(StartupLabel.Opening, .96f);
        yield return null;
        // The menu bridge and portrait have separate leases. A full bar means
        // both are ready, including after a failed download and retry.
        while (loadingOwners.Count > 0)
            yield return null;

        SetStartupProgress(StartupLabel.Opening, 1f);
        FinishStartup();
        var resources = ResourceManager.Instance;
        if (resources) resources.StartCoroutine(resources.WarmBattleAssets());
    }

    private void ShowOperationProgress(AsyncOperationHandle operation, float start, float weight)
    {
        var status = operation.GetDownloadStatus();
        bool downloading = status.TotalBytes > status.DownloadedBytes;
        float fraction = status.TotalBytes > 0 ? status.Percent : operation.PercentComplete;
        // Unity can discover further dependencies during a load. Never move backwards.
        SetStartupProgress(downloading ? StartupLabel.Downloading : StartupLabel.Loading,
            Mathf.Max(lastPercent / 100f, start + weight * fraction));
    }

    private void FinishStartup()
    {
        complete = true;
        elapsed = 0;
        ApplyLoadingVisuals();
        coverImage.texture = null;
        coverImage.material = null;
        startupCover = null;
        if (coverMaterial) Destroy(coverMaterial);
        coverMaterial = null;
        Destroy(coverImage.gameObject);
        Destroy(progressText.gameObject);
        Destroy(progressTrack.gameObject);
        Destroy(retryButton.gameObject);
        Destroy(startupNotice.gameObject);
        startupLogo = null;
        startupFont = null;
        progressRim = progressAmber = null;
        overlay.SetActive(false);
    }

    private void Fail(string error)
    {
        failed = true;
        ApplyLoadingVisuals();
        retryButton.gameObject.SetActive(true);
        if (!EventSystem.current)
        {
            retryEvents = new GameObject("Startup retry input", typeof(EventSystem), typeof(StandaloneInputModule));
            retryEvents.transform.SetParent(transform, false);
        }
        Debug.LogError("[RemoteStartup] " + error);
    }

    // Small built-in labels remain readable while remote fonts and bundles are unavailable.
    private static Rect LabelUv(StartupLabel label) => new Rect(0f, 1f - ((int)label + 1) * .125f, 1f, .125f);

    private RawImage CreateLabel(string name, Transform parent, Vector2 position, StartupLabel label)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        image.transform.SetParent(parent, false);
        image.rectTransform.anchoredPosition = position;
        image.rectTransform.sizeDelta = new Vector2(512, 32);
        image.texture = chineseLabels;
        image.uvRect = LabelUv(label);
        image.raycastTarget = false;
        image.enabled = chineseLabels != null;
        return image;
    }

    private static Text CreateText(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.rectTransform.anchoredPosition = position;
        text.rectTransform.sizeDelta = size;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 24;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        return text;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (coverMaterial) Destroy(coverMaterial);
        if (previewHandle.IsValid()) Addressables.Release(previewHandle);
        if (menu.IsValid()) Addressables.Release(menu);
    }
}
