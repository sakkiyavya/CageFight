using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Catalog-driven paging and card presentation; published art is a reusable template.</summary>
public sealed class FairyGuiBookPresenter
{
    readonly GComponent book,grid;
    readonly FairyGuiMenuData data;
    readonly Func<Sprite,NTexture> texture;
    readonly Dictionary<int,GObject> slots;
    readonly Dictionary<int,GButton> hits;
    readonly List<BookEntry> entries=new List<BookEntry>();
    readonly List<BookEntry> categoryEntries=new List<BookEntry>();
    readonly HashSet<string> loading=new HashSet<string>();
    GComponent selectionBorder;
    string category;int page;
    string selectedId;
    BookEntry referenceEntry;
    FairyGuiReferenceCard referenceCard;
    GTextField referencePage;
    readonly GTextField[] captions = new GTextField[12];
    readonly Dictionary<int, (FillType fill, AlignType align, VertAlignType verticalAlign)> avatarLayouts = new();
    readonly Dictionary<int,GComponent> extraCards=new Dictionary<int,GComponent>();
    public int CurrentPage=>page;
    public int PageCount=>Mathf.Max(1,(categoryEntries.Count+11)/12);
    public FairyGuiBookPresenter(GComponent book,FairyGuiMenuData data,Func<Sprite,NTexture> texture,Dictionary<int,GObject> slots,Dictionary<int,GButton> hits)
    {
        this.book=book;this.data=data;this.texture=texture;this.slots=slots;this.hits=hits;grid=book.GetChild("BookPage0").asCom;
        foreach (var pair in slots)
            if (pair.Value is GLoader avatar)
                avatarLayouts.Add(pair.Key, (avatar.fill, avatar.align, avatar.verticalAlign));
        category=data.bookCatalog.categories.Count>0?data.bookCatalog.categories[0]:"mouse";
        book.GetController("BookPageState").selectedIndex=0;
        foreach(var pair in hits){int index=pair.Key;pair.Value.relatedController=null;pair.Value.onClick.Add(()=>Select(index));}
        foreach(var child in book.GetChildren())if(child.name.StartsWith("AuthoredAvatarSelection",StringComparison.Ordinal))child.visible=false;
        // Old published packages have separate arrow art, grid buttons and overlay buttons.
        foreach (string name in new[] { "Visual1", "Visual2", "Action0", "Action1" })
        {
            var arrow = grid.GetChild(name);
            if (arrow != null) arrow.visible = false;
        }
        foreach (string name in new[] { "Page0Action0", "Page0Action1" })
        {
            var arrow = book.GetChild(name);
            if (arrow != null) arrow.visible = false;
        }
        if (grid.GetChild("Visual0") is GLoader spread)
            FairyGuiBookSwipe.Bind(book, spread, spread.texture,
                delta => page + delta >= 0 && page + delta < PageCount, Turn);
        book.onRemovedFromStage.Add(ResetAvatarFeedback);
        book.onRemovedFromStage.Add(CloseReference);
    }
    public void OpenCategory(string id){CloseReference();ResetAvatarFeedback();category=id;page=0;book.GetController("CardSelection").selectedIndex=0;Refresh();}
    public void Turn(int delta){CloseReference();ResetAvatarFeedback();page=Mathf.Clamp(page+delta,0,Mathf.Max(0,(categoryEntries.Count-1)/12));book.GetController("CardSelection").selectedIndex=0;Refresh();}
    Sprite Resolve(string key,Sprite fallback)
    {
        Sprite sprite=string.IsNullOrEmpty(key)?null:ResourceManager.Instance?.GetSprite(key);
        if(sprite==null&&!string.IsNullOrEmpty(key)&&ResourceManager.Instance!=null&&loading.Add(key))
            ResourceManager.Instance.LoadExtraResourceAsync<Sprite>(key,_=>{});
        return sprite!=null?sprite:fallback;
    }
    void Select(int slot)
    {
        int index=page*12+slot;if(index>=categoryEntries.Count)return;
        var entry=categoryEntries[index];if(!BookProgress.IsUnlocked(entry)){CurrencyFeedbackAudio.PlayWrong();return;}
        if (entry.IsReferenceCard)
        {
            book.GetController("CardSelection").selectedIndex = 0;
            referenceEntry = entry;
            if (referenceCard == null)
            {
                referenceCard = new FairyGuiReferenceCard { name = "ReferenceDetail" };
                referenceCard.SetXY(1158, 104);
                referenceCard.SetScale(.84f, .84f);
                book.AddChild(referenceCard);
                referenceCard.onClick.Add(() => { CloseReference(); Refresh(); });
            }
            referenceCard.visible = true;
            Refresh();
            selectionBorder?.GetTransition("SelectedAppear")?.Play();
            return;
        }
        CloseReference();
        selectedId=entry.id;
        book.GetController("CardSelection").selectedIndex=entries.IndexOf(entry)+1;Refresh();
        selectionBorder?.GetTransition("SelectedAppear")?.Play();
    }
    void CloseReference()
    {
        referenceEntry = null;
        if (referenceCard != null) referenceCard.visible = false;
    }

