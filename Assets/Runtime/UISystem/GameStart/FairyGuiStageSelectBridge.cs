using System;
using System.Collections.Generic;
using FairyGUI;
using TMPro;
using UnityEngine;

/// <summary>Uses the existing stage loader and FSM with the editable StageSelect UI package.</summary>
[DefaultExecutionOrder(11000)]
public sealed class FairyGuiStageSelectBridge : MonoBehaviour
{
    private static FairyGuiStageSelectBridge _instance;
    private readonly Dictionary<Sprite, NTexture> _textures = new Dictionary<Sprite, NTexture>();
    private GComponent _view;
    private StageConfigLoader _loader;
    private StageConfig _selected;
    private GuideDialoguePlayer _guide;
    private int _page = -1;
    private int _count = -1;
    private bool _visible;
    private bool _warned;
    private float _retryAt;
    private Vector2 _lastSize;
    private Rect _lastSafe;
    private bool _plateLoading;
    private NTexture _numberPlate;
    private float _nextProgressRefresh;
    private bool _lastProgressMaster;
    private readonly float[] _stageBaseY = new float[7];
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { _instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (_instance != null) return;
        var host = new GameObject(nameof(FairyGuiStageSelectBridge));
        DontDestroyOnLoad(host);
        _instance = host.AddComponent<FairyGuiStageSelectBridge>();
    }

    private void LateUpdate()
    {
        SceneFSM fsm = SceneFSM.Instance;
        bool wanted = fsm != null && fsm.CurrentStateEnum == GameState.StageSelect;
        if (!wanted)
        {
            // Keep the current background until the destination can attach in
            // LateUpdate; removing it during the FSM's enter coroutine exposes
            // the underlying camera for a frame.
            if(fsm!=null&&fsm.IsTransitioning)return;
            if (_visible) Hide();
            return;
        }
        if (fsm.IsTransitioning) return;
        if (!_visible)
        {
            if (Time.unscaledTime < _retryAt) return;
            _retryAt = Time.unscaledTime + 1f;
            if (!EnsureView()) return;
            GRoot.inst.AddChild(_view);
            FairyGuiCameraVisibility.Refresh();
            _visible = true;
            _page = _count = -1;
            _lastSize = Vector2.zero;
            _guide = FairyGuiMenuServices.Ensure().Guide;
            _guide?.SetFairyGuiPresentation(_view.GetChild("GuideDialogue")?.asCom);
        }

        // Stage data and dialogue live on the independent FairyGUI service host.
        FitToScreen();
        UpdateSelectionFramePosition();
        LoadNumberPlate();
        if (_loader == null) _loader=FairyGuiMenuServices.Ensure().Stages;
        if (_loader != null && (_page != _loader.CurrentPage || _count != _loader.LoadedConfigs.Count))
            RefreshStages();
        RefreshMode();
        if (Time.unscaledTime >= _nextProgressRefresh || _lastProgressMaster != GlobalRuleManager.IsMasterMode)
        {
            _nextProgressRefresh = Time.unscaledTime + 0.25f;
            RefreshProgressVisuals();
        }
        if (Input.GetKeyDown(KeyCode.Escape)) Back();
    }

    private bool EnsureView()
    {
        if (_view != null) return true;
        if (Resources.Load<TextAsset>("FairyGUI/StageSelect_fui") == null)
        {
            if (!_warned)
                Debug.LogWarning("[StageSelect] 缺少发布资源，请在 FairyGUI 编辑器发布 StageSelect 包。");
            _warned = true;
            return false;
        }
        try
        {
            RegisterFont();
            GRoot.inst.SetContentScaleFactor(1920, 824, UIContentScaler.ScreenMatchMode.MatchWidthOrHeight);
            if (UIPackage.GetByName("StageSelect") == null)
                UIPackage.AddPackage("FairyGUI/StageSelect");
            _view = UIPackage.CreateObject("StageSelect", "MainRoute")?.asCom;
            if (_view == null)
                throw new InvalidOperationException("请重新发布含 MainRoute 的 StageSelect 包。");
            _view.GetChild("ModeButton").onClick.Add(ToggleMode);
            _view.GetChild("Back").onClick.Add(Back);
            _view.GetChild("Previous").onClick.Add(() => TurnPage(false));
            _view.GetChild("Next").onClick.Add(() => TurnPage(true));
            _view.GetChild("Back").touchable = true;
            _view.GetChild("Previous").touchable = true;
            _view.GetChild("Next").touchable = true;
            DetailPart("Start").onClick.Add(StartStage);
            for (int i = 0; i < 7; i++)
            {
                int slot = i;
                GObject button = _view.GetChild("StageSlot" + i);
                _stageBaseY[i] = button.y;
                button.visible = false;
                button.onClick.Add(() => SelectSlot(slot));
            }
            _view.GetController("StageSelection").selectedIndex = 0;
            RefreshDetails();
            GlobalRuleManager.LoadMasterRulePool();
            FairyGuiMotion.Install(_view);
            return true;
        }
        catch (Exception error)
        {
            if (_view != null) { _view.Dispose(); _view = null; }
            if (!_warned) Debug.LogError("[StageSelect] 新选关界面加载失败，请检查发布资源。\n" + error);
            _warned = true;
            return false;
        }
    }

