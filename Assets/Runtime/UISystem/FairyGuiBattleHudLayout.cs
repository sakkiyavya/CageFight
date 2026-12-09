using System;
using System.Collections.Generic;
using System.Globalization;
using FairyGUI;
using UnityEngine;

/// <summary>Uses the published Battle components for both rendering and pointer input.</summary>
public sealed class FairyGuiBattleHudLayout : IDisposable
{
    internal const string BuildToggle = "BuildToggleInput";
    internal const string JoystickInput = "JoystickInput";
    internal const string SettingsInput = "SettingsInput";
    internal const string BookInput = "BookInput";

    private sealed class Hit
    {
        public GComponent node;
        public Rect design;
        public bool anchorLeft;
    }

    private sealed class SpellSlot
    {
        public GImage frame;
        public GImage icon;
        public GImage cooldown;
        public GTextField label, costLabel;
        public int displayedCost = -1;
        public GGraph mask;
        public GComponent clip;
        public GObject hit;
        public Sprite sprite;
        public NTexture framedTexture;
        public string key;
        public int seconds = -1;
        public int charges = -1;
    }

    private const int NoTouch = int.MinValue;
    private const float RuleIconSize = 96f;
    private const float RuleIconGap = 8f;
    private readonly FairyGuiBattleControls controls;
    private readonly FairyGuiSettingsPanel settings;
    private readonly Func<Sprite, NTexture> texture;
    private readonly GComponent view, joystick;
    private readonly EngineerHealthBar engineerHealth;
    private readonly List<EngineerHealthBar> enemyHealthBars = new List<EngineerHealthBar>();
    private readonly NTexture engineerFrame, stunStar;
    private readonly GImage joystickBase, joystickHandle;
    private readonly GImage upgrade, remove;
    private readonly GTextField timer, balance, income;
    private readonly bool hasResourceDivider;
    private readonly GObject fanPlate, buildToggle, cancel;
    private readonly GComponent resourcePlate;
    private readonly GObject resourceArtwork;
    private readonly Rect resourceArtworkDesign;
    private readonly Controller fan;
    private readonly Dictionary<GObject, Rect> authored = new Dictionary<GObject, Rect>();
    private readonly Dictionary<GTextField, int> fontSizes = new Dictionary<GTextField, int>();
    private readonly List<Hit> hits = new List<Hit>();
    private readonly Dictionary<int, NTexture> framedTextures = new Dictionary<int, NTexture>();
    private readonly GObject[] buildingArt = new GObject[3];
    private readonly GObject[] buildingHits = new GObject[3];
    private readonly SpellSlot[] spellSlots = new SpellSlot[4];
    private readonly HashSet<GObject> spellControls = new HashSet<GObject>();
    private readonly GLoader[] ruleIcons = new GLoader[10];
    private readonly Rect firstRuleBounds;
    private readonly GGraph ruleCatcher;
    private readonly GComponent rulePopup;
    private readonly GTextField ruleText;
    private GComponent bookModal, book;
    private BattleHeroSelection heroSelection;
    private FairyGuiBookPresenter bookPresenter;
    private float nextBookRefresh;
    private readonly float started = Time.time;
    private float fanProgress, fanFrom, fanStart = -10;
    private int heldBuilding = -1;
    private readonly float[] buildingReleased = { -10f, -10f, -10f };
    private float toggleReleased = -10f;
    private bool toggleHeld;
    private int buildingTouch = NoTouch, spellTouch = NoTouch, joystickTouch = NoTouch;
    private int aimedSlot = -1;
    private bool draggingSpell;
    private Vector2 stickOffset;
    private int displayedBalance = -1, displayedIncome = -1, displayedTimer = -1;
    public bool Expanded { get; private set; }
    internal bool ModalOpen => settings.IsOpen || bookModal != null || heroSelection?.IsOpen == true || FairyGuiBattleBridge.IsEntryGuideOpen;

