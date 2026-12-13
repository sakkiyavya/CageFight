using System.Collections;
using System.Collections.Generic;
using FairyGUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UIImage = UnityEngine.UI.Image;

/// <summary>
/// 选关和入场引导共用的头像对白表现。
/// 时序（每条）：导游头像弹入并换成条目头像 → 对话背景+文本弹出并播放条目音频
/// → 巴巴博士逐字显示字幕 → 气泡上飘、淡出 → 下一条。无对话的关卡不弹。
/// 订阅 StageButton.Selected（与 StageSelectSelection 共用同一事件源）；
/// 离开关卡选择界面（FSM 状态变化）时自动停止并隐藏。
/// </summary>
[DisallowMultipleComponent]
public sealed class GuideDialoguePlayer : MonoBehaviour
{
    [Header("表现对象")]
    [SerializeField] private UIImage guideAvatar;             // Guide 导游头像（按条目换 Sprite）。
    [SerializeField] private UIImage guideSayBackground;      // Guide say 对话背景。
    [SerializeField] private TextMeshProUGUI dialogueText;  // 背景内的对话文本。

    [Header("动画参数")]
    [SerializeField, Min(0.05f)] private float avatarPopDuration = 0.35f;   // 头像弹入时长。
    [SerializeField, Min(0f)] private float avatarHoldDelay = 0.15f;        // 头像弹出后到对话出现的间隔。
    [SerializeField, Min(0.5f)] private float lineDuration = 1.8f;          // 单条对话上飘 + 淡出总时长。
    [SerializeField, Min(0f)] private float riseDistance = 60f;             // 文本上飘距离（画布单位）。
    [SerializeField, Range(0f, 1f)] private float fadeStart = 0.55f;        // 从总时长多少比例开始淡出。
    [SerializeField, Min(0f)] private float lineInterval = 0.25f;           // 两条对话之间的间隔。
    private const float DoctorCharacterDelay = 0.055f;
    private const float DoctorPunctuationDelay = 0.12f;

    private StageConfig _config;
    private Coroutine _sequence;
    private bool _playing;
    private Vector3 _avatarBaseScale;
    private Vector3 _sayBaseScale;
    private Vector2 _sayBasePos;
    private CanvasGroup _sayGroup;   // Guide say 的 CanvasGroup（整体淡出用；缺失时退化到分别淡出）。
    private Canvas _fairyOverlay;
    private RectTransform _overlayContent;
    private GComponent _fairyView;
    private GLoader _fairyAvatar;
    private GComponent _fairyBubble;
    private GTextField _fairyText;
    private NTexture _fairyAvatarTexture;
    private float _fairyBubbleBaseX;
    private float _fairyBubbleBaseY;
    private GComponent _battleOverlay;
    private GGraph _battleShade;
    private GTextField _advancePrompt;
    private bool _advanceRequested;
    private float _previousTimeScale;
    private int _voiceRequest;

    public Canvas PresentationCanvas => _fairyOverlay;
    public GComponent FairyGuiPresentation => _fairyView;
    public bool IsPlaying => _playing;
    internal bool IsBattleGuidePlaying => _battleOverlay != null;
    public void ConfigureTimings(FairyGuiMenuData data)
    {
        avatarPopDuration=data.avatarPopDuration;avatarHoldDelay=data.avatarHoldDelay;
        lineDuration=data.lineDuration;riseDistance=data.riseDistance;
        fadeStart=data.fadeStart;lineInterval=data.lineInterval;
    }

    private void Awake()
    {
        StageButton.Selected += OnStageSelected;
        StageConfigLoader.PageTurned += StopMenuSequence;
        if (guideAvatar != null)
            _avatarBaseScale = guideAvatar.rectTransform.localScale;
        if (guideSayBackground != null)
        {
            _sayBaseScale = guideSayBackground.rectTransform.localScale;
            _sayBasePos = guideSayBackground.rectTransform.anchoredPosition;
            _sayGroup = guideSayBackground.GetComponent<CanvasGroup>();
        }
        HideAll();
    }

    private void OnDestroy()
    {
        StageButton.Selected -= OnStageSelected;
        StageConfigLoader.PageTurned -= StopMenuSequence;
        StopSequence();
        ReleaseFairyAvatarTexture();
        if (_fairyOverlay != null) Destroy(_fairyOverlay.gameObject);
    }