    public void BindReferenceTabs(GButton magic)
    {
        if (magic == null) return;
        var oldIcon = magic.GetChild("Visual12");
        if (oldIcon != null) oldIcon.visible = false;
        AddTabIcon(magic, "Spell");
        var engineer = new GButton { name = "EngineerBookTab", opaque = true };
        engineer.SetXY(magic.x, magic.y + 153);
        engineer.SetSize(magic.width, magic.height);
        book.AddChild(engineer);
        var backing = new GLoader { touchable = false, url = "ui://cgpanl01bp0_sprite002", fill = FillType.ScaleFree };
        backing.SetSize(engineer.width, engineer.height);
        engineer.AddChild(backing);
        AddTabIcon(engineer, "Engineer");
        engineer.onClick.Add(() => OpenCategory("engineer"));
        referencePage = FairyGuiReferenceCard.Text(20, new Color32(64,39,24,255), AlignType.Center);
        referencePage.SetXY(805, 593);
        referencePage.SetSize(229, 35);
        book.AddChild(referencePage);
    }

    void AddTabIcon(GButton tab, string art)
    {
        var icon = new GLoader { touchable = false, fill = FillType.Scale, texture = texture(Resources.Load<Sprite>("FairyGUI/BookCards/" + art + "Tab")) };
        icon.SetXY(17, 8);
        icon.SetSize(47, 47);
        tab.AddChild(icon);
    }

