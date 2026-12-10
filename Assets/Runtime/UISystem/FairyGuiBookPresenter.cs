using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Binds catalog entries to the shared, editor-authored handbook.</summary>
public sealed class FairyGuiBookPresenter
{
    public const int PageSize = TroopTheatreBook.Capacity;
    readonly IReadOnlyList<BookEntry> source;
    readonly Func<BookEntry, bool> unlocked, owned;
    readonly Func<BookEntry, bool, Sprite> previewSprite;
    readonly FairyGuiMenuData data;
    readonly Func<Sprite, NTexture> texture;
    readonly Controller category, layout;
    readonly GComponent unitDetail;
    readonly GComponent reference;
    readonly List<BookEntry> entries = new List<BookEntry>();
    readonly HashSet<string> loading = new HashSet<string>();
    readonly TroopTheatreBook mouse, cat, spells, statuses, engineers, enemies, factions;
    readonly Transition liftReferenceCard;
    readonly FairyGuiBookCard.DescriptionViewport description;
    GTweener unitCardTween;
    BookEntry describedEntry;
    bool showTheatreDetails;
    string clickedBookmark;
    TroopTheatreBook ActiveTheatre
    {
        get
        {
            switch (category.selectedPage)
            {
                case "mouse": return mouse;
                case "cat": return cat;
                case "magic": return spells;
                case "buff": return statuses;
                case "engineer": return engineers;
                case "en": return enemies;
                case "chicken":
                case "goat": return factions;
                default: return null;
            }
        }
    }
    BookEntry selected;
    int page;
    public int CurrentPage => page;
    public int PageCount => Mathf.Max(1, (entries.Count + PageSize - 1) / PageSize);

    public FairyGuiBookPresenter(GComponent book, FairyGuiMenuData data, Func<Sprite, NTexture> texture,
        IReadOnlyList<BookEntry> catalog = null, Func<BookEntry, bool> unlocked = null, Func<BookEntry, bool> owned = null,
        Func<BookEntry, bool, Sprite> previewSprite = null)
    {
        source = catalog ?? data.bookCatalog.Entries;
        this.unlocked = unlocked ?? BookProgress.IsUnlocked;
        this.owned = owned ?? BookProgress.IsOwned;
        this.previewSprite = previewSprite;
        this.data = data;
        this.texture = texture;
        category = book.GetController("Category");
        layout = book.GetController("Layout");
        unitDetail = book.GetChild("UnitDetail").asCom;
        if (unitDetail.GetChild("Text__TMP_2") is GTextField attributesHeading)
            attributesHeading.align = AlignType.Center;
        if (unitDetail.GetChild("Text__TMP_4") is GTextField descriptionHeading)
            descriptionHeading.align = AlignType.Center;
        reference = book.GetChild("ReferenceDetail").asCom;
        description = new FairyGuiBookCard.DescriptionViewport(unitDetail);
        liftReferenceCard = book.GetTransition("LiftReferenceCard");
        unitDetail.onClick.Add(CloseDetail);
        reference.onClick.Add(CloseDetail);
        if (book.GetChild("MouseSpread") is GComponent roster)
            mouse = new TroopTheatreBook(roster, "Mouse", ClickBookmark, Select, ToggleTheatreDetails,
                delta => page + delta >= 0 && page + delta < PageCount, Turn);
        if (book.GetChild("CatSpread") is GComponent catRoster)
            cat = new TroopTheatreBook(catRoster, "Cat", ClickBookmark, Select, ToggleTheatreDetails,
                delta => page + delta >= 0 && page + delta < PageCount, Turn);
        if (book.GetChild("SpellSpread") is GComponent spellRoster)
            spells = new TroopTheatreBook(spellRoster, "Grimoire", ClickBookmark, Select, ToggleTheatreDetails,
                delta => page + delta >= 0 && page + delta < PageCount, Turn);
        if (book.GetChild("StatusSpread") is GComponent statusRoster)
            statuses = new TroopTheatreBook(statusRoster, "StatusTheatre", ClickBookmark, Select, ToggleTheatreDetails,
                delta => page + delta >= 0 && page + delta < PageCount, Turn);
        if (book.GetChild("EngineerSpread") is GComponent engineerRoster)
            engineers = new TroopTheatreBook(engineerRoster, "Workshop", ClickBookmark, Select, ToggleTheatreDetails,
                delta => page + delta >= 0 && page + delta < PageCount, Turn);
        enemies = new TroopTheatreBook(book.GetChild("EnemySpread").asCom, "Enemy", ClickBookmark, Select, ToggleTheatreDetails,
            delta => page + delta >= 0 && page + delta < PageCount, Turn);
        factions = new TroopTheatreBook(book.GetChild("FactionSpread").asCom, "Faction", ClickBookmark, Select, ToggleTheatreDetails,
            delta => page + delta >= 0 && page + delta < PageCount, Turn);
        category.onChanged.Add(ResetPage);
        book.onRemovedFromStage.Add(() =>
        {
            StopUnitCardLift();
            describedEntry = null;
            visibleTheatre?.ReleaseMotion();
            visibleTheatre?.HighlightBookmark(null);
            visibleTheatre = null;
            clickedBookmark = null;
            selected = null;
            page = 0;
            showTheatreDetails = false;
        });
        book.onAddedToStage.Add(Refresh);
        Refresh();
    }