    private void OnDisable()
    {
        StopSequence();
        if (_fairyOverlay != null) _fairyOverlay.enabled = false;
    }

    /// <summary>Keep the existing guide presentation above the FairyGUI selection camera.</summary>
    public void SetFairyGuiPresentation(GComponent presentation)
    {
        StopSequence();
        if (IsFairyObjectAlive(_fairyView))
            _fairyView.visible = false;

        if (!IsFairyObjectAlive(presentation)) presentation = null;
        _fairyView = presentation;
        // Editor-only portrait follows Avatar layout; runtime uses the dialogue entry sprite.
        GObject preview = presentation?.GetChild("AvatarPreview");
        if (preview != null) preview.visible = false;
        _fairyAvatar = presentation?.GetChild("Avatar")?.asLoader;
        _fairyBubble = presentation?.GetChild("DialogueBubble")?.asCom;
        _fairyText = _fairyBubble?.GetChild("Text")?.asTextField;
        if (_fairyBubble != null)
        {
            _fairyBubbleBaseX = _fairyBubble.x;
            _fairyBubbleBaseY = _fairyBubble.y;
        }
        if (_fairyView != null)
        {
            _fairyView.touchable = false;
            _fairyView.visible = false;
        }
    }

    /// <summary>Legacy uGUI overlay fallback used only when no FairyGUI component is supplied.</summary>
    public void SetFairyGuiPresentation(bool enabled)
    {
        if (IsBattleGuidePlaying) return;
        if (!enabled && _fairyView != null)
        {
            StopSequence();
            if (IsFairyObjectAlive(_fairyView)) _fairyView.visible = false;
            _fairyView = null;
            _fairyAvatar = null;
            _fairyBubble = null;
            _fairyText = null;
            ReleaseFairyAvatarTexture();
        }
        if (enabled && _fairyOverlay == null && guideAvatar != null && guideSayBackground != null)
        {
            var host = new GameObject("StageGuideOverlay", typeof(RectTransform), typeof(Canvas));
            _fairyOverlay = host.GetComponent<Canvas>();
            _fairyOverlay.renderMode = RenderMode.ScreenSpaceOverlay;
            _fairyOverlay.sortingOrder = 30000;
            var content = new GameObject("GuideContent", typeof(RectTransform));
            _overlayContent = content.GetComponent<RectTransform>();
            _overlayContent.SetParent(host.transform, false);
            _overlayContent.anchorMin = _overlayContent.anchorMax = Vector2.zero;
            _overlayContent.pivot = Vector2.zero;
            _overlayContent.sizeDelta = new Vector2(1920, 824);
            ConfigureGuideRect(guideAvatar.rectTransform, new Vector2(110, 100), new Vector2(180, 180));
            ConfigureGuideRect(guideSayBackground.rectTransform, new Vector2(520, 110), new Vector2(620, 160));
            _avatarBaseScale = _sayBaseScale = Vector3.one;
            _sayBasePos = guideSayBackground.rectTransform.anchoredPosition;
            guideAvatar.preserveAspect = true;
            foreach (UnityEngine.UI.Graphic graphic in host.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                graphic.raycastTarget = false;
            LayoutOverlay();
        }
        if (_fairyOverlay != null) _fairyOverlay.enabled = enabled;
        if (!enabled) StopSequence();
    }

    private void ConfigureGuideRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.SetParent(_overlayContent, false);
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }

    private void LateUpdate()
    {
        if (_fairyOverlay != null && _fairyOverlay.enabled) LayoutOverlay();
        if (IsBattleGuidePlaying) LayoutBattleGuide();
    }

    private void LayoutOverlay()
    {
        Rect safe = FairyGuiViewport.ScreenSafe;
        _overlayContent.anchoredPosition = safe.position;
        float scale = Mathf.Min(safe.width / 1920f, safe.height / 824f);
        _overlayContent.localScale = new Vector3(scale, scale, 1);
    }

    private void Update()
    {
        // 离开关卡选择界面（点 GO 进加载/局内、X 回主菜单）时停止对话并隐藏。
        if (!_playing)
            return;

        SceneFSM fsm = SceneFSM.Instance;
        if (IsBattleGuidePlaying)
        {
            if (!fsm || fsm.CurrentStateEnum != GameState.Gameplay) StopSequence();
        }
        else if (GlobalRuleManager.IsMasterMode ||
            (fsm != null && fsm.CurrentStateEnum != GameState.StageSelect))
            StopSequence();
    }