    void ResetAvatarFeedback()
    {
        if(selectionBorder!=null)selectionBorder.visible=false;
    }
    public void Refresh()
    {
        entries.Clear();foreach(string cat in data.bookCatalog.categories){var list=data.bookCatalog.GetEntriesByCategory(cat);if(cat!="magic" && cat!="engineer")list.Sort((a,b)=>a.star.CompareTo(b.star));entries.AddRange(list);}
        categoryEntries.Clear();categoryEntries.AddRange(entries.FindAll(e=>e.categoryId==category));
        page=Mathf.Clamp(page,0,Mathf.Max(0,(categoryEntries.Count-1)/12));
        var selection=book.GetController("CardSelection");while(selection.pageCount<=entries.Count)selection.AddPage("Card"+selection.pageCount);
        if(selection.selectedIndex==0)selectedId=null;
        else if(selectedId!=null)selection.selectedIndex=entries.FindIndex(e=>e.id==selectedId)+1;
        if (referencePage != null)
        {
            referencePage.visible = category == "magic" || category == "engineer";
            if (referencePage.visible) referencePage.text = (category == "magic" ? "法术与状态" : "工程师") + "    " + (page + 1) + " / " + PageCount;
        }
        GObject selectedAvatar=null;
        for(int slot=0;slot<12;slot++)
        {
            int index=page*12+slot;var entry=index<categoryEntries.Count?categoryEntries[index]:null;
            bool unlocked=entry!=null&&BookProgress.IsUnlocked(entry);
            if(slots.TryGetValue(slot,out var art))
            {
                art.visible=unlocked;
                if (art is GLoader avatar)
                {
                    bool isSpell = entry != null && entry.cardKind == BookCardKind.Spell;
                    var layout = avatarLayouts[slot];
                    avatar.fill = isSpell ? FillType.Scale : layout.fill;
                    avatar.align = isSpell ? AlignType.Center : layout.align;
                    avatar.verticalAlign = isSpell ? VertAlignType.Middle : layout.verticalAlign;
                    avatar.texture = entry == null ? null : texture(Resolve(entry.avatarSpriteKey,
                        entry.statusPreview ? entry.statusPreview : entry.AvatarEditorFallback));
                    avatar.color = entry != null && BookProgress.IsOwned(entry) ? Color.white : new Color(.62f, .62f, .62f);
                }
                if(unlocked && (entry == referenceEntry || selection.selectedIndex>0 && entries.IndexOf(entry)==selection.selectedIndex-1))selectedAvatar=art;
                if (entry != null && entry.IsReferenceCard)
                {
                    var label = captions[slot];
                    if (label == null)
                    {
                        label = FairyGuiReferenceCard.Text(18, new Color32(57,34,20,255), AlignType.Center);
                        label.SetXY(grid.x + art.x - 10, grid.y + art.y + art.height - 1);
                        label.SetSize(art.width + 20, 25);
                        book.AddChild(label);
                        captions[slot] = label;
                    }
                    label.visible = true;
                    label.text = entry.displayName;
                }
                else if (captions[slot] != null) captions[slot].visible = false;
            }
            if(hits.TryGetValue(slot,out var hit))
            {
                hit.visible=entry!=null;
                var marker=book.GetChild("LiveBookLock"+slot)?.asLoader;
                if(marker==null){marker=new GLoader{name="LiveBookLock"+slot,touchable=false,fill=FillType.Scale};book.AddChild(marker);marker.url="ui://cgstage1lockart";}
                marker.SetXY(hit.x+hit.width*.27f,hit.y+hit.height*.25f);marker.SetSize(hit.width*.46f,hit.height*.5f);marker.visible=entry!=null&&!unlocked;
            }
        }
        // Unity chooses only which avatar is selected. All border art and
        // animation are authored in the FairyGUI component, without a C# fallback.
        if(selectionBorder==null&&UIPackage.GetByName("MenuPanels").GetItemByName("AvatarSelectionBorder")!=null)
        {selectionBorder=UIPackage.CreateObject("MenuPanels","AvatarSelectionBorder").asCom;selectionBorder.name="LiveAvatarSelection";selectionBorder.touchable=false;book.AddChild(selectionBorder);}
        if(selectionBorder!=null)
        {
            selectionBorder.visible=selectedAvatar!=null;
            if(selectedAvatar!=null){selectionBorder.SetXY(grid.x+selectedAvatar.x,grid.y+selectedAvatar.y);selectionBorder.SetSize(selectedAvatar.width,selectedAvatar.height);}
        }
        int selected=selection.selectedIndex-1;
        foreach(var pair in extraCards)pair.Value.visible=selected<entries.Count&&pair.Key==selected;
        if (referenceEntry != null)
            referenceCard.Bind(referenceEntry, texture, Resolve(referenceEntry.roleSpriteKey, referenceEntry.statusPreview ? referenceEntry.statusPreview : referenceEntry.RoleEditorFallback));
        if(selected<0)return;
        if(selected>=entries.Count){selection.selectedIndex=0;return;}
        var card=book.GetChild("DetailCard"+selected)?.asCom;
        if(card==null)
        {
            if(!extraCards.TryGetValue(selected,out card))
            {
                card=UIPackage.CreateObject("MenuPanels","DetailCard0").asCom;card.name="LiveDetailCard"+selected;card.SetXY(1180,235);FairyGuiMotion.Install(card);book.AddChild(card);
                card.onClick.Add(()=>selection.selectedIndex=0);extraCards.Add(selected,card);
            }
            card.visible=true;
        }
        var selectedEntry=entries[selected];
        FairyGuiBookCard.Bind(card,selectedEntry,data,texture,Resolve(selectedEntry.roleSpriteKey,selectedEntry.RoleEditorFallback));
    }
}