    internal FairyGuiBattleHudLayout(FairyGuiBattleControls controls, FairyGuiSettingsPanel settings, Func<Sprite, NTexture> texture)
    {
        this.controls = controls;
        this.settings = settings;
        this.texture = texture;
        view = UIPackage.CreateObject("Battle", "BattleHUD").asCom;
        joystick = UIPackage.CreateObject("Battle", "BattleJoystick").asCom;
        view.opaque = false;
        joystick.opaque = false;
        joystickBase = joystick.GetChild("BackGround_0").asImage;
        joystickHandle = joystick.GetChild("Handle_1").asImage;
        fan = view.GetController("BuildFan");
        view.GetController("BattlePreview").selectedIndex = 1;
        foreach (var child in view.GetChildren())
        {
            child.touchable = false;
            Remember(child);
            if (child.name.StartsWith("GlobalRule", StringComparison.Ordinal) ||
                child.name.StartsWith("Triangle", StringComparison.Ordinal) ||
                child.name.StartsWith("LoadStage", StringComparison.Ordinal) ||
                child.name == "Text__Legacy__33")
                child.visible = false;
        }
        Remember(joystickBase);
        Remember(joystickHandle);
        engineerFrame = texture(Resources.Load<Sprite>("FairyGUI/EngineerHealthFrame"));
        stunStar = texture(Resources.Load<Sprite>("FairyGUI/EngineerStunStar"));
        engineerHealth = new EngineerHealthBar(engineerFrame, stunStar);
        view.AddChildAt(engineerHealth, 0);
        fanPlate = view.GetChild("FanPlate");
        if (fanPlate is GImage plate)
        {
            var filter = new ColorFilter();
            filter.AdjustSaturation(-1);
            plate.filter = filter;
        }
        buildToggle = view.GetChild("BuildMain");
        upgrade = view.GetChild("BuildUpgrade_10").asImage;
        remove = view.GetChild("RemoveBuild_11").asImage;
        balance = view.GetChild("CoinCount_26").asTextField;
        income = view.GetChild("CoinPerSecond_27").asTextField;
        hasResourceDivider = view.GetChild("ResourceDivider") != null;
        timer = view.GetChild("BattleTimer").asTextField;
        resourcePlate = view.GetChild("BG_25")?.asCom;
        resourceArtwork = resourcePlate?.GetChild("Artwork");
        if (resourceArtwork != null)
            resourceArtworkDesign = RectOf(resourceArtwork);

        cancel = view.GetChild("NoSpell_34");
        authored[cancel] = new Rect(1638, 30, 150, 150);
        cancel.alpha = 1;
        cancel.visible = false;

        var toggleInput = AddHit(view, BuildToggle, buildToggle, () => SetExpanded(!Expanded));
        toggleInput.onTouchBegin.Add(context =>
        {
            if (ModalOpen || context.inputEvent.button > 0) return;
            toggleHeld = true;
            context.CaptureTouch();
        });
        toggleInput.onTouchEnd.Add(() =>
        {
            toggleHeld = false;
            toggleReleased = Time.unscaledTime;
        });
        AddHit(view, SettingsInput, view.GetChild("Set_28"), () =>
        {
            CancelTouches();
            settings.Open();
        });
        var bookIcon = view.GetChild("Hand_book_30");
        AddHit(view, BookInput, bookIcon, OpenBook);
        Rect bookBounds = authored[bookIcon];
        firstRuleBounds = new Rect(bookBounds.xMax + RuleIconGap, bookBounds.center.y - RuleIconSize * .5f,
            RuleIconSize, RuleIconSize);
        AddHit(view, "UpgradeInput", upgrade, controls.Upgrade.ToggleUpgrade);
        AddHit(view, "RemoveInput", remove, controls.Remove.ToggleRemove);

        string[] buildingNames = { "CampButton_4", "DarkCampButton_1", "Tower_7" };
        var sectors = new[]
        {
            new Rect(30, 105, 195, 200), new Rect(125, 40, 190, 185), new Rect(295, 50, 180, 195)
        };
        var polygons = new[]
        {
            new[] {new Vector2(0,200),new Vector2(5,105),new Vector2(90,0),new Vector2(195,110),new Vector2(170,190)},
            new[] {new Vector2(0,70),new Vector2(105,0),new Vector2(190,0),new Vector2(160,160),new Vector2(105,185)},
            new[] {new Vector2(30,0),new Vector2(100,35),new Vector2(180,120),new Vector2(65,195),new Vector2(0,155)}
        };
        for (int i = 0; i < buildingArt.Length; i++)
        {
            int index = i;
            buildingArt[i] = view.GetChild(buildingNames[i]);
            var sector = sectors[i];
            sector.position += authored[fanPlate].position;
            var hit = CreateHit(view, "BuildingInput" + i, sector, polygons[i]);
            buildingHits[i] = hit;
            hit.onTouchBegin.Add(context => StartBuilding(index, context));
            hit.onTouchMove.Add(MoveBuilding);
            hit.onTouchEnd.Add(EndBuilding);
            hit.visible = false;
        }

        // Extend the spell column upward so the build fan can open to its left.
        Vector2 backpackOffset = view.GetChild("SpellFrame1").xy - view.GetChild("SpellFrame3").xy;
        GImage AddBackpackImage(string sourceName, string name)
        {
            var source = view.GetChild(sourceName).asImage;
            var image = new GImage { name = name, texture = source.texture, color = source.color, touchable = false };
            image.SetSize(source.width, source.height);
            image.xy = source.xy + backpackOffset;
            view.AddChild(image);
            Remember(image);
            return image;
        }
        AddBackpackImage("SpellFrame1", "SpellFrame4");
        AddBackpackImage("Magic1_13", "Magic4_25");
        AddBackpackImage("CooldownMask_14", "CooldownMask_26");
        var originalLabel = view.GetChild("CooldownText1").asTextField;
        var backpackLabel = new GTextField { name = "CooldownText4", touchable = false,
            autoSize = AutoSizeType.None, textFormat = originalLabel.textFormat,
            align = originalLabel.align, verticalAlign = originalLabel.verticalAlign };
        backpackLabel.SetSize(originalLabel.width, originalLabel.height);
        backpackLabel.xy = originalLabel.xy + backpackOffset;
        view.AddChild(backpackLabel);
        Remember(backpackLabel);

        int[] spellIds = { 13, 17, 21, 25 };
        for (int i = 0; i < spellSlots.Length; i++)
        {
            int index = i;
            GImage frame = view.GetChild("SpellFrame" + (i + 1)).asImage;
            GImage icon = view.GetChild("Magic" + (i + 1) + "_" + spellIds[i]).asImage;
            GImage cooldown = view.GetChild("CooldownMask_" + (spellIds[i] + 1)).asImage;
            GTextField label = view.GetChild("CooldownText" + (i + 1)).asTextField;
            var clip = new GComponent { name = "SpellClip" + (i + 1), touchable = false };
            var mask = new GGraph { touchable = false };
            clip.AddChild(mask);
            clip.mask = mask.displayObject;
            view.AddChild(clip);
            clip.AddChild(icon);
            clip.AddChild(cooldown);
            cooldown.fillMethod = FillMethod.Radial360;
            cooldown.fillOrigin = (int)Origin360.Bottom;
            cooldown.fillClockwise = true;
            cooldown.sortingOrder = 1;
            label.sortingOrder = 2;
            var costLabel = new GTextField { name = "SpellGold" + (i + 1), touchable = false,
                autoSize = AutoSizeType.None, align = AlignType.Center, verticalAlign = VertAlignType.Middle,
                sortingOrder = 2, visible = false };
            costLabel.textFormat = new TextFormat { font = label.textFormat.font, size = 24,
                color = new Color32(255, 224, 133, 255), outline = 2, outlineColor = Color.black };
            var bounds = authored[frame];
            costLabel.SetSize(bounds.width, 32);
            costLabel.SetXY(bounds.x, bounds.yMax - 38);
            view.AddChild(costLabel);
            Remember(costLabel);
            var hit = CreateHit(view, "SpellInput" + i, authored[frame]);
            spellControls.UnionWith(new GObject[] { frame, icon, cooldown, label, costLabel, hit });
            hit.rootContainer.hitArea = new EllipseMesh();
            hit.sortingOrder = 3;
            hit.onTouchBegin.Add(context => StartSpell(index, context));
            hit.onTouchMove.Add(MoveSpell);
            hit.onTouchEnd.Add(EndSpell);
            spellSlots[i] = new SpellSlot
            {
                frame = frame, icon = icon, cooldown = cooldown, label = label, costLabel = costLabel, hit = hit, clip = clip, mask = mask
            };
        }

        var stick = CreateHit(joystick, JoystickInput, authored[joystickBase]);
        stick.onTouchBegin.Add(StartJoystick);
        stick.onTouchMove.Add(MoveJoystick);
        stick.onTouchEnd.Add(EndJoystick);

        for (int i = 0; i < ruleIcons.Length; i++)
        {
            int index = i;
            Rect bounds = firstRuleBounds;
            bounds.x += i * (RuleIconSize + RuleIconGap);
            var target = CreateHit(view, "RuleInput" + i, bounds, anchorLeft: true);
            target.SetSize(RuleIconSize, RuleIconSize);
            var icon = new GLoader
            {
                fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false
            };
            icon.SetSize(RuleIconSize, RuleIconSize);
            icon.AddRelation(target, RelationType.Size);
            target.AddChild(icon);
            target.onClick.Add(() => ShowRule(index));
            ruleIcons[i] = icon;
        }
        ruleCatcher = new GGraph { name = "RuleDismiss" };
        ruleCatcher.onClick.Add(CloseRule);
        view.AddChild(ruleCatcher);
        rulePopup = new GComponent { name = "RuleDescription", touchable = false };
        var plateBackground = new GGraph { touchable = false };
        plateBackground.DrawRect(360, 98, 1, new Color(.74f,.57f,.31f), new Color(.12f,.09f,.07f,.94f));
        rulePopup.AddChild(plateBackground);
        ruleText = new GTextField { touchable = false, verticalAlign = VertAlignType.Middle };
        ruleText.SetXY(12, 6);
        ruleText.SetSize(336, 86);
        ruleText.textFormat = new TextFormat { font = "Noto Sans SC Medium", size = 18, color = Color.white };
        rulePopup.SetSize(360, 98);
        rulePopup.AddChild(ruleText);
        view.AddChild(rulePopup);
        CloseRule();

        controls.Spells.ResetForBattle();
        controls.Spells.HudCancelZone = IsCancelPoint;
        if (BuildingPlace.Instance) BuildingPlace.Instance.HudCancelZone = IsCancelPoint;
        GRoot.inst.AddChild(view);
        GRoot.inst.AddChild(joystick);
    }

