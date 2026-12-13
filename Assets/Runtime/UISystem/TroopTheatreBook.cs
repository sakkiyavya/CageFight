using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Data and interaction for a pop-up theatre spread authored in MenuPanels/Book.</summary>
internal sealed class TroopTheatreBook
{
    internal const int Capacity = 6;
    internal const float SlotScale = .914f;
    // The featured spread follows the illustrated reference; subsequent units keep catalog order.
    static readonly string[] MouseFeatured = { "Mouse eyes", "Scavenger", "Miner rat", "Miaosuan", "Dice hand", "Board friend" };
    static readonly (string Id, string Title)[] Categories =
    {
        ("magic", "法术"), ("buff", "状态"), ("en", "敌方"), ("engineer", "工程师"),
        ("mouse", "鼠族"), ("cat", "猫族"), ("chicken", "鸡族"), ("goat", "羊族")
    };
    const string BookmarkArtPath = "FairyGUI/BookBookmarks/";
    static NTexture clothTexture, highlightTexture;
    readonly (GObject Cloth, GObject Highlight)[] bookmarks = new (GObject, GObject)[Categories.Length];
    int highlightedBookmark = -1;
    static readonly string[] CatFeatured = { "Cat apprentice", "Cat son", "Cat Bonze", "Cat mom", "Cat soldier", "Cat Mix" };
    internal const string MineralId = BookSpellExhibit.MineralId;
    static readonly string[] SpellFeatured = { "spell.huge_cheese_magic", MineralId, "spell.strange_mine_magic",
        "spell.Unstable ore Magic", "spell.hundred_years_ice", "spell.dancing_statue_magic" };
    const string ColdId = "status.ColdDebuff";
    static readonly string[] StatusFeatured = { ColdId, "status.TraumaDebuff", "status.CourageBuff",
        "status.ResoluteBuff", "status.PhantomNightmareBuff", "status.GiantBuff" };
    static readonly string[] EngineerFeatured = { "engineer.mouse_engineer_1", "engineer.Bababoyi", "engineer.Broom cat",
        "engineer.Kende", "engineer.Omniscient", "engineer.Goat Professor" };
    // Each illustration and its timeline belong to the same performer page in EngineerWorkshopStage.
    static readonly string[] EngineerFigures = { "Mouse", "Driller", "Pilot", "Chef", "Oracle", "Professor" };
    static readonly string[] EngineerActs = { "CastCrowbar", "GravityDrill", "Tailwind", "InvertedCrown", "RedFurnace", "ChargeCoil" };
    bool IsEngineer => LayoutPage == "Workshop";
    internal NTexture PublishedArt(BookEntry entry, bool portrait)
    {
        if (entry == null) return null;
        if (IsSpell) return BookSpellExhibit.PublishedArt(entry.id, portrait);
        if (IsStatus)
        {
            if (!portrait) return BookStatusMotion.Cast(entry.id);
            const string prefix = "status.";
            if (entry.id == null || !entry.id.StartsWith(prefix, StringComparison.Ordinal)) return null;
            return UIPackage.GetItemAssetByURL("ui://cgpanl01stIcon" + entry.id.Substring(prefix.Length)) as NTexture;
        }
        if (LayoutPage == "Enemy")
        {
            int i = EnemyIndex(entry.prefabKey);
            if (i < 0) return null;
            var enemy = Enemies[i];
            string publishedKey = portrait ? enemy.Avatar : enemy.Role;
            if (string.IsNullOrEmpty(publishedKey) || publishedKey != (portrait ? entry.avatarSpriteKey : entry.roleSpriteKey)) return null;
            return UIPackage.GetItemAssetByURL("ui://cgpanl01fo" + (portrait ? "Face" : "") + enemy.Art) as NTexture;
        }
        if (!IsEngineer) return null;
        int index = Array.IndexOf(EngineerFeatured, entry.id);
        if (index < 0) return null;
        return UIPackage.GetItemAssetByURL("ui://cgpanl01ew" + (portrait ? "Face" : "") + EngineerFigures[index]) as NTexture;
    }
    internal bool IsStatus => LayoutPage == "StatusTheatre";
    internal bool IsSpell => LayoutPage == "Grimoire";
    // 按图鉴顺序排列。未随 MenuPanels 发布的图片由图鉴自己的精灵键加载。
    static readonly (string Id, string Art, string Avatar, string Role)[] Enemies =
    {
        ("BabaDoctor Y-7", "Escort", "Enemy Troop UI_1", "BabaDoctor Y-7 AP_7"),
        ("Y-3", "Deployment", "Enemy Troop UI_0", "Y-3 AP_0"),
        (BellCatBookExhibit.Key, null, null, null),
        ("Great Dark Mage", "Clock", "Book Avatar Great Dark Mage", "1111_0"),
        ("Dark Magic Beast", "Barrier", null, "Dark Magic Beast AP_6"),
        ("Family follow", "Grapple", "Enemy Troop UI_5", "Family follow_15"),
        ("Mass-produce mouse", "March", "Enemy Troop UI_7", "Mass-produce mouse_7"),
        ("BabaDoctor Believer", "Volley", "Enemy Troop UI_8", "BabaDoctor Believer_0"),
        ("Eternal follow", "Spectre", "Enemy Troop UI_6", "Eternal follow AP_0")
    };
    static int EnemyIndex(string id)
    {
        for (int i = 0; i < Enemies.Length; i++)
            if (Enemies[i].Id == id) return i;
        return -1;
    }
    readonly GTextField heading;
    internal void SetFaction(string category)
    {
        var faction = stage.GetController("Faction");
        if (faction == null) return;
        _scenery?.Set(category);
        heading.text = category == "chicken" ? "鸡族" : "羊族";
        if (faction.selectedPage == category) return;
        Stop();
        faction.selectedPage = category;
        lastPage = 0;
        raised = false;
    }
    internal static int OrderInCategory(string category, string id)
    {
        string[] ids;
        switch (category)
        {
            case "mouse": ids = MouseFeatured; break;
            case "cat": ids = CatFeatured; break;
            case "magic": ids = SpellFeatured; break;
            case "buff": ids = StatusFeatured; break;
            case "engineer": ids = EngineerFeatured; break;
            case "en":
                int rank = EnemyIndex(id);
                return rank < 0 ? int.MaxValue : rank;
            default: return int.MaxValue;
        }
        int index = Array.IndexOf(ids, id);
        return index < 0 ? int.MaxValue : index;
    }
    readonly BookSpellExhibit spellExhibit;
    readonly BookStatusMotion statusMotion;
    GComponent heroStage;
    GLoader heroFigure;
    HeroPaperMotion heroMotion;
    CageEnvoyBookExhibit cageExhibit;
    BellCatBookExhibit bellExhibit;
    Transition action, greeting;
    internal string LayoutPage { get; }
    internal GComponent Spread { get; }
    internal GButton[] Slots => slots;
    internal GButton Bookmark(int index) => Spread.GetChild("Tab" + Categories[index].Id).asButton;
    internal bool HasRosterDetailLayout => LayoutPage == "Mouse" || LayoutPage == "Cat";
    readonly GButton[] slots = new GButton[Capacity];
    readonly GComponent stage;
    readonly BookFactionScenery _scenery;
    readonly GLoader actor;
    internal bool IsTroop => LayoutPage == "Mouse" || LayoutPage == "Cat" || LayoutPage == "Enemy" || LayoutPage == "Faction";
    FairyGuiPackageLoader.MotionLease motionLease;
    readonly BookTroopMotion body = new BookTroopMotion();
    BookSpriteAttack spriteAttack;
    bool eggFitted;
    Vector2 eggActorXY, eggActorSize;
    VertAlignType eggActorAlign;
    readonly GTextField title, quote, pager;
    readonly GObject hit, plate;
    readonly GButton viewInfo;
    readonly Controller performer;
    BookEntry shown;
    string pose;
    readonly Transition unfoldRoster;
    Transition factionAccent;
    int lastPage;
    bool raised;

