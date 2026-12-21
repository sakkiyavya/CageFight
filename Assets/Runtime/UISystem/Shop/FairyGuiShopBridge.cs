using System;
using System.Collections.Generic;
using FairyGUI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// FairyGUI shop presenter opened explicitly through Open(); no legacy Canvas dependencies.
/// </summary>
[DefaultExecutionOrder(10000)]
public sealed partial class FairyGuiShopBridge : MonoBehaviour
{
    private const string PackagePath = "FairyGUI/Shop";
    private const string PackageName = "Shop";
    private const string MainComponentName = "Main";
    private const string ShopFontAssetName = "SourceHanSansSC-Bold SDF";
    private const string ShopRuntimeFontName = "CageFightShopFont";
    private const string ShopSansFontAlias = "Noto Sans SC Medium";
    private const string ShopSerifFontAlias = "Noto Serif SC SemiBold";
    private const int DesignWidth = 1920;
    private const int DesignHeight = 824;

    private static FairyGuiShopBridge _instance;

    private GComponent _shopView;
    private GObject _shopBackground, _shopClose;
    private float _shopCloseX, _currencyRight;
    private GComponent _shopInputSurface;
    private GComponent _shopShell;
    private FairyGuiShopMotion shopMotion;
    private Rect _lastSafeArea, _lastCapsule;
    private float _layoutExtraHeight;
    private Vector2 _lastRootSize;
    private GTextField _goldText;
    private GTextField _diamondText;
    private UserGlobalInfo _subscribedUserInfo;
    private UserGlobalInfoPersistence _shopUserPersistence;
    private float _nextSceneScanTime;
    private bool _shopVisible;
    private bool _packageLoadFailed;
    private static bool _fontRegistered;

    /// <summary>True while the FairyGUI shop is attached to GRoot.</summary>
    public static bool IsOpen => _instance != null && _instance._shopVisible;
    internal static GComponent TutorialShell => IsOpen ? _instance._shopShell : null;
    internal static bool CoversMenu => _instance != null && _instance._shopView?.onStage == true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _instance = null;
        _fontRegistered = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (_instance != null)
            return;