    private void OnStageSelected(StageButton button)
    {
        if (button == null)
            return;

        PlayStage(button.Config);
    }

    /// <summary>Shared entry point for native uGUI buttons and FairyGUI stage buttons.</summary>
    public void PlayStage(StageConfig config)
    {
        if (IsBattleGuidePlaying) return;
        if (GlobalRuleManager.IsMasterMode)
        {
            StopSequence();
            return;
        }

        if (config == null || config.guideDialogues == null || config.guideDialogues.Count == 0)
        {
            StopSequence();   // 无对话的关卡：清掉正在播放的对话。
            return;
        }

        if (_config == config && _playing)
            return;   // 同一关播放中重复点击不重播。

        StopSequence();
        _config = config;
        if (guideAvatar != null) guideAvatar.rectTransform.localRotation = Quaternion.identity;
        _sequence = StartCoroutine(PlaySequence(config.guideDialogues));
    }

    internal static bool HasBattleGuide(StageConfig config) =>
        config && config.battleGuideDialogues != null &&
        config.battleGuideDialogues.Exists(line => line != null && !string.IsNullOrWhiteSpace(line.text));

    internal bool TryPlayBattle(StageConfig config) =>
        HasBattleGuide(config) && TryPlayBattleLines(config.battleGuideDialogues);

    internal bool TryPlayBattleLines(IReadOnlyList<GuideDialogueEntry> lines)
    {
        if (lines == null || lines.Count == 0 || !isActiveAndEnabled || IsBattleGuidePlaying) return false;
        if (!FairyGuiPackageLoader.EnsureReady("StageSelect"))
        {
            Debug.LogWarning("[GuideDialoguePlayer] 入场引导界面资源尚未就绪，已跳过本次引导。", this);
            return false;
        }

        var presentation = UIPackage.CreateObject("StageSelect", "GuideDialogue")?.asCom;
        if (presentation?.GetChild("DialogueBubble")?.asCom?.GetChild("Text")?.asTextField == null)
        {
            presentation?.Dispose();
            Debug.LogWarning("[GuideDialoguePlayer] 入场引导缺少对白组件。", this);
            return false;
        }

        SetFairyGuiPresentation(presentation);
        _battleOverlay = new GComponent { name = "BattleEntryGuide", opaque = true, sortingOrder = 10002 };
        _battleShade = new GGraph { touchable = false };
        _battleOverlay.AddChild(_battleShade);
        _battleOverlay.AddChild(presentation);

        _advancePrompt = new GTextField
        {
            name = "AdvancePrompt", text = "点击继续", visible = false, touchable = false,
            verticalAlign = VertAlignType.Middle, autoSize = AutoSizeType.None,
            textFormat = new TextFormat { font = "Noto Sans SC Medium", size = 25, color = Color.white, align = AlignType.Center }
        };
        float promptY = _fairyBubbleBaseY + _fairyBubble.height + 6f;
        _advancePrompt.SetXY(_fairyBubbleBaseX, promptY);
        _advancePrompt.SetSize(_fairyBubble.width, 42f);
        presentation.SetSize(presentation.width, promptY + _advancePrompt.height);
        presentation.AddChild(_advancePrompt);

        _battleOverlay.onClick.Add(() =>
        {
            if (_fairyBubble.visible) _advanceRequested = true;
        });
        GRoot.inst.AddChild(_battleOverlay);
        LayoutBattleGuide();
        _previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        _sequence = StartCoroutine(PlaySequence(lines));
        return true;
    }

    private void LayoutBattleGuide()
    {
        Vector2 size = GRoot.inst.size;
        _battleOverlay.SetSize(size.x, size.y);
        if (_battleShade.size != size)
            _battleShade.DrawRect(size.x, size.y, 0, Color.clear, new Color(0f, 0f, 0f, .40f));

        Rect safe = FairyGuiViewport.RootSafe;
        float margin = safe.width * .07f;
        safe.xMin += margin;
        safe.xMax -= margin;
        FairyGuiViewport.FitCentered(_fairyView, safe, 1.2f);
    }

    internal void StopBattleGuide()
    {
        if (IsBattleGuidePlaying) StopSequence();
    }

    private void StopMenuSequence()
    {
        if (!IsBattleGuidePlaying) StopSequence();
    }