    private static void RegisterFont()
    {
        if (FontManager.sFontFactory.ContainsKey("CageFightStageFont")) return;
        var configured=FairyGuiMenuServices.Ensure().Data?.fontAsset;
        if(configured!=null)
        {
            FontManager.RegisterFont(new TMPFont{name="CageFightStageFont",fontAsset=configured,fontWeight=FontWeight.Bold},"Noto Sans SC Medium");
            return;
        }
        foreach (TMP_FontAsset asset in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (asset == null || asset.name != "SourceHanSansSC-Bold SDF") continue;
            var font = new TMPFont { name = "CageFightStageFont", fontAsset = asset, fontWeight = FontWeight.Bold };
            FontManager.RegisterFont(font, "Noto Sans SC Medium");
            return;
        }
        throw new InvalidOperationException("缺少已加载的思源黑体 SDF 字体。");
    }

    private void RefreshStages()
    {
        bool pageChanged = _page != _loader.CurrentPage;
        _page = _loader.CurrentPage;
        _count = _loader.LoadedConfigs.Count;
        if (pageChanged)
        {
            _selected = null;
            _view.GetTransition("DetailEnter")?.Stop();
            _view.GetTransition("DetailRefresh")?.Stop();
            _view.GetController("StageSelection").selectedIndex = 0;
        }
        for (int i = 0; i < 7; i++)
        {
            StageConfig config = ConfigAt(i);
            _view.GetChild("StageSlot" + i).visible = config != null;
            GLoader icon = StagePart("StageIcon", i).asLoader;
            icon.visible = config != null;
            if (config != null && config.icon != null)
                icon.texture = Wrap(config.icon);
            else
                icon.url = "ui://cgstage1atk001";
            GLoader lockedIcon = _view.GetChild("StageSlot" + i).asCom.GetChild("lockedIcon")?.asLoader;
            if (lockedIcon != null)
            {
                if (config != null && config.icon != null)
                {
                    lockedIcon.texture = Wrap(config.icon);
                    lockedIcon.color = new Color(0.47f, 0.47f, 0.47f);
                }
                else lockedIcon.url = "ui://cgstage1darkatk";
            }
            GLoader goldIcon = _view.GetChild("StageSlot" + i).asCom.GetChild("goldIcon")?.asLoader;
            if (goldIcon != null)
            {
                if (config != null && config.icon != null)
                {
                    goldIcon.texture = Wrap(config.icon);
                    var goldFilter = new ColorFilter();
                    goldFilter.Tint(new Color(1f, 0.71f, 0.2f), 0.65f);
                    goldFilter.AdjustBrightness(0.12f);
                    goldIcon.filter = goldFilter;
                }
                else
                {
                    goldIcon.filter = null;
                    goldIcon.url = "ui://cgstage1goldatk";
                }
            }
            GLoader plate = StagePart("StagePlate", i).asLoader;
            plate.visible = config != null;
            if (_numberPlate != null)
                plate.texture = _numberPlate;
            else
                plate.url = "ui://cgstage1badge1";
            GTextField label = StagePart("StageNumber", i).asTextField;
            label.color = config != null && config == _selected
                ? new Color(0.65f, 0.17f, 0.03f) : new Color(0.15f, 0.09f, 0.04f);
            label.text = config != null ? "1-" + config.stageId : "";
        }
        GTextField pageNumber = _view.GetChild("PageNumber")?.asTextField;
        if (pageNumber != null)
            pageNumber.text = (_page + 1) + " / " + _loader.PageCount;
        _view.GetChild("Previous").alpha = _loader.CanTurnPage(false) ? 1f : 0.3f;
        _view.GetChild("Next").alpha = _loader.CanTurnPage(true) ? 1f : 0.3f;
        _view.GetChild("Previous").touchable = _loader.CanTurnPage(false);
        _view.GetChild("Next").touchable = _loader.CanTurnPage(true);
        RefreshDetails();
        RefreshProgressVisuals();
    }

    private static bool IsClearedInMode(UserGlobalInfo info, int stageId, bool master)
    {
        return info != null && info.IsStageCleared(stageId, master);
    }

    private static bool IsAvailable(UserGlobalInfo info, StageConfig config, bool master)
    {
        return config != null && StageProgression.CanEnter(info, config.stageId, master);
    }

