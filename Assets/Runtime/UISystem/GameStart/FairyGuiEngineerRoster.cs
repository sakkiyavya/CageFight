using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

internal sealed class FairyGuiEngineerRoster
{
    const string StarterEngineerId = UserGlobalInfo.StarterEngineerId;
    internal const string ArtPrefix = "ui://cgpanl01resprite";
    const float CardGap = 17f;

    sealed class Card
    {
        public EngineerDefinition Definition;
        public GButton Button;
        public string Name;
        public string Description;
        public string InnateSpellName;
        public string FullArtUrl;
        public string PortraitUrl;
    }

    readonly List<Card> _cards = new List<Card>();
    readonly BookCatalog _catalog;
    readonly GComponent _roster;
    readonly GButton _confirm;
    readonly GLoader _previewArt;
    readonly GTextField _previewName, _abilityLabel, _abilityName, _abilityDescription;
    readonly Func<Sprite, NTexture> _texture;
    readonly Func<string, bool> _selectEngineer;

    IReadOnlyList<EngineerDefinition> _definitions;
    int _definitionCount;
    Card _preview;
    string _equippedId;
    bool _ready, _open;

    public FairyGuiEngineerRoster(GComponent panel, BookCatalog catalog, Func<Sprite, NTexture> texture, Func<string, bool> selectEngineer)
    {
        _catalog = catalog;
        _roster = panel.GetChild("EngineerRoster").asCom;
        _confirm = panel.GetChild("ConfirmEngineer").asButton;
        _previewArt = panel.GetChild("PreviewArt").asLoader;
        _previewName = panel.GetChild("PreviewName").asTextField;
        _abilityLabel = panel.GetChild("AbilityLabel").asTextField;
        _abilityName = panel.GetChild("AbilityName").asTextField;
        _abilityDescription = panel.GetChild("AbilityDescription").asTextField;
        _texture = texture;
        _selectEngineer = selectEngineer;

        panel.onAddedToStage.Add(() => _open = true);
        _confirm.onClick.Add(Confirm);
    }

    public void Refresh(ResourceManager resources, string equippedId, bool ready)
    {
        var definitions = resources.EngineerDefinitions;
        if (!ReferenceEquals(_definitions, definitions) || _definitionCount != definitions.Count)
        {
            _definitions = definitions;
            _definitionCount = definitions.Count;
            Rebuild();
        }

        bool equippedChanged = _equippedId != equippedId;
        _equippedId = equippedId;
        _ready = ready;
        if (_open || equippedChanged || _preview == null)
        {
            _preview = FindCard(equippedId) ?? (_cards.Count == 0 ? null : _cards[0]);
            if (_open && _preview != null)
                _roster.scrollPane.ScrollToView(_preview.Button);
            _open = false;
        }
        Render(resources);
    }

    void Rebuild()
    {
        string previewId = _preview?.Definition.Id;
        _roster.RemoveChildren(0, -1, true);
        _cards.Clear();
        foreach (var definition in _definitions)
        {
            if (definition == null || string.IsNullOrEmpty(definition.Id)) continue;
            var (name, artIndex) = Presentation(definition);
            var card = new Card
            {
                Definition = definition,
                Name = name,
                Description = _catalog ? _catalog.GetEngineerDescription(definition.Id) : null,
                InnateSpellName = FindSpellName(definition.InnateSpellId),
                Button = UIPackage.CreateObject("MenuPanels", "EngineerRosterCard").asButton,
                FullArtUrl = artIndex == 0 ? null : ArtPrefix + artIndex.ToString("D3"),
                PortraitUrl = artIndex == 0 ? null : ArtPrefix + (artIndex + 1).ToString("D3")
            };
            card.Button.name = definition.Id;
            card.Button.GetChild("EngineerName").text = name;
            card.Button.onClick.Add(() =>
            {
                _preview = card;
                Render(ResourceManager.Instance);
            });
            if (definition.Id == StarterEngineerId) _cards.Insert(0, card);
            else _cards.Add(card);
        }
        float x = 5;
        foreach (var card in _cards)
        {
            card.Button.SetXY(x, 1);
            _roster.AddChild(card.Button);
            x += card.Button.width + CardGap;
        }
        _preview = FindCard(previewId);
    }