    private IEnumerator PlaySequence(IReadOnlyList<GuideDialogueEntry> entries)
    {
        _playing = true;
        if ((_fairyBubble == null || _fairyText == null) && (guideSayBackground == null || dialogueText == null))
            Debug.LogWarning("[GuideDialoguePlayer] guideSayBackground/dialogueText 未配置，对话无法显示。", this);

        for (int i = 0; i < entries.Count; i++)
        {
            GuideDialogueEntry entry = entries[i];
            if (entry == null || string.IsNullOrWhiteSpace(entry.text))
                continue;

            Sprite avatar = null;
            var resources = ResourceManager.Instance;
            if (!string.IsNullOrEmpty(entry.avatarSpriteKey) && resources)
            {
                avatar = resources.GetSprite(entry.avatarSpriteKey);
                if (!avatar && !IsBattleGuidePlaying)
                {
                    // Selecting another stage stops the dialogue, but the shared portrait can finish loading.
                    yield return resources.StartCoroutine(resources.LoadPresentationSprite(entry.avatarSpriteKey));
                    if (resources) avatar = resources.GetSprite(entry.avatarSpriteKey);
                }
            }

            // 语音从头像弹入时开始，覆盖头像出场和字幕前的停顿。
            PlayAudio(entry.audioKey);

            // FairyGUI 组件存在时优先驱动包内对象，否则使用原 uGUI 头像。
            if (_fairyAvatar != null)
            {
                if (avatar != null)
                {
                    SetFairyAvatar(avatar);
                    _fairyView.visible = true;
                    _fairyAvatar.visible = true;
                    yield return AvatarEntrance(_fairyAvatar, avatarPopDuration);
                }
                else
                {
                    _fairyAvatar.visible = false;
                }
            }
            else if (guideAvatar != null)
            {
                if (avatar != null)
                {
                    guideAvatar.sprite = avatar;
                    guideAvatar.gameObject.SetActive(true);
                    yield return AvatarEntrance(guideAvatar.rectTransform, _avatarBaseScale, avatarPopDuration);
                }
                else guideAvatar.gameObject.SetActive(false);
            }

            if (avatarHoldDelay > 0f)
                yield return new WaitForSecondsRealtime(avatarHoldDelay);

            // Guide 图集里巴巴博士的四个表情。其他角色和无头像的规则提示仍整句显示。
            bool typeLine = entry.avatarSpriteKey is "Guide_8" or "Guide_9" or "Guide_18" or "Guide_19";
            string initialText = typeLine ? string.Empty : entry.text;
            if (_fairyBubble != null && _fairyText != null)
            {
                _fairyView.visible = true;
                _fairyText.text = initialText;
                _fairyText.color = Color.black;
                _fairyBubble.alpha = 1f;
                _fairyBubble.SetXY(_fairyBubbleBaseX, _fairyBubbleBaseY);
                _fairyBubble.visible = true;
                yield return PopIn(_fairyBubble, 0.22f);
                if (typeLine)
                {
                    _advanceRequested = false;
                    yield return TypeDoctorLine(entry.text);
                }
                if (IsBattleGuidePlaying)
                {
                    _advanceRequested = false;
                    _advancePrompt.visible = true;
                    yield return new WaitUntil(() => _advanceRequested);
                    _advancePrompt.visible = false;
                }
                yield return RiseAndFadeFairy(IsBattleGuidePlaying ? .18f : lineDuration);
                _fairyBubble.visible = false;
            }
            else if (guideSayBackground != null && dialogueText != null)
            {
                dialogueText.text = initialText;
                dialogueText.maxVisibleCharacters = int.MaxValue;
                dialogueText.color = Color.black;   // 对话文本为黑色。
                if (_sayGroup != null)
                    _sayGroup.alpha = 1f;
                guideSayBackground.rectTransform.anchoredPosition = _sayBasePos;
                guideSayBackground.gameObject.SetActive(true);
                yield return PopIn(guideSayBackground.rectTransform, _sayBaseScale, 0.22f);
                if (typeLine)
                    yield return TypeDoctorLine(entry.text);

                // 3) 整个对话框（背景 + 文本）渐上飘、整体淡出，然后隐藏背景。
                yield return RiseAndFade();
                guideSayBackground.gameObject.SetActive(false);
            }

            if (lineInterval > 0f)
                yield return new WaitForSecondsRealtime(lineInterval);
        }

        // 导游头像退场：缩小到消失后隐藏。
        if (_fairyAvatar != null)
        {
            yield return ScaleDown(_fairyAvatar, 0.25f);
            _fairyAvatar.visible = false;
            if (_fairyView != null) _fairyView.visible = false;
        }
        else if (guideAvatar != null)
        {
            yield return ScaleDown(guideAvatar.rectTransform, _avatarBaseScale, 0.25f);
            guideAvatar.gameObject.SetActive(false);
        }

        _playing = false;
        _sequence = null;
        CloseBattleGuide();
    }