    private void RefreshProgressVisuals()
    {
        if (_loader == null || _view == null) return;
        UserGlobalInfo info = UserGlobalInfo.Instance;
        bool master = GlobalRuleManager.IsMasterMode;
        _lastProgressMaster = master;
        for (int slot = 0; slot < 7; slot++)
        {
            StageConfig config = ConfigAt(slot);
            if (config == null) continue;
            bool available = IsAvailable(info, config, master);
            _view.GetChild("StageSlot" + slot).touchable = available;
            Controller progress = _view.GetChild("StageSlot" + slot).asCom.GetController("Progress");
            if (progress == null) continue;
            bool cleared = IsClearedInMode(info, config.stageId, master);
            progress.selectedIndex = cleared ? 2 : available ? 1 : 0;
        }

        if (_selected != null && !IsAvailable(info, _selected, master))
            ClearSelection();
    }

    private StageConfig ConfigAt(int slot)
    {
        int index = (_loader != null ? _loader.CurrentPage : 0) * 7 + slot;
        return _loader != null && index < _loader.LoadedConfigs.Count ? _loader.LoadedConfigs[index] : null;
    }

    private void SelectSlot(int slot)
    {
        StageConfig config = ConfigAt(slot);
        if (!IsAvailable(UserGlobalInfo.Instance, config, GlobalRuleManager.IsMasterMode)) return;
        _selected = config;
        _view.GetController("StageSelection").selectedIndex = slot + 1;
        for (int i = 0; i < 7; i++)
        {
            GTextField number = StagePart("StageNumber", i).asTextField;
            number.color = i == slot ? new Color(0.65f, 0.17f, 0.03f) : new Color(0.25f, 0.15f, 0.06f);
            number.text = ConfigAt(i) == null ? "" : "1-" + ConfigAt(i).stageId;
        }
        RefreshDetails();
        _guide?.PlayStage(config);
    }

    private GObject StagePart(string prefix, int slot)
    {
        GComponent button = _view.GetChild("StageSlot" + slot)?.asCom;
        string childName = prefix == "StageIcon" ? "icon" : prefix == "StagePlate" ? "plate" : "title";
        return button != null ? button.GetChild(childName) : _view.GetChild(prefix + slot);
    }

    private GObject DetailPart(string name)
    {
        return _view.GetChild("DetailPanel").asCom.GetChild(name);
    }

    private void UpdateSelectionFramePosition()
    {
        int slot = _view.GetController("StageSelection").selectedIndex - 1;
        if (slot < 0 || slot >= 7) return;
        GObject button = _view.GetChild("StageSlot" + slot);
        if (button == null) return;
        for (int i = 0; i < 6; i++)
        {
            GObject contour = _view.GetChild(i == 0 ? "SelectedStageFrame" : "SelectedStageGlow" + i);
            if (contour == null) continue;
            contour.SetXY(button.x, button.y);
        }
    }

    private void RefreshDetails()
    {
        DetailPart("StageTitle").asTextField.text = _selected != null ? "第1—" + _selected.stageId + "关" : "选择关卡";
        string type = "";
        if (_selected != null)
            type = _selected.stageType == UserGlobalInfo.StageType.Defense ? "防御关" :
                _selected.stageType == UserGlobalInfo.StageType.Attack ? "进攻关" : "首领关";
        DetailPart("StageType").asTextField.text = type;
        DetailPart("Hint").asTextField.text = _selected == null ? "请点击卷轴上的关卡" : "";
        bool canStart = IsAvailable(UserGlobalInfo.Instance, _selected, GlobalRuleManager.IsMasterMode);
        DetailPart("Start").touchable = canStart;
        DetailPart("Start").alpha = canStart ? 1 : 0.55f;
        for (int i = 0; i < 4; i++)
        {
            Sprite sprite = _selected != null && _selected.displayIcons != null && i < _selected.displayIcons.Count
                ? _selected.displayIcons[i] : null;
            DetailPart("EnemyIcon" + i).asLoader.texture = Wrap(sprite);
        }
    }

    private NTexture Wrap(Sprite sprite)
    {
        if (sprite == null) return null;
        if (!_textures.TryGetValue(sprite, out NTexture texture))
        {
            texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            _textures.Add(sprite, texture);
        }
        return texture;
    }

    private void LoadNumberPlate()
    {
        if (_numberPlate != null || _plateLoading || ResourceManager.Instance == null) return;
        _plateLoading = true;
        ResourceManager.Instance.LoadExtraResourceAsync<Sprite>("Level selection lcon AP_0", sprite =>
        {
            if (this == null || _view == null) return;
            _plateLoading = false;
            if (sprite == null) return;
            _numberPlate = Wrap(sprite);
            for (int i = 0; i < 7; i++)
                StagePart("StagePlate", i).asLoader.texture = _numberPlate;
        });
    }