    internal TroopTheatreBook(GComponent spread, string layoutPage, Action<string> open, Action<int> select, Action details,
        Func<int, bool> canTurn, Action<int> turn)
    {
        LayoutPage = layoutPage;
        Spread = spread;
        heading = spread.GetChild("Heading").asTextField;
        stage = spread.GetChild("Stage").asCom;
        actor = stage.GetChild("Actor").asLoader;
        if (IsSpell) spellExhibit = new BookSpellExhibit(stage);
        else FairyGuiBookArt.Apply(stage.GetChild("Floor"), "Floor");
        if (layoutPage == "Enemy" || layoutPage == "Faction")
            _scenery = new BookFactionScenery(stage, layoutPage == "Faction");
        if (IsStatus) statusMotion = new BookStatusMotion(actor);
        performer = stage.GetController("Performer");
        title = spread.GetChild("Name").asTextField;
        quote = spread.GetChild("Quote").asTextField;
        pager = spread.GetChild("Pager").asTextField;
        ClearSyntheticBold(heading);
        ClearSyntheticBold(title);
        hit = spread.GetChild("DetailsHit");
        plate = spread.GetChild("Plate");
        FairyGuiBookArt.Apply(plate, "Nameplate");
        hit.onClick.Add(() => details());
        viewInfo = spread.GetChild("ViewInfoButton")?.asButton;
        if (viewInfo != null) viewInfo.onClick.Add(() => details());
        if (!IsSpell) stage.onClick.Add(Replay);
        for (int i = 0; i < slots.Length; i++)
        {
            int index = i;
            slots[i] = spread.GetChild("Slot" + i).asButton;
            FitSlot(slots[i]);
            slots[i].onClick.Add(() => select(index));
        }
        for (int i = 0; i < Categories.Length; i++)
        {
            var category = Categories[i];
            var button = spread.GetChild("Tab" + category.Id).asButton;
            if (button.GetChild("BookmarkHighlight") == null)
                ReplaceLegacyBookmarkArt(button, category.Title, i >= 4);
            bookmarks[i] = (button.GetChild("BookmarkCloth"), button.GetChild("BookmarkHighlight"));
            FairyGuiBookArt.Apply(bookmarks[i].Cloth, "Bookmark");
            FairyGuiBookArt.Apply(bookmarks[i].Highlight, "BookmarkSelected");
            button.onClick.Add(() => open(category.Id));
        }
        unfoldRoster = spread.GetTransition("UnfoldRoster");
        FitSpread(spread);
        var paper = spread.GetChild("Paper").asLoader;
        FairyGuiBookArt.Apply(paper, "Tome");
        FairyGuiBookSwipe.BindGesture(spread, paper, canTurn, turn);
        spread.onRemovedFromStage.Add(() =>
        {
            stage.GetTransition("RaiseStage").Stop(true, false);
            _scenery?.Stop();
            ReleaseMotion();
            unfoldRoster?.Stop(true, false);
            lastPage = 0;
            raised = false;
            shown = null;
        });
    }