    // 先排好整句再逐字显示，换行时文字不会跳动。随对白主协程一同停止。
    private IEnumerator TypeDoctorLine(string line)
    {
        TypingEffect typing = null;
        if (_fairyText != null)
        {
            _fairyText.text = line;
            typing = new TypingEffect(_fairyText);
            typing.Start();
        }
        else
        {
            dialogueText.maxVisibleCharacters = 0;
            dialogueText.text = line;
        }

        float remaining = 0f;
        for (int i = 0; i < line.Length; i++)
        {
            if (char.IsWhiteSpace(line[i])) continue;
            while (remaining > 0f && !(IsBattleGuidePlaying && _advanceRequested))
            {
                yield return null;
                remaining -= Time.unscaledDeltaTime;
            }
            // 入场引导中首次点击补全本句，再次点击才切换到下一句。
            if (IsBattleGuidePlaying && _advanceRequested) break;
            if (typing != null)
            {
                if (!typing.Print()) break;
            }
            else
                dialogueText.maxVisibleCharacters = i + 1;

            remaining += DoctorCharacterDelay;
            if ("，。！？；：、!?".IndexOf(line[i]) >= 0)
                remaining += DoctorPunctuationDelay;
        }
        if (typing != null) typing.Cancel();
        else dialogueText.maxVisibleCharacters = int.MaxValue;
    }

    /// <summary>退场动画：从基准缩放平滑缩小到 0（缩小到消失），结束后复位基准缩放。</summary>
    private static IEnumerator ScaleDown(RectTransform rt, Vector3 baseScale, float duration)
    {
        if (rt == null)
            yield break;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            rt.localScale = baseScale * (1f - t);
            yield return null;
        }