    private static Rect RectOf(GObject node) => new Rect(node.x, node.y, node.width, node.height);

    private void Remember(GObject node)
    {
        authored[node] = RectOf(node);
        if (!(node is GTextField label)) return;
        var format = label.textFormat;
        fontSizes[label] = format.size;
        if (format.outline <= 0) return;
        format.outline = Mathf.Clamp(format.outline / Mathf.Max(1, format.size), 0, .12f);
        label.textFormat = format;
    }

    private GComponent CreateHit(GComponent parent, string name, Rect design, Vector2[] polygon = null, bool anchorLeft = false)
    {
        var node = new GComponent { name = name, opaque = polygon == null };
        if (polygon != null)
        {
            var shape = new GGraph();
            shape.DrawPolygon(design.width, design.height, polygon, Color.clear);
            shape.AddRelation(node, RelationType.Size);
            node.AddChild(shape);
        }
        parent.AddChild(node);
        hits.Add(new Hit { node = node, design = design, anchorLeft = anchorLeft });
        return node;
    }

    private GComponent AddHit(GComponent root, string name, GObject art, Action action)
    {
        var hit = CreateHit(root, name, authored[art]);
        hit.onClick.Add(() =>
        {
            if (!ModalOpen) action();
        });
        return hit;
    }

    private static Vector2 ScreenPoint(InputEvent input) => new Vector2(input.x, Screen.height - input.y);
    private void StartBuilding(int index, EventContext context)
    {
        if (ModalOpen || !Expanded || buildingTouch != NoTouch || spellTouch != NoTouch) return;
        var input = context.inputEvent;
        if (input.button > 0 || !controls.Buildings[index].BeginPlacement(Input.touchCount > 0 ? input.touchId : -1)) return;
        buildingTouch = input.touchId;
        heldBuilding = index;
        context.CaptureTouch();
        BuildingPlace.Instance.UpdatePlacement(ScreenPoint(input));
    }