    internal static void FitSlot(GButton slot)
    {
        slot.SetPivot(.5f, 0);
        slot.SetScale(SlotScale, SlotScale);
        var label = slot.GetTextField();
        ClearSyntheticBold(label);
        var format = label.textFormat;
        format.size = 22;
        label.textFormat = format;
        label.y = 113;
    }

    void FitSpread(GComponent spread)
    {
        var anchor = new GGraph { touchable = false };
        spread.AddChild(anchor);
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            // A relation moves both the button and its authored UnfoldRoster keyframes.
            slot.AddRelation(anchor, RelationType.Top_Top);
            anchor.y += 132 + i / 2 * 135 - slot.y;
            slot.RemoveRelation(anchor, RelationType.Top_Top);
        }
        spread.RemoveChild(anchor, true);
        heading.y = 69;
        bool legacy = pager.y >= 599f;
        pager.y = 539;
        if (!legacy) return;
        plate.y = hit.y = 495;
        plate.height = hit.height = 122;
        FitPlateLine(title, 526, 35, 25);
        FitPlateLine(quote, 561, 28, 19);
    }

    static void FitPlateLine(GTextField line, int y, int height, int size)
    {
        line.SetXY(897, y);
        line.SetSize(276, height);
        line.singleLine = true;
        line.autoSize = AutoSizeType.Shrink;
        var format = line.textFormat;
        format.size = size;
        line.textFormat = format;
    }

    internal void HighlightBookmark(string id)
    {
        int next = id == null ? -1 : Array.FindIndex(Categories, category => category.Id == id);
        if (highlightedBookmark == next) return;
        if (highlightedBookmark >= 0)
        {
            bookmarks[highlightedBookmark].Cloth.visible = true;
            bookmarks[highlightedBookmark].Highlight.visible = false;
        }
        highlightedBookmark = next;
        if (highlightedBookmark >= 0)
        {
            bookmarks[highlightedBookmark].Cloth.visible = false;
            bookmarks[highlightedBookmark].Highlight.visible = true;
        }
    }

    // Cached MenuPanels packages still have the old illustrated bookmark loader.
    static void ReplaceLegacyBookmarkArt(GButton button, string title, bool right)
    {
        var oldIcon = button.GetChild("icon");
        if (oldIcon != null) oldIcon.visible = false;
        button.SetScale(1, 1);

        if (clothTexture == null)
            clothTexture = new NTexture(Resources.Load<Texture2D>(BookmarkArtPath + "BookmarkCloth"));
        if (highlightTexture == null)
            highlightTexture = new NTexture(Resources.Load<Texture2D>(BookmarkArtPath + "BookmarkClothSelected"));

        int artX = right ? 10 : 36;
        FlipType flip = right ? FlipType.Horizontal : FlipType.None;
        AddBookmarkArt(button, "BookmarkCloth", clothTexture, artX, flip, true);
        AddBookmarkArt(button, "BookmarkHighlight", highlightTexture, artX, flip, false);
        var caption = new GTextField
        {
            name = "title",
            touchable = false,
            singleLine = true,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Middle,
            autoSize = AutoSizeType.Shrink
        };
        var format = caption.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = 30;
        format.color = new Color32(255, 240, 204, 255);
        caption.textFormat = format;
        caption.SetXY(artX + 13, 10);
        caption.SetSize(132, 60);
        caption.text = title;
        button.AddChild(caption);
    }

    static void AddBookmarkArt(GButton button, string name, NTexture texture, int x, FlipType flip, bool visible)
    {
        var image = new GImage { name = name, texture = texture, flip = flip, touchable = false, visible = visible };
        image.SetXY(x, 9);
        image.SetSize(158, 62);
        button.AddChild(image);
    }

    // Older published spreads ask for synthetic bold on top of the already-bold menu font.
    static void ClearSyntheticBold(GTextField label)
    {
        if (label == null) return;
        var format = label.textFormat;
        if (!format.bold || format.font != "Noto Sans SC Medium") return;
        format.bold = false;
        label.textFormat = format;
    }

    // Published status illustrations are trimmed for legibility; newly authored entries can use their catalog sprite.
    static void SetStatusArt(GLoader target, BookEntry entry, NTexture fallback)
    {
        if (entry.id != null && entry.id.StartsWith("status.", StringComparison.Ordinal))
        {
            string url = "ui://cgpanl01stUnit" + entry.id.Substring(7);
            if (target.url == url) return;
            if (UIPackage.GetItemByURL(url) != null)
            {
                target.url = url;
                return;
            }
        }
        if (target.texture != fallback) target.texture = fallback;
    }

    internal static void SetSlot(GButton slot, BookEntry entry, bool unlocked, bool selected, NTexture avatar, bool owned)
    {
        slot.visible = entry != null;
        if (entry == null) return;
        slot.GetController("SlotState").selectedPage = !unlocked ? "Locked" : selected ? "Selected" : "Normal";
        var icon = slot.GetChild("icon").asLoader;
        if (icon.texture != avatar) icon.texture = avatar;
        icon.grayed = unlocked && !owned && !entry.IsPublicEnemy;
        slot.title = unlocked ? entry.displayName : "";
    }

    internal void Show(BookEntry entry, NTexture role, int page, int total, bool stats, NTexture[] cageAttackFrames = null, BookSpriteAttack.Frame[] attackFrames = null)
    {
        if (LayoutPage == "Enemy") _scenery?.Set("en");
        pager.text = page + " / " + total;
        bool returningFromCard = !stats && !stage.visible;
        stage.visible = !stats;
        if (HasRosterDetailLayout || LayoutPage == "Faction")
        {
            plate.visible = !stats;
            title.visible = !stats;
            quote.visible = !stats;
            hit.visible = !stats;
        }
        hit.touchable = entry != null;
        if (viewInfo != null) viewInfo.visible = entry != null && !stats;
        if (LayoutPage == "Enemy")
        {
            title.text = entry?.displayName ?? "尚未发现";
            quote.text = entry?.theatreCaption ?? "";
        }
        else if (IsEngineer)
        {
            title.text = entry?.displayName ?? "尚未发现";
            string detail = entry?.detailText ?? "";
            int start = detail.LastIndexOf("专属法术", StringComparison.Ordinal);
            quote.text = start >= 0 ? detail.Substring(start + "专属法术".Length).Trim() : "";
        }
        else if (IsSpell || IsStatus)
        {
            title.text = entry?.displayName ?? "尚未发现";
            string summary = entry?.detailText ?? "";
            int split = summary.IndexOf('\n');
            quote.text = split < 0 ? summary.Trim() : summary.Substring(0, split).Trim();
        }
        else
        {
            string stars = entry != null ? new string('★', Mathf.Clamp(entry.star, 0, 7)) : "";
            title.text = entry != null ? entry.displayName + "   " + stars : "尚未发现";
            string description = entry?.explainText ?? "";
            int line = description.LastIndexOf('\n');
            bool hasCaption = entry != null && (entry.heroRule || LayoutPage == "Faction" && !string.IsNullOrEmpty(entry.theatreCaption));
            quote.text = entry == null ? "遇见兵种后收录" : hasCaption ? entry.theatreCaption : description.Substring(line + 1).Trim();
        }
        bool changed = shown != entry;
        if (changed || stats) ReleaseMotion();
        bool showCage = LayoutPage == "Enemy" && CageEnvoyBookExhibit.Matches(entry);
        bool showBell = LayoutPage == "Enemy" && entry?.prefabKey == BellCatBookExhibit.Key;
        if (showBell && !stats)
        {
            bellExhibit ??= new BellCatBookExhibit(stage, actor);
            bellExhibit.Show(role);
        }
        else if (showCage)
        {
            actor.texture = null;
            if (cageExhibit == null) cageExhibit = new CageEnvoyBookExhibit(stage);
            cageExhibit.Show(role, cageAttackFrames, !stats);
        }
        else if (IsSpell)
        {
            spellExhibit.Show(entry?.id, role);
        }
        else if (IsStatus && entry != null)
        {
            var cast = BookStatusMotion.Cast(entry.id);
            if (cast == null) SetStatusArt(actor, entry, role);
            else if (actor.texture != cast) actor.texture = cast;
        }
        else if (entry != null && entry.heroRule)
        {
            actor.texture = null;
            if (heroStage == null)
            {
                heroStage = new GComponent { name = "HeroExhibit", touchable = false };
                stage.AddChild(heroStage);
                heroStage.SetSize(stage.width, stage.height);
                var floor = new GLoader { touchable = false };
                heroStage.AddChild(floor);
                heroFigure = new GLoader { fill = FillType.Scale, align = AlignType.Center, touchable = false };
                heroStage.AddChild(heroFigure);
                heroMotion = new HeroPaperMotion(heroFigure, floor);
            }
            heroFigure.texture = role;
            heroStage.visible = !stats;
        }
        else if (!body.Owns(actor) && actor.texture != role) actor.texture = role;
        if (!stats && entry?.prefabKey == "Blast Egg") FitEggPortrait();
        var attackProfile = BookSpriteAttack.For(entry);
        shown = entry;
        switch (entry?.id)
        {
            case null: pose = "Empty"; break;
            case "Cat apprentice": pose = "Apprentice"; break;
            case "Mouse eyes": pose = "Eyes"; break;
            case "Dice hand": pose = "Dice"; break;
            case "Board friend": pose = "Card"; break;
            case "Scavenger": pose = "Stone"; break;
            default: pose = "Unit"; break;
        }
        if (IsEngineer && entry != null)
        {
            int index = Array.IndexOf(EngineerFeatured, entry.id);
            pose = index >= 0 ? EngineerActs[index] : "Unit";
        }
        if (LayoutPage == "Enemy" && entry != null)
            pose = !string.IsNullOrEmpty(entry.enemyPerformance) && performer.HasPage(entry.enemyPerformance)
                && stage.GetTransition(entry.enemyPerformance) != null ? entry.enemyPerformance : "Unit";
        if (!IsSpell) performer.selectedPage = pose;
        if (attackProfile != null && !stats)
        {
            spriteAttack ??= new BookSpriteAttack(stage, actor);
            spriteAttack.Show(attackProfile, attackFrames);
        }
        if (!stage.onStage || stats) return;
        if (!raised || lastPage != page)
        {
            unfoldRoster?.Play();
            lastPage = page;
        }
        if (!raised)
        {
            raised = true;
            if (!IsSpell && !IsStatus) stage.GetTransition("RaiseStage").Play();
            _scenery?.Raise();
            changed = true;
        }
        if (changed || returningFromCard)
        {
            if (IsTroop)
            {
                if (showCage) cageExhibit.Play();
                else if (entry != null && entry.heroRule) heroMotion.Play(entry.heroTroopId);
                else if (!showBell && entry != null && attackProfile == null && !eggFitted && pose != "Eyes")
                    body.ShowIdle(FigureLoader(), entry.prefabKey);
            }
            else if (!IsSpell) Replay();
        }
    }

    GLoader FigureLoader() => pose == "Apprentice" ? stage.GetChild("Apprentice").asLoader : actor;

    void FitEggPortrait()
    {
        if (eggFitted) return;
        eggFitted = true;
        eggActorXY = actor.xy;
        eggActorSize = actor.size;
        eggActorAlign = actor.verticalAlign;
        float center = actor.xMin + actor.width * .5f;
        float foot = actor.yMin + actor.height * .95f;
        actor.verticalAlign = VertAlignType.Bottom;
        actor.SetSize(eggActorSize.x * .59f, eggActorSize.y * .59f);
        actor.xMin = center - actor.width * .5f;
        actor.yMin = foot - actor.height;
    }

    internal void ReleaseMotion()
    {
        Stop();
        if (heroStage != null) heroStage.visible = false;
        cageExhibit?.Hide();
        bellExhibit?.Clear();
        spriteAttack?.Clear();
        if (eggFitted && !actor.isDisposed)
        {
            actor.SetSize(eggActorSize.x, eggActorSize.y);
            actor.SetXY(eggActorXY.x, eggActorXY.y);
            actor.verticalAlign = eggActorAlign;
        }
        eggFitted = false;
        body.Clear();
        if (pose == "Eyes" && !stage.isDisposed)
            stage.GetChild("Eyes").asLoader.url = "ui://cgpanl01msPose0";
        motionLease?.Dispose();
        motionLease = null;
    }

    void Stop()
    {
        heroMotion?.Stop();
        spellExhibit?.Stop();
        statusMotion?.Stop();
        factionAccent?.Stop(true, false);
        factionAccent = null;
        action?.Stop(true, false);
        greeting?.Stop(true, false);
        action = null;
        greeting = null;
    }

    void PlayTroopProps(float releaseTime)
    {
        float delay = 0f;
        if (pose == "Stone" || pose == "Card" || pose == "Dice")
        {
            action = stage.GetTransition("Throw" + pose);
            // The projectile first appears at frame ten on these 60 fps prop tracks.
            delay = Mathf.Max(0f, releaseTime - 10f / 60f);
        }
        else if (pose == "Apprentice") action = stage.GetTransition("PaperFishLeap");
        else if (LayoutPage == "Enemy" && pose != "Unit") action = stage.GetTransition(pose);
        else return;
        action?.Play(1, delay, null);
    }

    internal void Replay()
    {
        if (!stage.visible || !stage.onStage) return;
        if (IsSpell)
        {
            spellExhibit.Replay();
            return;
        }
        Stop();
        if (LayoutPage == "Faction")
        {
            string faction = stage.GetController("Faction")?.selectedPage;
            factionAccent = stage.GetTransition(faction == "chicken" ? "CrownBounce" : "CoilSpark");
            factionAccent?.Play();
        }
        if (shown == null) return;
        if (LayoutPage == "Enemy" && shown.prefabKey == BellCatBookExhibit.Key)
        {
            bellExhibit?.Play();
            return;
        }
        if (LayoutPage == "Enemy" && CageEnvoyBookExhibit.Matches(shown))
        {
            cageExhibit?.Play();
            return;
        }
        if (BookSpriteAttack.For(shown) != null)
        {
            spriteAttack?.Play();
            return;
        }
        if (shown.heroRule && heroMotion != null)
        {
            heroMotion.Play(shown.heroTroopId);
            return;
        }
        if (IsTroop)
        {
            if (eggFitted)
            {
                greeting = stage.GetTransition("Greet");
                greeting?.Play();
                return;
            }
            if (string.IsNullOrEmpty(shown.prefabKey) || (pose != "Eyes" && !body.ShowIdle(FigureLoader(), shown.prefabKey)))
            {
                greeting = stage.GetTransition("Greet");
                greeting?.Play();
                PlayTroopProps(0f);
                return;
            }
            if (motionLease == null) motionLease = new FairyGuiPackageLoader.MotionLease(shown.prefabKey);
            var requested = motionLease;
            var entry = shown;
            requested.WhenReady(ready =>
            {
                if (motionLease != requested || shown != entry) return;
                if (!ready)
                {
                    requested.Dispose();
                    motionLease = null;
                    return;
                }
                if (stage.onStage && stage.visible) PlayTroop();
            });
            return;
        }
        if (IsStatus)
        {
            statusMotion.Play(shown.id);
            return;
        }
        PlayOther();
    }

    void PlayTroop()
    {
        if (pose == "Eyes")
        {
            action = stage.GetTransition("Fire");
            action.Play();
        }
        else
        {
            GLoader figure = FigureLoader();
            if (!body.Play(figure, shown.prefabKey, PlayTroopProps))
            {
                greeting = stage.GetTransition("Greet");
                greeting?.Play();
                PlayTroopProps(0f);
            }
        }
    }

    void PlayOther()
    {
        if ((IsEngineer || LayoutPage == "Enemy") && pose != "Unit")
        {
            action = stage.GetTransition(pose);
            action?.Play();
            return;
        }
        switch (pose)
        {
            case "Apprentice": action = stage.GetTransition("PaperFishLeap"); break;
            case "Eyes": action = stage.GetTransition("Fire"); break;
            default:
                greeting = stage.GetTransition("Greet");
                if (pose == "Stone" || pose == "Card" || pose == "Dice")
                    action = stage.GetTransition("Throw" + pose);
                break;
        }
        greeting?.Play();
        action?.Play();
    }
}