        rt.localScale = baseScale;
    }

    private static IEnumerator ScaleDown(GObject obj, float duration)
    {
        if (obj == null)
            yield break;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float scale = 1f - Mathf.Clamp01(elapsed / duration);
            obj.SetScale(scale, scale);
            yield return null;
        }
        obj.SetScale(1f, 1f);
    }

    /// <summary>缩放弹入：0 倍带回弹过冲弹到基准缩放。</summary>
    private static IEnumerator PopIn(RectTransform rt, Vector3 baseScale, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(elapsed / duration);
            float back = 1f + 1.70158f * Mathf.Pow(p - 1f, 3f) + 1.70158f * Mathf.Pow(p - 1f, 2f);
            rt.localScale = baseScale * Mathf.Lerp(0f, 1f, Mathf.Clamp01(back));
            yield return null;
        }
        rt.localScale = baseScale;
    }

    private static IEnumerator PopIn(GObject obj, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(elapsed / duration);
            float back = 1f + 1.70158f * Mathf.Pow(p - 1f, 3f) + 1.70158f * Mathf.Pow(p - 1f, 2f);
            float scale = Mathf.Lerp(0f, 1f, Mathf.Clamp01(back));
            obj.SetScale(scale, scale);
            yield return null;
        }
        obj.SetScale(1f, 1f);
    }

    /// <summary>
    /// 头像趣味出场：回弹过冲放大 + 衰减的挤压拉伸 + 左右摇摆，最后落回基准。
    /// </summary>
    private static IEnumerator AvatarEntrance(RectTransform rt, Vector3 baseScale, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(elapsed / duration);

            // 回弹过冲缩放（easeOutBack）。
            float back = 1f + 1.70158f * Mathf.Pow(p - 1f, 3f) + 1.70158f * Mathf.Pow(p - 1f, 2f);
            float grow = Mathf.Lerp(0f, 1f, Mathf.Clamp01(back));

            // 挤压拉伸（衰减振荡）与左右摇摆。
            float wave = Mathf.Sin(p * Mathf.PI * 3f) * (1f - p);
            float squash = 1f + 0.16f * wave;
            float stretch = 1f - 0.12f * wave;
            float wobble = wave * 14f;

            rt.localScale = new Vector3(
                baseScale.x * grow * squash,
                baseScale.y * grow * stretch,
                baseScale.z * grow);
            rt.localRotation = Quaternion.Euler(0f, 0f, wobble);
            yield return null;
        }

        rt.localScale = baseScale;
        rt.localRotation = Quaternion.identity;
    }

    private static IEnumerator AvatarEntrance(GObject obj, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(elapsed / duration);
            float back = 1f + 1.70158f * Mathf.Pow(p - 1f, 3f) + 1.70158f * Mathf.Pow(p - 1f, 2f);
            float grow = Mathf.Lerp(0f, 1f, Mathf.Clamp01(back));
            float wave = Mathf.Sin(p * Mathf.PI * 3f) * (1f - p);
            obj.SetScale(grow * (1f + 0.16f * wave), grow * (1f - 0.12f * wave));
            obj.rotation = wave * 14f;
            yield return null;
        }
        obj.SetScale(1f, 1f);
        obj.rotation = 0f;
    }

    /// <summary>
    /// 退场动画：整个对话框（Guide say 背景 + 内部文本）向上飘动并整体渐变淡出，结束复位。
    /// 优先用 CanvasGroup 统一控制透明度；缺失时退化到分别淡出背景与文本。
    /// </summary>
    private IEnumerator RiseAndFade()
    {
        if (guideSayBackground == null)
            yield break;

        RectTransform rt = guideSayBackground.rectTransform;
        Vector2 startPos = rt.anchoredPosition;
        UIImage bgImage = guideSayBackground;
        Color bgBase = bgImage != null ? bgImage.color : Color.white;
        Color textBase = dialogueText != null ? dialogueText.color : Color.black;

        float elapsed = 0f;
        float fadeSpan = Mathf.Max(0.001f, 1f - Mathf.Clamp01(fadeStart));

        while (elapsed < lineDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / lineDuration);

            // 整个对话框向上飘。
            rt.anchoredPosition = startPos + Vector2.up * (riseDistance * t);

            // 后半段整体淡出。
            float alpha = 1f;
            if (t > fadeStart)
                alpha = 1f - (t - fadeStart) / fadeSpan;
            alpha = Mathf.Clamp01(alpha);

            if (_sayGroup != null)
            {
                _sayGroup.alpha = alpha;
            }
            else
            {
                if (bgImage != null)
                    bgImage.color = new Color(bgBase.r, bgBase.g, bgBase.b, bgBase.a * alpha);
                if (dialogueText != null)
                    dialogueText.color = new Color(textBase.r, textBase.g, textBase.b, textBase.a * alpha);
            }

            yield return null;
        }

        rt.anchoredPosition = startPos;
        if (_sayGroup != null)
            _sayGroup.alpha = 1f;
        else
        {
            if (bgImage != null)
                bgImage.color = bgBase;
            if (dialogueText != null)
                dialogueText.color = textBase;
        }
    }

    private IEnumerator RiseAndFadeFairy(float duration)
    {
        if (_fairyBubble == null)
            yield break;

        float elapsed = 0f;
        float fadeSpan = Mathf.Max(0.001f, 1f - Mathf.Clamp01(fadeStart));
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            _fairyBubble.SetXY(_fairyBubbleBaseX, _fairyBubbleBaseY - riseDistance * t);
            _fairyBubble.alpha = t > fadeStart
                ? Mathf.Clamp01(1f - (t - fadeStart) / fadeSpan)
                : 1f;
            yield return null;
        }
        _fairyBubble.SetXY(_fairyBubbleBaseX, _fairyBubbleBaseY);
        _fairyBubble.alpha = 1f;
    }

    private void SetFairyAvatar(Sprite sprite)
    {
        ReleaseFairyAvatarTexture();
        if (sprite == null || _fairyAvatar == null)
            return;
        _fairyAvatarTexture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
        _fairyAvatar.texture = _fairyAvatarTexture;
    }

    private void ReleaseFairyAvatarTexture()
    {
        if (_fairyAvatar != null)
            _fairyAvatar.texture = null;
        _fairyAvatarTexture?.Dispose();
        _fairyAvatarTexture = null;
    }

    /// <summary>
    /// 播放本条对话音频。缓存未命中时现场发起异步加载并在加载完成后播放，
    /// 避免预载竞态（点击关卡时资源尚未就绪）导致语音被静默吞掉；
    /// 加载失败会打出明确报错（最常见原因：audioKey 未登记到 AudioRegistry，
    /// 需要重新执行 关卡构建/资源构建/一键生成全部资源注册表）。
    /// </summary>
    private void PlayAudio(string audioKey)
    {
        int request = ++_voiceRequest;
        if (string.IsNullOrEmpty(audioKey) || ResourceManager.Instance == null || AudioManager.Instance == null)
            return;

        AudioClip clip = ResourceManager.Instance.GetAudio(audioKey);
        if (clip != null)
        {
            PlayEffectAtCamera(clip);
            return;
        }

        Debug.LogWarning($"[GuideDialoguePlayer] 导游语音未在缓存中：{audioKey}，正在现场异步加载。", this);
        ResourceManager.Instance.LoadExtraResourceAsync<AudioClip>(audioKey, loaded =>
        {
            if (!_playing || request != _voiceRequest) return;
            if (loaded != null && AudioManager.Instance != null)
            {
                PlayEffectAtCamera(loaded);
            }
            else
            {
                Debug.LogError(
                    $"[GuideDialoguePlayer] 导游语音加载失败：{audioKey}\n" +
                    "请确认该 Key 已登记到 AudioRegistry（新增音频后执行 关卡构建/资源构建/一键生成全部资源注册表）。",
                    this);
            }
        });
    }

    /// <summary>
    /// 把语音"喇叭"挂在主摄像机位置播放：UI 语音是 2D 反馈，声源距离摄像机为零，
    /// 音效通道的距离衰减与剔除对它天然不生效，不需要改动全局音效通道逻辑。
    /// </summary>
    private void PlayEffectAtCamera(AudioClip clip)
    {
        Transform origin = AudioManager.Instance.MainCamera != null
            ? AudioManager.Instance.MainCamera.transform
            : transform;
        AudioManager.Instance.PlayEffectClip(clip, 32, origin);
    }

    private void StopSequence()
    {
        _voiceRequest++;
        if (_sequence != null)
        {
            StopCoroutine(_sequence);
            _sequence = null;
        }
        _playing = false;
        _config = null;
        HideAll();
        CloseBattleGuide();
    }

    private void CloseBattleGuide()
    {
        if (_battleOverlay == null) return;

        ReleaseFairyAvatarTexture();
        _battleOverlay.Dispose();
        _battleOverlay = null;
        _battleShade = null;
        _advancePrompt = null;
        _fairyView = _fairyBubble = null;
        _fairyAvatar = null;
        _fairyText = null;
        if (Time.timeScale == 0f) Time.timeScale = _previousTimeScale;
    }

    private static bool IsFairyObjectAlive(GObject obj)
    {
        return obj != null && !obj.isDisposed && obj.displayObject != null && obj.displayObject.cachedTransform != null;
    }

    private void HideAll()
    {
        if (IsFairyObjectAlive(_fairyAvatar))
        {
            _fairyAvatar.visible = false;
            _fairyAvatar.SetScale(1f, 1f);
            _fairyAvatar.rotation = 0f;
        }
        if (IsFairyObjectAlive(_fairyBubble))
        {
            _fairyBubble.visible = false;
            _fairyBubble.alpha = 1f;
            _fairyBubble.SetScale(1f, 1f);
            _fairyBubble.SetXY(_fairyBubbleBaseX, _fairyBubbleBaseY);
        }
        if (IsFairyObjectAlive(_fairyView))
            _fairyView.visible = false;
        if (guideAvatar != null)
            guideAvatar.gameObject.SetActive(false);
        if (guideSayBackground != null)
            guideSayBackground.gameObject.SetActive(false);
    }

    /// <summary>关卡配置加载完成后预载导游对话资源（头像精灵 + 音频，幂等）。</summary>
    public static void Preload(StageConfig config)
    {
        var resources = ResourceManager.Instance;
        if (config == null || config.guideDialogues == null || !resources)
            return;

        for (int i = 0; i < config.guideDialogues.Count; i++)
        {
            GuideDialogueEntry entry = config.guideDialogues[i];
            if (entry == null)
                continue;

            if (!string.IsNullOrEmpty(entry.avatarSpriteKey))
                resources.StartCoroutine(resources.LoadPresentationSprite(entry.avatarSpriteKey));
            if (!string.IsNullOrEmpty(entry.audioKey))
                resources.LoadExtraResourceAsync<AudioClip>(entry.audioKey);
        }
    }
}
