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
    private static readonly float[] CategoryBaseY = { 221, 310, 401, 491 };
    private static readonly string[] ResponsivePageNames = { "RecruitPage", "ChestPage", "SpellPage" };

    private static FairyGuiShopBridge _instance;

    private GComponent _shopView;
    private GObject _shopBackground;
    private GComponent _shopInputSurface;
    private GComponent _shopShell;
    private Rect _lastSafeArea;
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
        if (_giftPage != null) ShopSecondaryDialogs.CloseOwnedBy(_giftPage);

        if (_shopView != null)
        {
            _shopView.Dispose();
            _shopView = null;
        }

        DisposeRecruitmentIcons();
        foreach (var icon in _extraWeaponIcons.Values) icon.Dispose();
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
            if (_shopVisible) RefreshRecruitment();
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

        BindUserInfo();
        RefreshCurrencyText();
        FairyGuiMotion.Reset(_shopView);

        if (_shopView.parent == null)
            GRoot.inst.AddChild(_shopView);
        FairyGuiCameraVisibility.Refresh();

        _lastRootSize = Vector2.zero;
        FitShopBackground();
        _shopView.visible = true;
        _shopVisible = true;
        RefreshRecruitment();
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
            BindGiftPacks();
            FairyGuiMotion.Install(_shopView);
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
        format.size = 26;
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
        Rect safe = FairyGuiViewport.RootSafe;
        if (safe.width <= 0 || safe.height <= 0 || (_lastRootSize == rootSize && _lastSafeArea == safe))
            return;
        _lastRootSize = rootSize;
        _lastSafeArea = safe;

        float contentScale = Mathf.Min(safe.width / DesignWidth, safe.height / DesignHeight);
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
    }

    private void PositionResponsiveContent()
    {
        if (_shopShell == null)
            return;

        // Header stays at the safe-area top. The counter follows the bottom,
        // while navigation and merchandise use the additional tablet height.
        var homeTabs = _shopShell.GetChild("HomeTabBar");
        if (homeTabs != null) homeTabs.y = 174f + _layoutExtraHeight * .5f;
        GObject counter = _shopShell.GetChild("Counter");
        if (counter != null)
            counter.y = 322 + _layoutExtraHeight;

        for (int i = 0; i < CategoryBaseY.Length; i++)
        {
            GObject category = _shopShell.GetChild("Category" + (i + 1));
            if (category != null)
                category.y = CategoryBaseY[i] + _layoutExtraHeight * 0.45f;
        }

        foreach (string pageName in ResponsivePageNames)
        {
            GObject page = _shopShell.GetChild(pageName);
            if (page != null)
                page.y = _layoutExtraHeight * 0.5f;
        }

        GComponent recruit = _shopShell.GetChild("RecruitPage")?.asCom;
        GObject sign = recruit?.GetChild("RecruitInfoSign");
        if (sign != null)
            sign.y = 557 + _layoutExtraHeight * 0.5f;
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
        RefreshGiftPacks();
    }

    // Matches the authored Engineers controller order in EngineerShopPage.
    private static readonly string[] EngineerShopIds =
        { "Bababoyi", "Broom cat", "Kende", "mouse_engineer_1", "Omniscient" };

    private GComponent _engineerShop;
    private Controller _engineerSelection;
    private GButton _engineerUnlock;
    private GTextField _engineerPrice;
    private GObject _engineerCurrency;

    private void BindEngineerShop()
    {
        var tabs = _shopShell?.GetChild("HomeTabBar")?.asCom;
        _engineerShop = tabs?.GetChild("EngineerShopPage")?.asCom;
        if (_engineerShop == null) return;
        var catalog = FairyGuiMenuServices.Ensure().Data?.bookCatalog;
        for (int i = 0; catalog && i < EngineerShopIds.Length; i++)
        {
            string description = catalog.GetEngineerDescription(EngineerShopIds[i]);
            if (string.IsNullOrWhiteSpace(description)) continue;
            if (_engineerShop.GetChild("Role" + i) is GTextField role) role.text = "工程师特点";
            if (_engineerShop.GetChild("Ability" + i) is GTextField ability)
            {
                ability.autoSize = AutoSizeType.Shrink;
                ability.text = description;
            }
        }
        _engineerSelection = _engineerShop.GetController("Engineers");
        _engineerUnlock = _engineerShop.GetChild("UnlockEngineer")?.asButton;
        _engineerPrice = _engineerShop.GetChild("Price")?.asTextField;
        _engineerCurrency = _engineerShop.GetChild("PriceIcon");
        _engineerSelection?.onChanged.Add(RefreshEngineerShop);
        _engineerUnlock?.onClick.Add(ConfirmEngineerPurchase);
        RefreshEngineerShop();
    }

    private static bool EngineerIsAvailable(UserGlobalInfo user, string engineerId)
    {
        if (user != null && user.IsProductOwned(ShopProductKind.Engineer, engineerId))
            return true;
        return ResourceManager.Instance != null &&
            ResourceManager.Instance.TryGetDefaultLoadout(out string starter, out _, out _, out _) &&
            string.Equals(starter, engineerId, StringComparison.Ordinal);
    }

    private bool TryGetEngineerOffer(out ShopProductDefinition product, out int index)
    {
        product = null;
        index = _engineerSelection?.selectedIndex ?? -1;
        return index >= 0 && index < EngineerShopIds.Length &&
            ShopProductCatalog.TryGetProduct("engineer/" + EngineerShopIds[index], out product);
    }

    private void RefreshEngineerShop()
    {
        if (_engineerUnlock == null) return;

        var user = UserGlobalInfo.Instance;
        bool listed = TryGetEngineerOffer(out var product, out int index);
        bool available = index >= 0 && index < EngineerShopIds.Length &&
            EngineerIsAvailable(user, EngineerShopIds[index]);
        bool forSale = listed && !available;
        _engineerUnlock.title = available ? "已拥有" : listed ? "解锁工程师" : "暂未上架";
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
        if (user == null || !TryGetEngineerOffer(out var product, out int index) ||
            EngineerIsAvailable(user, product.contentId)) return;

        string title = _engineerShop.GetChild("Name" + index)?.text ?? product.contentId;
        var portrait = (_engineerShop.GetChild("Portrait" + index) as GLoader)?.texture;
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
        AddExtraWeaponsToShop(page, catalog);
        _weaponCatalogSelection?.onChanged.Add(RefreshEngineerWeaponShop);
        _equipWeaponButton?.onClick.Add(EquipShopWeapon);
        RefreshEngineerWeaponShop();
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
        bool canEquip = user != null && EngineerWeaponEquipment.IsUniversal(equipmentIndex);
        bool equipped = canEquip && user.EquippedEngineerWeaponIndex == equipmentIndex;
        if (_weaponShopStatus != null)
            _weaponShopStatus.text = equipped ? "当前使用中" : canEquip && user.OwnsGiftWeapon(equipmentIndex) ? "礼包已领取 · 可装备" : canEquip ? "可装备" : "暂不可装备";
        _equipWeaponButton.title = equipped ? "已装备" : "装备武器";
        _equipWeaponButton.touchable = canEquip && !equipped;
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
        for (int index = EngineerWeaponEquipment.CollapseWinchIndex; index < EngineerWeaponEquipment.Names.Length; index++)
        {
            string name = EngineerWeaponEquipment.Names[index];
            var art = UniversalEngineerWeaponSettings.Current.PreviewTexture(index);
            if (!art || _weaponCatalogSelection.HasPage(name)) continue;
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
            var icon = new NTexture(art) { destroyMethod = DestroyMethod.None };
            _extraWeaponIcons.Add(index, icon);
            AddWeaponShopArt(catalog, button.x + 25f, button.y + 7f, 118f, 66f).texture = icon;
            var label = AddWeaponShopLabel(catalog, catalog.GetChild("Label9")?.asTextField, name);
            label?.SetXY(button.x + 5f, button.y + 75f);
        }
        if (_extraWeaponIcons.Count == 0) return;
        catalog.EnsureBoundsCorrect();
        _extraWeaponPreview = new GComponent { name = "ExtraWeaponPreview", touchable = false };
        page.AddChild(_extraWeaponPreview);
        _extraWeaponArt = AddWeaponShopArt(_extraWeaponPreview, 401f, 28f, 390f, 372f);
        _extraWeaponName = AddWeaponShopLabel(_extraWeaponPreview, page.GetChild("Name9")?.asTextField, "");
        AddWeaponShopLabel(_extraWeaponPreview, page.GetChild("Type9")?.asTextField, "通用武器");
        _extraWeaponDescription = AddWeaponShopLabel(_extraWeaponPreview, page.GetChild("Description9")?.asTextField, "");
    }

    private static GLoader AddWeaponShopArt(GComponent parent, float x, float y, float width, float height)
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

    private static GTextField AddWeaponShopLabel(GComponent parent, GTextField template, string label)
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
        int equipmentIndex = SelectedShopWeaponIndex;
        if (user != null && EngineerWeaponEquipment.IsUniversal(equipmentIndex))
            user.SetEngineerWeapon(equipmentIndex);
    }

    #region 法术页

    private const int SpellSlotsPerPage = 3;
    private const int SpellCategoryIndex = 3;

    private GComponent _spellPage;
    private readonly List<SpellDefinition> _spellList = new List<SpellDefinition>();
    private readonly Dictionary<Sprite, NTexture> _spellTextures = new Dictionary<Sprite, NTexture>();
    private int _spellPageIndex;

    /// <summary>
    /// 法术页：左侧头像框展示法术头像、框上展示名称，右侧花纹框展示详细文本，底部左右翻页。
    /// 售价与购买按钮暂时没有数据来源（SpellDefinition 既无售价也无拥有状态），先隐藏。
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
                if (spell != null && !ShopProductCatalog.IsEngineerInnateSpell(spell.Id, resources))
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
            FairyGuiBookSwipe.Bind(_spellPage, book, book.texture,
                delta => _spellPageIndex + delta >= 0 && _spellPageIndex + delta < SpellPageCount(),
                delta => { _spellPageIndex += delta; RefreshSpellSlots(); });
    }

    private void RefreshSpellDetail()
    {
        if (_spellPage == null)
            return;
        if (!(_spellPage.GetChild("SpellDetail") is GTextField detail))
            return;

        Controller selection = _spellPage.GetController("SpellSelection");
        int slot = selection != null ? Mathf.Clamp(selection.selectedIndex, 0, SpellSlotsPerPage - 1) : 0;
        int index = _spellPageIndex * SpellSlotsPerPage + slot;
        detail.text = index >= 0 && index < _spellList.Count
            ? DescribeSpell(_spellList[index])
            : string.Empty;
    }

    private static string DescribeSpell(SpellDefinition spell)
    {
        var builder = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(spell.Description))
            builder.Append(spell.Description.Trim()).Append('\n').Append('\n');
        builder.Append("冷却：").Append(spell.Cooldown.ToString("0.#")).Append(" 秒\n");
        builder.Append(spell.GoldCost <= 0 ? "施放消耗：无\n" : "施放消耗：" + spell.GoldCost + " 金币\n");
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