internal sealed class HeroPaperMotion : BookPaperMotion
{
    internal HeroPaperMotion(GLoader figure, GLoader floor) : base(figure, floor) { }
    protected override bool Floats(string id) => id == "space_mouse" || id == "w73_angel_formula";

    protected override void Arrange(string id)
    {
        switch (id)
        {
            case "space_mouse":
                back = new Card("crater", 210, 457, 195, 92, Motion.Lift, 1, 30);
                accent = new Card("star", 440, 300, 90, 96, Motion.Turn, 8, 28, 32);
                subject = Figure(Motion.Descend, 86, -8, w: 300, h: 320);
                break;
            case "w73_angel_formula":
                back = new Card("crystal", 185, 440, 130, 162, Motion.Fan, 2, 0, -24);
                accent = new Card("star", 427, 321, 103, 110, Motion.Bloom, 10, 24);
                subject = Figure(Motion.Lift, 66, w: 294, h: 320);
                break;
            case "gulu":
                back = new Card("fang", 178, 450, 124, 140, Motion.Fan, 2, 0, -25);
                accent = new Card("fang", 440, 442, 130, 148, Motion.Fan, 5, 0, 25, true);
                subject = Figure(Motion.Bloom, 44, w: 318, h: 320);
                break;
            default:
                back = new Card("star", 174, 370, 132, 140, Motion.Turn, 1, 28, -30);
                accent = new Card("star", 451, 319, 90, 98, Motion.Turn, 20, 24, 30);
                subject = Figure(Motion.Fold, 40, w: 298, h: 320);
                break;
        }
    }
}