    private void MoveBuilding(EventContext context)
    {
        if (context.inputEvent.touchId == buildingTouch)
            BuildingPlace.Instance?.UpdatePlacement(ScreenPoint(context.inputEvent));
    }

    private void EndBuilding(EventContext context)
    {
        var input = context.inputEvent;
        if (input.touchId != buildingTouch) return;
        ClearBuildingTouch();
        var place = BuildingPlace.Instance;
        if (!place) return;
        if (FairyGuiPointer.WasCanceled(input.touchId)) place.CancelPlacement();
        else
        {
            place.UpdatePlacement(ScreenPoint(input));
            place.ExitPlaceMode();
        }
    }

    private void ClearBuildingTouch()
    {
        buildingTouch = NoTouch;
        if (heldBuilding >= 0) buildingReleased[heldBuilding] = Time.unscaledTime;
        heldBuilding = -1;
    }

    private void StartSpell(int index, EventContext context)
    {
        if (ModalOpen || buildingTouch != NoTouch || spellTouch != NoTouch) return;
        var input = context.inputEvent;
        if (input.button > 0 || !controls.Spells.TryGetSpell(index, out var definition)) return;
        bool aiming = controls.Spells.BeginAim(index, ScreenPoint(input));
        if (definition.DragAim && !aiming) return;
        draggingSpell = aiming;
        aimedSlot = index;
        spellTouch = input.touchId;
        context.CaptureTouch();
    }

    private void MoveSpell(EventContext context)
    {
        if (draggingSpell && context.inputEvent.touchId == spellTouch)
            controls.Spells.UpdateAim(aimedSlot, ScreenPoint(context.inputEvent));
    }