    private void ToggleMode()
    {
        if (UserGlobalInfo.Instance == null) return;
        UserGlobalInfo.Instance.SetMasterModeEnabled(!GlobalRuleManager.IsMasterMode);
        GlobalRuleManager.LoadMasterRulePool();
        RefreshMode();
    }

    private void RefreshMode()
    {
        bool master = GlobalRuleManager.IsMasterMode;
        _view.GetChild("ModeButton").asButton.selected = master;
        GObject oldLabel = _view.GetChild("ModeLabel");
        if (oldLabel != null) oldLabel.visible = false;
        if (_lastProgressMaster != master)
        {
            RefreshProgressVisuals();
            RefreshDetails();
        }
    }

    private void ClearSelection()
    {
        _selected = null;
        _view.GetController("StageSelection").selectedIndex = 0;
        RefreshDetails();
    }

    private void TurnPage(bool next) { if (_loader != null) _loader.TurnPage(next); }
    private void Back() { SceneFSM.Instance.LoadState(GameState.Menu); }
    private void StartStage()
    {
        if (IsAvailable(UserGlobalInfo.Instance, _selected, GlobalRuleManager.IsMasterMode) &&
            SceneFSM.Instance != null && !SceneFSM.Instance.IsTransitioning)
            SceneFSM.Instance.BeginStageLoad(_selected);
    }

    private void FitToScreen()
    {
        GRoot root = GRoot.inst;
        Rect pixels = Screen.safeArea;
        Vector2 size = new Vector2(root.width, root.height);
        if (_lastSize == size && _lastSafe == pixels) return;
        _lastSize = size;
        _lastSafe = pixels;
        float rx = root.width / Mathf.Max(1, Screen.width), ry = root.height / Mathf.Max(1, Screen.height);
        Rect safe = new Rect(pixels.x * rx, (Screen.height - pixels.yMax) * ry, pixels.width * rx, pixels.height * ry);
        if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, root.width, root.height);
        float scale = Mathf.Min(safe.width / 1920f, safe.height / 824f);
        _view.SetScale(scale, scale);
        _view.SetXY(safe.x + (safe.width - 1920 * scale) / 2, safe.y);
        float extra = Mathf.Max(0, safe.height / scale - 824);
        // Texture alpha borders were trimmed; keep the original on-screen
        // parchment bounds while extending the layout for tablet screens.
        float mapHeight = 650 + extra;
        _view.GetChild("Map").SetXY(135 + 1235f * 12 / 1915, 100 + mapHeight * 13 / 821);
        _view.GetChild("Map").SetSize(1235f * 1888 / 1915, mapHeight * 794 / 821);
        // The animation uses a centered pivot; resizing must retain the authored top-left position.
        _view.GetChild("DetailPanel").SetSize(450, 685 + extra, true);
        float panelHeight = 685 + extra;
        DetailPart("Details").SetXY(0, panelHeight * 3 / 1536);
        DetailPart("Details").SetSize(450f * 1000 / 1024, panelHeight * 1533 / 1536);
        DetailPart("StageTitle").y = 67 * panelHeight / 685;
        DetailPart("StageType").y = 142 * panelHeight / 685;
        DetailPart("Start").y = 557 + extra;
        _view.GetChild("Previous").y = _view.GetChild("Next").y = 310 + extra * 0.5f;
        DetailPart("EnemyTitle").y = 252 + extra * 0.4f;
        DetailPart("Divider").y = 298 + extra * 0.4f;
        DetailPart("Hint").y = 477 + extra;
        for (int i = 0; i < _stageBaseY.Length; i++)
        {
            float y = _stageBaseY[i] + extra * (_stageBaseY[i] - 100) / 550f;
            _view.GetChild("StageSlot" + i).y = y;
        }
        for (int i = 0; i < 4; i++)
            DetailPart("EnemyIcon" + i).y = 322 + (i / 2) * 78 + extra * 0.5f;
        float cover = Mathf.Max((root.width + 4) / 1920f, (root.height + 4) / 824f);
        GObject bg = _view.GetChild("Background");
        Vector2 origin = _view.GlobalToLocal(root.LocalToGlobal(new Vector2(
            (root.width - 1920 * cover) / 2, (root.height - 824 * cover) / 2)));
        bg.SetSize(1920 * cover / scale, 824 * cover / scale);
        bg.SetXY(origin.x, origin.y);
    }

    private void Hide()
    {
        FairyGuiMotion.Reset(_view);
        _view?.RemoveFromParent();
        _guide?.SetFairyGuiPresentation(false);
        FairyGuiCameraVisibility.Refresh();
        _visible = false;
    }

    private void OnDestroy()
    {
        Hide();
        _view?.Dispose();
        foreach (NTexture texture in _textures.Values) texture.Dispose();
        if (_instance == this) _instance = null;
    }
}