    void ClickBookmark(string id)
    {
        clickedBookmark = id;
        OpenCategory(id);
    }

    public void OpenCategory(string id)
    {
        if (!category.HasPage(id)) return;
        if (category.selectedPage == id) ResetPage();
        else category.selectedPage = id;
    }

    TroopTheatreBook visibleTheatre;

    void ResetPage()
    {
        if (clickedBookmark != category.selectedPage) clickedBookmark = null;
        selected = null;
        showTheatreDetails = false;
        page = 0;
        Refresh();
    }

    public void Turn(int delta)
    {
        page = Mathf.Clamp(page + delta, 0, PageCount - 1);
        selected = null;
        showTheatreDetails = false;
        Refresh();
    }

    void ToggleTheatreDetails()
    {
        if (ActiveTheatre == null || selected == null) return;
        showTheatreDetails = !showTheatreDetails;
        Refresh();
        if (showTheatreDetails)
        {
            if (selected.IsReferenceCard) liftReferenceCard?.Play();
            else PlayUnitCardLift();
        }
    }


    const float UnitCardMagnification = 1.2f;

    Vector2 UnitCardRestPosition => ActiveTheatre.HasRosterDetailLayout
        ? new Vector2(967, 226) : new Vector2(1027, 218);

    void ApplyUnitCardLayout()
    {
        // Match the two authored variant scales, then enlarge the entire card, not just its portrait.
        float scale = (ActiveTheatre.HasRosterDetailLayout ? 1.315f : 1f) * UnitCardMagnification;
        unitDetail.SetScale(scale, scale);
        if (unitCardTween == null)
        {
            var rest = UnitCardRestPosition;
            unitDetail.SetXY(rest.x, rest.y);
            unitDetail.alpha = 1;
            unitDetail.rotation = 0;
        }
    }

    void PlayUnitCardLift()
    {
        StopUnitCardLift();
        var rest = UnitCardRestPosition;
        PoseUnitCard(rest, 0);
        unitCardTween = GTween.To(0, 1, 16f / 60f).SetEase(EaseType.QuadOut).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t => PoseUnitCard(rest, t.value.x))
            .OnComplete(() => unitCardTween = null);
    }

    void PoseUnitCard(Vector2 rest, float progress)
    {
        float left = 1f - progress;
        unitDetail.SetXY(rest.x + 14 * left, rest.y + 22 * left);
        unitDetail.alpha = Mathf.Lerp(.32f, 1f, Mathf.Min(1, 1.6f * progress));
        unitDetail.rotation = 2.1f * left;
    }

    void StopUnitCardLift()
    {
        unitCardTween?.Kill(false);
        unitCardTween = null;
    }


    void CloseDetail()
    {
        if (ActiveTheatre != null) showTheatreDetails = false;
        else selected = null;
        Refresh();
    }

    void Select(int slot)
    {
        int index = page * PageSize + slot;
        if (index >= entries.Count) return;
        var entry = entries[index];
        if (!unlocked(entry)) { CurrencyFeedbackAudio.PlayWrong(); return; }
        var theatre = ActiveTheatre;
        bool replay = theatre != null && selected == entry && !showTheatreDetails;
        selected = entry;
        showTheatreDetails = false;
        Refresh();
        if (theatre != null && (theatre.IsTroop || replay)) theatre.Replay();
    }

    public static int DisplayOrder(string category, string id) => TroopTheatreBook.OrderInCategory(category, id);

#if UNITY_EDITOR
    public void PreviewPage(string tab, int pageIndex, BookEntry focus)
    {
        OpenCategory(tab);
        page = Mathf.Clamp(pageIndex, 0, PageCount - 1);
        selected = focus != null && entries.IndexOf(focus) / PageSize == page && entries.Contains(focus) ? focus : null;
        Refresh();
    }
