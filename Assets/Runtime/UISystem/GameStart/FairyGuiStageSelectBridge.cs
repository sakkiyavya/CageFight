using System;
using System.Collections;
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
    private StageSelectClickEffect _clickEffect;
    private MasterModeEdgeEffect _masterEdges;
    private FairyGuiChapterSelect _chapters;
    private StageConfigLoader _loader;
    private StageConfig _selected;
    private GuideDialoguePlayer _guide;
    private GComponent _track;
    private readonly List<GComponent> _slots = new List<GComponent>();
    private readonly GTextField[] _enemyNames = new GTextField[4];
    private int _selectedSlot = -1;
    private int _count = -1;
    private int _chapter = -1;
    private bool _visible;
    private bool _warned;
    private float _retryAt;
    private Vector2 _lastSize;
    private Rect _lastSafe;
    private Vector2 _fittedModePosition, _mapPosition, _backPosition;
    private float _detailSpace;
    private bool _plateLoading;
    private float _plateRetryAt;
    private NTexture _numberPlate;
    private const float ModeFlipDuration = 0.34f;
    private GButton _modeButton;
    private GImage _normalCoin, _masterCoin;
    private float _modeFlipStart;
    private bool _modeFlipActive, _modeFlipCommitted, _modeFlipTargetMaster;
    private float _nextProgressRefresh;
    private bool _lastProgressMaster;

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

    readonly MenuLessons tutorial = new MenuLessons();
    readonly FairyGuiRouteMotion routeMotion = new FairyGuiRouteMotion();
    readonly FairyGuiRouteMotion notice = new FairyGuiRouteMotion();
    readonly FairyGuiRouteMotion portraits = new FairyGuiRouteMotion();

    private void LateUpdate()
    {
        SceneFSM fsm = SceneFSM.Instance;
        bool wanted = fsm != null && fsm.CurrentStateEnum == GameState.StageSelect;
        if (!wanted || fsm.IsTransitioning) tutorial.Hide();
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
            _chapter = _count = -1;
            _lastSize = Vector2.zero;
            _guide = FairyGuiMenuServices.Ensure().Guide;
            _guide?.SetFairyGuiPresentation(_view.GetChild("GuideDialogue")?.asCom);
        }

        // Stage data and dialogue live on the independent FairyGUI service host.
        FitToScreen();
        _clickEffect?.Tick();
        if (GlobalRuleManager.IsMasterMode && _masterEdges == null)
            _masterEdges = new MasterModeEdgeEffect();
        _masterEdges?.Tick(GlobalRuleManager.IsMasterMode);
        UpdateSelectionFramePosition();
        LoadNumberPlate();
        if (_loader == null) _loader=FairyGuiMenuServices.Ensure().Stages;
        if (_loader != null && (_chapter != _loader.CurrentChapter || _count != _loader.LoadedConfigs.Count))
            RefreshStages();
        RefreshMode();
        UpdateModeFlip();
        _chapters?.Update(_loader);
        if (fsm.StageLoadFailed && _slots.Count > 0)
        {
            fsm.AcknowledgeStageLoadFailure();
            int slot = 0;
            while (slot < _slots.Count && ConfigAt(slot) != fsm.CurrentStageConfig) slot++;
            notice.ShowTip(_view, _slots[slot < _slots.Count ? slot : 0], "加载失败，请重试", 4f);
        }
        if (_loader != null && _loader.CurrentChapter == 1 && _slots.Count > 0 && ConfigAt(0)?.stageId == 1 &&
            _chapters?.IsOpen != true && !_modeFlipActive && !fsm.IsTransitioning)
            tutorial.Route(_modeButton, _selected ? DetailPart("Start") : _slots[0], _selected != null);
        else tutorial.Hide();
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
        // 远程 Addressables 加载：未就绪时返回 false，由外层重试循环下一帧再试。
        if (!FairyGuiPackageLoader.EnsureReady("StageSelect")) return false;
        try
        {
            RegisterFont();
            GRoot.inst.SetContentScaleFactor(1920, 824, UIContentScaler.ScreenMatchMode.MatchWidthOrHeight);
            _view = UIPackage.CreateObject("StageSelect", "MainRoute")?.asCom;
            if (_view == null)
                throw new InvalidOperationException("请重新发布含 MainRoute 的 StageSelect 包。");
            _clickEffect = new StageSelectClickEffect(_view);
            _modeButton = _view.GetChild("ModeButton").asButton;
            _modeButton.changeStateOnClick = false;
            _normalCoin = _modeButton.GetChild("NormalLantern")?.asImage;
            _masterCoin = _modeButton.GetChild("MasterLantern")?.asImage;
            LayoutModeButton();
            foreach (string name in new[] { "NormalPulse", "MasterPulse", "MasterNotice" })
            {
                var oldEffect = _modeButton.GetChild(name);
                if (oldEffect != null) oldEffect.visible = false;
            }
            _modeButton.onClick.Add(ToggleMode);
            var backButton = _view.GetChild("Back");
            FairyGuiViewport.PadButton(backButton, 9, 6);
            FairyGuiViewport.PadButton(_view.GetChild("ChooseChapter"), 10, 6);
            backButton.onClick.Add(Back);
            backButton.touchable = true;
            _view.GetChild("Previous")?.Dispose();
            _view.GetChild("Next")?.Dispose();
            _track = _view.GetChild("StageTrack")?.asCom;
            if (_track?.scrollPane == null)
                throw new InvalidOperationException("请发布包含连续关卡拖动条的 StageSelect 包。");
            _slots.Clear();
            for (int i = 0; i < 7; i++)
                BindSlot(_track.GetChild("StageSlot" + i).asCom);
            var start = DetailPart("Start");
            UIClickFeedback.SetCue(start, ClickCue.Start);
            start.onClick.Add(StartStage);
            _view.GetController("StageSelection").selectedIndex = 0;
            ConfigureDetails();
            RefreshDetails();
            FairyGuiMotion.Install(_view);
            _chapters=new FairyGuiChapterSelect(_view,()=>
            {
                _track.scrollPane.SetPosX(0, false);
                ClearSelection();RefreshStages();
            });
            _view.GetChild("ChooseChapter").onClick.Add(notice.Reset);
            return true;
        }
        catch (Exception error)
        {
            _clickEffect?.Dispose();
            _clickEffect = null;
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

    private void BindSlot(GComponent button)
    {
        int index = _slots.Count;
        _slots.Add(button);
        FairyGuiViewport.MinimumFont(button.GetChild("title"), 31);
        button.visible = false;
        UIClickFeedback.SetCue(button, ClickCue.Stage);
        button.onClick.Add(() => SelectSlot(index));
    }

    private void BindStageBadge(GComponent slot, StageConfig config)
    {
        var type = slot.GetController("StageType");
        var locked = slot.GetChild("lockedIcon").asLoader;
        var cleared = slot.GetChild("goldIcon").asLoader;
        if (config.icon == null)
        {
            // StageSlot owns the three progress variants for each stage type.
            locked.color = Color.white;
            cleared.filter = null;
            type?.SetSelectedPage(config.stageType.ToString());
            return;
        }

        // Keep explicit sprite overrides on their own page. A loader texture
        // assignment updates its icon gear, and slots are reused across chapters.
        type?.SetSelectedPage("Custom");
        var texture = Wrap(config.icon);
        slot.GetChild("icon").asLoader.texture = texture;
        locked.texture = texture;
        locked.color = new Color(0.47f, 0.47f, 0.47f);
        cleared.texture = texture;
        var goldFilter = new ColorFilter();
        goldFilter.Tint(new Color(1f, 0.71f, 0.2f), 0.65f);
        goldFilter.AdjustBrightness(0.12f);
        cleared.filter = goldFilter;
    }

    private void RefreshStages()
    {
        routeMotion.Reset();
        notice.Reset();
        bool chapterChanged = _chapter != _loader.CurrentChapter;
        _chapter = _loader.CurrentChapter;
        _count = _loader.LoadedConfigs.Count;
        if (chapterChanged)
        {
            _track.scrollPane.SetPosX(0, false);
            _selectedSlot = -1;
            _selected = null;
            _view.GetTransition("DetailEnter")?.Stop();
            _view.GetTransition("DetailRefresh")?.Stop();
            _view.GetController("StageSelection").selectedIndex = 0;
        }
        // Keep each stage at a stable position, including gaps in a chapter's configuration.
        while (_slots.Count < _count)
        {
            int i = _slots.Count;
            var button = UIPackage.CreateObject("StageSelect", "StageSlot").asCom;
            button.name = "StageSlot" + i;
            // Leave the next number plate fully outside the initial scroll mask.
            button.SetXY(1060 + (i - 7) * 148, _slots[i % 2 == 0 ? 0 : 1].y);
            _track.AddChild(button);
            BindSlot(button);
        }
        // Remove surplus nodes so a shorter chapter also gets a shorter scroll range.
        while (_slots.Count > Mathf.Max(7, _count))
        {
            int last = _slots.Count - 1;
            _slots[last].Dispose();
            _slots.RemoveAt(last);
        }
        for (int i = 0; i < _slots.Count; i++)
        {
            StageConfig config = ConfigAt(i);
            _slots[i].visible = config != null;
            if (config == null) continue;
            BindStageBadge(_slots[i], config);
            GLoader plate = StagePart("StagePlate", i).asLoader;
            if (_numberPlate != null)
                plate.texture = _numberPlate;
            else
                plate.url = "ui://cgstage1badge1";
            GTextField label = StagePart("StageNumber", i).asTextField;
            label.color = config == _selected
                ? new Color(0.65f, 0.17f, 0.03f) : new Color(0.15f, 0.09f, 0.04f);
            label.text = _loader.CurrentChapter + "-" + (i + 1);
        }
        RefreshDetails();
        RefreshProgressVisuals();
        if (_count > 0 && !_lastProgressMaster)
            routeMotion.Route(_view, _track, _slots, !_chapters.IsOpen);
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
        for (int slot = 0; slot < _slots.Count; slot++)
        {
            StageConfig config = ConfigAt(slot);
            if (config == null) continue;
            bool available = IsAvailable(info, config, master);
            _slots[slot].touchable = true; // 锁定关也能点出真实解锁条件。
            Controller progress = _slots[slot].asCom.GetController("Progress");
            if (progress == null) continue;
            bool cleared = IsClearedInMode(info, config.stageId, master);
            progress.selectedIndex = cleared ? 2 : available ? 1 : 0;
        }

        if (_selected != null && !IsAvailable(info, _selected, master))
            ClearSelection();
    }

    private StageConfig ConfigAt(int slot)
    {
        return _loader != null && slot < _loader.LoadedConfigs.Count ? _loader.LoadedConfigs[slot] : null;
    }

    private void SelectSlot(int slot)
    {
        StageConfig config = ConfigAt(slot);
        notice.Reset();
        if (!IsAvailable(UserGlobalInfo.Instance, config, GlobalRuleManager.IsMasterMode))
        {
            if (config != null && GlobalRuleManager.IsMasterMode)
                notice.Locked(_view, _slots[slot], $"请先通关普通 {_chapter}-{slot + 1}");
            else if (config != null)
            {
                var previous = slot > 0 ? ConfigAt(slot - 1) : null;
                string message = previous != null && previous.stageId == config.stageId - 1
                    ? $"请先通关 {_chapter}-{slot}" : "该关卡尚未解锁";
                notice.Locked(_view, _slots[slot], message);
            }
            return;
        }
        _selected = config;
        _selectedSlot = slot;
        _view.GetController("StageSelection").selectedIndex = slot % 7 + 1;
        for (int i = 0; i < _slots.Count; i++)
        {
            GTextField number = StagePart("StageNumber", i).asTextField;
            number.color = i == slot ? new Color(0.65f, 0.17f, 0.03f) : new Color(0.25f, 0.15f, 0.06f);
            number.text = ConfigAt(i) == null ? "" : _loader.CurrentChapter + "-" + (i + 1);
        }
        RefreshDetails();
        if (!GlobalRuleManager.IsMasterMode)
        {
            for (int i = 0; i < 4; i++)
            {
                var icon = DetailPart("EnemyIcon" + i).asLoader;
                if (icon.texture != null)
                    portraits.Pop(.09f + .05f * i, icon.xy + icon.size * .5f, 12, icon, _enemyNames[i]);
            }
        }
        if (config.stageId != 1 || !MenuLessons.NewPlayer(UserGlobalInfo.Instance))
            _guide?.PlayStage(config);
    }

    private GObject StagePart(string prefix, int slot)
    {
        string childName = prefix == "StagePlate" ? "plate" : "title";
        return _slots[slot].GetChild(childName);
    }

    private GObject DetailPart(string name)
    {
        return _view.GetChild("DetailPanel").asCom.GetChild(name);
    }

    private void UpdateSelectionFramePosition()
    {
        int slot = _selectedSlot;
        for (int i = 0; i < 6; i++)
        {
            GObject contour = _track.GetChild(i == 0 ? "SelectedStageFrame" : "SelectedStageGlow" + i);
            if (contour == null) continue;
            contour.visible = slot >= 0 && slot < _slots.Count;
            if (contour.visible) contour.SetXY(_slots[slot].x, _slots[slot].y);
        }
    }

    private static string ChineseChapterNumber(int chapter)
    {
        const string digits = "零一二三四五六七八九";
        chapter = Mathf.Max(1, chapter);
        if (chapter < 10) return digits[chapter].ToString();
        if (chapter < 100)
            return (chapter < 20 ? "" : digits[chapter / 10].ToString()) + "十"
                + (chapter % 10 == 0 ? "" : digits[chapter % 10].ToString());
        return chapter.ToString();
    }

    private void ConfigureDetails()
    {
        var hint = DetailPart("Hint").asTextField;
        hint.autoSize = AutoSizeType.Shrink;
        foreach (string name in new[] { "StageTitle", "StageType", "Hint", "EnemyTitle" })
        {
            var field = DetailPart(name);
            field.x = 38;
            field.width = 374;
            FairyGuiViewport.MinimumFont(field, name == "StageTitle" ? 44 : name == "Hint" ? 30 : 32);
        }
        var start = DetailPart("Start");
        start.SetScale(1.18f, 1.18f);
        start.x = 55;
        FairyGuiViewport.PadButton(start, 10, 5);
        DetailPart("StageType").asTextField.autoSize = AutoSizeType.Shrink;
        for (int i = 0; i < _enemyNames.Length; i++)
        {
            var label = new GTextField { name = "EnemyName" + i, touchable = false,
                autoSize = AutoSizeType.Shrink, singleLine = true,
                align = AlignType.Center, verticalAlign = VertAlignType.Middle };
            label.SetSize(178, 38);
            label.textFormat = hint.textFormat;
            hint.parent.AddChild(label);
            _enemyNames[i] = label;
        }
    }

    private static string EnemyName(Sprite sprite)
    {
        var catalog = FairyGuiMenuServices.Instance?.Data?.bookCatalog;
        if (!catalog || !sprite) return "";
        string key = sprite.name;
        foreach (var entry in catalog.Entries)
            if (entry != null && entry.avatarSpriteKey == key)
                return entry.displayName;
        return "";
    }

    private static string Objective(StageConfig stage)
    {
        bool defense = stage.stageType == UserGlobalInfo.StageType.Defense;
        bool boss = stage.stageType == UserGlobalInfo.StageType.Boss;
        bool hasBase = (!boss || stage.spawnEnemyBaseInBossStage) && stage.enemyTeams?.Count > 0 &&
            !string.IsNullOrEmpty(stage.enemyTeams[0]?.raceId);
        int seconds = Mathf.CeilToInt(defense ? stage.DefenseTime : stage.attackTimeLimit);
        if (boss || seconds <= 0) return BattleOpening.Objective(stage.stageType, false, hasBase);
        string clock = $"{seconds / 60:00}:{seconds % 60:00}";
        if (defense) return hasBase ? $"坚守 {clock} 或击破敌营" : $"坚守 {clock}";
        return $"{clock} 内击破敌营";
    }

    private void RefreshDetails()
    {
        portraits.Reset();
        GTextField stageTitle = DetailPart("StageTitle").asTextField;
        stageTitle.autoSize = AutoSizeType.Shrink;
        stageTitle.text = "选择关卡";
        if (_selected != null && _loader != null)
        {
            for (int i = 0; i < _loader.LoadedConfigs.Count; i++)
            {
                if (_loader.LoadedConfigs[i] != _selected) continue;
                stageTitle.text = "第" + ChineseChapterNumber(_loader.CurrentChapter) + "章 第" + (i + 1) + "关";
                break;
            }
        }
        string type = "";
        if (_selected != null)
            type = _selected.stageType == UserGlobalInfo.StageType.Defense ? "防御关" :
                _selected.stageType == UserGlobalInfo.StageType.Attack ? "进攻关" : "首领关";
        bool normal = !GlobalRuleManager.IsMasterMode;
        var kind = DetailPart("StageType").asTextField;
        kind.y = (normal ? 119 : 134) - _detailSpace * .7f;
        kind.text = type;
        var hint = DetailPart("Hint").asTextField;
        hint.text = _selected == null ? "请点击卷轴上的关卡" : normal ? Objective(_selected) : "";
        bool canStart = IsAvailable(UserGlobalInfo.Instance, _selected, GlobalRuleManager.IsMasterMode);
        DetailPart("Start").touchable = canStart;
        DetailPart("Start").alpha = canStart ? 1 : 0.55f;
        int count = 0;
        for (int i = 0; i < 4; i++)
        {
            Sprite sprite = _selected != null && _selected.displayIcons != null && i < _selected.displayIcons.Count
                ? _selected.displayIcons[i] : null;
            if (sprite == null && normal) continue;
            _enemyNames[count].text = normal ? EnemyName(sprite) : "";
            DetailPart("EnemyIcon" + count++).asLoader.texture = Wrap(sprite);
        }
        for (int i = 0; i < 4; i++)
        {
            var icon = DetailPart("EnemyIcon" + i).asLoader;
            if (i >= count) icon.texture = null;
            var label = _enemyNames[i];
            label.visible = normal && i < count && !string.IsNullOrEmpty(label.text);
            bool single = count % 2 == 1 && i == count - 1;
            float center = single ? 225 : 130 + i % 2 * 190;
            float size = count > 2 ? (normal ? 86 : 118) + _detailSpace * .35f : 134 + _detailSpace * .45f;
            icon.SetSize(size, size);
            icon.SetXY(center - size * .5f, count <= 2 ? 335 : 303 + i / 2 * (127 + _detailSpace * .5f));
            label.SetXY(center - label.width * .5f, icon.y + size);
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
        var resources = ResourceManager.Instance;
        if (_numberPlate != null || _plateLoading || !resources || Time.unscaledTime < _plateRetryAt) return;
        _plateLoading = true;
        StartCoroutine(LoadNumberPlate(resources));
    }

    private IEnumerator LoadNumberPlate(ResourceManager resources)
    {
        const string key = "Level selection lcon AP_0";
        yield return resources.LoadPresentationSprite(key);
        _plateLoading = false;
        _plateRetryAt = Time.unscaledTime + 1f;
        if (!resources || _view == null) yield break;

        _numberPlate = Wrap(resources.GetSprite(key));
        if (_numberPlate == null) yield break;
        for (int i = 0; i < _slots.Count; i++)
            StagePart("StagePlate", i).asLoader.texture = _numberPlate;
    }

    // 横排保留原图的翻转轴和状态控制器，图案、文字和间隙共用同一块触控区。
    private void LayoutModeButton()
    {
        _modeButton.SetSize(410, 180);
        _modeButton.opaque = true;
        foreach (var coin in new[] { _normalCoin, _masterCoin })
        {
            if (coin == null) continue;
            coin.SetPivot(.5f, .5f);
            float scale = 180f / Mathf.Max(coin.width, coin.height);
            coin.SetSize(coin.width * scale, coin.height * scale);
            coin.SetXY(90 - coin.width * .5f, 90 - coin.height * .5f);
            coin.touchable = false;
        }
        foreach (string badge in new[] { "NormalBadge", "MasterBadge" })
        {
            var label = _modeButton.GetChild(badge).asTextField;
            label.SetXY(174, 50);
            label.SetSize(232, 80);
            label.singleLine = true;
            label.touchable = false;
            label.color = new Color32(255, 237, 192, 255);
            FairyGuiViewport.MinimumFont(label, 46);
        }
        var edge = new GGraph { touchable = false, x = 80, y = 41 };
        var inset = new GGraph { touchable = false, x = 84, y = 45 };
        edge.DrawRoundRect(330, 98, new Color32(191, 137, 61, 255), new[] { 18f, 18f, 18f, 18f });
        inset.DrawRoundRect(322, 90, new Color32(58, 33, 20, 255), new[] { 15f, 15f, 15f, 15f });
        _modeButton.AddChildAt(edge, 0);
        _modeButton.AddChildAt(inset, 1);
    }

    private void ToggleMode()
    {
        if (UserGlobalInfo.Instance == null || _modeFlipActive) return;
        _modeFlipTargetMaster = !GlobalRuleManager.IsMasterMode;

        // A stale package can still switch difficulty even if its artwork is missing.
        if (_normalCoin == null || _masterCoin == null)
        {
            CommitModeFlip();
            return;
        }

        _modeFlipStart = Time.unscaledTime;
        _modeFlipCommitted = false;
        _modeFlipActive = true;
        _modeButton.touchable = false;
    }

    private void UpdateModeFlip()
    {
        if (!_modeFlipActive) return;

        float t = Mathf.Clamp01((Time.unscaledTime - _modeFlipStart) / ModeFlipDuration);
        if (!_modeFlipCommitted && t >= 0.5f) CommitModeFlip();
        float faceWidth = Mathf.Max(0.045f, Mathf.Abs(Mathf.Cos(t * Mathf.PI)));
        SetModeCoinScale(faceWidth);
        if (t >= 1f) FinishModeFlip();
    }

    private void CommitModeFlip()
    {
        _modeFlipCommitted = true;
        var info = UserGlobalInfo.Instance;
        if (info == null) return;
        if (GlobalRuleManager.IsMasterMode != _modeFlipTargetMaster)
            info.SetMasterModeEnabled(_modeFlipTargetMaster);
        RefreshMode();
    }

    private void FinishModeFlip()
    {
        if (!_modeFlipActive) return;
        if (!_modeFlipCommitted) CommitModeFlip();
        _modeFlipActive = false;
        SetModeCoinScale(1f);
        _modeButton.touchable = true;
    }

    private void SetModeCoinScale(float width)
    {
        _normalCoin?.SetScale(width, 1f);
        _masterCoin?.SetScale(width, 1f);
    }

    private void RefreshMode()
    {
        bool master = GlobalRuleManager.IsMasterMode;
        if (_modeButton != null && _modeButton.selected != master)
        {
            _modeButton.selected = master;
            // These old, authored lantern effects would fight the coin's flip scale.
            _modeButton.GetTransition("MasterSwitch")?.Stop(false, false);
            _modeButton.GetTransition("NormalSwitch")?.Stop(false, false);
            if (_normalCoin != null) _normalCoin.rotation = 0f;
            if (_masterCoin != null) _masterCoin.rotation = 0f;
            if (!_modeFlipActive) SetModeCoinScale(1f);
        }
        if (_lastProgressMaster != master)
        {
            notice.Reset();
            routeMotion.Reset();
            if (!master && _count > 0) routeMotion.Route(_view, _track, _slots, false);
            RefreshProgressVisuals();
            RefreshDetails();
        }
    }
    private void ClearSelection()
    {
        _selectedSlot = -1;
        _selected = null;
        _view.GetController("StageSelection").selectedIndex = 0;
        RefreshDetails();
    }

    private void Back() { if(_chapters!=null&&_chapters.IsOpen){_chapters.Close();return;}SceneFSM.Instance.LoadState(GameState.Menu); }
    private void StartStage()
    {
        FinishModeFlip();
        if (IsAvailable(UserGlobalInfo.Instance, _selected, GlobalRuleManager.IsMasterMode) &&
            SceneFSM.Instance != null && !SceneFSM.Instance.IsTransitioning)
            SceneFSM.Instance.BeginStageLoad(_selected);
    }

    private void FitToScreen()
    {
        GRoot root = GRoot.inst;
        Rect safe = FairyGuiViewport.RootSafe;
        Vector2 size = root.size;
        if (safe.width <= 0 || safe.height <= 0) return;
        if (_lastSize == size && _lastSafe == safe)
        {
            KeepRouteAnchors();
            return;
        }
        _lastSize = size;
        _lastSafe = safe;
        // The chapter overlay retains the published canvas. Lay out the route
        // and the details independently inside its safe local coordinates.
        float designWidth = _view.sourceWidth > 0 ? _view.sourceWidth : 1920f;
        float designHeight = _view.sourceHeight > 0 ? _view.sourceHeight : 824f;
        float scale = Mathf.Min(safe.width / designWidth, safe.height / designHeight);
        _view.SetScale(scale, scale);
        _view.SetXY(safe.x + (safe.width - designWidth * scale) / 2,
            safe.y + (safe.height - designHeight * scale) / 2);

        Vector2 localMin = _view.GlobalToLocal(root.LocalToGlobal(safe.min));
        Vector2 localMax = _view.GlobalToLocal(root.LocalToGlobal(safe.max));
        float extra = Mathf.Clamp(-localMin.y, 0, 285);
        float left = Mathf.Max(-120, localMin.x);
        float routeScale = (1200 - left) / _track.width;
        float trackY = 180 + extra * .06f;
        _track.SetXY(left + 100, trackY);
        _track.SetScale(routeScale, routeScale);
        _mapPosition = new Vector2(left + 14, 100 - extra * .6f);
        _view.GetChild("Map").SetSize(1340 - left, 653 + extra * 1.22f);
        var chapter = _view.GetChild("ChooseChapter");
        chapter.SetScale(1.27f, 1.27f);
        chapter.SetXY(left + 86, _mapPosition.y - 86);
        float modeScale = Mathf.Min(1.16f, (trackY - 10 - localMin.y) / _modeButton.height);
        _modeButton.SetScale(modeScale, modeScale);
        _fittedModePosition = new Vector2(1270 - _modeButton.width * modeScale,
            trackY - 5 - _modeButton.height * modeScale);
        _backPosition = new Vector2(localMax.x - 105, 22 - extra * .7f);
        var guide = _view.GetChild("GuideDialogue");
        // The speech bubble extends below the published component's height.
        var bubble = guide.asCom.GetChild("DialogueBubble");
        float guideHeight = Mathf.Max(guide.height, bubble.y + bubble.height);
        float guideScale = Mathf.Min(1.12f, (localMax.y - trackY - 380 * routeScale - 12) / guideHeight);
        guide.SetScale(guideScale, guideScale);
        guide.SetXY(left + 50, localMax.y - guideHeight * guideScale - 6);
        KeepRouteAnchors();

        // DetailEnter/DetailRefresh animate the panel itself. Fit its contents
        // without replacing those transitions or moving its hit targets separately.
        _detailSpace = Mathf.Min(102, extra * .68f);
        var paper = DetailPart("Details");
        paper.SetXY(-32, -39 - _detailSpace);
        paper.SetSize(505, 766 + 2 * _detailSpace);
        DetailPart("StageTitle").y = 49 - _detailSpace * .84f;
        DetailPart("Hint").y = 170 - _detailSpace * .5f;
        DetailPart("EnemyTitle").y = 239 - _detailSpace * .18f;
        DetailPart("Divider").y = 285 - _detailSpace * .13f;
        DetailPart("Start").y = 565 + _detailSpace;
        RefreshDetails();
        FitViewportBackground(_view);
    }

    private void KeepRouteAnchors()
    {
        // The published entrance timeline writes the original XY values.
        _modeButton.xy = _fittedModePosition;
        _view.GetChild("Map").xy = _mapPosition;
        _view.GetChild("Back").xy = _backPosition;
    }

    // Only the decorative background bleeds beyond the design canvas. Controls
    // remain at their authored rectangles within the safe-area fitted page.
    internal static void FitViewportBackground(GComponent page)
    {
        GObject background=page.GetChild("Background");
        if(background==null||page.parent==null)return;
        GRoot root=GRoot.inst;
        Vector2 topLeft=page.GlobalToLocal(root.LocalToGlobal(Vector2.zero));
        Vector2 bottomRight=page.GlobalToLocal(root.LocalToGlobal(root.size));
        float designWidth=page.sourceWidth>0?page.sourceWidth:1920f;
        float designHeight=page.sourceHeight>0?page.sourceHeight:824f;
        float cover=Mathf.Max((bottomRight.x-topLeft.x+4)/designWidth,
            (bottomRight.y-topLeft.y+4)/designHeight);
        background.SetSize(designWidth*cover,designHeight*cover);
        background.SetXY((topLeft.x+bottomRight.x-background.width)/2,
            (topLeft.y+bottomRight.y-background.height)/2);
    }

    private void Hide()
    {
        bool live = FairyGuiMotion.IsAlive(_view);
        routeMotion.Reset(live);
        portraits.Reset(live);
        notice.Reset(live);
        tutorial.Dispose();
        if (live)
        {
            FinishModeFlip();
            _clickEffect?.Clear();
        }
        _masterEdges?.Detach();
        _chapters?.Close();
        if (live)
        {
            FairyGuiMotion.Reset(_view);
            _view.RemoveFromParent();
        }
        _guide?.SetFairyGuiPresentation(false);
        FairyGuiCameraVisibility.Refresh();
        _visible = false;
    }

    private void OnDestroy()
    {
        Hide();
        _masterEdges?.Dispose();
        _chapters?.Dispose();
        _clickEffect?.Dispose();
        _view?.Dispose();
        foreach (NTexture texture in _textures.Values) texture.Dispose();
        if (_instance == this) _instance = null;
    }
}