    private void EndSpell(EventContext context)
    {
        var input = context.inputEvent;
        if (input.touchId != spellTouch) return;
        spellTouch = NoTouch;
        if (FairyGuiPointer.WasCanceled(input.touchId)) controls.Spells.CancelAim();
        else if (draggingSpell)
        {
            controls.Spells.UpdateAim(aimedSlot, ScreenPoint(input));
            controls.Spells.ReleaseAim(aimedSlot);
        }
        else
        {
            var hit = spellSlots[aimedSlot].hit;
            Vector2 local = hit.GlobalToLocal(input.position) - hit.size * .5f;
            float radius = Mathf.Min(hit.width, hit.height) * .5f;
            if (local.sqrMagnitude <= radius * radius) controls.Spells.Cast(aimedSlot);
        }

        draggingSpell = false;
        aimedSlot = -1;
    }

    private void StartJoystick(EventContext context)
    {
        if (ModalOpen || joystickTouch != NoTouch || context.inputEvent.button > 0) return;
        joystickTouch = context.inputEvent.touchId;
        context.CaptureTouch();
        MoveJoystick(context);
    }

    private void MoveJoystick(EventContext context)
    {
        if (context.inputEvent.touchId != joystickTouch) return;
        Vector2 point = GRoot.inst.GlobalToLocal(context.inputEvent.position);
        Vector2 offset = point - RectOf(joystickBase).center;
        float radius = Mathf.Max(1, joystickBase.width * .35f);
        stickOffset = Vector2.ClampMagnitude(offset, radius);
        float deadZone = radius * .10f;
        controls.Joystick.SetHudDirection(stickOffset.sqrMagnitude <= deadZone * deadZone
            ? Vector2.zero : new Vector2(stickOffset.x, -stickOffset.y));
    }

    private void EndJoystick(EventContext context)
    {
        if (context.inputEvent.touchId != joystickTouch) return;
        ResetJoystick();
    }

    private void ResetJoystick()
    {
        joystickTouch = NoTouch;
        stickOffset = Vector2.zero;
        if (controls && controls.Joystick) controls.Joystick.SetHudDirection(Vector2.zero);
    }

    internal void CancelTouches()
    {
        ResetJoystick();
        spellTouch = NoTouch;
        aimedSlot = -1;
        draggingSpell = false;
        buildingTouch = NoTouch;
        heldBuilding = -1;
        toggleHeld = false;
        if (controls && controls.Spells) controls.Spells.CancelAim();
        BuildingPlace.Instance?.CancelPlacement();
    }

    private bool IsCancelPoint(Vector2 screenPoint) =>
        Fit(authored[cancel]).Contains(GRoot.inst.GlobalToLocal(new Vector2(screenPoint.x, Screen.height - screenPoint.y)));

    internal bool BlocksWorldPoint(Vector2 screenPoint)
    {
        if (ModalOpen || ruleCatcher.visible) return true;
        Vector2 point = GRoot.inst.GlobalToLocal(new Vector2(screenPoint.x, Screen.height - screenPoint.y));
        foreach (var hit in hits)
        {
            if (!hit.node.visible) continue;
            Rect rect = RectOf(hit.node);
            if (hit.node.rootContainer.hitArea?.HitTest(rect, point) ?? rect.Contains(point))
                return true;
        }
        return false;
    }

    private void SetExpanded(bool expanded)
    {
        if (buildingTouch != NoTouch) return;
        fanFrom = fanProgress;
        fanStart = Time.unscaledTime;
        Expanded = expanded;
        foreach (var hit in buildingHits) hit.visible = expanded;
        if (expanded) fan.selectedIndex = 1;
    }

    private Rect viewport;
    private float viewportScale;

    private void LayoutViewport()
    {
        Rect safe = FairyGuiViewport.RootSafe;
        if (safe == viewport || safe.width <= 0 || safe.height <= 0) return;
        viewport = safe;
        viewportScale = Mathf.Min(viewport.width / 1920f, viewport.height / 824f);
        float scale = viewportScale;
        foreach (var pair in authored) ApplyRect(pair.Key, Fit(pair.Value, anchorBottom: spellControls.Contains(pair.Key)));
        foreach (var hit in hits) ApplyRect(hit.node, Fit(hit.design, hit.anchorLeft, spellControls.Contains(hit.node)));
        foreach (var pair in fontSizes)
        {
            var format = pair.Key.textFormat;
            int size = Mathf.Max(1, Mathf.RoundToInt(pair.Value * scale));
            if (format.size != size)
            {
                format.size = size;
                pair.Key.textFormat = format;
            }
        }

        if (resourceArtwork != null && resourcePlate.sourceWidth > 0 && resourcePlate.sourceHeight > 0)
        {
            float sx = resourcePlate.width / resourcePlate.sourceWidth;
            float sy = resourcePlate.height / resourcePlate.sourceHeight;
            ApplyRect(resourceArtwork, new Rect(resourceArtworkDesign.x * sx, resourceArtworkDesign.y * sy,
                resourceArtworkDesign.width * sx, resourceArtworkDesign.height * sy));
        }
    }