#endif

    Sprite Resolve(string key, Sprite fallback)
    {
        var resources = ResourceManager.Instance;
        if (!resources || string.IsNullOrEmpty(key)) return fallback;
        Sprite sprite = resources.GetSprite(key);
        if (!sprite && loading.Add(key))
        {
            // Editor/registry cache hits can complete inline: bind them without refreshing recursively.
            bool requesting = true;
            resources.LoadExtraResourceAsync<Sprite>(key, loaded =>
            {
                if (!loaded) return;
                loading.Remove(key);
                if (requesting) sprite = loaded;
                else if (!unitDetail.isDisposed && unitDetail.parent?.onStage == true) Refresh();
            });
            requesting = false;
        }
        return sprite ? sprite : fallback;
    }

    NTexture ResolveAvatar(TroopTheatreBook theatre, BookEntry entry)
    {
        var published = theatre.PublishedArt(entry, true);
        if (published != null) return published;
        Sprite configured = entry.IsHeroEntry ? entry.ConfiguredEditorAvatar : null;
        Sprite fallback = theatre.IsStatus && entry.statusPreview ? entry.statusPreview : entry.AvatarEditorFallback;
        return texture(previewSprite?.Invoke(entry, true) ?? (configured ? configured : null) ??
            Resolve(entry.avatarSpriteKey, fallback));
    }

    public void Refresh()
    {
        var tab = category.selectedPage;
        entries.Clear();
        foreach (var entry in source)
            if (entry != null && entry.Bookmark == tab) entries.Add(entry);
        var theatre = ActiveTheatre;
        if (visibleTheatre != theatre)
        {
            StopUnitCardLift();
            describedEntry = null;
            visibleTheatre?.ReleaseMotion();
            visibleTheatre?.HighlightBookmark(null);
            visibleTheatre = theatre;
        }
        if (theatre == null) return;
        theatre.HighlightBookmark(clickedBookmark == tab ? tab : null);
        // Stable insertion keeps the authored catalogue order for entries with equal priority.
        for (int i = 1; i < entries.Count; i++)
        {
            var item = entries[i];
            int rank = DisplayOrder(tab, item.id), j = i;
            while (j > 0 && DisplayOrder(tab, entries[j - 1].id) > rank)
            {
                entries[j] = entries[j - 1];
                j--;
            }
            entries[j] = item;
        }
        if (theatre == factions) theatre.SetFaction(tab);
        page = Mathf.Clamp(page, 0, PageCount - 1);
        if (selected != null && (!entries.Contains(selected) || !unlocked(selected))) selected = null;
        int first = page * PageSize;
        int end = Mathf.Min(first + PageSize, entries.Count);
        if (selected == null)
        {
            showTheatreDetails = false;
            if (theatre.IsSpell && page == 0)
                selected = entries.Find(e => e.id == TroopTheatreBook.MineralId && unlocked(e));
            for (int i = first; selected == null && i < end; i++)
                if (unlocked(entries[i])) { selected = entries[i]; break; }
        }
        if (!showTheatreDetails)
        {
            StopUnitCardLift();
            describedEntry = null;
            liftReferenceCard?.Stop(true, false);
        }
        layout.selectedPage = showTheatreDetails ? theatre.LayoutPage + "Stats" : theatre.LayoutPage;
        for (int i = 0; i < PageSize; i++)
        {
            BookEntry entry = first + i < end ? entries[first + i] : null;
            bool available = entry != null && unlocked(entry);
            NTexture avatar = available ? ResolveAvatar(theatre, entry) : null;
            theatre.SetSlot(i, entry, available, entry == selected, avatar, available && owned(entry));
        }
        var roleArt = theatre.PublishedArt(selected, false);
        Sprite role = null;
        bool showCage = CageEnvoyBookExhibit.Matches(selected);
        var attackProfile = BookSpriteAttack.For(selected);
        bool hasIdle = !showCage && attackProfile == null && selected != null && theatre.IsTroop && (selected.id == "Mouse eyes" ||
            !string.IsNullOrEmpty(UIPackage.GetItemURL("MenuPanels", "Figure_" + selected.prefabKey)));
        if (roleArt == null && selected != null && (showTheatreDetails || !hasIdle))
        {
            role = selected.heroRule ? selected.RoleEditorFallback : previewSprite?.Invoke(selected, false) ?? Resolve(selected.roleSpriteKey, theatre.IsStatus && selected.statusPreview ? selected.statusPreview : selected.RoleEditorFallback);
            roleArt = texture(role);
        }
        NTexture[] cageAttackFrames = null;
        if (showCage && !showTheatreDetails)
        {
            var frameKeys = CageEnvoyBookExhibit.AttackFrameKeys;
            cageAttackFrames = new NTexture[frameKeys.Length];
            for (int i = 0; i < frameKeys.Length; i++)
                cageAttackFrames[i] = texture(Resolve(frameKeys[i], null));
        }
        BookSpriteAttack.Frame[] attackFrames = null;
        if (attackProfile != null && !showTheatreDetails)
        {
            var keys = attackProfile.Keys;
            attackFrames = new BookSpriteAttack.Frame[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                var frame = Resolve(keys[i], null);
                if (frame) attackFrames[i] = new BookSpriteAttack.Frame(texture(frame), frame);
            }
        }
        theatre.Show(selected, roleArt, page + 1, PageCount, showTheatreDetails, cageAttackFrames, attackFrames);
        if (showTheatreDetails && selected != null)
        {
            if (selected.IsReferenceCard)
            {
                var portrait = theatre.IsStatus && selected.statusPreview ? texture(selected.statusPreview) : roleArt;
                FairyGuiReferenceCard.BindAuthored(reference, selected, portrait);
            }
            else
            {
                ApplyUnitCardLayout();
                FairyGuiBookCard.BindRuntime(unitDetail, selected, data, texture, role, Resolve);
                description.Bind(describedEntry != selected);
                describedEntry = selected;
                if (roleArt != null) unitDetail.GetChild("LiveRole").asLoader.texture = roleArt;
            }
        }
    }
}
