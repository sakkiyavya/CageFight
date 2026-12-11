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

    private enum Anchor { TopLeft, TopCenter, TopRight, BottomLeft, BottomRight }

    private sealed class Hit
    {
        public GComponent node;
        public Rect design;
        public Anchor anchor;
    }

    // FairyGUI 的 PolygonMesh 按本地原像素判定。先把触点映射回设计尺寸，
    // 同一扇区在任何缩放系数下都仍与图标对齐。
    private sealed class ScaledSectorHit : IHitTest
    {
        private readonly PolygonMesh polygon = new PolygonMesh();
        private readonly Rect design;

        public ScaledSectorHit(Vector2 size, Vector2[] points)
        {
            design = new Rect(Vector2.zero, size);
            foreach (var point in points) polygon.Add(point);
        }

        public bool HitTest(Rect content, Vector2 point)
        {
            if (content.width <= 0f || content.height <= 0f || !content.Contains(point)) return false;
            return polygon.HitTest(design, new Vector2(
                (point.x - content.x) * design.width / content.width,
                (point.y - content.y) * design.height / content.height));
        }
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
    private readonly GTextField objectiveLabel, objectiveSuffix;
    private readonly GGraph objectivePlate, objectiveAccent;
    private const float ObjectiveHold = 1.65f, ObjectiveRise = .72f;
    private const float EnemyLevelHold = 1.5f, EnemyLevelRise = .67f;
    private readonly GComponent enemyLevelBadge;
    private readonly GTextField enemyLevelTitle, enemyIdolTitle;
    private float objectiveAge;
    private bool objectiveInitialized, objectiveFinished, objectiveAttack, objectiveUsesClock;
    private readonly bool hasResourceDivider;
    private readonly GObject fanPlate, buildToggle, cancel;
    private readonly GComponent resourcePlate;
    private readonly GObject resourceArtwork;
    private readonly Rect resourceArtworkDesign;
    private readonly Controller fan;
    private readonly Dictionary<GObject, Rect> authored = new Dictionary<GObject, Rect>();
    private readonly Dictionary<GObject, Anchor> anchors = new Dictionary<GObject, Anchor>();
    private readonly Dictionary<GTextField, int> fontSizes = new Dictionary<GTextField, int>();
    private readonly List<Hit> hits = new List<Hit>();
    private readonly Dictionary<int, NTexture> framedTextures = new Dictionary<int, NTexture>();
    private readonly GObject[] buildingArt = new GObject[3];
    private readonly GObject[] buildingHits = new GObject[3];
    private readonly SpellSlot[] spellSlots = new SpellSlot[4];
    private readonly GLoader[] ruleIcons = new GLoader[10];
    private readonly GGraph[] heroRuleFrames = new GGraph[10];
    private readonly Rect firstRuleBounds;
    private readonly GGraph ruleCatcher;
    private readonly GComponent rulePopup;
    private readonly GTextField ruleText;
    private int openRuleIndex;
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
    internal GComponent HintRoot => view;
    internal bool HintFanExpanded => Expanded;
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
            Remember(child, HudAnchor(child.name));
            if (child.name.StartsWith("GlobalRule", StringComparison.Ordinal) ||
                child.name.StartsWith("Triangle", StringComparison.Ordinal) ||
                child.name.StartsWith("LoadStage", StringComparison.Ordinal) ||
                child.name == "Text__Legacy__33")
                child.visible = false;
        }
        Remember(joystickBase, Anchor.BottomLeft);
        Remember(joystickHandle, Anchor.BottomLeft);
        // 摇杆底座整个组合沿左下安全边放置，而非留在旧模板偏内的坐标。
        Vector2 stickShift = new Vector2(38f - authored[joystickBase].x, 551f - authored[joystickBase].y);
        foreach (var stickArt in new GObject[] { joystickBase, joystickHandle })
        {
            Rect stickRect = authored[stickArt];
            stickRect.position += stickShift;
            authored[stickArt] = stickRect;
        }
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
        objectivePlate = new GGraph { name = "BattleObjectivePlate", touchable = false, visible = false };
        objectivePlate.DrawRect(682, 128, 2, new Color32(174, 123, 60, 230), new Color32(35, 24, 19, 239));
        objectiveAccent = new GGraph { name = "BattleObjectiveAccent", touchable = false, visible = false };
        objectiveAccent.DrawRect(108, 3, 0, Color.clear, new Color32(222, 171, 92, 255));
        objectiveLabel = CreateObjectiveLabel("BattleObjective");
        objectiveSuffix = CreateObjectiveLabel("BattleObjectiveSuffix");
        // Keep the authored, live timer above the brief objective plate.
        view.AddChildAt(objectivePlate, view.GetChildIndex(timer));
        view.AddChildAt(objectiveAccent, view.GetChildIndex(timer));
        view.AddChild(objectiveLabel);
        view.AddChild(objectiveSuffix);
        enemyLevelBadge = new GComponent { name = "BattleEnemyLevels", visible = false, touchable = false };
        enemyLevelBadge.SetSize(590, 110);
        var enemyLevelPlate = new GGraph { touchable = false };
        enemyLevelPlate.DrawRect(590, 110, 2, new Color32(144, 105, 64, 222), new Color32(35, 24, 19, 226));
        enemyLevelBadge.AddChild(enemyLevelPlate);
        enemyLevelTitle = CreateObjectiveLabel("EnemyTotalLevel");
        enemyIdolTitle = CreateObjectiveLabel("EnemyIdolLevels");
        enemyLevelTitle.visible = enemyIdolTitle.visible = true;
        SetScaledFont(enemyLevelTitle, 40);
        SetScaledFont(enemyIdolTitle, 32);
        ApplyRect(enemyLevelTitle, new Rect(12, 6, 566, 49));
        ApplyRect(enemyIdolTitle, new Rect(12, 54, 566, 45));
        enemyLevelBadge.AddChild(enemyLevelTitle);
        enemyLevelBadge.AddChild(enemyIdolTitle);
        view.AddChild(enemyLevelBadge);
        resourcePlate = view.GetChild("BG_25")?.asCom;
        resourceArtwork = resourcePlate?.GetChild("Artwork");
        if (resourceArtwork != null)
            resourceArtworkDesign = RectOf(resourceArtwork);

        cancel = view.GetChild("NoSpell_34");
        authored[cancel] = new Rect(1594, 32, 150, 150);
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
            var hit = CreateHit(view, "BuildingInput" + i, sector, Anchor.BottomRight, polygons[i]);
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
            Remember(image, Anchor.BottomRight);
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
        Remember(backpackLabel, Anchor.BottomRight);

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
            Remember(costLabel, Anchor.BottomRight);
            var hit = CreateHit(view, "SpellInput" + i, authored[frame], Anchor.BottomRight);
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

        var stick = CreateHit(joystick, JoystickInput, authored[joystickBase], Anchor.BottomLeft);
        stick.onTouchBegin.Add(StartJoystick);
        stick.onTouchMove.Add(MoveJoystick);
        stick.onTouchEnd.Add(EndJoystick);

        for (int i = 0; i < ruleIcons.Length; i++)
        {
            int index = i;
            Rect bounds = firstRuleBounds;
            bounds.x += i * (RuleIconSize + RuleIconGap);
            var target = CreateHit(view, "RuleInput" + i, bounds, Anchor.TopLeft);
            target.SetSize(RuleIconSize, RuleIconSize);
            var icon = new GLoader
            {
                fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false
            };
            icon.SetSize(RuleIconSize, RuleIconSize);
            icon.AddRelation(target, RelationType.Size);
            target.AddChild(icon);
            var heroFrame = new GGraph { name = "ActiveHeroRuleFrame", touchable = false, visible = false };
            heroFrame.DrawRect(RuleIconSize, RuleIconSize, 3, new Color(.98f, .78f, .39f), Color.clear);
            heroFrame.AddRelation(target, RelationType.Size);
            target.AddChild(heroFrame);
            heroRuleFrames[i] = heroFrame;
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
        ruleText = new GTextField { touchable = false, verticalAlign = VertAlignType.Middle, autoSize = AutoSizeType.Shrink };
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

    private static GTextField CreateObjectiveLabel(string name) => new GTextField
    {
        name = name, touchable = false, visible = false, singleLine = true,
        verticalAlign = VertAlignType.Middle, autoSize = AutoSizeType.Shrink,
        textFormat = new TextFormat
        {
            font = "Noto Sans SC Medium", align = AlignType.Center, size = 34,
            color = new Color32(255, 230, 178, 255), outline = .065f, outlineColor = Color.black
        }
    };

    private static Rect RectOf(GObject node) => new Rect(node.x, node.y, node.width, node.height);

    private static Anchor HudAnchor(string name)
    {
        if (name == "BattleTimer") return Anchor.TopCenter;
        if (name == "BuildUpgrade_10" || name == "RemoveBuild_11" || name == "NoSpell_34")
            return Anchor.TopRight;
        if (name == "FanPlate" || name == "BuildMain" || name == "CampButton_4" ||
            name == "DarkCampButton_1" || name == "Tower_7" ||
            name.StartsWith("Spell", StringComparison.Ordinal) ||
            name.StartsWith("Magic", StringComparison.Ordinal) ||
            name.StartsWith("Cooldown", StringComparison.Ordinal))
            return Anchor.BottomRight;
        return Anchor.TopLeft;
    }

    private void Remember(GObject node, Anchor anchor)
    {
        authored[node] = RectOf(node);
        anchors[node] = anchor;
        if (!(node is GTextField label)) return;
        var format = label.textFormat;
        fontSizes[label] = format.size;
        if (format.outline <= 0) return;
        format.outline = Mathf.Clamp(format.outline / Mathf.Max(1, format.size), 0, .12f);
        label.textFormat = format;
    }

    private GComponent CreateHit(GComponent parent, string name, Rect design, Anchor anchor, Vector2[] polygon = null)
    {
        var node = new GComponent { name = name, opaque = true };
        if (polygon != null)
            node.rootContainer.hitArea = new ScaledSectorHit(design.size, polygon);
        parent.AddChild(node);
        hits.Add(new Hit { node = node, design = design, anchor = anchor });
        return node;
    }

    private GComponent AddHit(GComponent root, string name, GObject art, Action action)
    {
        var hit = CreateHit(root, name, authored[art], anchors[art]);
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
        FairyGuiBattleBridge.ShowFirstSpellHint(definition);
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
        RectOf(cancel).Contains(GRoot.inst.GlobalToLocal(new Vector2(screenPoint.x, Screen.height - screenPoint.y)));

    internal bool BlocksWorldPoint(Vector2 screenPoint)
    {
        if (ModalOpen || ruleCatcher.visible) return true;
        Vector2 global = new Vector2(screenPoint.x, Screen.height - screenPoint.y);
        foreach (var hit in hits)
        {
            if (!hit.node.visible || !hit.node.touchable || !hit.node.onStage) continue;
            Rect rect = new Rect(Vector2.zero, hit.node.size);
            Vector2 local = hit.node.GlobalToLocal(global);
            if (hit.node.rootContainer.hitArea?.HitTest(rect, local) ?? rect.Contains(local))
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

    private const float DesignWidth = 1920f;
    private const float DesignHeight = 824f;
    private const float MinLayoutWidth = 1500f;
    private Rect lastSafeArea, viewport;
    private float viewportScale;

    private void LayoutViewport(Rect safe)
    {
        if (safe == lastSafeArea || safe.width <= 0 || safe.height <= 0) return;
        if (viewportScale > 0 && (joystickTouch != NoTouch || buildingTouch != NoTouch ||
            spellTouch != NoTouch || toggleHeld)) CancelTouches();
        lastSafeArea = safe;

        float margin = 12f * Mathf.Min(safe.width / MinLayoutWidth, safe.height / DesignHeight);
        viewport = Rect.MinMaxRect(safe.xMin + margin, safe.yMin + margin, safe.xMax - margin, safe.yMax - margin);
        viewportScale = Mathf.Min(viewport.width / MinLayoutWidth, viewport.height / DesignHeight);
        float scale = viewportScale;
        foreach (var pair in authored) ApplyRect(pair.Key, Fit(pair.Value, anchors[pair.Key]));
        foreach (var hit in hits) ApplyRect(hit.node, Fit(hit.design, hit.anchor));

        // 规则与计时各占自己的区域；窄屏规则图标换行，不挤到右边工具或法术。
        float rightReserve = 455f;
        int columns = Mathf.Clamp(Mathf.FloorToInt((viewport.width / scale - firstRuleBounds.x -
            rightReserve + RuleIconGap) / (RuleIconSize + RuleIconGap)), 1, ruleIcons.Length);
        for (int i = 0; i < ruleIcons.Length; i++)
        {
            Rect slot = firstRuleBounds;
            slot.position += new Vector2(i % columns, i / columns) * (RuleIconSize + RuleIconGap);
            ApplyRect(ruleIcons[i].parent, Fit(slot, Anchor.TopLeft));
        }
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

    private Rect Fit(Rect design, Anchor anchor)
    {
        Rect area = viewport;
        float scale = viewportScale;
        bool right = anchor == Anchor.TopRight || anchor == Anchor.BottomRight;
        bool bottom = anchor == Anchor.BottomLeft || anchor == Anchor.BottomRight;
        float x = anchor == Anchor.TopCenter ? area.center.x + (design.x - DesignWidth * .5f) * scale :
            right ? area.xMax - (DesignWidth - design.x) * scale : area.xMin + design.x * scale;
        float y = bottom ? area.yMax - (DesignHeight - design.y) * scale : area.yMin + design.y * scale;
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
        LayoutViewport(FairyGuiViewport.RootSafe);
        UpdateHeroSelection();
        joystickHandle.xy = Fit(authored[joystickHandle], Anchor.BottomLeft).position + stickOffset;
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
        Vector2 origin = Fit(authored[buildToggle], Anchor.BottomRight).center;
        AnimateFan(fanPlate, origin, fanProgress, 1f);
        AnimateFan(buildToggle, origin, 1f, PressScale(toggleHeld, toggleReleased));
        for (int i = 0; i < buildingArt.Length; i++)
        {
            float stagger = Mathf.Clamp01((elapsed - i * .035f) / .25f);
            float amount = Expanded ? Mathf.Lerp(fanFrom, 1f, 1 - Mathf.Pow(1 - stagger, 3)) : fanProgress;
            AnimateFan(buildingArt[i], origin, amount, PressScale(heldBuilding == i, buildingReleased[i]));
        }

        for (int i = 0; i < spellSlots.Length; i++) UpdateSpell(i);
        UpdateOpeningObjective();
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
        Rect rect = Fit(authored[node], anchors[node]);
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
        if (objectiveInitialized && !objectiveUsesClock && !string.IsNullOrEmpty(enemyLevelTitle.text)) return;
        var goal = controls.Goal;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(goal && goal.HasCountdown ? goal.RemainingSeconds : Time.time - started));
        if (seconds != displayedTimer)
        {
            displayedTimer = seconds;
            timer.text = $"{seconds / 60:00}:{seconds % 60:00}";
        }
    }

    private void UpdateOpeningObjective()
    {
        if (viewportScale <= 0f) return;
        if (!objectiveInitialized)
        {
            objectiveInitialized = true;
            var stage = SceneFSM.Instance?.CurrentStageConfig;
            if (!stage) { objectiveFinished = true; return; }
            var goal = controls.Goal;
            objectiveUsesClock = goal && goal.HasCountdown && stage.stageType != UserGlobalInfo.StageType.Boss;
            objectiveAttack = objectiveUsesClock && stage.stageType == UserGlobalInfo.StageType.Attack;
            if (!objectiveUsesClock)
                timer.text = stage.stageType == UserGlobalInfo.StageType.Boss
                    ? (stage.spawnEnemyBaseInBossStage ? "拆营或击败 Boss" : "击败敌方 Boss") :
                    stage.stageType == UserGlobalInfo.StageType.Attack ? "击破敌方大本营" : "守住我方大本营";
            objectiveLabel.text = objectiveAttack ? "在" : "坚守至倒计时结束，或击破敌营";
            objectiveSuffix.text = "内击破敌方大本营";

            int bonus = GlobalRuleManager.EnemyLevelBonus;
            enemyLevelTitle.text = $"敌方总等级  Lv.{LevelScale.WithBonus(stage.EnemyTotalLevel, bonus)}";
            enemyIdolTitle.text = $"神像等级  攻 Lv.{Mathf.Max(1, stage.enemyAttackMagicLevel + bonus)}  ·  防 Lv.{Mathf.Max(1, stage.enemyDefenseMagicLevel + bonus)}";
        }
        if (string.IsNullOrEmpty(enemyLevelTitle.text)) return;

        Rect timerHome = Fit(authored[timer], Anchor.TopCenter);
        // Give the existing dialogue and settings priority without changing battle time.
        bool obscured = ModalOpen || DialogueManager.IsInputBlocked || Time.timeScale <= 0f;
        bool heroArriving = heroSelection?.ShowingArrival == true;
        if (!obscured)
            objectiveAge = Mathf.Min(ObjectiveHold + ObjectiveRise + EnemyLevelHold + EnemyLevelRise,
                objectiveAge + Mathf.Min(Time.unscaledDeltaTime, .1f));
        float firstEnd = ObjectiveHold + ObjectiveRise;
        objectiveFinished = objectiveAge >= firstEnd;
        bool showing = !obscured && !heroArriving && !objectiveFinished;
        objectivePlate.visible = objectiveAccent.visible = showing;
        objectiveLabel.visible = showing && objectiveUsesClock;
        objectiveSuffix.visible = showing && objectiveAttack;

        if (!showing)
        {
            ApplyRect(timer, timerHome);
            SetScaledFont(timer, (objectiveUsesClock ? fontSizes[timer] : 29f) * viewportScale);
        }
        else
        {
            float rise = Mathf.Clamp01((objectiveAge - ObjectiveHold) / ObjectiveRise);
            float slide = rise * rise * (3f - 2f * rise);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.30f, .92f, rise));
            float scale = viewportScale * Mathf.Lerp(1f, .66f, slide);
            Vector2 center = Vector2.Lerp(new Vector2(viewport.center.x, viewport.yMin + viewport.height * .43f), timerHome.center, slide);
            objectivePlate.SetScale(scale, scale);
            objectivePlate.SetXY(center.x - 341f * scale, center.y - 64f * scale);
            objectiveAccent.SetScale(scale, scale);
            objectiveAccent.SetXY(center.x - 54f * scale, center.y + 62f * scale);
            objectiveLabel.alpha = objectiveSuffix.alpha = objectivePlate.alpha = objectiveAccent.alpha = fade;

            Vector2 offset = objectiveAttack ? new Vector2(-146f, 0f) :
                objectiveUsesClock ? new Vector2(0f, 21f) : Vector2.zero;
            Vector2 timeCenter = center + offset * viewportScale * (1f - slide);
            Vector2 openingSize = objectiveUsesClock ? new Vector2(184f, 60f) : new Vector2(606f, 66f);
            Vector2 timeSize = Vector2.Lerp(openingSize * viewportScale, timerHome.size, slide);
            ApplyRect(timer, new Rect(timeCenter - timeSize * .5f, timeSize));
            float timeFont = objectiveUsesClock ? Mathf.Lerp(49f, fontSizes[timer], slide) : Mathf.Lerp(47f, 29f, slide);
            SetScaledFont(timer, timeFont * viewportScale);
            if (objectiveAttack)
            {
                float textY = timeCenter.y - 28f * scale;
                ApplyRect(objectiveLabel, new Rect(timeCenter.x - timeSize.x * .5f - 61f * scale, textY, 54f * scale, 56f * scale));
                ApplyRect(objectiveSuffix, new Rect(timeCenter.x + timeSize.x * .5f + 12f * scale, textY, 324f * scale, 56f * scale));
            }
            else if (objectiveUsesClock)
                ApplyRect(objectiveLabel, new Rect(center.x - 305f * scale, timeCenter.y - timeSize.y * .5f - 43f * scale, 610f * scale, 50f * scale));
            SetScaledFont(objectiveLabel, 34f * scale);
            if (objectiveAttack) SetScaledFont(objectiveSuffix, 34f * scale);
        }
        UpdateEnemyLevelBadge(timerHome, objectiveAge - firstEnd, obscured || heroArriving);
    }

    private void UpdateEnemyLevelBadge(Rect timerHome, float age, bool obscured)
    {
        bool pinned = age >= EnemyLevelHold + EnemyLevelRise - .001f;
        enemyLevelBadge.visible = age >= 0f && (!obscured || pinned);
        if (!enemyLevelBadge.visible) return;
        float rise = Mathf.Clamp01((age - EnemyLevelHold) / EnemyLevelRise);
        float slide = rise * rise * (3f - 2f * rise);
        float scale = viewportScale * Mathf.Lerp(1f, .60f, slide);
        Vector2 origin = new Vector2(viewport.center.x - 295f * viewportScale,
            viewport.yMin + viewport.height * .43f - 55f * viewportScale);
        Vector2 target = new Vector2(timerHome.xMax + 10f * viewportScale,
            timerHome.center.y - 33f * viewportScale);
        enemyLevelBadge.xy = Vector2.Lerp(origin, target, slide);
        enemyLevelBadge.SetScale(scale, scale);
        enemyLevelBadge.alpha = Mathf.Lerp(.65f, 1f, Mathf.Clamp01(age / .18f));
    }

    private static void SetScaledFont(GTextField label, float size)
    {
        int pixels = Mathf.Max(1, Mathf.RoundToInt(size));
        var format = label.textFormat;
        if (format.size == pixels) return;
        format.size = pixels;
        label.textFormat = format;
    }

    private void UpdateSpell(int index)
    {
        SpellSlot slot = spellSlots[index];
        bool available = controls.Spells.TryGetSpell(index, out var definition);
        slot.hit.visible = available;
        slot.costLabel.visible = available && (UserGlobalInfo.Instance?.HasMagicBackpack == true || GlobalRuleManager.BlackMarketActive);
        if (slot.costLabel.visible)
        {
            int cost = GlobalRuleManager.BattleSpellCost(definition);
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
        float cooldown = available ? definition.BattleCooldown : 0f;
        slot.cooldown.fillAmount = cooldown > 0f ? 1f - Mathf.Clamp01(remaining / cooldown) : 1f;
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
            heroRuleFrames[i].visible = icon.parent.visible && rules[i].isHero;
            if (icon.parent.visible)
                icon.texture = texture(rules[i].icon);
        }
        if (!ruleCatcher.visible) return;
        if (ruleCatcher.width != view.width || ruleCatcher.height != view.height)
            ruleCatcher.DrawRect(view.width, view.height, 0, Color.clear, Color.clear);
        Rect iconArea = RectOf(ruleIcons[openRuleIndex].parent);
        Vector2 popupSize = rulePopup.size * viewportScale;
        rulePopup.SetScale(viewportScale, viewportScale);
        rulePopup.SetXY(Mathf.Clamp(iconArea.xMin, viewport.xMin, viewport.xMax - popupSize.x),
            Mathf.Clamp(iconArea.yMax + RuleIconGap * viewportScale, viewport.yMin, viewport.yMax - popupSize.y));
    }

    private void ShowRule(int index)
    {
        if (ModalOpen || index >= controls.Rules.Entries.Count) return;
        openRuleIndex = index;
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