    private Rect Fit(Rect design, bool anchorLeft = false, bool anchorBottom = false)
    {
        Rect area = viewport;
        float scale = viewportScale;
        float x = !anchorLeft && design.x > 960 ? area.xMax - (1920 - design.x) * scale : area.x + design.x * scale;
        float y = anchorBottom || design.y > 412 ? area.yMax - (824 - design.y) * scale : area.y + design.y * scale;
        if (!anchorLeft && design.x == 840) x = area.center.x - design.width * scale * .5f;
        return new Rect(x, y, design.width * scale, design.height * scale);
    }

    private static void ApplyRect(GObject node, Rect rect)
    {
        node.SetXY(rect.x, rect.y);
        node.SetSize(rect.width, rect.height);
    }

    private void UpdateEngineerHealthBars()
    {
        var camera = Camera.main;
        engineerHealth.Refresh(EngineerController.Active, camera);
        int count = 0;
        foreach (var team in TeamCommander.ActiveTeams)
        {
            var enemy = team.Engineer;
            if (!enemy || !enemy.isActiveAndEnabled || !enemy.EnemyAI) continue;
            if (count == enemyHealthBars.Count)
            {
                var bar = new EngineerHealthBar(engineerFrame, stunStar) { name = "EnemyEngineerHealthBar" };
                view.AddChildAt(bar, 0);
                enemyHealthBars.Add(bar);
            }
            enemyHealthBars[count++].Refresh(enemy, camera);
        }
        for (int i = count; i < enemyHealthBars.Count; i++)
            enemyHealthBars[i].Refresh(null, camera);
    }

    internal void Update()
    {
        var root = GRoot.inst;
        view.SetSize(root.width, root.height);
        joystick.SetSize(root.width, root.height);
        UpdateEngineerHealthBars();
        LayoutViewport();
        UpdateHeroSelection();
        joystickHandle.xy = Fit(authored[joystickHandle]).position + stickOffset;
        var placement = BuildingPlace.Instance;
        bool placing = placement && placement.IsPlacing;
        if (buildingTouch != NoTouch && !placing)
            ClearBuildingTouch();
        cancel.visible = controls.Spells.IsAiming || placing;
        upgrade.color = BuildingUpgradeButton.Active ? new Color(.65f,.92f,1f) : Color.white;
        remove.color = BuildingRemoveButton.Active ? new Color(1f,.58f,.48f) : Color.white;

        float elapsed = Time.unscaledTime - fanStart;
        float progress = Mathf.Clamp01(elapsed / (Expanded ? .3f : .18f));
        fanProgress = Mathf.Lerp(fanFrom, Expanded ? 1 : 0, 1 - Mathf.Pow(1 - progress, 3));
        fan.selectedIndex = Expanded || fanProgress > .001f ? 1 : 0;
        Vector2 origin = Fit(authored[buildToggle]).center;
        AnimateFan(fanPlate, origin, fanProgress, 1f);
        AnimateFan(buildToggle, origin, 1f, PressScale(toggleHeld, toggleReleased));
        for (int i = 0; i < buildingArt.Length; i++)
        {
            float stagger = Mathf.Clamp01((elapsed - i * .035f) / .25f);
            float amount = Expanded ? Mathf.Lerp(fanFrom, 1f, 1 - Mathf.Pow(1 - stagger, 3)) : fanProgress;
            AnimateFan(buildingArt[i], origin, amount, PressScale(heldBuilding == i, buildingReleased[i]));
        }

        for (int i = 0; i < spellSlots.Length; i++) UpdateSpell(i);
        UpdateCounters();
        UpdateRules();
        if (bookModal != null)
        {
            bookModal.SetSize(root.width, root.height);
            FitBook();
            if (Time.unscaledTime >= nextBookRefresh)
            {
                nextBookRefresh = Time.unscaledTime + .15f;
                bookPresenter.Refresh();
            }
        }
    }