    Card FindCard(string id) => _cards.Find(card => card.Definition.Id == id);

    string FindSpellName(string spellId)
    {
        if (!_catalog || string.IsNullOrEmpty(spellId)) return null;
        string entryId = "spell." + spellId;
        foreach (var entry in _catalog.Entries)
            if (entry != null && entry.cardKind == BookCardKind.Spell && entry.id == entryId)
                return entry.displayName;
        return null;
    }

    void Confirm()
    {
        if (!_ready || _preview == null || _preview.Definition.Id == _equippedId) return;
        string id = _preview.Definition.Id;
        var user = UserGlobalInfo.Instance;
        if (user == null) return;
        if (!user.CanSelectEngineer(id))
        {
            FairyGuiShopBridge.OpenEngineerOffer(id);
            return;
        }
        if (!_selectEngineer(id)) return;
        _equippedId = id;
        Render(ResourceManager.Instance);
    }

    void Render(ResourceManager resources)
    {
        foreach (var card in _cards)
        {
            card.Button.GetController("Preview").selectedIndex = card == _preview ? 1 : 0;
            card.Button.GetChild("ActiveMark").visible = card.Definition.Id == _equippedId;
            SetArt(card.Button.GetChild("Portrait").asLoader, card.PortraitUrl, resources, card.Definition, true);
        }

        _confirm.visible = _preview != null;
        if (_preview == null)
        {
            _previewArt.url = null;
            _previewName.text = string.Empty;
            _abilityLabel.text = _abilityName.text = _abilityDescription.text = string.Empty;
            return;
        }

        var definition = _preview.Definition;
        SetArt(_previewArt, _preview.FullArtUrl, resources, definition, false);
        _previewName.text = _preview.Name;
        string spellName = _preview.InnateSpellName;
        if (string.IsNullOrEmpty(spellName) && resources != null && resources.TryGetSpell(definition.InnateSpellId, out var spell))
            spellName = spell.DisplayName;
        _abilityLabel.text = string.IsNullOrEmpty(spellName) ? string.Empty : "专属法术";
        _abilityName.text = spellName ?? string.Empty;
        _abilityDescription.text = _preview.Description ?? string.Empty;

        bool equipped = definition.Id == _equippedId;
        _confirm.GetController("Equipped").selectedIndex = equipped ? 1 : 0;
        var user = UserGlobalInfo.Instance;
        bool owned = user != null && user.CanSelectEngineer(definition.Id);
        bool listed = ShopProductCatalog.TryGetProduct("engineer/" + definition.Id, out var offer);
        bool forSale = !owned && listed;
        if (forSale)
            _confirm.GetChild("Select").text = $"解锁 · {offer.diamondPrice}钻石";
        else
            _confirm.GetChild("Select").text = owned ? "选择出战" : "暂未上架";
        _confirm.touchable = _ready && !equipped && (owned || forSale);
        _confirm.grayed = !_ready || (!owned && !forSale);
    }

    void SetArt(GLoader loader, string packageUrl, ResourceManager resources, EngineerDefinition definition, bool portrait)
    {
        if (packageUrl != null)
        {
            loader.url = packageUrl;
            return;
        }
        if (loader.url != null) loader.url = null;
        var preferred = portrait ? definition.PortraitFrameKey : definition.IconKey;
        var fallback = portrait ? definition.IconKey : definition.PortraitFrameKey;
        var sprite = resources != null ? resources.GetSprite(preferred) ?? resources.GetSprite(fallback) : null;
        var texture = _texture(sprite);
        if (loader.texture != texture) loader.texture = texture;
    }

    internal static (string Name, int ArtIndex) Presentation(EngineerDefinition definition) => definition.Id switch
    {
        StarterEngineerId => ("鼠工程师", 7),
        "Bababoyi" => ("巴巴博伊", 1),
        "Broom cat" => ("扫帚猫", 3),
        "Kende" => ("肯德", 5),
        "Omniscient" => ("全知者", 10),
        _ => (string.IsNullOrEmpty(definition.DisplayName) ? definition.Id : definition.DisplayName, 0)
    };
}