        var host = new GameObject(nameof(FairyGuiShopBridge));
        DontDestroyOnLoad(host);
        _instance = host.AddComponent<FairyGuiShopBridge>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (_instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        UnsubscribeFromUserInfo();
        CloseRecruitDialog();
        if (_giftPage != null) ShopSecondaryDialogs.CloseOwnedBy(_giftPage);

        if (_shopView != null)
        {
            shopMotion?.Reset();
            _shopView.Dispose();
            _shopView = null;
        }

        DisposeRecruitmentIcons();
        // Only our standalone wrappers belong to this view. Atlas regions belong to the package.
        foreach (var icon in _extraWeaponIcons.Values)
            if (icon.root == icon) icon.Dispose();
        _extraWeaponIcons.Clear();
        foreach (var texture in _giftTextures.Values) texture.Dispose();
        _giftTextures.Clear();
        _instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_shopVisible) HideShop();
    }

    private void Update()
    {
        if (_shopVisible && !ShopSecondaryDialogs.IsOpen && Input.GetKeyDown(KeyCode.Escape))
            HideShop();

        // Some test scenes instantiate their persistent UI after sceneLoaded.
        if (Time.unscaledTime >= _nextSceneScanTime)
        {
            _nextSceneScanTime = Time.unscaledTime + 1f;
            BindUserInfo();
            if (_shopVisible)
            {
                SyncEngineerShopList();
                RefreshRecruitment();
                if (_giftDay != DailyRecruitment.Today) RefreshGiftPacks();
            }
        }
    }

    private void LateUpdate()
    {
        if (_shopVisible)
        {
            FitShopBackground();
            PositionResponsiveContent();
        }

    }

    /// <summary>Shows the FairyGUI shop. Can also be called by future gameplay code.</summary>
    public static bool Open()
    {
        return _instance != null && _instance.ShowShop();
    }

    /// <summary>Closes the FairyGUI shop. Can also be called by future gameplay code.</summary>
    public static void Close()
    {
        if (_instance != null)
            _instance.HideShop();
    }

    private bool ShowShop()
    {
        if (!EnsureShopView())
            return false;

        bool entering = !_shopVisible;
        BindUserInfo();
        RefreshCurrencyText();
        FairyGuiMotion.Reset(_shopView);

        if (_shopView.parent == null)
            GRoot.inst.AddChild(_shopView);
        FairyGuiCameraVisibility.Refresh();

        _lastRootSize = Vector2.zero;
        _shopView.visible = true;
        _shopVisible = true;
        RefreshRecruitment();
        if (entering) shopMotion.Enter();
        FitShopBackground();
        PositionResponsiveContent();
        return true;
    }

    private void HideShop()
    {
        CloseRecruitDialog();
        if (_giftPage != null) ShopSecondaryDialogs.CloseOwnedBy(_giftPage);
        _shopVisible = false;
        if (_shopView != null&&_shopView.parent!=null)
            FairyGuiMotion.Close(_shopView,()=>{if(!_shopVisible){_shopView.RemoveFromParent();FairyGuiCameraVisibility.Refresh();}});
        else FairyGuiCameraVisibility.Refresh();
    }

    private bool EnsureShopView()
    {
        if (_shopView != null)
            return true;
        if (_packageLoadFailed)
            return false;

        try
        {
            RegisterShopFont();

            GRoot.inst.SetContentScaleFactor(
                DesignWidth,
                DesignHeight,
                UIContentScaler.ScreenMatchMode.MatchWidthOrHeight);

            // 远程 Addressables 加载：未就绪时返回 false（不要标记为失败），外层重试。
            if (!FairyGuiPackageLoader.EnsureReady(PackageName) ||
                !FairyGuiPackageLoader.EnsureReady("MenuPanels"))
                return false;

            _shopView = UIPackage.CreateObject(PackageName, MainComponentName)?.asCom;
            if (_shopView == null)
                throw new InvalidOperationException("Main component was not found in the Shop package.");

            GComponent shell = _shopView.GetChild("CommonShell")?.asCom;
            if (shell == null)
                throw new InvalidOperationException("CommonShell component was not found in Shop/Main.");

            _shopInputSurface = new GComponent { name = "ShopInputSurface", opaque = true };
            _shopView.AddChildAt(_shopInputSurface, 0);
            _shopBackground = shell.GetChild("Background");
            _shopShell = shell;
            shell.SetXY(0, 0);
            ClearOversizedFontOutlines(_shopView);

            GObject closeButton = shell.GetChild("Close");
            if (closeButton == null)
                throw new InvalidOperationException("Close button was not found in Shop/CommonShell.");

            _shopClose = closeButton;
            _shopClose.y = 0;
            _shopCloseX = DesignWidth - closeButton.width - 22;
            var title = shell.GetChild("TitleSign");
            title.x = -24;
            title.SetScale(.88f, .88f);
            var currency = shell.GetChild("CurrencySecondary");
            _currencyRight = currency.x + currency.width;
            closeButton.onClick.Add(HideShop);
            // The bar's opaque frame is at source Y=173..493 of 572 pixels;
            // align to that visible frame rather than the transparent image box.
            _goldText = CreateCurrencyText(shell, "GoldAmount", 816, 43);
            _diamondText = CreateCurrencyText(shell, "DiamondAmount", 1120, 43);
            shell.GetController("CategoryTabs")?.onChanged.Add(RefreshCurrencyText);
            BindEngineerShop();
            BindEngineerWeaponShop();
            BindSpellPage();
            BindRecruitment();
            BindCatChest("WoodChestOffer", false);
            BindCatChest("CrystalChestOffer", true);
            BindGiftPacks();
            for (int i = 1; i <= 4; i++)
            {
                var tab = shell.GetChild("Category" + i);
                tab.x = 36;
                tab.SetScale(1.16f, 1.16f);
                FairyGuiViewport.PadButton(tab, 8, 9);
            }
            FairyGuiViewport.PadButton(shell.GetChild("AddPrimary"), 13, 13);
            FairyGuiViewport.PadButton(shell.GetChild("AddSecondary"), 13, 13);
            FairyGuiViewport.PadButton(_spellPage?.GetChild("Buy"), 10, 12);
            FairyGuiMotion.Install(_shopView);
            shopMotion = new FairyGuiShopMotion(_shopView, shell);
            return true;
        }
        catch (Exception exception)
        {
            _packageLoadFailed = true;
            Debug.LogError($"[FairyGuiShopBridge] 无法加载 FairyGUI 商店，请检查发布资源。\n{exception}", this);
            return false;
        }
    }

    private static GTextField CreateCurrencyText(GComponent parent, string name, float x, float y)
    {
        var field = new GTextField
        {
            name = name,
            autoSize = AutoSizeType.None,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Middle,
            singleLine = true,
            touchable = false
        };

        field.SetXY(x, y);
        field.SetSize(132, 42);
        TextFormat format = field.textFormat;
        format.font = ShopRuntimeFontName;
        format.size = 30;
        format.color = new Color(1f, 0.93f, 0.72f, 1f);
        format.bold = false;
        format.outline = 0;
        field.textFormat = format;
        parent.AddChild(field);
        return field;
    }

    private static void ClearOversizedFontOutlines(GComponent component)
    {
        foreach (GObject child in component.GetChildren())
        {
            if (child is GTextField text && text.stroke >= 1f)
                text.stroke = 0;
            if (child is GComponent nested)
                ClearOversizedFontOutlines(nested);
        }
    }

    private void FitShopBackground()
    {
        if (_shopBackground == null)
            return;

        var rootSize = new Vector2(GRoot.inst.width, GRoot.inst.height);
        Rect safe = FairyGuiViewport.Safe(new Rect(Vector2.zero, rootSize), out var capsule);
        safe = FairyGuiViewport.HeaderSafe(safe, ref capsule);
        if (safe.width <= 0 || safe.height <= 0 ||
            (_lastRootSize == rootSize && _lastSafeArea == safe && _lastCapsule == capsule))
            return;
        _lastRootSize = rootSize;
        _lastSafeArea = safe;
        _lastCapsule = capsule;

        float contentScale = Mathf.Min(safe.width / DesignWidth, safe.height / DesignHeight);
        // Move only the close button when the host overlaps the shop header.
        _shopClose.x = _shopCloseX;
        if (capsule.width > 0 && capsule.height > 0 &&
            capsule.yMax > safe.y + _shopClose.y * contentScale &&
            capsule.yMin < safe.y + (_shopClose.y + _shopClose.height) * contentScale)
        {
            float left = safe.center.x - DesignWidth * contentScale * .5f;
            float closeX = (capsule.xMin - left) / contentScale - _shopClose.width - 12f;
            if (closeX >= _currencyRight + 12f)
                _shopClose.x = Mathf.Min(_shopCloseX, closeX);
            else
            {
                safe = FairyGuiViewport.AvoidCapsule(safe, capsule);
                contentScale = Mathf.Min(safe.width / DesignWidth, safe.height / DesignHeight);
            }
        }
        _layoutExtraHeight = Mathf.Max(0, safe.height / contentScale - DesignHeight);
        _shopView.SetScale(contentScale, contentScale);
        _shopView.SetXY(safe.x + (safe.width - DesignWidth * contentScale) * 0.5f, safe.y);
        _shopInputSurface.SetXY(-_shopView.x / contentScale, -_shopView.y / contentScale);
        _shopInputSurface.SetSize(rootSize.x / contentScale, rootSize.y / contentScale);
        // Convert from the viewport into the actual nested parent coordinates.
        // Main/CommonShell can have an authored offset; centering only against
        // the design dimensions leaves that offset as a visible screen-edge gap.
        float cover = Mathf.Max((rootSize.x + 4f) / DesignWidth, (rootSize.y + 4f) / DesignHeight);
        float width = DesignWidth * cover;
        float height = DesignHeight * cover;
        Vector2 globalOrigin = GRoot.inst.LocalToGlobal(new Vector2(
            (rootSize.x - width) * 0.5f, (rootSize.y - height) * 0.5f));
        Vector2 localOrigin = _shopBackground.parent.GlobalToLocal(globalOrigin);
        _shopBackground.SetSize(width / contentScale, height / contentScale);
        _shopBackground.SetXY(localOrigin.x, localOrigin.y);
        LayoutHomeShelf();
    }

    // The gift list is scrollable. Increase the viewport itself on taller screens
    // so the player sees another row instead of larger clipped cards.
    private void LayoutHomeShelf()
    {
        var tabs = _shopShell.GetChild("HomeTabBar").asCom;
        const float shelfWidth = 1510, shelfLeft = 360, tabOrigin = 556;
        float top = 124 + _layoutExtraHeight * .16f;
        tabs.y = top;
        float tabScale = Mathf.Min(1.34f, 1.27f + _layoutExtraHeight / 1600);
        float tabX = 550 - tabOrigin;
        foreach (string name in new[] { "bundleTab", "engineerTab", "weaponTab" })
        {
            var tab = tabs.GetChild(name);
            tab.SetScale(tabScale, tabScale);
            tab.SetXY(tabX, 0);
            tabX += 318 * tabScale;
            FairyGuiViewport.PadButton(tab, 5, 6);
        }

        float shelfTop = 54 * tabScale + 10;
        float space = DesignHeight + _layoutExtraHeight - top - shelfTop - 26;
        float scale = shelfWidth / 1420;
        float height = Mathf.Min(960, space / scale);
        var frame = tabs.GetChild("BundleScrollFrame").asCom;
        frame.SetXY(shelfLeft - tabOrigin, shelfTop);
        frame.SetScale(scale, scale);
        frame.height = height;
        frame.GetChild("Back").height = frame.GetChild("Binding").height = height;
        frame.GetChild("Leather").height = height - 10;
        var list = tabs.GetChild("BundlePage");
        list.SetXY(frame.x + 17 * scale, frame.y + 14 * scale);
        list.SetScale(scale, scale);
        list.height = height - 28;

        foreach (string name in new[] { "EngineerShopPage", "EngineerWeaponShopPage" })
        {
            var page = tabs.GetChild(name);
            float k = Mathf.Min(shelfWidth / page.width, space / page.height);
            page.SetScale(k, k);
            page.SetXY(shelfLeft - tabOrigin + (shelfWidth - page.width * k) * .5f,
                shelfTop + Mathf.Min(44, (space - page.height * k) * .5f));
        }
    }

    private void PositionResponsiveContent()
    {
        if (_shopShell == null)
            return;

        float height = DesignHeight + _layoutExtraHeight;
        GObject counter = _shopShell.GetChild("Counter");
        if (counter != null)
            counter.y = 322 + _layoutExtraHeight + (shopMotion?.CounterOffset ?? 0);

        float gap = Mathf.Min(137, 108 + _layoutExtraHeight * .08f);
        for (int i = 0; i < 4; i++)
        {
            GObject category = _shopShell.GetChild("Category" + (i + 1));
            if (category != null)
                category.y = 202 + _layoutExtraHeight * .32f + i * gap;
        }

        shopMotion?.PositionMarker();
        // Fit the occupied artwork, leaving the header and the navigation rail
        // outside each shelf. Card and chest animations keep their local space.
        GComponent recruit = _shopShell.GetChild("RecruitPage")?.asCom;
        FitMerchandise(recruit, 1230, 137, 594, 1.27f, height);
        FitMerchandise(_shopShell.GetChild("ChestPage"), 1165, 135, 530, 1.29f, height);
        FitMerchandise(_spellPage, 1202, 135, 510, 1.24f, height);
        GObject sign = recruit?.GetChild("RecruitInfoSign");
        if (sign != null)
            sign.SetXY((176 - recruit.x) / recruit.scaleX - sign.width * .5f,
                (height - 20 - recruit.y) / recruit.scaleY - sign.height);
    }

    private static void FitMerchandise(GObject page, float centerX, float top, float artHeight, float maxScale, float height)
    {
        if (page == null) return;
        float scale = Mathf.Min(maxScale, (height - 190) / artHeight);
        float y = 162 + (height - 190 - artHeight * scale) * .5f;
        page.SetScale(scale, scale);
        page.SetXY(1118 - centerX * scale + page.pivotX * page.width * (scale - 1),
            y - top * scale + page.pivotY * page.height * (scale - 1));
    }

    internal static void RegisterShopFont()
    {
        if (_fontRegistered)
            return;

        TMP_FontAsset[] fontAssets = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        TMP_FontAsset shopFontAsset = FairyGuiMenuServices.Ensure().Data?.fontAsset;
        for (int i = 0; i < fontAssets.Length; i++)
        {
            if (shopFontAsset != null) break;
            if (fontAssets[i] != null && fontAssets[i].name == ShopFontAssetName)
            {
                shopFontAsset = fontAssets[i];
                break;
            }
        }

        if (shopFontAsset == null)
            throw new InvalidOperationException($"未找到字体资源：{ShopFontAssetName}");

        var shopFont = new TMPFont
        {
            name = ShopRuntimeFontName,
            fontAsset = shopFontAsset,
            fontWeight = FontWeight.Bold
        };

        FontManager.RegisterFont(shopFont, ShopSansFontAlias);
        FontManager.RegisterFont(shopFont, ShopSerifFontAlias);
        UIConfig.defaultFont = ShopRuntimeFontName;
        _fontRegistered = true;
    }

    private void BindUserInfo()
    {
        UserGlobalInfo current = UserGlobalInfo.Instance;
        if (_subscribedUserInfo == current)
            return;

        UnsubscribeFromUserInfo();
        _subscribedUserInfo = current;
        if (_subscribedUserInfo != null)
        {
            _subscribedUserInfo.Changed += RefreshCurrencyText;
            _shopUserPersistence = current.GetComponent<UserGlobalInfoPersistence>();
            if (_shopUserPersistence != null) _shopUserPersistence.Loaded += RefreshCurrencyText;
        }

        RefreshCurrencyText();
    }

    private void UnsubscribeFromUserInfo()
    {
        if (_subscribedUserInfo != null)
            _subscribedUserInfo.Changed -= RefreshCurrencyText;
        if (_shopUserPersistence != null) _shopUserPersistence.Loaded -= RefreshCurrencyText;
        _shopUserPersistence = null;
        _subscribedUserInfo = null;
    }

    private void RefreshCurrencyText()
    {
        bool chestPage = _shopShell?.GetController("CategoryTabs")?.selectedIndex == 2;
        var info = _subscribedUserInfo;
        int primary = (chestPage ? info?.BrassKeyCount : info?.GoldBarCount) ?? 0;
        int secondary = (chestPage ? info?.CrystalKeyCount : info?.DiamondCount) ?? 0;
        if (_goldText != null) _goldText.text = primary.ToString();
        if (_diamondText != null) _diamondText.text = secondary.ToString();
        // Key acquisition is not wired yet; do not advertise a gold/diamond top-up here.
        var addPrimary = _shopShell?.GetChild("AddPrimary");
        var addSecondary = _shopShell?.GetChild("AddSecondary");
        if (addPrimary != null) addPrimary.visible = !chestPage;
        if (addSecondary != null) addSecondary.visible = !chestPage;
        RefreshEngineerShop();
        RefreshEngineerWeaponShop();
        if (_shopShell?.GetController("CategoryTabs")?.selectedIndex == SpellCategoryIndex) RefreshSpellDetail();
        RefreshGiftPacks();
    }

    private GComponent _engineerShop, _engineerList;
    private GButton _engineerUnlock, _selectedEngineerButton;
    private GTextField _engineerPrice, _engineerScrollHint;
    private GObject _engineerCurrency;
    private EngineerDefinition _previewEngineer;
    private IReadOnlyList<EngineerDefinition> _engineerDefinitions;
    private int _engineerCount;

    private void BindEngineerShop()
    {
        var tabs = _shopShell?.GetChild("HomeTabBar")?.asCom;
        _engineerShop = tabs?.GetChild("EngineerShopPage")?.asCom;
        if (_engineerShop == null) return;

        // Use the shop's published vertical touch-scroll catalog with engineer rows.
        _engineerList = UIPackage.CreateObject(PackageName, "EngineerWeaponCatalog").asCom;
        _engineerList.RemoveChildren(0, -1, true);
        _engineerList.name = "EngineerCatalog";
        var first = _engineerShop.GetChild("Engineer0");
        var pages = _engineerShop.GetController("Engineers");
        var last = _engineerShop.GetChild("Engineer" + (pages.pageCount - 1));
        float bottom = last.y + last.height;
        _engineerList.SetXY(first.x, first.y);
        _engineerList.SetSize(first.width, bottom - first.y);
        _engineerShop.AddChild(_engineerList);

        // Keep the first detail layout as the preview for whichever engineer is selected.
        pages.selectedIndex = 0;
        for (int i = 0; i < pages.pageCount; i++)
        {
            _engineerShop.GetChild("Engineer" + i).visible = false;
            _engineerShop.GetChild("Portrait" + i).visible = false;
            _engineerShop.GetChild("EngineerLabel" + i).visible = false;
        }
        var hint = tabs.GetChild("EngineerWeaponShopPage")?.asCom?.GetChild("ScrollHint")?.asTextField;
        if (hint != null)
        {
            _engineerScrollHint = AddShopLabel(_engineerShop, hint, hint.text);
            _engineerScrollHint.SetSize(first.width, hint.height);
            _engineerScrollHint.SetXY(first.x, bottom - hint.height);
            _engineerScrollHint.visible = false;
        }

        _engineerUnlock = _engineerShop.GetChild("UnlockEngineer").asButton;
        _engineerPrice = _engineerShop.GetChild("Price").asTextField;
        _engineerCurrency = _engineerShop.GetChild("PriceIcon");
        _engineerUnlock.onClick.Add(ConfirmEngineerPurchase);
        SyncEngineerShopList();
        RefreshEngineerShop();
    }

    private void SyncEngineerShopList()
    {
        var resources = ResourceManager.Instance;
        if (_engineerList == null || !resources) return;
        var definitions = resources.EngineerDefinitions;
        if (ReferenceEquals(definitions, _engineerDefinitions) && definitions.Count == _engineerCount) return;
        _engineerDefinitions = definitions;
        _engineerCount = definitions.Count;
        string selectedId = _previewEngineer ? _previewEngineer.Id : null;
        _selectedEngineerButton = null;
        _previewEngineer = null;
        _engineerList.RemoveChildren(0, -1, true);

        var first = _engineerShop.GetChild("Engineer0");
        var portrait = _engineerShop.GetChild("Portrait0");
        var label = _engineerShop.GetChild("EngineerLabel0").asTextField;
        float step = _engineerShop.GetChild("Engineer1").y - first.y;
        GButton selection = null;
        foreach (var definition in definitions)
        {
            if (!definition || string.IsNullOrWhiteSpace(definition.Id) ||
                ShopGiftPackCatalog.GiftSource(ShopProductKind.Engineer, definition.Id) != null) continue;
            var row = UIPackage.CreateObject(PackageName, "EngineerShopChoice").asButton;
            row.name = definition.Id;
            row.data = definition;
            row.y = _engineerList.numChildren * step;
            _engineerList.AddChild(row);
            var (name, artIndex) = FairyGuiEngineerRoster.Presentation(definition);
            var icon = AddShopArt(row, portrait.x - first.x, portrait.y - first.y, portrait.width, portrait.height);
            icon.name = "Portrait";
            BindEngineerArt(icon, definition, artIndex, true);
            AddShopLabel(row, label, name).SetXY(label.x - first.x, label.y - first.y);
            row.onClick.Add(() => SelectShopEngineer(row));
            if (selection == null || definition.Id == selectedId) selection = row;
        }
        if (_engineerScrollHint != null)
        {
            float fullHeight = _engineerScrollHint.y + _engineerScrollHint.height - first.y;
            float contentHeight = (_engineerList.numChildren - 1) * step + first.height;
            _engineerScrollHint.visible = contentHeight > fullHeight;
            _engineerList.height = fullHeight - (_engineerScrollHint.visible ? _engineerScrollHint.height : 0);
        }
        _engineerList.EnsureBoundsCorrect();
        if (selection != null)
        {
            SelectShopEngineer(selection);
            _engineerList.scrollPane.ScrollToView(selection);
        }
        else RefreshEngineerShop();
    }

    private void SelectShopEngineer(GButton row)
    {
        if (_selectedEngineerButton != null) _selectedEngineerButton.selected = false;
        _selectedEngineerButton = row;
        row.selected = true;
        _previewEngineer = (EngineerDefinition)row.data;
        var (name, artIndex) = FairyGuiEngineerRoster.Presentation(_previewEngineer);
        _engineerShop.GetChild("Name0").text = name;
        _engineerShop.GetChild("Role0").text = "工程师特点";
        var ability = _engineerShop.GetChild("Ability0").asTextField;
        ability.autoSize = AutoSizeType.Shrink;
        string description = FairyGuiMenuServices.Ensure().Data?.bookCatalog?.GetEngineerDescription(_previewEngineer.Id);
        if (string.IsNullOrWhiteSpace(description) &&
            ResourceManager.Instance.TryGetSpell(_previewEngineer.InnateSpellId, out var spell))
            description = spell.Description;
        ability.text = description ?? string.Empty;
        BindEngineerArt(_engineerShop.GetChild("Character0").asLoader, _previewEngineer, artIndex, false);
        RefreshEngineerShop();
    }

    private void BindEngineerArt(GLoader loader, EngineerDefinition definition, int artIndex, bool portrait)
    {
        if (artIndex > 0)
        {
            loader.data = null;
            loader.url = FairyGuiEngineerRoster.ArtPrefix + (portrait ? artIndex + 1 : artIndex).ToString("D3");
            return;
        }
        string key = portrait ? definition.PortraitFrameKey : definition.IconKey;
        if (string.IsNullOrEmpty(key)) key = portrait ? definition.IconKey : definition.PortraitFrameKey;
        loader.data = key;
        var resources = ResourceManager.Instance;
        loader.texture = ShopSpriteTexture(resources.GetSprite(key));
        if (!string.IsNullOrEmpty(key)) StartCoroutine(LoadEngineerArt(resources, loader, key));
    }

    private System.Collections.IEnumerator LoadEngineerArt(ResourceManager resources, GLoader loader, string key)
    {
        yield return resources.LoadPresentationSprite(key);
        // A late download must not overwrite a more recent selection.
        if (resources && !loader.isDisposed && Equals(loader.data, key))
            loader.texture = ShopSpriteTexture(resources.GetSprite(key));
    }

    private static bool EngineerIsAvailable(UserGlobalInfo user, string engineerId)
    {
        return string.Equals(engineerId, UserGlobalInfo.StarterEngineerId, StringComparison.Ordinal) ||
            (user != null && user.CanSelectEngineer(engineerId));
    }

    private bool TryGetEngineerOffer(out ShopProductDefinition product)
    {
        product = null;
        return _previewEngineer && ShopGiftPackCatalog.GiftSource(ShopProductKind.Engineer, _previewEngineer.Id) == null &&
            ShopProductCatalog.TryGetProduct("engineer/" + _previewEngineer.Id, out product);
    }

    private void RefreshEngineerShop()
    {
        if (_engineerUnlock == null) return;

        bool hasSelection = _previewEngineer != null;
        _engineerShop.GetChild("Character0").visible = hasSelection;
        _engineerShop.GetChild("Name0").visible = hasSelection;
        _engineerShop.GetChild("Role0").visible = hasSelection;
        _engineerShop.GetChild("Ability0").visible = hasSelection;
        _engineerUnlock.visible = hasSelection;
        var user = UserGlobalInfo.Instance;
        bool listed = TryGetEngineerOffer(out var product);
        bool available = _previewEngineer && EngineerIsAvailable(user, _previewEngineer.Id);
        bool forSale = listed && !available;
        _engineerUnlock.title = _previewEngineer && _previewEngineer.Id == UserGlobalInfo.StarterEngineerId
            ? "初始角色" : available ? "已拥有" : listed ? "解锁工程师" : "暂未上架";
        _engineerUnlock.touchable = forSale && user != null;
        _engineerUnlock.grayed = !_engineerUnlock.touchable;
        if (_engineerPrice != null)
        {
            _engineerPrice.visible = forSale;
            _engineerPrice.text = forSale ? product.diamondPrice.ToString("N0") : string.Empty;
        }
        if (_engineerCurrency != null) _engineerCurrency.visible = forSale;
    }

    private void ConfirmEngineerPurchase()
    {
        var user = UserGlobalInfo.Instance;
        if (user == null || !TryGetEngineerOffer(out var product) ||
            EngineerIsAvailable(user, product.contentId)) return;

        string title = _engineerShop.GetChild("Name0").text;
        var portrait = _selectedEngineerButton.GetChild("Portrait").asLoader.texture;
        bool affordable = user.DiamondCount >= product.diamondPrice;
        ShopSecondaryDialogs.Confirm(this, affordable ? "解锁工程师" : "钻石不足", title, () =>
        {
            if (!_shopVisible || UserGlobalInfo.Instance != user) return;
            if (ShopPurchaseService.TryPurchase(product.productId))
                ShopSecondaryDialogs.ItemReward(title, portrait);
            RefreshEngineerShop();
        }, ShopSecondaryDialogs.Diamond, product.diamondPrice, affordable, portrait, purchase: true);
    }

    private Controller _weaponCatalogSelection;
    private Controller _weaponPreviewSelection;
    private GTextField _weaponShopStatus;
    private GComponent _weaponPrice;
    private GTextField _weaponPriceAmount;
    private GButton _equipWeaponButton;
    private readonly Dictionary<int, NTexture> _extraWeaponIcons = new Dictionary<int, NTexture>();
    private GComponent _extraWeaponPreview;
    private GLoader _extraWeaponArt;
    private GTextField _extraWeaponName, _extraWeaponDescription;

    private void BindEngineerWeaponShop()
    {
        var tabs = _shopShell?.GetChild("HomeTabBar")?.asCom;
        var page = tabs?.GetChild("EngineerWeaponShopPage")?.asCom;
        if (page == null) return;

        var catalog = page.GetChild("Catalog")?.asCom;
        _weaponCatalogSelection = catalog?.GetController("Weapons");
        _weaponPreviewSelection = page.GetController("PreviewWeapon");
        _weaponShopStatus = page.GetChild("EquipmentStatus")?.asTextField;
        _equipWeaponButton = page.GetChild("EquipWeapon")?.asButton;
        if (_equipWeaponButton != null) BindWeaponPrice(page);
        AddExtraWeaponsToShop(page, catalog);
        _weaponCatalogSelection?.onChanged.Add(RefreshEngineerWeaponShop);
        _equipWeaponButton?.onClick.Add(EquipShopWeapon);
        RefreshEngineerWeaponShop();
    }

    private void BindWeaponPrice(GComponent page)
    {
        _weaponPrice = new GComponent { name = "WeaponPrice", touchable = false };
        _weaponPrice.SetSize(212, 90);
        _weaponPrice.SetXY(_equipWeaponButton.x + (_equipWeaponButton.width - _weaponPrice.width) * .5f,
            _equipWeaponButton.y - 94);
        page.AddChild(_weaponPrice);
        _weaponPrice.AddChild(new GImage
        {
            name = "PricePlate", texture = UIPackage.GetItemAssetByURL("ui://cgshop01cmbar") as NTexture,
            size = _weaponPrice.size, touchable = false
        });
        AddShopArt(_weaponPrice, 48, 31, 46, 42).url = ShopSecondaryDialogs.Diamond;
        _weaponPriceAmount = new GTextField
        {
            name = "Amount", textFormat = new TextFormat { font = ShopSansFontAlias, size = 34 },
            verticalAlign = VertAlignType.Middle, autoSize = AutoSizeType.Shrink,
            singleLine = true, touchable = false
        };
        _weaponPriceAmount.SetSize(92, 50);
        _weaponPriceAmount.SetXY(104, 27);
        _weaponPrice.AddChild(_weaponPriceAmount);
    }

    private int SelectedShopWeaponIndex => Array.IndexOf(
        EngineerWeaponEquipment.Names, _weaponCatalogSelection?.selectedPage);

    private void RefreshEngineerWeaponShop()
    {
        if (_weaponCatalogSelection == null || _equipWeaponButton == null) return;

        if (_weaponPreviewSelection != null)
            _weaponPreviewSelection.selectedPage = _weaponCatalogSelection.selectedPage;
        var user = UserGlobalInfo.Instance;
        int equipmentIndex = SelectedShopWeaponIndex;
        if (_extraWeaponPreview != null)
        {
            _extraWeaponPreview.visible = _extraWeaponIcons.TryGetValue(equipmentIndex, out var icon);
            if (icon != null)
            {
                _extraWeaponArt.texture = icon;
                if (_extraWeaponName != null) _extraWeaponName.text = EngineerWeaponEquipment.Names[equipmentIndex];
                if (_extraWeaponDescription != null) _extraWeaponDescription.text = EngineerWeaponEquipment.Description(equipmentIndex);
            }
        }
        bool canEquip = user != null && user.OwnsEngineerWeapon(equipmentIndex);
        bool equipped = canEquip && user.EquippedEngineerWeaponIndex == equipmentIndex;
        int price = EngineerWeaponEquipment.UnlockDiamondPrice(equipmentIndex);
        bool forSale = user != null && !canEquip && price > 0 && ShopGiftPackCatalog.WeaponGiftSource(equipmentIndex) == null;
        _weaponPrice.visible = forSale;
        if (forSale)
        {
            _weaponPriceAmount.text = price.ToString("N0");
            _weaponPriceAmount.color = user.DiamondCount >= price
                ? new Color32(255, 239, 193, 255) : new Color32(255, 128, 101, 255);
        }
        if (_weaponShopStatus != null)
        {
            _weaponShopStatus.visible = !forSale;
            _weaponShopStatus.text = equipped ? "当前使用中" : canEquip ? "已拥有 · 可装备" : "暂不可装备";
        }
        _equipWeaponButton.title = equipped ? "已装备" : forSale ? "解锁武器" : "装备武器";
        _equipWeaponButton.touchable = (canEquip || forSale) && !equipped;
        _equipWeaponButton.grayed = !_equipWeaponButton.touchable;

    }

    private void AddExtraWeaponsToShop(GComponent page, GComponent catalog)
    {
        if (_weaponCatalogSelection == null || _weaponPreviewSelection == null) return;
        var first = catalog.GetChild("Weapon8");
        var otherColumn = catalog.GetChild("Weapon9");
        var nextRow = catalog.GetChild("Weapon3");
        if (first == null || otherColumn == null || nextRow == null) return;
        float rowHeight = nextRow.y - first.y;
        foreach (int index in EngineerWeaponEquipment.SelectableIndices)
        {
            if (EngineerWeaponEquipment.UnlockDiamondPrice(index) <= 0 || ShopGiftPackCatalog.WeaponGiftSource(index) != null) continue;
            string name = EngineerWeaponEquipment.Names[index];
            if (_weaponCatalogSelection.HasPage(name)) continue;
            // The shop atlas has complete docked poses. The wrench uses the original magnet slot.
            int slotId = index == EngineerWeaponEquipment.WrenchIndex ? 0 : index;
            var icon = UIPackage.GetItemAssetByURL("ui://cgshop01engweapon" + slotId) as NTexture;
            var art = icon == null ? EngineerWeaponPreview.Current.PreviewTexture(index) : null;
            if (icon == null && !art) continue;
            var button = UIPackage.CreateObject(PackageName, "EngineerWeaponShopChoice")?.asButton;
            if (button == null) break;

            int slot = _weaponCatalogSelection.pageCount;
            _weaponCatalogSelection.AddPage(name);
            _weaponPreviewSelection.AddPage(name);
            button.name = "Weapon" + index;
            button.SetXY(slot % 2 == 0 ? first.x : otherColumn.x, first.y + slot / 2 * rowHeight);
            button.relatedController = _weaponCatalogSelection;
            button.relatedPageId = _weaponCatalogSelection.GetPageIdByName(name);
            catalog.AddChild(button);
            if (icon == null)
            {
                icon = new NTexture(art);
                icon.destroyMethod = DestroyMethod.None;
            }
            _extraWeaponIcons.Add(index, icon);
            var artLoader = AddShopArt(catalog, button.x + 25f, button.y + 7f, 118f, 66f);
            artLoader.name = "Art" + index;
            artLoader.texture = icon;
            var label = AddShopLabel(catalog, catalog.GetChild("Label9")?.asTextField, name);
            if (label != null)
            {
                label.name = "Label" + index;
                label.SetXY(button.x + 5f, button.y + 75f);
            }
        }
        // 包内预置按钮不会经过上面的动态添加逻辑。模板用完后再移除，保留其余格子的图标偏移。
        FilterWeaponCatalog(catalog, first.x, otherColumn.x, first.y, rowHeight);
        catalog.EnsureBoundsCorrect();
        if (_extraWeaponIcons.Count == 0) return;
        _extraWeaponPreview = new GComponent { name = "ExtraWeaponPreview", touchable = false };
        page.AddChild(_extraWeaponPreview);
        _extraWeaponArt = AddShopArt(_extraWeaponPreview, 401f, 28f, 390f, 372f);
        _extraWeaponName = AddShopLabel(_extraWeaponPreview, page.GetChild("Name9")?.asTextField, "");
        AddShopLabel(_extraWeaponPreview, page.GetChild("Type9")?.asTextField, "通用武器");
        _extraWeaponDescription = AddShopLabel(_extraWeaponPreview, page.GetChild("Description9")?.asTextField, "");
    }

    private void FilterWeaponCatalog(GComponent catalog, float left, float right, float top, float rowHeight)
    {
        for (int slot = _weaponCatalogSelection.pageCount - 1; slot >= 0; slot--)
        {
            string name = _weaponCatalogSelection.GetPageName(slot);
            int index = Array.IndexOf(EngineerWeaponEquipment.Names, name);
            if (ShopGiftPackCatalog.WeaponGiftSource(index) == null) continue;
            catalog.GetChild("Weapon" + index)?.Dispose();
            catalog.GetChild("Art" + index)?.Dispose();
            catalog.GetChild("Label" + index)?.Dispose();
            _weaponCatalogSelection.RemovePageAt(slot);
            _weaponPreviewSelection.RemovePage(name);
        }

        for (int slot = 0; slot < _weaponCatalogSelection.pageCount; slot++)
        {
            int index = Array.IndexOf(EngineerWeaponEquipment.Names, _weaponCatalogSelection.GetPageName(slot));
            var button = catalog.GetChild("Weapon" + index);
            if (button == null) continue;
            float x = slot % 2 == 0 ? left : right;
            float y = top + slot / 2 * rowHeight;
            var art = catalog.GetChild("Art" + index);
            var label = catalog.GetChild("Label" + index);
            if (art != null) art.SetXY(x + (art.x - button.x), y + (art.y - button.y));
            if (label != null) label.SetXY(x + (label.x - button.x), y + (label.y - button.y));
            button.SetXY(x, y);
        }
    }

    private static GLoader AddShopArt(GComponent parent, float x, float y, float width, float height)
    {
        var loader = new GLoader
        {
            fill = FillType.Scale, align = AlignType.Center,
            verticalAlign = VertAlignType.Middle, touchable = false
        };
        loader.SetXY(x, y);
        loader.SetSize(width, height);
        parent.AddChild(loader);
        return loader;
    }

    private static GTextField AddShopLabel(GComponent parent, GTextField template, string label)
    {
        if (template == null) return null;
        var text = new GTextField
        {
            autoSize = AutoSizeType.None, align = template.align, verticalAlign = template.verticalAlign,
            textFormat = template.textFormat, text = label, touchable = false
        };
        text.SetSize(template.width, template.height);
        text.SetXY(template.x, template.y);
        parent.AddChild(text);
        return text;
    }

    private void EquipShopWeapon()
    {
        var user = UserGlobalInfo.Instance;
        int index = SelectedShopWeaponIndex;
        if (!_shopVisible || user == null || (_shopUserPersistence != null && !_shopUserPersistence.IsLoaded)) return;
        if (user.OwnsEngineerWeapon(index))
        {
            user.SetEngineerWeapon(index);
            return;
        }
        int price = EngineerWeaponEquipment.UnlockDiamondPrice(index);
        if (price <= 0 || ShopGiftPackCatalog.WeaponGiftSource(index) != null) return;
        string name = EngineerWeaponEquipment.Names[index];
        if (!_extraWeaponIcons.TryGetValue(index, out var art))
            art = UIPackage.GetItemAssetByURL("ui://cgshop01engweapon" + index) as NTexture;
        bool affordable = user.DiamondCount >= price;
        ShopSecondaryDialogs.Confirm(this, affordable ? "解锁武器" : "钻石不足", name, () =>
        {
            if (!_shopVisible || UserGlobalInfo.Instance != user || SelectedShopWeaponIndex != index) return;
            if (user.TryPurchaseEngineerWeapon(index, price))
                ShopSecondaryDialogs.ItemReward(name, art);
            RefreshEngineerWeaponShop();
        }, ShopSecondaryDialogs.Diamond, price, affordable, art, purchase: true);
    }

    internal static bool OpenEngineerOffer(string id)
    {
        if (ShopGiftPackCatalog.GiftSource(ShopProductKind.Engineer, id) != null ||
            !ShopProductCatalog.TryGetProduct("engineer/" + id, out _) || !Open()) return false;
        var shop = _instance;
        shop.SyncEngineerShopList();
        var row = shop._engineerList?.GetChild(id)?.asButton;
        if (row == null) return false;

        var home = shop._shopShell.GetChild("HomeTabBar").asCom;
        shop._shopShell.GetController("CategoryTabs").selectedIndex = 0;
        home.GetController("HomeTabs").selectedPage = "工程师";
        shop.SelectShopEngineer(row);
        shop._engineerList.scrollPane?.ScrollToView(row);
        return true;
    }

    internal static bool OpenWeaponOffer(int index)
    {
        if (EngineerWeaponEquipment.UnlockDiamondPrice(index) <= 0 ||
            ShopGiftPackCatalog.WeaponGiftSource(index) != null || !Open()) return false;
        var shop = _instance;
        string name = EngineerWeaponEquipment.Names[index];
        if (shop._weaponCatalogSelection?.HasPage(name) != true) return false;

        var home = shop._shopShell.GetChild("HomeTabBar").asCom;
        shop._shopShell.GetController("CategoryTabs").selectedIndex = 0;
        home.GetController("HomeTabs").selectedIndex = 2;
        shop._weaponCatalogSelection.selectedPage = name;
        var catalog = home.GetChild("EngineerWeaponShopPage")?.asCom?.GetChild("Catalog")?.asCom;
        var row = catalog?.GetChild("Weapon" + index);
        if (row != null) catalog.scrollPane?.ScrollToView(row);
        shop.RefreshEngineerWeaponShop();
        return true;
    }


    #region 法术页

    private const int SpellSlotsPerPage = 3;
    private const int SpellCategoryIndex = 3;

    private GComponent _spellPage;
    private string _spellBuyTitle;
    private readonly List<SpellDefinition> _spellList = new List<SpellDefinition>();
    private readonly Dictionary<Sprite, NTexture> _spellTextures = new Dictionary<Sprite, NTexture>();
    private int _spellPageIndex;

    /// <summary>
    /// 法术页：左侧头像框展示法术头像、框上展示名称，右侧花纹框展示详细文本，底部左右翻页。
    /// 永久解锁的钻石价格和局内金币消耗分开展示。
    /// </summary>
    private void BindSpellPage()
    {
        _spellPage = _shopShell.GetChild("SpellPage")?.asCom;
        if (_spellPage == null)
            return;

        Controller tabs = _shopShell.GetController("CategoryTabs");
        if (tabs != null)
            tabs.onChanged.Add(RefreshSpellSlotsIfVisible);

        // Published shop packages may still contain the old arrow controls.
        foreach (string name in new[] { "SpellPagePrev", "SpellPageNext", "SpellPagePrevLabel", "SpellPageNextLabel" })
            _spellPage.GetChild(name)?.Dispose();
        BindBookSwipe();

        Controller selection = _spellPage.GetController("SpellSelection");
        if (selection != null)
            selection.onChanged.Add(RefreshSpellDetail);

        for (int i = 0; i < SpellSlotsPerPage; i++)
        {
            // Older packages contain a second selection frame on the page itself.
            // Let the radio button own the highlight so page resets and clicks agree.
            _spellPage.GetChild("SelectedSlot" + (i + 1))?.Dispose();
            GButton button = _spellPage.GetChild("SpellSlot" + (i + 1))?.asButton;
            if (button == null || selection == null) continue;
            button.mode = ButtonMode.Radio;
            button.relatedController = selection;
            button.relatedPageId = selection.GetPageId(i);
            button.selected = selection.selectedIndex == i;
        }

        if (_spellPage.GetChild("Buy") is GButton buy)
        {
            _spellBuyTitle = buy.title;
            buy.onClick.Add(ConfirmSpellPurchase);
        }
        if (_spellPage.GetChild("SpellPageIndex") is GTextField pageIndex)
            pageIndex.SetXY(970, 520);
        ConfigureSpellSizing();
        RefreshSpellSlots();
    }

    /// <summary>
    /// 名称与详情文案长度不可控：统一让文字在超出时自动缩小字号。
    /// 头像等比铺满金框内圈，并在 loader 本身裁切，兼容新旧包的头像层级。
    /// </summary>
    private void ConfigureSpellSizing()
    {
        if (_spellPage == null)
            return;

        for (int i = 0; i < SpellSlotsPerPage; i++)
        {
            GComponent slot = _spellPage.GetChild("SpellSlot" + (i + 1))?.asCom;
            if (slot == null)
                continue;
            GLoader icon = SpellIconLoader(slot);
            if (icon != null)
            {
                // 金边头像框.png 的透明留白也包含在控件尺寸里；可见内圈仅占
                // 原图约 x=21%..80%、y=21%..79%，不能把整个控件当作内圈。
                GObject frame = slot.GetChild("IconFrame");
                GObject host = slot.GetChild("SpellIcon");
                if (frame != null && host != null)
                {
                    float innerWidth = frame.width * 0.586f;
                    float innerHeight = frame.height * 0.574f;
                    // Leave room for the frame's bevel, including for square icons.
                    float inset = Mathf.Min(innerWidth, innerHeight) * 0.065f;
                    host.SetXY(frame.x + frame.width * 0.212f + inset,
                        frame.y + frame.height * 0.214f + inset);
                    host.SetSize(innerWidth - 2f * inset, innerHeight - 2f * inset);
                    if (host != icon)
                    {
                        icon.SetXY(0, 0);
                        icon.SetSize(host.width, host.height);
                    }
                }
                icon.autoSize = false;
                icon.align = AlignType.Center;
                icon.verticalAlign = VertAlignType.Middle;
                icon.fill = FillType.Scale;
            }
            if (slot.GetChild("SpellName") is GTextField name)
                name.autoSize = AutoSizeType.Shrink;
        }

        if (_spellPage.GetChild("SpellDetail") is GTextField detail)
        {
            // Keep the text inset from the ornaments, including in older published packages.
            detail.SetXY(1298, 229);
            detail.SetSize(330, 214);
            detail.verticalAlign = VertAlignType.Middle;
            detail.autoSize = AutoSizeType.Shrink;
        }
    }

    /// <summary>头像 loader：新包是裁切容器 SpellIconClip 里的 Icon；旧包是直接挂在槽位上的 loader。</summary>
    private static GLoader SpellIconLoader(GComponent slot)
    {
        GObject host = slot.GetChild("SpellIcon");
        if (host is GLoader loader)
            return loader;
        return host?.asCom?.GetChild("Icon") as GLoader;
    }

    private void RefreshSpellSlotsIfVisible()
    {
        Controller tabs = _shopShell?.GetController("CategoryTabs");
        if (tabs != null && tabs.selectedIndex == SpellCategoryIndex)
            RefreshSpellSlots();
    }

    private int SpellPageCount()
    {
        return Mathf.Max(1, (_spellList.Count + SpellSlotsPerPage - 1) / SpellSlotsPerPage);
    }

    private void RefreshSpellSlots()
    {
        if (_spellPage == null)
            return;

        ResourceManager resources = ResourceManager.Instance;
        _spellList.Clear();
        if (resources != null)
        {
            foreach (var spell in resources.SpellDefinitions)
                if (spell != null && ShopProductCatalog.IsSelectableSpell(spell.Id, resources))
                    _spellList.Add(spell);
        }

        _spellPageIndex = Mathf.Clamp(_spellPageIndex, 0, SpellPageCount() - 1);

        for (int i = 0; i < SpellSlotsPerPage; i++)
        {
            GComponent slot = _spellPage.GetChild("SpellSlot" + (i + 1))?.asCom;
            if (slot == null)
                continue;

            int index = _spellPageIndex * SpellSlotsPerPage + i;
            slot.visible = index < _spellList.Count;
            if (!slot.visible)
                continue;

            SpellDefinition spell = _spellList[index];
            GLoader icon = SpellIconLoader(slot);
            if (icon != null)
                icon.texture = SpellIconTexture(resources, spell.IconKey);
            if (slot.GetChild("SpellName") is GTextField name)
                name.text = spell.DisplayName;
        }

        if (_spellPage.GetChild("SpellPageIndex") is GTextField indexText)
            indexText.text = SpellPageCount() <= 1
                ? string.Empty
                : (_spellPageIndex + 1) + " / " + SpellPageCount();

        Controller selection = _spellPage.GetController("SpellSelection");
        if (selection != null && selection.selectedIndex != 0)
            selection.selectedIndex = 0;

        RefreshSpellDetail();
    }

    private void BindBookSwipe()
    {
        if (_spellPage.GetChild("SpellBook") is GImage book)
            FairyGuiBookSwipe.BindSpellBook(_spellPage, book,
                delta => _spellPageIndex + delta >= 0 && _spellPageIndex + delta < SpellPageCount(),
                delta => { _spellPageIndex += delta; RefreshSpellSlots(); });
    }

    private void RefreshSpellDetail()
    {
        if (_spellPage == null)
            return;
        if (!(_spellPage.GetChild("SpellDetail") is GTextField detail))
            return;

        var spell = SelectedShopSpell();
        detail.text = spell ? DescribeSpell(spell) : string.Empty;
        var user = UserGlobalInfo.Instance;
        bool listed = ShopProductCatalog.TryGetProduct("spell/" + (spell ? spell.Id : string.Empty), out var product);
        bool owned = spell && user && user.CanSelectSpell(spell.Id);
        bool forSale = spell && listed && !owned;
        if (_spellPage.GetChild("Price") is GTextField price)
        {
            price.visible = forSale;
            price.text = forSale ? product.diamondPrice.ToString("N0") : string.Empty;
        }
        if (_spellPage.GetChild("PriceDiamond") is GObject diamond) diamond.visible = forSale;
        if (_spellPage.GetChild("Buy") is GButton buy)
        {
            buy.visible = spell;
            buy.title = owned ? "已解锁" : forSale ? _spellBuyTitle :
                spell && UserGlobalInfo.IsFirstClearSpell(spell.Id) ? "第 1 关首胜赠送" : "暂未开放";
            var persistence = user ? user.GetComponent<UserGlobalInfoPersistence>() : null;
            buy.touchable = forSale && user && (!persistence || persistence.IsLoaded);
            buy.grayed = !buy.touchable;
        }
    }

    private SpellDefinition SelectedShopSpell()
    {
        var selection = _spellPage?.GetController("SpellSelection");
        int slot = selection != null ? Mathf.Clamp(selection.selectedIndex, 0, SpellSlotsPerPage - 1) : 0;
        int index = _spellPageIndex * SpellSlotsPerPage + slot;
        return index >= 0 && index < _spellList.Count ? _spellList[index] : null;
    }

    private void ConfirmSpellPurchase()
    {
        var user = UserGlobalInfo.Instance;
        var spell = SelectedShopSpell();
        if (!user || !spell || user.CanSelectSpell(spell.Id) ||
            !ShopProductCatalog.TryGetProduct("spell/" + spell.Id, out var product)) return;

        bool affordable = user.DiamondCount >= product.diamondPrice;
        var portrait = SpellIconTexture(ResourceManager.Instance, spell.IconKey);
        ShopSecondaryDialogs.Confirm(this, affordable ? "解锁法术" : "钻石不足", spell.DisplayName, () =>
        {
            if (!_shopVisible || UserGlobalInfo.Instance != user) return;
            if (ShopPurchaseService.TryPurchase(product.productId))
                ShopSecondaryDialogs.ItemReward(spell.DisplayName, portrait);
            RefreshSpellDetail();
        }, ShopSecondaryDialogs.Diamond, product.diamondPrice, affordable, portrait, purchase: true);
    }

    internal static bool OpenSpellOffer(string id)
    {
        if (!ShopProductCatalog.TryGetProduct("spell/" + id, out _) || !Open()) return false;
        var shop = _instance;
        if (shop._spellPage == null) return false;
        shop._shopShell.GetController("CategoryTabs").selectedIndex = SpellCategoryIndex;
        int index = shop._spellList.FindIndex(spell => spell && spell.Id == id);
        if (index < 0) return false;
        shop._spellPageIndex = index / SpellSlotsPerPage;
        shop.RefreshSpellSlots();
        shop._spellPage.GetController("SpellSelection").selectedIndex = index % SpellSlotsPerPage;
        shop.RefreshSpellDetail();
        return true;
    }

    private static string DescribeSpell(SpellDefinition spell)
    {
        var builder = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(spell.Description))
            builder.Append(spell.Description.Trim()).Append('\n').Append('\n');
        builder.Append("冷却：").Append(spell.Cooldown.ToString("0.#")).Append(" 秒\n");
        builder.Append(spell.GoldCost <= 0 ? "施放消耗：无\n" : "施放消耗：" + EngineerWeaponEquipment.PlayerSpellCost(spell.GoldCost) + " 金币\n");
        if (spell.DragAim)
            builder.Append("基础施法距离：").Append(spell.MaxDistance.ToString("0.#")).Append(" 米\n");
        return builder.ToString().TrimEnd('\n');
    }

    private NTexture SpellIconTexture(ResourceManager resources, string key)
    {
        if (resources == null || string.IsNullOrEmpty(key))
            return null;

        Sprite sprite = resources.GetSprite(key);
        if (sprite == null)
        {
            // 图标没预载时先留空，异步拉一次，下次进页面就有了。
            resources.LoadExtraResourceAsync<Sprite>(key, _ => { });
            return null;
        }

        if (!_spellTextures.TryGetValue(sprite, out NTexture cached))
        {
            cached = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            _spellTextures.Add(sprite, cached);
        }
        return cached;
    }

    #endregion

}
