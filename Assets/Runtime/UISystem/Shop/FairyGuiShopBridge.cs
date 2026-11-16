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
public sealed class FairyGuiShopBridge : MonoBehaviour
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
    private GComponent _shopShell;
    private Rect _lastSafeArea;
    private float _layoutExtraHeight;
    private Vector2 _lastRootSize;
    private GTextField _goldText;
    private GTextField _diamondText;
    private UserGlobalInfo _subscribedUserInfo;
    private float _nextSceneScanTime;
    private bool _shopVisible;
    private bool _packageLoadFailed;
    private bool _fontRegistered;

    /// <summary>True while the FairyGUI shop is attached to GRoot.</summary>
    public static bool IsOpen => _instance != null && _instance._shopVisible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _instance = null;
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

        if (_shopView != null)
        {
            _shopView.Dispose();
            _shopView = null;
        }

        _instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_shopVisible) HideShop();
    }

    private void Update()
    {
        if (_shopVisible && Input.GetKeyDown(KeyCode.Escape))
            HideShop();

        // Some test scenes instantiate their persistent UI after sceneLoaded.
        if (Time.unscaledTime >= _nextSceneScanTime)
        {
            _nextSceneScanTime = Time.unscaledTime + 1f;
            BindUserInfo();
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
        return true;
    }

    private void HideShop()
    {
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
            if (!FairyGuiPackageLoader.EnsureReady(PackageName))
                return false;

            _shopView = UIPackage.CreateObject(PackageName, MainComponentName)?.asCom;
            if (_shopView == null)
                throw new InvalidOperationException("Main component was not found in the Shop package.");

            GComponent shell = _shopView.GetChild("CommonShell")?.asCom;
            if (shell == null)
                throw new InvalidOperationException("CommonShell component was not found in Shop/Main.");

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
            BindSpellPage();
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
        Rect safePixels = Screen.safeArea;
        if (_lastRootSize == rootSize && _lastSafeArea == safePixels)
            return;

        _lastRootSize = rootSize;
        _lastSafeArea = safePixels;
        float pixelToRootX = rootSize.x / Mathf.Max(1, Screen.width);
        float pixelToRootY = rootSize.y / Mathf.Max(1, Screen.height);
        Rect safe = new Rect(safePixels.x * pixelToRootX,
            (Screen.height - safePixels.yMax) * pixelToRootY,
            safePixels.width * pixelToRootX, safePixels.height * pixelToRootY);
        if (safe.width <= 0 || safe.height <= 0)
            safe = new Rect(0, 0, rootSize.x, rootSize.y);

        float contentScale = Mathf.Min(safe.width / DesignWidth, safe.height / DesignHeight);
        _layoutExtraHeight = Mathf.Max(0, safe.height / contentScale - DesignHeight);
        _shopView.SetScale(contentScale, contentScale);
        _shopView.SetXY(safe.x + (safe.width - DesignWidth * contentScale) * 0.5f, safe.y);
        PositionResponsiveContent();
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

    private void RegisterShopFont()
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
            _subscribedUserInfo.Changed += RefreshCurrencyText;

        RefreshCurrencyText();
    }

    private void UnsubscribeFromUserInfo()
    {
        if (_subscribedUserInfo != null)
            _subscribedUserInfo.Changed -= RefreshCurrencyText;
        _subscribedUserInfo = null;
    }

    private void RefreshCurrencyText()
    {
        if (_goldText != null)
            _goldText.text = _subscribedUserInfo != null ? _subscribedUserInfo.GoldBarCount.ToString() : "0";
        if (_diamondText != null)
            _diamondText.text = _subscribedUserInfo != null ? _subscribedUserInfo.DiamondCount.ToString() : "0";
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

        GObject previous = _spellPage.GetChild("SpellPagePrev");
        if (previous != null)
        {
            previous.touchable = true;
            previous.onClick.Add(() => TurnSpellPage(-1));
        }

        GObject next = _spellPage.GetChild("SpellPageNext");
        if (next != null)
        {
            next.touchable = true;
            next.onClick.Add(() => TurnSpellPage(1));
        }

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
                    host.SetXY(frame.x + frame.width * 0.212f, frame.y + frame.height * 0.214f);
                    host.SetSize(frame.width * 0.586f, frame.height * 0.574f);
                    if (host != icon)
                    {
                        icon.SetXY(0, 0);
                        icon.SetSize(host.width, host.height);
                    }
                }
                icon.autoSize = false;
                icon.align = AlignType.Center;
                icon.verticalAlign = VertAlignType.Middle;
                icon.fill = FillType.ScaleNoBorder;
                // ScaleNoBorder 只负责等比铺满，不会自动裁掉超出 loader 的内容。
                // 直接在内容容器裁切，旧包没有 SpellIconClip 时也不会越界。
                var viewport = (Container)icon.displayObject;
                var aperture = new Shape();
                viewport.AddChild(aperture);
                viewport.mask = aperture;
                Action resizeAperture = () =>
                {
                    float w = icon.width;
                    float h = icon.height;
                    float bevel = Mathf.Min(w, h) * 0.11f;
                    aperture.SetSize(w, h);
                    aperture.DrawPolygon(new[]
                    {
                        new Vector2(bevel, 0), new Vector2(w - bevel, 0),
                        new Vector2(w, bevel), new Vector2(w, h - bevel),
                        new Vector2(w - bevel, h), new Vector2(bevel, h),
                        new Vector2(0, h - bevel), new Vector2(0, bevel)
                    }, Color.white);
                };
                resizeAperture();
                viewport.clipRect = new Rect(0, 0, icon.width, icon.height);
                icon.onSizeChanged.Add(() =>
                {
                    viewport.clipRect = new Rect(0, 0, icon.width, icon.height);
                    resizeAperture();
                });
            }
            if (slot.GetChild("SpellName") is GTextField name)
                name.autoSize = AutoSizeType.Shrink;
        }

        if (_spellPage.GetChild("SpellDetail") is GTextField detail)
            detail.autoSize = AutoSizeType.Shrink;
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
            _spellList.AddRange(resources.SpellDefinitions);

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

        GObject previous = _spellPage.GetChild("SpellPagePrev");
        if (previous != null)
            previous.visible = _spellPageIndex > 0;
        GObject previousLabel = _spellPage.GetChild("SpellPagePrevLabel");
        if (previousLabel != null)
            previousLabel.visible = _spellPageIndex > 0;

        GObject next = _spellPage.GetChild("SpellPageNext");
        if (next != null)
            next.visible = _spellPageIndex < SpellPageCount() - 1;
        GObject nextLabel = _spellPage.GetChild("SpellPageNextLabel");
        if (nextLabel != null)
            nextLabel.visible = _spellPageIndex < SpellPageCount() - 1;

        if (_spellPage.GetChild("SpellPageIndex") is GTextField indexText)
            indexText.text = SpellPageCount() <= 1
                ? string.Empty
                : (_spellPageIndex + 1) + " / " + SpellPageCount();

        Controller selection = _spellPage.GetController("SpellSelection");
        if (selection != null && selection.selectedIndex != 0)
            selection.selectedIndex = 0;

        RefreshSpellDetail();
    }

    private void TurnSpellPage(int delta)
    {
        if (_spellPage == null || _spellList.Count == 0)
            return;

        int target = Mathf.Clamp(_spellPageIndex + delta, 0, SpellPageCount() - 1);
        if (target == _spellPageIndex)
            return;

        _spellPageIndex = target;
        Controller selection = _spellPage.GetController("SpellSelection");
        if (selection != null)
            selection.selectedIndex = 0;
        RefreshSpellSlots();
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
            builder.Append("拖拽瞄准：").Append(spell.MaxDistance.ToString("0.#")).Append(" 米\n");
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
