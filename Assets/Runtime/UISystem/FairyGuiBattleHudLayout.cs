using System;
using System.Collections.Generic;
using System.Globalization;
using FairyGUI;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Uses the published Battle components for both rendering and pointer input.</summary>
public sealed class FairyGuiBattleHudLayout : IDisposable
{
    internal const string BuildToggle = "BuildToggleInput";
    internal const string JoystickInput = "JoystickInput";
    internal const string SettingsInput = "SettingsInput";
    internal const string BookInput = "BookInput";

    private enum Anchor { TopLeft, TopCenter, TopRight, BottomRight, Construction }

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
        public GTextField label;
        public GoldBadge badge;
        public GGraph mask;
        public GComponent clip;
        public GObject hit;
        public Sprite sprite;
        public NTexture framedTexture;
        public string key;
        public int seconds = -1;
        public int charges = -1;
    }

    private sealed class GoldBadge : GComponent
    {
        private readonly GTextField amount;
        private bool insufficient;
        internal int Cost { get; private set; } = -1;

        internal GoldBadge(string badgeName, NTexture coin, string font, float w)
        {
            name = badgeName;
            touchable = false;
            visible = false;
            SetSize(w, 33);
            SetPivot(.5f, .5f, true);

            // 切角金边、内圈和底部阴影。图形只在创建时生成，缩放跟随整个角标。
            void Layer(float inset, float y, Color32 color)
            {
                float l = inset, r = w - inset, t = inset, b = height - inset;
                float cut = 7 - inset * .48f;
                var plate = new GGraph { touchable = false, y = y };
                plate.DrawPolygon(w, height, new[] {
                    new Vector2(l + cut, t), new Vector2(r - cut, t), new Vector2(r, t + cut),
                    new Vector2(r, b - cut), new Vector2(r - cut, b), new Vector2(l + cut, b),
                    new Vector2(l, b - cut), new Vector2(l, t + cut) }, color);
                AddChild(plate);
            }
            Layer(0, 1, new Color32(22, 13, 8, 255));
            Layer(.8f, 0, new Color32(65, 39, 13, 255));
            Layer(1.7f, 0, new Color32(231, 172, 84, 255));
            Layer(3.1f, 0, new Color32(99, 62, 29, 255));
            Layer(4, 0, new Color32(34, 22, 14, 255));
            var icon = new GImage { texture = coin, touchable = false };
            icon.SetSize(24, 23);
            icon.SetXY(7, 5);
            AddChild(icon);
            amount = new GTextField { name = "Amount", touchable = false, singleLine = true,
                autoSize = AutoSizeType.Shrink, verticalAlign = VertAlignType.Middle };
            amount.textFormat = new TextFormat { font = font, size = 46, align = AlignType.Center };
            amount.SetSize((w - 36) * 2, 68);
            amount.SetScale(.5f, .5f);
            amount.SetXY(30, -1);
            AddChild(amount);
        }

        internal void Refresh(int cost, int coins)
        {
            bool low = coins >= 0 && coins < cost;
            if (cost != Cost || low != insufficient)
            {
                if (cost != Cost) amount.text = cost < 0 ? "" : cost.ToString(CultureInfo.InvariantCulture);
                Cost = cost;
                insufficient = low;
                amount.color = low ? new Color32(255, 136, 112, 255) : new Color32(255, 228, 164, 255);
            }
            visible = cost >= 0;
        }
    }

    private const int NoTouch = int.MinValue;
    private const float ThumbScale = 1.2f;
    private const float BackpackScale = .85f;
    private const float BackpackPitch = 176f;
    private const float RuleIconSize = 96f;
    private const float RuleIconGap = 8f;
    private readonly FairyGuiBattleControls controls;
    private readonly FairyGuiSettingsPanel settings;
    private readonly Func<Sprite, NTexture> texture;
    private readonly GComponent view, joystick, stickInput;
    private readonly Vector2 baseSize, handleSize;
    private readonly List<RaycastResult> pointerHits = new List<RaycastResult>();
    private readonly EngineerHealthBar engineerHealth;
    private readonly List<EngineerHealthBar> enemyHealthBars = new List<EngineerHealthBar>();
    private readonly NTexture engineerFrame, stunStar;
    private readonly GImage joystickBase, joystickHandle;
    private readonly GImage upgrade, remove;
    private readonly GTextField timer, balance, income;
    private readonly GComponent recordingControl;
    private readonly BattleOpening opening;
    private readonly bool hasResourceDivider;
    private readonly GObject fanPlate, buildToggle, cancel;
    private readonly GComponent toggleInput;
    private readonly ScaledSectorHit expandedToggleHit;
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
    private readonly GoldBadge[] buildingBadges = new GoldBadge[3];
    private readonly GObject[] buildingHits = new GObject[3];
    private readonly SpellSlot[] spellSlots = new SpellSlot[4];
    private readonly GLoader[] ruleIcons = new GLoader[10];
    private readonly BattleRulePresentation rulePresentation;
    private readonly GImage[] ruleProps = new GImage[10];
    internal bool OpeningRuleVisible => rulePresentation.Blocking;
    private readonly GGraph[] heroRuleFrames = new GGraph[10];
    private readonly Rect firstRuleBounds;
    private readonly GGraph ruleCatcher;
    private readonly GComponent rulePopup;
    private readonly GTextField ruleText;
    private int openRuleIndex;
    private GComponent bookModal, book;
    private readonly FairyGuiBookArt.Opening openingBook = new FairyGuiBookArt.Opening();
    private BattleHeroSelection heroSelection;
    private FairyGuiBookPresenter bookPresenter;
    private float nextBookRefresh;

    private float fanProgress, fanFrom, fanStart = -10;
    private float nextBuildingCostRefresh;
    private bool backpackLayout;
    private int heldBuilding = -1;
    private readonly float[] buildingReleased = { -10f, -10f, -10f };
    private float toggleReleased = -10f;
    private bool toggleHeld;
    private int buildingTouch = NoTouch, spellTouch = NoTouch, joystickTouch = NoTouch;
    private int aimedSlot = -1;
    private bool draggingSpell;
    private Vector2 stickOrigin;
    private BuildingTraining pendingCamp;
    private float campPressTime;
    private int displayedBalance = -1, displayedIncome = -1;
    public bool Expanded { get; private set; }
    internal GComponent HintRoot => view;
    internal bool OpeningComplete => opening.Settled;
    internal BuildingButton Camp => controls.Buildings[0];
    internal bool HasActiveTouch => buildingTouch != NoTouch || spellTouch != NoTouch || joystickTouch != NoTouch;
    internal GObject FirstSpell()
    {
        // Teach the newly equipped spell before the engineer's innate slot.
        for (int i = 1; i < spellSlots.Length; i++)
            if (spellSlots[i].hit.visible) return spellSlots[i].frame;
        return spellSlots[0].hit.visible ? spellSlots[0].frame : null;
    }
    internal bool ModalOpen => settings.IsOpen || openingBook.Active || bookModal != null || heroSelection?.IsOpen == true || FairyGuiBattleBridge.IsEntryGuideOpen;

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
        baseSize = joystickBase.size;
        handleSize = joystickHandle.size;
        joystickBase.visible = joystickHandle.visible = false;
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
        recordingControl = CreateRecordingControl();
        opening = new BattleOpening(view, timer, controls.Goal);
        resourcePlate = view.GetChild("BG_25")?.asCom;
        resourceArtwork = resourcePlate?.GetChild("Artwork");
        if (resourceArtwork != null)
            resourceArtworkDesign = RectOf(resourceArtwork);

        cancel = view.GetChild("NoSpell_34");
        authored[cancel] = new Rect(1594, 32, 150, 150);
        cancel.alpha = 1;
        cancel.visible = false;

        toggleInput = AddHit(view, BuildToggle, buildToggle, () => SetExpanded(!Expanded));
        // 收起时整块可点。展开后按六边形边缘分隔主按钮和三个建造扇区。
        expandedToggleHit = new ScaledSectorHit(buildToggle.size, new[] {
            new Vector2(89,8), new Vector2(156,46), new Vector2(156,126),
            new Vector2(89,165), new Vector2(23,126), new Vector2(23,46)
        });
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

        var coinArt = view.GetChild("ResourceCoin")?.asImage.texture
            ?? UIPackage.GetByName("Battle").GetItem("hud_sprite002")?.texture;
        string[] buildingNames = { "CampButton_4", "DarkCampButton_1", "Tower_7" };
        var sectors = new[]
        {
            new Rect(30, 105, 195, 200), new Rect(125, 40, 190, 185), new Rect(295, 50, 180, 195)
        };
        var polygons = new[]
        {
            new[] {new Vector2(0,200),new Vector2(5,105),new Vector2(90,0),new Vector2(164,100),new Vector2(164,184)},
            new[] {new Vector2(0,60),new Vector2(85,0),new Vector2(190,0),new Vector2(164,143),new Vector2(136,128),new Vector2(70,162)},
            new[] {new Vector2(25,0),new Vector2(100,35),new Vector2(180,120),new Vector2(65,195),new Vector2(35,156),new Vector2(0,135)}
        };
        for (int i = 0; i < buildingArt.Length; i++)
        {
            int index = i;
            buildingArt[i] = view.GetChild(buildingNames[i]);
            buildingBadges[i] = new GoldBadge("BuildingGold" + i, coinArt, balance.textFormat.font, 99);
            view.AddChild(buildingBadges[i]);
            var sector = sectors[i];
            sector.position += authored[fanPlate].position;
            var hit = CreateHit(view, "BuildingInput" + i, sector, Anchor.Construction, polygons[i]);
            buildingHits[i] = hit;
            hit.onTouchBegin.Add(context => StartBuilding(index, context));
            hit.onTouchMove.Add(MoveBuilding);
            hit.onTouchEnd.Add(EndBuilding);
            hit.visible = false;
        }

        // 第四槽复用原有贴图和遮罩，实际位置由背包布局统一设置。
        GImage AddBackpackImage(string sourceName, string name)
        {
            var source = view.GetChild(sourceName).asImage;
            var image = new GImage { name = name, texture = source.texture, color = source.color, touchable = false };
            image.SetSize(source.width, source.height);
            image.xy = source.xy;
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
        backpackLabel.xy = originalLabel.xy;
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
            label.singleLine = true;
            label.autoSize = AutoSizeType.Shrink;
            var badge = new GoldBadge("SpellGold" + (i + 1), coinArt, balance.textFormat.font, 96) { sortingOrder = 2 };
            view.AddChild(badge);
            var hit = CreateHit(view, "SpellInput" + i, authored[frame], Anchor.BottomRight);
            hit.rootContainer.hitArea = new EllipseMesh();
            hit.sortingOrder = 3;
            hit.onTouchBegin.Add(context => StartSpell(index, context));
            hit.onTouchMove.Add(MoveSpell);
            hit.onTouchEnd.Add(EndSpell);
            spellSlots[i] = new SpellSlot
            {
                frame = frame, icon = icon, cooldown = cooldown, label = label, badge = badge, hit = hit, clip = clip, mask = mask
            };
        }

        // 独立放在 HUD 下面，不加入拦截建筑点击的 hits 列表。
        stickInput = new GComponent { name = JoystickInput, opaque = true };
        joystick.AddChild(stickInput);
        stickInput.onTouchBegin.Add(StartJoystick);
        stickInput.onTouchMove.Add(MoveJoystick);
        stickInput.onTouchEnd.Add(EndJoystick);

        rulePresentation = new BattleRulePresentation(controls.Rules, texture, coinArt);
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
            var prop = new GImage { touchable = false, visible = false };
            prop.SetPivot(.5f, .5f, true);
            target.AddChild(prop);
            ruleProps[i] = prop;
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
        GRoot.inst.AddChild(joystick);
        GRoot.inst.AddChild(view);
    }

    private static Rect RectOf(GObject node) => new Rect(node.x, node.y, node.width, node.height);

    private static Anchor HudAnchor(string name)
    {
        if (name == "BattleTimer") return Anchor.TopCenter;
        if (name == "BuildUpgrade_10" || name == "RemoveBuild_11" || name == "NoSpell_34")
            return Anchor.TopRight;
        if (name == "FanPlate" || name == "BuildMain" || name == "CampButton_4" ||
            name == "DarkCampButton_1" || name == "Tower_7")
            return Anchor.Construction;
        if (name.StartsWith("Spell", StringComparison.Ordinal) ||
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

    private GComponent CreateRecordingControl()
    {
        // 和其他 HUD 按钮共用安全区域及世界点击拦截，位于设置和图鉴下方。
        var hit = CreateHit(view, "StopBattleRecording", new Rect(62, 263, 218, 58), Anchor.TopLeft);
        hit.visible = false;
        var badge = new GComponent { touchable = false };
        badge.SetSize(218, 58);
        hit.AddChild(badge);
        var background = new GGraph { touchable = false };
        background.DrawRoundRect(218, 58, new Color(.105f, .076f, .055f, .86f),
            new float[] { 27, 27, 27, 27 });
        badge.AddChild(background);
        var dot = new GGraph { touchable = false };
        dot.DrawEllipse(17, 17, new Color32(255, 87, 66, 255));
        dot.SetXY(17, 20);
        badge.AddChild(dot);
        var label = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true,
            touchable = false, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        var format = label.textFormat;
        format.font = "Noto Sans SC Medium";
        format.color = new Color32(255, 240, 201, 255);
        format.size = 24;
        label.textFormat = format;
        label.SetSize(175, 56);
        label.SetXY(35, 1);
        label.text = "录制中 · 关闭";
        badge.AddChild(label);
        hit.onClick.Add(() =>
        {
            if (ModalOpen || !DouyinBattleRecorder.IsRecording) return;
            DouyinBattleRecorder.DiscardCurrent();
            hit.visible = false;
        });
        return hit;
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
        if (ModalOpen || !FairyGuiBattleBridge.AllowsBuilding(index) || !Expanded || buildingTouch != NoTouch || spellTouch != NoTouch) return;
        var input = context.inputEvent;
        if (input.button > 0 || !controls.Buildings[index].BeginPlacement(Input.touchCount > 0 ? input.touchId : -1)) return;
        UIClickFeedback.PlaySound(controls, ClickCue.Build);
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
        UIClickFeedback.PlaySound(controls, ClickCue.Spell);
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

    private bool MovementBlocked => ModalOpen || DialogueManager.IsInputBlocked || Time.timeScale <= 0f;

    internal bool InMovementArea(Vector2 screenPoint) =>
        stickInput.onStage && RectOf(stickInput).Contains(
            joystick.GlobalToLocal(new Vector2(screenPoint.x, Screen.height - screenPoint.y)));

    // 只允许普通兵营与移动共用手势，升级/拆除标记和原生面板优先。
    private bool CanStartMovement(Vector2 screenPoint, out BuildingTraining camp)
    {
        camp = null;
        var events = EventSystem.current;
        if (!events) return true;
        events.RaycastAll(new PointerEventData(events) { position = screenPoint }, pointerHits);
        foreach (var hit in pointerHits)
        {
            if (ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject)) return false;
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject);
            if (!target) continue;
            if (target != hit.gameObject || !target.TryGetComponent(out BuildingTraining building)) return false;
            if (!camp) camp = building;
        }
        return true;
    }

    private void StartJoystick(EventContext context)
    {
        var input = context.inputEvent;
        var point = ScreenPoint(input);
        if (joystickTouch != NoTouch || input.button > 0 || MovementBlocked ||
            FairyGuiBattleBridge.BlocksWorldPointer(point) || !CanStartMovement(point, out pendingCamp)) return;
        campPressTime = Time.unscaledTime;
        joystickTouch = input.touchId;
        stickOrigin = joystick.GlobalToLocal(input.position);
        context.CaptureTouch();
        // 每次按下只定位一次。贴边时只内收图案，方向仍从实际触点计算。
        Rect area = RectOf(stickInput);
        Vector2 half = joystickBase.size * .5f;
        var center = new Vector2(Mathf.Clamp(stickOrigin.x, area.xMin + half.x, area.xMax - half.x),
            Mathf.Clamp(stickOrigin.y, area.yMin + half.y, area.yMax - half.y));
        joystickBase.xy = center - half;
        PositionJoystickHandle(Vector2.zero);
        joystickBase.visible = joystickHandle.visible = !pendingCamp;
    }

    private void MoveJoystick(EventContext context)
    {
        if (context.inputEvent.touchId != joystickTouch) return;
        if (MovementBlocked) { ResetJoystick(); return; }
        Vector2 point = joystick.GlobalToLocal(context.inputEvent.position);
        if (pendingCamp)
        {
            if (WithinTapSlop(point)) return;
            pendingCamp = null; // 不可逆，反向拖回起点也只归中。
        }
        joystickBase.visible = joystickHandle.visible = true;
        // 把摇杆柄的半径也留在底座内，贴边拖动时不侵入系统手势区。
        float radius = Mathf.Max(1f, (joystickBase.width - joystickHandle.width) * .5f);
        Vector2 offset = Vector2.ClampMagnitude(point - stickOrigin, radius);
        PositionJoystickHandle(offset);
        float deadZone = radius * .10f;
        controls.Joystick.SetHudDirection(offset.sqrMagnitude <= deadZone * deadZone
            ? Vector2.zero : new Vector2(offset.x, -offset.y));
    }

    private void PositionJoystickHandle(Vector2 offset)
    {
        joystickHandle.xy = joystickBase.xy + (joystickBase.size - joystickHandle.size) * .5f + offset;
    }

    // 按安全区短边计算，避免同一手势在高分屏上变得过于敏感。
    private bool WithinTapSlop(Vector2 point)
    {
        float threshold = Mathf.Min(stickInput.height * .018f, joystickBase.width * .1f);
        return (point - stickOrigin).sqrMagnitude < threshold * threshold;
    }

    private void EndJoystick(EventContext context)
    {
        var input = context.inputEvent;
        if (input.touchId != joystickTouch) return;
        var camp = pendingCamp;
        bool tap = camp && !MovementBlocked && !FairyGuiPointer.WasCanceled(joystickTouch) &&
            Time.unscaledTime - campPressTime <= BuildingTraining.TapSeconds &&
            WithinTapSlop(joystick.GlobalToLocal(input.position)) &&
            !FairyGuiBattleBridge.BlocksWorldPointer(ScreenPoint(input)) &&
            CanStartMovement(ScreenPoint(input), out var released) && released == camp;
        ResetJoystick();
        if (tap) camp.SelectForTraining();
    }

    private void ResetJoystick()
    {
        pendingCamp = null;
        joystickTouch = NoTouch;
        if (FairyGuiMotion.IsAlive(joystickBase) && FairyGuiMotion.IsAlive(joystickHandle))
        {
            PositionJoystickHandle(Vector2.zero);
            joystickBase.visible = joystickHandle.visible = false;
        }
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

    internal void FoldConstruction()
    {
        if (Expanded) SetExpanded(false);
    }

    private void SetExpanded(bool expanded)
    {
        if (buildingTouch != NoTouch) return;
        fanFrom = fanProgress;
        fanStart = Time.unscaledTime;
        Expanded = expanded;
        toggleInput.rootContainer.hitArea = expanded ? expandedToggleHit : null;
        foreach (var hit in buildingHits) hit.visible = expanded;
        if (expanded)
        {
            nextBuildingCostRefresh = 0;
            fan.selectedIndex = 1;
        }
    }

    private const float DesignWidth = 1920f;
    private const float DesignHeight = 824f;
    private const float MinLayoutWidth = 1500f;
    private Rect lastSafeArea, lastCapsule, viewport;
    private float headerTop, headerRight, toolOffset;
    private float viewportScale, constructionScale;

    private void LayoutViewport(Rect safe, Rect capsule)
    {
        bool equipped = UserGlobalInfo.Instance?.HasMagicBackpack == true;
        float top = FairyGuiViewport.HeaderSafe(safe, ref capsule).yMin;
        if ((safe == lastSafeArea && top == headerTop && capsule == lastCapsule && equipped == backpackLayout) ||
            safe.width <= 0 || safe.height <= 0) return;
        if (viewportScale > 0 && (joystickTouch != NoTouch || buildingTouch != NoTouch ||
            spellTouch != NoTouch || toggleHeld)) CancelTouches();
        lastSafeArea = safe;
        headerTop = top;
        lastCapsule = capsule;
        backpackLayout = equipped;

        float margin = 12f * Mathf.Min(safe.width / MinLayoutWidth, safe.height / DesignHeight);
        viewport = Rect.MinMaxRect(safe.xMin + margin, safe.yMin + margin, safe.xMax - margin, safe.yMax - margin);
        viewportScale = Mathf.Min(viewport.width / MinLayoutWidth, viewport.height / DesignHeight);
        // Lift the header without changing font sizes, the skill cluster or the bottom inset.
        viewport.yMin = headerTop + margin;
        float scale = viewportScale;
        ApplyRect(stickInput, new Rect(safe.x, safe.y, safe.width * .5f, safe.height));
        float stickScale = Mathf.Min(scale * ThumbScale,
            Mathf.Min(stickInput.width / baseSize.x, stickInput.height / baseSize.y));
        joystickBase.size = baseSize * stickScale;
        joystickHandle.size = handleSize * stickScale;
        // On narrower displays keep the toggle near 13% of usable width so the
        // expanded fan leaves more of the central playfield visible.
        constructionScale = Mathf.Clamp(viewport.width * .13f / (authored[buildToggle].width * scale), 1.1f, ThumbScale);
        // Only the right side of the header shares space with the host capsule.
        // Keep the clock centered and use the same offset for tool art and hit areas.
        headerRight = viewport.xMax;
        toolOffset = 0;
        if (capsule.width > 0 && capsule.height > 0 && viewport.Overlaps(capsule))
        {
            if (capsule.yMin < viewport.yMin + 150f * scale)
                headerRight = Mathf.Min(headerRight, capsule.xMin - margin);
            var firstTool = authored[remove];
            float toolRight = viewport.xMax - (DesignWidth - firstTool.xMax) * scale;
            if (toolRight > capsule.xMin - margin && capsule.yMin < viewport.yMin + firstTool.yMax * scale)
                toolOffset = Mathf.Max(0, capsule.yMax + margin - viewport.yMin - firstTool.yMin * scale);
        }
        foreach (var pair in authored) ApplyRect(pair.Key, Fit(pair.Value, anchors[pair.Key]));
        foreach (var hit in hits) ApplyRect(hit.node, Fit(hit.design, hit.anchor));
        recordingControl.GetChildAt(0).SetScale(scale, scale);

        // 普通三槽沿用发布包的位置和大小；背包四槽以原左列和底行作为定位基准。
        Rect first = authored[spellSlots[0].frame], bottom = authored[spellSlots[2].frame];
        for (int i = 0; i < spellSlots.Length; i++)
        {
            var slot = spellSlots[i];
            if (backpackLayout)
            {
                var center = new Vector2(first.center.x + (i % 2) * BackpackPitch,
                    bottom.center.y - 6 - (1 - i / 2) * BackpackPitch);
                var size = first.size * BackpackScale;
                Rect cell = Fit(new Rect(center - size * .5f, size), Anchor.BottomRight);
                ApplyRect(slot.frame, cell);
                ApplyRect(slot.label, cell);
                ApplyRect(slot.hit, cell);
            }
            Rect frame = RectOf(slot.frame);
            slot.badge.SetScale(scale * 1.04f, scale * 1.04f);
            slot.badge.SetXY(frame.center.x, frame.center.y + frame.height * .365f);
        }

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
            bool compact = backpackLayout && pair.Key.name.StartsWith("CooldownText", StringComparison.Ordinal);
            int size = Mathf.Max(1, Mathf.RoundToInt(pair.Value * scale * (compact ? BackpackScale : 1f)));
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
        // The fan grows left/up, away from spell slots and the gesture bar.
        if (anchor == Anchor.Construction)
        {
            Vector2 pivot = new Vector2(authored[fanPlate].xMax, authored[buildToggle].yMax);
            design = new Rect(pivot + (design.position - pivot) * constructionScale, design.size * constructionScale);
            design.x -= 12f;
            anchor = Anchor.BottomRight;
        }
        bool right = anchor == Anchor.TopRight || anchor == Anchor.BottomRight;
        bool bottom = anchor == Anchor.BottomRight;
        float x = anchor == Anchor.TopCenter ? area.center.x + (design.x - DesignWidth * .5f) * scale :
            right ? area.xMax - (DesignWidth - design.x) * scale : area.xMin + design.x * scale;
        float y = bottom ? area.yMax - (DesignHeight - design.y) * scale : area.yMin + design.y * scale;
        if (anchor == Anchor.TopRight)
        {
            y += toolOffset;
            if (lastCapsule.width > 0 && lastCapsule.height > 0 &&
                lastCapsule.Overlaps(new Rect(x, y, design.width * scale, design.height * scale)))
                y = lastCapsule.yMax + 12f * scale;
        }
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
        recordingControl.visible = DouyinBattleRecorder.IsRecording;
        UpdateEngineerHealthBars();
        UpdateHeroSelection();
        if (openingBook.Active)
        {
            if (settings.IsOpen || heroSelection?.IsOpen == true || FairyGuiBattleBridge.IsEntryGuideOpen || DialogueManager.IsInputBlocked)
                openingBook.Cancel();
            else openingBook.Tick();
        }
        if (joystickTouch != NoTouch && MovementBlocked) ResetJoystick();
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
        UpdateCounters();
        bool refreshCosts = Expanded && Time.unscaledTime >= nextBuildingCostRefresh;
        if (refreshCosts) nextBuildingCostRefresh = Time.unscaledTime + .5f;
        for (int i = 0; i < buildingArt.Length; i++)
        {
            float stagger = Mathf.Clamp01((elapsed - i * .035f) / .25f);
            float amount = Expanded ? Mathf.Lerp(fanFrom, 1f, 1 - Mathf.Pow(1 - stagger, 3)) : fanProgress;
            var art = buildingArt[i];
            AnimateFan(art, origin, amount, PressScale(heldBuilding == i, buildingReleased[i]));
            var badge = buildingBadges[i];
            // 展开时先读取全部价格，避免错峰进入的后两个扇区等到下一轮刷新。
            if (refreshCosts || amount > .001f)
                badge.Refresh(refreshCosts ? controls.Buildings[i].CurrentConstructionCost : badge.Cost, displayedBalance);
            if (amount <= .001f)
            {
                badge.visible = false;
                continue;
            }
            // 扇区点击范围不变；中间的暗兵营上移，避开建造按钮尖角。
            Rect sector = RectOf(art);
            float scale = sector.width / authored[art].width;
            float centerX = sector.center.x + (i == 1 ? -3 : i == 2 ? 3 : 0) * scale;
            Vector2 size = sector.size * .73f;
            float y = sector.y - sector.height * (i == 1 ? .153f : .035f);
            ApplyRect(art, new Rect(centerX - size.x * .5f, y, size.x, size.y));
            badge.alpha = amount;
            badge.SetScale(scale * .97f, scale * .97f);
            badge.SetXY(centerX, y + size.y + 12 * scale);
        }

        for (int i = 0; i < spellSlots.Length; i++) UpdateSpell(i);
        opening.Update(viewport, viewportScale, Fit(authored[timer], Anchor.TopCenter).center, headerRight,
            ModalOpen || DialogueManager.IsInputBlocked || Time.timeScale <= 0f || rulePresentation.Playing,
            cancel.visible, Time.unscaledDeltaTime);
        UpdateRules();
        if (bookModal != null)
        {
            bookModal.size = view.size;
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
        if (heroSelection != null && !heroSelection.IsOpen)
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
    }

    private void UpdateSpell(int index)
    {
        SpellSlot slot = spellSlots[index];
        bool available = controls.Spells.TryGetSpell(index, out var definition);
        slot.hit.visible = available;
        slot.badge.Refresh(available ? GlobalRuleManager.BattleSpellCost(definition) : -1, displayedBalance);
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
        slot.frame.visible = slot.framedTexture == null && (index < 3 || backpackLayout);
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
            if (slot.framedTexture == null) rect.y -= diameter * .024f;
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

    // Run before the stage guide so the two overlays never contend for the pause.
    internal bool TickRules(bool suspended)
    {
        var root = GRoot.inst;
        view.SetSize(root.width, root.height);
        joystick.SetSize(root.width, root.height);
        controls.Rules.SyncEntries();
        var safe = FairyGuiViewport.Safe(new Rect(Vector2.zero, root.size), out var capsule);
        LayoutViewport(safe, capsule);
        bool wasBlocking = OpeningRuleVisible;
        bool blocked = suspended || settings.IsOpen || openingBook.Active || bookModal != null || DialogueManager.IsInputBlocked;
        rulePresentation.Tick(viewport, ruleIcons, blocked);
        if (!wasBlocking && OpeningRuleVisible)
        {
            CloseRule();
            CancelTouches();
        }
        return rulePresentation.Playing;
    }

    private void UpdateRules()
    {
        var rules = controls.Rules.Entries;
        for (int i = 0; i < ruleIcons.Length; i++)
        {
            var icon = ruleIcons[i];
            icon.parent.visible = i < rules.Count && rules[i].icon != null && rulePresentation.IsRevealed(rules[i]);
            heroRuleFrames[i].visible = icon.parent.visible && rules[i].isHero;
            if (icon.parent.visible)
            {
                icon.texture = texture(rules[i].icon);
                rulePresentation.FitProp(ruleProps[i], rules[i].id, icon.parent.width);
            }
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
        if (ModalOpen) return;
        CancelTouches();
        openingBook.Begin(ShowBook, battle: true);
    }

    private void ShowBook()
    {
        var panel = UIPackage.CreateObject("MenuPanels", "BookPanel")?.asCom;
        var presenter = FairyGuiMenuBridge.BindBattleBook(panel, FairyGuiMenuServices.Ensure().Data, texture);
        if (presenter == null)
        {
            panel?.Dispose();
            return;
        }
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
        openingBook.Cancel();
        bookModal?.Dispose();
        bookModal = book = null;
        bookPresenter = null;
    }

    public void Dispose()
    {
        rulePresentation.Dispose();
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
        opening.Dispose();
        joystick.Dispose();
        foreach (var cached in framedTextures.Values) cached.Dispose();
    }
}