    private void UpdateHeroSelection()
    {
        if (heroSelection != null && !heroSelection.IsOpen && !heroSelection.ShowingArrival)
        {
            heroSelection.Dispose();
            heroSelection = null;
        }

        if (heroSelection == null && !ModalOpen && MainBaseHeroSummoning.TryBeginSelection() is MainBaseHeroSummoning source)
        {
            CancelTouches();
            CloseRule();
            TroopTrainingPanel.DeselectBuilding(TroopTrainingPanel.ActiveBuilding);
            BuildingUpgradeButton.CloseAll();
            BuildingRemoveButton.CloseAll();
            heroSelection = new BattleHeroSelection(source, texture);
        }

        heroSelection?.Fit(viewport);
    }

    private static float PressScale(bool held, float releaseTime)
    {
        if (held) return .91f;
        float t = Mathf.Clamp01((Time.unscaledTime - releaseTime) / .22f);
        return 1f + Mathf.Sin(t * Mathf.PI * 2) * .045f * (1f - t);
    }

    private void AnimateFan(GObject node, Vector2 origin, float amount, float pressScale)
    {
        Rect rect = Fit(authored[node]);
        float spread = .15f + .85f * amount;
        Vector2 size = rect.size * (spread * pressScale);
        Vector2 center = Vector2.LerpUnclamped(origin, rect.center, spread);
        ApplyRect(node, new Rect(center - size * .5f, size));
        node.alpha = amount;
    }

    private void UpdateCounters()
    {
        var coins = Coins.Instance;
        if (coins && displayedBalance != coins.CurrentCoins)
        {
            displayedBalance = coins.CurrentCoins;
            balance.text = displayedBalance.ToString(hasResourceDivider ? "N0" : "0", CultureInfo.InvariantCulture);
        }
        if (coins && displayedIncome != coins.NetCoinPerSec)
        {
            displayedIncome = coins.NetCoinPerSec;
            string rate = displayedIncome.ToString(hasResourceDivider ? "N0" : "0", CultureInfo.InvariantCulture);
            income.text = hasResourceDivider ? $"+{rate}/秒" : rate;
        }
        var goal = controls.Goal;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(goal && goal.HasCountdown ? goal.RemainingSeconds : Time.time - started));
        if (seconds != displayedTimer)
        {
            displayedTimer = seconds;
            timer.text = $"{seconds / 60:00}:{seconds % 60:00}";
        }
    }

    private void UpdateSpell(int index)
    {
        SpellSlot slot = spellSlots[index];
        bool available = controls.Spells.TryGetSpell(index, out var definition);
        slot.hit.visible = available;
        slot.costLabel.visible = available && UserGlobalInfo.Instance?.HasMagicBackpack == true;
        if (slot.costLabel.visible)
        {
            int cost = EngineerWeaponEquipment.PlayerSpellCost(definition.GoldCost);
            if (cost != slot.displayedCost) slot.costLabel.text = cost + " 金币";
            slot.displayedCost = cost;
        }
        string key = available ? definition.IconKey : null;
        if (slot.key != key)
        {
            slot.key = key;
            slot.framedTexture = FramedSpell(key);
            slot.sprite = null;
        }
        var sprite = available && slot.framedTexture == null && ResourceManager.Instance ? ResourceManager.Instance.GetSprite(key) : null;
        if (sprite != slot.sprite || !available)
            slot.sprite = sprite;
        var art = slot.framedTexture ?? texture(slot.sprite);
        slot.frame.visible = slot.framedTexture == null && (index < 3 || UserGlobalInfo.Instance?.HasMagicBackpack == true);
        slot.icon.visible = slot.cooldown.visible = available && art != null;
        if (art != null)
        {
            if (slot.icon.texture != art) slot.icon.texture = slot.cooldown.texture = art;
            Rect frame = RectOf(slot.frame);
            float diameter = Mathf.Min(frame.width, frame.height);
            Vector2 size = Vector2.one * diameter;
            if (slot.framedTexture == null && slot.sprite != null)
                size = slot.sprite.rect.size.normalized * (diameter * .91f);
            Rect rect = new Rect(frame.center - size * .5f, size);
            ApplyRect(slot.icon, rect);
            ApplyRect(slot.cooldown, rect);
            slot.clip.SetSize(view.width, view.height);
            slot.mask.SetXY(frame.x, frame.y);
            if (slot.mask.width != frame.width || slot.mask.height != frame.height)
                slot.mask.DrawEllipse(frame.width, frame.height, Color.white);
        }

        float remaining = available ? controls.Spells.RemainingCooldown(index) : 0;
        slot.icon.color = new Color(.38f, .38f, .38f);
        slot.cooldown.color = Color.white;
        slot.cooldown.fillAmount = available && definition.Cooldown > 0 ? 1f - Mathf.Clamp01(remaining / definition.Cooldown) : 1f;
        int seconds = remaining > .05f ? Mathf.CeilToInt(remaining) : 0;
        int charges = available && definition.MaxCharges > 1 ? controls.Spells.AvailableCharges(index) : -1;
        if (seconds == slot.seconds && charges == slot.charges) return;
        slot.seconds = seconds;
        slot.charges = charges;
        slot.label.text = seconds > 0 ? seconds.ToString() : charges > 0 ? $"{charges}/{definition.MaxCharges}" : string.Empty;
    }

    private NTexture FramedSpell(string key)
    {
        if (key == null || !key.StartsWith("Magic UI_", StringComparison.Ordinal) ||
            !int.TryParse(key.Substring(9), out int index) || index < 0 || index >= 35) return null;
        if (framedTextures.TryGetValue(index, out var cached)) return cached;
        var package = UIPackage.GetByName("Battle");
        var item = package?.GetItem("designSpellAtlas");
        if (item == null) return null;
        package.GetItemAsset(item);
        var atlas = item.texture;
        if (atlas == null) return null;
        var rect = new Rect(15 + index % 5 * 201 - atlas.offset.x, 15 + index / 5 * 202 - atlas.offset.y, 190, 190);
        var result = new NTexture(atlas, rect, atlas.rotated) { destroyMethod = DestroyMethod.None };
        framedTextures.Add(index, result);
        return result;
    }

    private void UpdateRules()
    {
        var rules = controls.Rules.Entries;
        for (int i = 0; i < ruleIcons.Length; i++)
        {
            var icon = ruleIcons[i];
            icon.parent.visible = i < rules.Count && rules[i].icon != null;
            if (icon.parent.visible)
                icon.texture = texture(rules[i].icon);
        }
        if (!ruleCatcher.visible) return;
        if (ruleCatcher.width != view.width || ruleCatcher.height != view.height)
            ruleCatcher.DrawRect(view.width, view.height, 0, Color.clear, Color.clear);
        Rect near = Fit(new Rect(firstRuleBounds.x, firstRuleBounds.yMax + RuleIconGap, 360, 98), anchorLeft: true);
        rulePopup.SetScale(near.width / 360f, near.height / 98f);
        rulePopup.SetXY(near.x, near.y);
    }

    private void ShowRule(int index)
    {
        if (ModalOpen || index >= controls.Rules.Entries.Count) return;
        ruleText.text = controls.Rules.Entries[index].description;
        ruleCatcher.visible = rulePopup.visible = true;
    }

    private void CloseRule() => ruleCatcher.visible = rulePopup.visible = false;

    private void OpenBook()
    {
        if (!FairyGuiPackageLoader.EnsureReady("MenuPanels") || !FairyGuiPackageLoader.EnsureReady("StageSelect")) return;
        var panel = UIPackage.CreateObject("MenuPanels", "BookPanel")?.asCom;
        var presenter = FairyGuiMenuBridge.BindBattleBook(panel, FairyGuiMenuServices.Ensure().Data, texture);
        if (presenter == null)
        {
            panel?.Dispose();
            return;
        }
        CancelTouches();
        book = panel;
        bookPresenter = presenter;
        var close = book.GetChild("CloseButton");
        close.onClick.Add(() => FairyGuiMotion.Close(book, CloseBook));
        FairyGuiMotion.Install(book);
        bookModal = new GComponent { name = "BattleBook", opaque = true, sortingOrder = 9999 };
        var root = GRoot.inst;
        bookModal.SetSize(root.width, root.height);
        root.AddChild(bookModal);
        bookModal.AddChild(book);
        FitBook();
        bookPresenter.Refresh();
    }

    private void FitBook()
    {
        FairyGuiViewport.FitCentered(book, viewport);
        if (Input.GetKeyDown(KeyCode.Escape)) FairyGuiMotion.Close(book, CloseBook);
    }

    private void CloseBook()
    {
        bookModal?.Dispose();
        bookModal = book = null;
        bookPresenter = null;
    }

    public void Dispose()
    {
        heroSelection?.Dispose();
        heroSelection = null;
        settings.Dismiss();
        CloseBook();
        CancelTouches();
        if (controls && controls.Spells) controls.Spells.HudCancelZone = null;
        if (BuildingPlace.Instance) BuildingPlace.Instance.HudCancelZone = null;
        BuildingUpgradeButton.CloseAll();
        BuildingRemoveButton.CloseAll();
        view.Dispose();
        joystick.Dispose();
        foreach (var cached in framedTextures.Values) cached.Dispose();
    }
}
