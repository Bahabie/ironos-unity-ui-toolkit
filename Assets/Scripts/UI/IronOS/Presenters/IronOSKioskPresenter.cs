using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.Economy;
using IronLegacy.Logistics;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Presenter for the IronOS Kiosk-style Tycoon Dashboard.
    ///
    /// Strictly adheres to:
    ///   • Zero-GC, Passive View MVP architecture
    ///   • Lapsed Listener prevention via <see cref="EventRegistry"/>
    ///   • Replace-on-Navigate sub-view lifecycle
    ///   • Modern Store Simulation Game Layout (Cyan Header, Floating Bottom-Right Cart Pill, Slide-over Cart Drawer)
    /// </summary>
    public sealed class IronOSKioskPresenter : BasePresenter
    {
        // ── Interned View IDs (Zero-GC) ──────────────────────────────────────────
        public const string ViewIdMarket     = "View_Market";
        public const string ViewIdManagement = "View_Management";
        public const string ViewIdBank       = "View_Bank";
        public const string ViewIdStart      = "View_Start";
        public const string ViewIdBack       = "View_Back";

        // ── UXML Element Names ───────────────────────────────────────────────────
        public const string MainContentAreaName      = "MainContentArea";
        public const string BtnMarketName            = "NavButton_Market";
        public const string BtnManagementName        = "NavButton_Management";
        public const string BtnBankName              = "NavButton_Bank";
        public const string BtnStartName             = "NavButton_Start";
        public const string BtnBackName              = "NavButton_Back";
        public const string ClockLabelName           = "TaskbarClock";

        // Market Container and Window Controls
        public const string MarketGridContainerName  = "MarketGridContainer";
        public const string MarketItemGridName       = "MarketItemGrid"; // backward-compatible alias
        public const string WindowCloseBtnName       = "WindowCloseBtn";
        public const string PlayerBalanceDisplayName = "PlayerBalanceDisplay";
        public const string PlayerBalanceLabelName   = "PlayerBalanceLabel"; // fallback alias

        // Floating Action Cart Pill
        public const string FloatingCartBtnName      = "FloatingCartBtn";
        public const string FloatingCartTotalName    = "FloatingCartTotal";
        public const string FloatingCartBadgeName    = "FloatingCartBadge";
        public const string CartPillBtnName          = "CartPillBtn";     // backward-compatible alias
        public const string HeaderCartTotalName      = "HeaderCartTotal"; // backward-compatible alias
        public const string HeaderCartBadgeName      = "HeaderCartBadge"; // backward-compatible alias

        // Slide-over Right Cart Drawer
        public const string MarketCartDrawerName         = "MarketCartDrawer";
        public const string CartDrawerItemCountName      = "CartDrawerItemCount";
        public const string CartDrawerCloseBtnName       = "CartDrawerCloseBtn";
        public const string CartDrawerScrollViewName     = "CartDrawerScrollView";
        public const string CartDrawerItemsContainerName = "CartDrawerItemsContainer";
        public const string CartEmptyNoticeName          = "CartEmptyNotice";
        public const string CartDrawerTotalDueName       = "CartDrawerTotalDue";
        public const string BuyOrderBtnName              = "BuyOrderBtn";

        // Simulation Product Card Element Names
        public const string ItemNameLabelName        = "ItemName";
        public const string ItemSubtitleLabelName    = "ItemSubtitle";
        public const string UnitPriceLabelName       = "UnitPriceLabel";
        public const string BtnMinusName             = "BtnMinus";
        public const string BtnPlusName              = "BtnPlus";
        public const string CardQtyInputName         = "CardQtyInput";
        public const string CardQtyLabelName         = "CardQtyLabel";
        public const string CartQtyInputName         = "CartQtyInput";
        public const string LineTotalLabelName       = "LineTotalLabel";
        public const string AddToCartBtnName         = "AddToCartBtn";
        public const string BuyBtnName               = "BuyBtn"; // fallback alias

        // ── USS Class Names ──────────────────────────────────────────────────────
        public const string NavButtonActiveClass     = "iron-nav-button--active";

        // ── Back-references & Registries ─────────────────────────────────────────
        private readonly VisualElement _root;
        private readonly EventRegistry _eventRegistry;
        private readonly Dictionary<string, VisualTreeAsset> _viewTemplates;

        // Supply card stamp template
        private readonly VisualTreeAsset _supplyCardTemplate;

        // ── Cached UI elements ───────────────────────────────────────────────────
        private VisualElement _mainContentArea;
        private Button _btnMarket;
        private Button _btnManagement;
        private Button _btnBank;
        private Button _btnStart;
        private Label  _clockLabel;
        private Button _currentActiveButton;
        private string _currentViewId;

        // Active Market Window Controls & Slide-over Drawer
        private Button        _floatingCartBtn;
        private Label         _floatingCartTotal;
        private Label         _floatingCartBadge;
        private VisualElement _marketCartDrawer;
        private Label         _cartDrawerItemCount;
        private Button        _cartDrawerCloseBtn;
        private VisualElement _cartDrawerItemsContainer;
        private Label         _cartEmptyNotice;
        private Label         _cartDrawerTotalDue;
        private Button        _buyOrderBtn;
        private Label         _playerBalanceDisplay;
        private Label         _playerBalanceSymbol;

        // Per-Card Cached Elements & Stepper Quantities (Catalog Cards)
        private readonly TextField[]     _cardQtyInputs           = new TextField[4];
        private readonly Label[]         _cardQtyLabels           = new Label[4];
        private readonly Label[]         _cardLineTotalLabels     = new Label[4];
        private readonly int[]           _cardSelectedQuantities  = new int[4] { 1, 1, 1, 1 };

        // Pre-instantiated Cart Drawer Item Row References (Zero-GC Recycling)
        private readonly VisualElement[] _drawerRowRoots          = new VisualElement[4];
        private readonly Label[]         _drawerRowSubtotals      = new Label[4];
        private readonly TextField[]     _drawerRowQtyInputs      = new TextField[4];
        private readonly Label[]         _drawerRowQuantities     = new Label[4];

        // Running Cart State & Drawer Visibility
        private readonly int[] _cartQuantities = new int[4];
        private bool           _isDrawerOpen   = false;
        private double         _cartSubtotal   = 0.0;
        private int            _cartTotalItems = 0;

        // Active Management Window Presenter (Phase 4.1)
        private ManagementAppView      _managementView;
        private ManagementAppPresenter _managementPresenter;

        public ManagementAppPresenter ManagementPresenter => _managementPresenter;

        // Active Bank Window Presenter (Phase 4.7)
        private BankAppView      _bankView;
        private BankAppPresenter _bankPresenter;

        public BankAppPresenter BankPresenter => _bankPresenter;

        // ── Window-Level & Card-Level Registries (Zero-GC, Disposed on Window Close) ──
        private EventRegistry _windowRegistry;
        private EventRegistry _marketCardRegistry;

        // ── Events ───────────────────────────────────────────────────────────────
        public event Action<string, VisualElement> OnViewSwitched;
        public event Action OnStartRequested;
        public event Action OnBackRequested;

        // ── Properties ───────────────────────────────────────────────────────────
        public EventRegistry          Registry           => _eventRegistry;
        public string                 CurrentViewId      => _currentViewId;
        public VisualElement          MainContentArea    => _mainContentArea;
        public double                 PlayerBalance      => EconomyManager.Instance != null ? EconomyManager.Instance.CurrentBalance : 0.0;
        public double                 CartSubtotal       => _cartSubtotal;
        public int                    CartTotalItems     => _cartTotalItems;
        public bool                   IsDrawerOpen       => _isDrawerOpen;
        public IReadOnlyList<int>     CartQuantities     => _cartQuantities;
        public Button                 FloatingCartBtn    => _floatingCartBtn;
        public VisualElement          MarketCartDrawer   => _marketCartDrawer;
        public Button                 BuyOrderBtn        => _buyOrderBtn;

        // ── Mock Supply Catalog ──────────────────────────────────────────────────
        // Readonly struct — entirely stack-allocated, Zero-GC.
        private readonly struct SupplyItemData
        {
            public readonly string Name;
            public readonly string Subtitle;
            public readonly string Code;
            public readonly double UnitPrice;
            public readonly string Storage;
            public readonly string Batch;

            public SupplyItemData(
                string name, string subtitle, string code,
                double unitPrice, string storage, string batch)
            {
                Name      = name;
                Subtitle  = subtitle;
                Code      = code;
                UnitPrice = unitPrice;
                Storage   = storage;
                Batch     = batch;
            }
        }

        // Pre-allocated catalog — 4 items matching modern store simulation reference
        private static readonly SupplyItemData[] k_MockCatalog =
        {
            new SupplyItemData("RAW IRON ORE",        "Industrial Grade Fe-56", "FE-01", 45.00, "Storage: Hopper", "Batch: 10 Tons"),
            new SupplyItemData("ANTHRACITE COAL",      "High-Carbon Grade C-90", "C-07",  28.50, "Storage: Bunker", "Batch: 10 Tons"),
            new SupplyItemData("SCRAP METAL GRADE B",  "Ferrous Recycled Stock", "SC-03", 18.00, "Storage: Bin",    "Batch: 10 Tons"),
            new SupplyItemData("FOUNDRY FLUX BLEND",   "Limestone / Silica Mix", "FF-12", 62.00, "Storage: Silo",   "Batch: 10 Tons"),
        };

        // ── Constructors ─────────────────────────────────────────────────────────

        /// <summary>
        /// Constructs the presenter using the root <see cref="VisualElement"/> of IronOS_Kiosk.uxml.
        /// </summary>
        public IronOSKioskPresenter(
            VisualElement root,
            Dictionary<string, VisualTreeAsset> viewTemplates = null,
            VisualTreeAsset supplyCardTemplate = null)
        {
            _root                = root;
            _eventRegistry       = new EventRegistry();
            _viewTemplates       = viewTemplates;
            _supplyCardTemplate  = supplyCardTemplate;
        }

        /// <summary>
        /// Constructs the presenter with pre-resolved VisualElements.
        /// </summary>
        public IronOSKioskPresenter(
            VisualElement mainContentArea,
            Button btnMarket,
            Button btnManagement,
            Button btnBank,
            Button btnStart,
            Dictionary<string, VisualTreeAsset> viewTemplates = null,
            VisualTreeAsset supplyCardTemplate = null)
        {
            _mainContentArea     = mainContentArea;
            _btnMarket           = btnMarket;
            _btnManagement       = btnManagement;
            _btnBank             = btnBank;
            _btnStart            = btnStart;
            _eventRegistry       = new EventRegistry();
            _viewTemplates       = viewTemplates;
            _supplyCardTemplate  = supplyCardTemplate;
        }

        // ── Lifecycle ────────────────────────────────────────────────────────────

        /// <summary>
        /// Prepares the Kiosk dashboard:
        ///   1. Resolves MainContentArea from root and clears it (Boot Rule: clean desktop on boot).
        ///   2. Resolves dock navigation buttons and system tray elements.
        ///   3. Registers Zero-GC nav-click delegates via <see cref="EventRegistry"/>.
        ///   4. Syncs with centralized EconomyManager balance if active in scene.
        /// </summary>
        public override void Initialize()
        {
            base.Initialize();

            // Subscribe to Central EconomyManager balance updates (Single Source of Truth)
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
                EconomyManager.Instance.OnBalanceChanged += HandleBalanceChanged;
            }

            // Resolve Main Content Area if root was supplied
            if (_mainContentArea == null && _root != null)
            {
                _mainContentArea = _root.Q<VisualElement>(MainContentAreaName);
            }

            // Boot Rule: Main Content Area is cleared and hidden on boot (clean desktop)
            if (_mainContentArea != null)
            {
                _mainContentArea.Clear();
                _mainContentArea.style.display = DisplayStyle.None;
            }

            // Resolve buttons and clock label from root
            if (_root != null)
            {
                if (_btnMarket     == null) _btnMarket     = _root.Q<Button>(BtnMarketName);
                if (_btnManagement == null) _btnManagement = _root.Q<Button>(BtnManagementName);
                if (_btnBank       == null) _btnBank       = _root.Q<Button>(BtnBankName);
                if (_btnStart      == null) _btnStart      = _root.Q<Button>(BtnStartName)
                                                          ?? _root.Q<Button>(BtnBackName);
                if (_clockLabel    == null) _clockLabel    = _root.Q<Label>(ClockLabelName);
            }

            // Zero-GC Event Registration — custom string userArg eliminates closures
            if (_btnMarket     != null) _eventRegistry.Register<ClickEvent, string>(_btnMarket,     OnNavButtonClicked, ViewIdMarket);
            if (_btnManagement != null) _eventRegistry.Register<ClickEvent, string>(_btnManagement, OnNavButtonClicked, ViewIdManagement);
            if (_btnBank       != null) _eventRegistry.Register<ClickEvent, string>(_btnBank,       OnNavButtonClicked, ViewIdBank);
            if (_btnStart      != null) _eventRegistry.Register<ClickEvent, string>(_btnStart,      OnNavButtonClicked, ViewIdStart);
        }

        // ── Clock ────────────────────────────────────────────────────────────────

        /// <summary>
        /// Updates the digital clock display on the bottom taskbar.
        /// </summary>
        public void SetClockTime(string timeString)
        {
            if (_clockLabel != null)
                _clockLabel.text = timeString;
        }

        // ── Navigation ───────────────────────────────────────────────────────────

        /// <summary>
        /// Zero-GC event handler invoked when any desktop navigation icon is clicked.
        /// Receives the target viewId directly via userArg — no closure capture.
        /// </summary>
        public void OnNavButtonClicked(ClickEvent evt, string viewId)
        {
            // Handle Start / Menu toggle (decoupled from terminal close)
            if (viewId == ViewIdStart)
            {
                Debug.Log("[IronOS] Start Menu toggled (Telemetry nominal). Terminal remains open.");
                OnStartRequested?.Invoke();
                return;
            }

            // Handle legacy Back / Exit button
            if (viewId == ViewIdBack)
            {
                OnBackRequested?.Invoke();
                return;
            }

            // Update active state visuals on dock buttons
            if (_currentActiveButton != null)
                _currentActiveButton.RemoveFromClassList(NavButtonActiveClass);

            if (evt?.currentTarget is Button clickedBtn)
            {
                clickedBtn.AddToClassList(NavButtonActiveClass);
                _currentActiveButton = clickedBtn;
            }

            // Open window in Main Content Area
            SwitchActiveView(viewId);
        }

        /// <summary>
        /// Instantiates the target sub-view window, binds window controls, and populates contents.
        /// Replaces any existing window and ensures Zero-GC delegate execution.
        /// </summary>
        public void SwitchActiveView(string viewId)
        {
            if (_mainContentArea == null) return;

            // Dispose previous window and card event registries before clearing hierarchy
            _windowRegistry?.Dispose();
            _windowRegistry = null;

            _marketCardRegistry?.Dispose();
            _marketCardRegistry = null;

            // Clear active sub-view element references
            ClearMarketReferences();
            ClearManagementReferences();
            ClearBankReferences();

            // Destroy previous window hierarchy
            _mainContentArea.Clear();
            _currentViewId = viewId;

            // Make MainContentArea visible
            _mainContentArea.style.display = DisplayStyle.Flex;

            // Stamp registered template if available
            if (_viewTemplates != null &&
                _viewTemplates.TryGetValue(viewId, out VisualTreeAsset template) &&
                template != null)
            {
                VisualElement windowInstance = template.CloneTree();
                windowInstance.style.flexGrow = 1f;
                windowInstance.style.width    = Length.Percent(100);
                windowInstance.style.height   = Length.Percent(100);
                _mainContentArea.Add(windowInstance);

                // Allocate a fresh window-level registry for this session
                _windowRegistry = new EventRegistry();

                // Wire diegetic Close Button [X] to CloseActiveWindow
                Button closeBtn = windowInstance.Q<Button>(WindowCloseBtnName);
                if (closeBtn != null)
                {
                    _windowRegistry.Register<ClickEvent>(closeBtn, OnCloseButtonClicked);
                }

                // If opening Market view, bind simulation controls, floating cart pill, drawer, and cards
                if (viewId == ViewIdMarket)
                {
                    _floatingCartBtn          = windowInstance.Q<Button>(FloatingCartBtnName)
                                             ?? windowInstance.Q<Button>(CartPillBtnName);
                    _floatingCartTotal        = windowInstance.Q<Label>(FloatingCartTotalName)
                                             ?? windowInstance.Q<Label>(HeaderCartTotalName);
                    _floatingCartBadge        = windowInstance.Q<Label>(FloatingCartBadgeName)
                                             ?? windowInstance.Q<Label>(HeaderCartBadgeName);
                    _marketCartDrawer         = windowInstance.Q<VisualElement>(MarketCartDrawerName);
                    _cartDrawerItemCount      = windowInstance.Q<Label>(CartDrawerItemCountName);
                    _cartDrawerCloseBtn       = windowInstance.Q<Button>(CartDrawerCloseBtnName);
                    _cartDrawerItemsContainer = windowInstance.Q<VisualElement>(CartDrawerItemsContainerName);
                    _cartEmptyNotice          = windowInstance.Q<Label>(CartEmptyNoticeName);
                    _cartDrawerTotalDue       = windowInstance.Q<Label>(CartDrawerTotalDueName);
                    _buyOrderBtn              = windowInstance.Q<Button>(BuyOrderBtnName);
                    _playerBalanceDisplay     = windowInstance.Q<Label>(PlayerBalanceDisplayName)
                                             ?? windowInstance.Q<Label>(PlayerBalanceLabelName);
                    _playerBalanceSymbol      = windowInstance.Q<Label>(null, "sim-balance-readout__symbol")
                                             ?? windowInstance.Q<Label>(null, "sim-balance-symbol");
                    if (_playerBalanceSymbol != null)
                    {
                        _playerBalanceSymbol.style.color = new StyleColor(new Color32(16, 124, 65, 255)); // Win10 Excel Green #107C41 (LAW 2)
                    }

                    // Ensure drawer starts closed
                    _isDrawerOpen = false;
                    if (_marketCartDrawer != null)
                    {
                        _marketCartDrawer.style.display = DisplayStyle.None;
                    }

                    if (_floatingCartBtn != null)
                    {
                        _windowRegistry.Register<ClickEvent>(_floatingCartBtn, OnFloatingCartClicked);
                    }

                    if (_cartDrawerCloseBtn != null)
                    {
                        _windowRegistry.Register<ClickEvent>(_cartDrawerCloseBtn, OnCartDrawerCloseClicked);
                    }

                    if (_buyOrderBtn != null)
                    {
                        _windowRegistry.Register<ClickEvent>(_buyOrderBtn, OnBuyOrderClicked);
                    }

                    if (EconomyManager.Instance != null)
                    {
                        EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
                        EconomyManager.Instance.OnBalanceChanged += HandleBalanceChanged;
                    }

                    int currentBalance = EconomyManager.Instance != null ? EconomyManager.Instance.CurrentBalance : 2500;
                    UpdatePlayerBalanceDisplay(currentBalance);

                    VisualElement grid = windowInstance.Q<VisualElement>(MarketGridContainerName)
                                      ?? windowInstance.Q<VisualElement>(MarketItemGridName);

                    if (grid != null)
                    {
                        PopulateMarketCards(grid);
                    }
                    else
                    {
                        Debug.LogWarning(
                            $"[IronOS] Market container ('{MarketGridContainerName}') not found in Market template. " +
                            "Verify IronOS_KioskMarket.uxml.");
                    }

                    if (_cartDrawerItemsContainer != null)
                    {
                        PopulateCartDrawer(_cartDrawerItemsContainer);
                    }

                    RefreshCartUI();
                }
                else if (viewId == ViewIdManagement)
                {
                    _managementView = new ManagementAppView(windowInstance);
                    _managementPresenter = new ManagementAppPresenter(_managementView);
                    _managementPresenter.OnCloseRequested += CloseActiveWindow;
                    _managementPresenter.Initialize();
                }
                else if (viewId == ViewIdBank)
                {
                    _bankView = new BankAppView(windowInstance);
                    _bankPresenter = new BankAppPresenter(_bankView);
                    _bankPresenter.OnCloseRequested += CloseActiveWindow;
                    _bankPresenter.Initialize();
                }
            }

            // Notify subscribers
            OnViewSwitched?.Invoke(viewId, _mainContentArea);
        }

        /// <summary>
        /// Closes the currently active application window and returns to the clean desktop workspace.
        /// Disposes all window and card event delegates and clears MainContentArea.
        /// </summary>
        public void CloseActiveWindow()
        {
            // Dispose window and card event registries to prevent lapsed listeners
            _windowRegistry?.Dispose();
            _windowRegistry = null;

            _marketCardRegistry?.Dispose();
            _marketCardRegistry = null;

            ClearMarketReferences();
            ClearManagementReferences();
            ClearBankReferences();

            // Clear active state on dock icons
            if (_currentActiveButton != null)
            {
                _currentActiveButton.RemoveFromClassList(NavButtonActiveClass);
                _currentActiveButton = null;
            }

            _currentViewId = null;

            // Clear and hide MainContentArea to return to the clean desktop
            if (_mainContentArea != null)
            {
                _mainContentArea.Clear();
                _mainContentArea.style.display = DisplayStyle.None;
            }

            Debug.Log("[IronOS] Application window closed. Returned to desktop workspace.");
        }

        /// <summary>
        /// Clears all cached references related to the Management window and disposes its presenter.
        /// </summary>
        private void ClearManagementReferences()
        {
            if (_managementPresenter != null)
            {
                _managementPresenter.OnCloseRequested -= CloseActiveWindow;
                _managementPresenter.Dispose();
                _managementPresenter = null;
            }
            _managementView = null;
        }

        /// <summary>
        /// Clears all cached references related to the Bank window and disposes its presenter.
        /// </summary>
        private void ClearBankReferences()
        {
            if (_bankPresenter != null)
            {
                _bankPresenter.OnCloseRequested -= CloseActiveWindow;
                _bankPresenter.Dispose();
                _bankPresenter = null;
            }
            _bankView = null;
        }

        /// <summary>
        /// Clears all cached references related to the Market window and Cart Drawer.
        /// </summary>
        private void ClearMarketReferences()
        {
            _floatingCartBtn          = null;
            _floatingCartTotal        = null;
            _floatingCartBadge        = null;
            _marketCartDrawer         = null;
            _cartDrawerItemCount      = null;
            _cartDrawerCloseBtn       = null;
            _cartDrawerItemsContainer = null;
            _cartEmptyNotice          = null;
            _cartDrawerTotalDue       = null;
            _buyOrderBtn              = null;
            _playerBalanceDisplay     = null;
            _playerBalanceSymbol      = null;
            _isDrawerOpen             = false;

            Array.Clear(_cardQtyInputs, 0, _cardQtyInputs.Length);
            Array.Clear(_cardQtyLabels, 0, _cardQtyLabels.Length);
            Array.Clear(_cardLineTotalLabels, 0, _cardLineTotalLabels.Length);
            Array.Clear(_drawerRowRoots, 0, _drawerRowRoots.Length);
            Array.Clear(_drawerRowSubtotals, 0, _drawerRowSubtotals.Length);
            Array.Clear(_drawerRowQtyInputs, 0, _drawerRowQtyInputs.Length);
            Array.Clear(_drawerRowQuantities, 0, _drawerRowQuantities.Length);
        }

        /// <summary>
        /// Zero-GC callback when the window title bar close button [X] is clicked.
        /// </summary>
        private void OnCloseButtonClicked(ClickEvent evt)
        {
            CloseActiveWindow();
        }

        // ── Market Catalog Cards Population ──────────────────────────────────────

        /// <summary>
        /// Stamps 4 two-column <c>SupplyItemCard.uxml</c> clones into <paramref name="grid"/>.
        /// Binds quantity stepper [-] and [+] buttons and Add To Cart CTA.
        /// </summary>
        private void PopulateMarketCards(VisualElement grid)
        {
            if (_supplyCardTemplate == null)
            {
                Debug.LogWarning(
                    "[IronOS] Simulation Store: SupplyItemCard template is null. " +
                    "Verify auto-load in IronOSKioskView._supplyCardTemplate.");
                return;
            }

            grid.Clear();

            if (_marketCardRegistry == null)
            {
                _marketCardRegistry = new EventRegistry();
            }

            int catalogLength = k_MockCatalog.Length;
            for (int i = 0; i < catalogLength; i++)
            {
                SupplyItemData data = k_MockCatalog[i];

                // Stamp template
                VisualElement card = _supplyCardTemplate.CloneTree();

                // Resolve named elements
                Label itemName         = card.Q<Label>(ItemNameLabelName);
                Label itemSubtitle     = card.Q<Label>(ItemSubtitleLabelName);
                Label unitPriceLabel   = card.Q<Label>(UnitPriceLabelName);
                Button btnMinus        = card.Q<Button>(BtnMinusName);
                Button btnPlus         = card.Q<Button>(BtnPlusName);
                TextField cardQtyInput = card.Q<TextField>(CardQtyInputName)
                                      ?? card.Q<TextField>(CardQtyLabelName);
                Label cardQtyLabel     = card.Q<Label>(CardQtyLabelName);
                Label lineTotalLabel   = card.Q<Label>(LineTotalLabelName);
                Button addToCartBtn    = card.Q<Button>(AddToCartBtnName)
                                      ?? card.Q<Button>(BuyBtnName);

                // Assign initial texts
                if (itemName != null) itemName.text = data.Name;
                if (itemSubtitle != null) itemSubtitle.text = data.Subtitle;
                if (unitPriceLabel != null)
                {
                    unitPriceLabel.text = $"Unit Price: ${data.UnitPrice.ToString("N2", CultureInfo.InvariantCulture)}";
                }

                // Cache per-card elements
                if (i < _cardQtyInputs.Length)
                {
                    _cardQtyInputs[i] = cardQtyInput;
                    _cardQtyLabels[i] = cardQtyLabel;
                    _cardLineTotalLabels[i] = lineTotalLabel;
                }

                // Initialize line totals
                UpdateCardLineTotal(i);

                // Wire stepper buttons via EventRegistry with integer index
                if (btnMinus != null)
                {
                    _marketCardRegistry.Register<ClickEvent, int>(btnMinus, OnMinusButtonClicked, i);
                }

                if (btnPlus != null)
                {
                    _marketCardRegistry.Register<ClickEvent, int>(btnPlus, OnPlusButtonClicked, i);
                }

                // Wire interactive quantity text input with numeric-only filter and clamp [1, 32]
                if (cardQtyInput != null)
                {
                    cardQtyInput.maxLength = 2;
                    int capturedIndex = i;
                    _marketCardRegistry.Register<KeyDownEvent>(cardQtyInput, OnNumericOnlyKeyDown, TrickleDown.TrickleDown);
                    cardQtyInput.RegisterValueChangedCallback(evt => OnCardQtyInputChanged(evt, capturedIndex));
                    cardQtyInput.RegisterCallback<FocusOutEvent>(_ => OnCardQtyFocusOut(capturedIndex));
                }

                // Wire Add To Cart button
                if (addToCartBtn != null)
                {
                    _marketCardRegistry.Register<ClickEvent, int>(addToCartBtn, OnAddToCartClicked, i);
                }

                grid.Add(card);
            }

            Debug.Log($"[IronOS] Market populated — {catalogLength} split simulation store cards injected.");
        }

        /// <summary>
        /// Pre-instantiates 4 recycling item rows inside the right-hand slide-over Cart Drawer.
        /// Zero managed heap allocations during steppers and cart toggling.
        /// Rows with quantity > 0 are displayed (Flex); rows with quantity == 0 are hidden (None).
        /// </summary>
        private void PopulateCartDrawer(VisualElement container)
        {
            if (container == null) return;

            container.Clear();

            if (_marketCardRegistry == null)
            {
                _marketCardRegistry = new EventRegistry();
            }

            int catalogLength = k_MockCatalog.Length;
            for (int i = 0; i < catalogLength; i++)
            {
                SupplyItemData data = k_MockCatalog[i];

                // Outer row container (horizontal flex layout)
                VisualElement row = new VisualElement();
                row.AddToClassList("sim-cart-item-row");

                // Far-left icon container box
                VisualElement iconBox = new VisualElement();
                iconBox.AddToClassList("sim-cart-item__icon-box");

                Label iconText = new Label(data.Code);
                iconText.AddToClassList("sim-cart-item__icon-text");
                iconBox.Add(iconText);

                // Right details column
                VisualElement details = new VisualElement();
                details.AddToClassList("sim-cart-item__details");

                // Header row: Item name and line subtotal
                VisualElement header = new VisualElement();
                header.AddToClassList("sim-cart-item-row__header");

                Label nameLabel = new Label(data.Name);
                nameLabel.AddToClassList("sim-cart-item-row__name");

                Label subtotalLabel = new Label("$0.00");
                subtotalLabel.AddToClassList("sim-cart-item-row__subtotal");

                header.Add(nameLabel);
                header.Add(subtotalLabel);

                // Controls row: Unit price and stepper [-] QtyInput [+]
                VisualElement controls = new VisualElement();
                controls.AddToClassList("sim-cart-item-row__controls");

                Label unitPriceLabel = new Label($"${data.UnitPrice.ToString("N2", CultureInfo.InvariantCulture)}/ea");
                unitPriceLabel.AddToClassList("sim-cart-item-row__unit-price");

                VisualElement stepper = new VisualElement();
                stepper.AddToClassList("sim-cart-stepper");

                Button btnMinus = new Button { text = "-" };
                btnMinus.AddToClassList("sim-cart-stepper__btn");

                TextField qtyInput = new TextField();
                qtyInput.name = CartQtyInputName;
                qtyInput.value = "1";
                qtyInput.AddToClassList("sim-cart-stepper__qty");

                Button btnPlus = new Button { text = "+" };
                btnPlus.AddToClassList("sim-cart-stepper__btn");

                stepper.Add(btnMinus);
                stepper.Add(qtyInput);
                stepper.Add(btnPlus);

                controls.Add(unitPriceLabel);
                controls.Add(stepper);

                details.Add(header);
                details.Add(controls);

                row.Add(iconBox);
                row.Add(details);

                // Wire steppers via EventRegistry with integer itemIndex
                _marketCardRegistry.Register<ClickEvent, int>(btnMinus, OnDrawerMinusClicked, i);
                _marketCardRegistry.Register<ClickEvent, int>(btnPlus, OnDrawerPlusClicked, i);

                // Wire interactive quantity text input with numeric-only filter and clamp [1, 32]
                qtyInput.maxLength = 2;
                int capturedIndex = i;
                _marketCardRegistry.Register<KeyDownEvent>(qtyInput, OnNumericOnlyKeyDown, TrickleDown.TrickleDown);
                qtyInput.RegisterValueChangedCallback(evt => OnCartDrawerQtyInputChanged(evt, capturedIndex));
                qtyInput.RegisterCallback<FocusOutEvent>(_ => OnCartDrawerQtyFocusOut(capturedIndex));

                // Cache references for zero-alloc updates
                if (i < _drawerRowRoots.Length)
                {
                    _drawerRowRoots[i]      = row;
                    _drawerRowSubtotals[i]  = subtotalLabel;
                    _drawerRowQtyInputs[i]  = qtyInput;
                }

                // Initially hidden (quantity 0)
                row.style.display = DisplayStyle.None;

                container.Add(row);
            }
        }

        // ── Steppers & Add To Cart ───────────────────────────────────────────────

        /// <summary>
        /// Restricts keyboard input on quantity fields strictly to numeric digits (0-9).
        /// Intercepts non-numeric keystrokes (letters, symbols, punctuation, spaces) during TrickleDown
        /// to prevent them from ever entering the text field.
        /// </summary>
        private void OnNumericOnlyKeyDown(KeyDownEvent evt)
        {
            // Allow keyboard shortcuts (Ctrl/Cmd + C, V, A, X, Z)
            if (evt.actionKey) return;

            // Allow standard editing and navigation keys
            switch (evt.keyCode)
            {
                case KeyCode.Backspace:
                case KeyCode.Delete:
                case KeyCode.Tab:
                case KeyCode.LeftArrow:
                case KeyCode.RightArrow:
                case KeyCode.UpArrow:
                case KeyCode.DownArrow:
                case KeyCode.Home:
                case KeyCode.End:
                case KeyCode.Escape:
                    return;

                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    // Blur focused text field on enter so FocusOut normalizes the value
                    if (evt.target is VisualElement targetVe)
                    {
                        targetVe.Blur();
                    }
                    return;
            }

            // Strictly reject any character that is NOT a numeric digit [0-9]
            if (evt.character != '\0' && !char.IsDigit(evt.character))
            {
                evt.StopImmediatePropagation();
                evt.StopPropagation();
            }
        }

        /// <summary>
        /// Decrements card amount (minimum 1).
        /// </summary>
        private void OnMinusButtonClicked(ClickEvent evt, int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cardSelectedQuantities.Length) return;

            if (_cardSelectedQuantities[itemIndex] > 1)
            {
                _cardSelectedQuantities[itemIndex]--;
                UpdateCardLineTotal(itemIndex);
            }
        }

        /// <summary>
        /// Increments card amount (maximum 32).
        /// </summary>
        private void OnPlusButtonClicked(ClickEvent evt, int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cardSelectedQuantities.Length) return;

            if (_cardSelectedQuantities[itemIndex] < 32)
            {
                _cardSelectedQuantities[itemIndex]++;
                UpdateCardLineTotal(itemIndex);
            }
        }

        /// <summary>
        /// Handles interactive quantity text changes on market cards.
        /// Parses input, strips any non-digit characters (paste/IME defense),
        /// and clamps strictly between 1 and 32 to prevent economic exploits.
        /// </summary>
        private void OnCardQtyInputChanged(ChangeEvent<string> evt, int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cardSelectedQuantities.Length) return;
            if (_cardQtyInputs[itemIndex] == null) return;

            string raw = evt.newValue ?? string.Empty;
            string digitsOnly = string.Empty;
            for (int j = 0; j < raw.Length; j++)
            {
                if (char.IsDigit(raw[j]))
                {
                    digitsOnly += raw[j];
                }
            }

            // If non-digit characters were entered (e.g. pasted or IME), immediately strip them
            if (raw != digitsOnly)
            {
                string fallback = digitsOnly.Length > 0
                    ? digitsOnly
                    : (!string.IsNullOrEmpty(evt.previousValue) ? evt.previousValue : "1");
                _cardQtyInputs[itemIndex].SetValueWithoutNotify(fallback);
                digitsOnly = fallback;
            }

            // Allow field to be temporarily empty while the user is actively backspacing/typing
            if (string.IsNullOrEmpty(digitsOnly))
            {
                return;
            }

            if (int.TryParse(digitsOnly, out int parsedValue))
            {
                int clamped = Mathf.Clamp(parsedValue, 1, 32);
                _cardSelectedQuantities[itemIndex] = clamped;

                string clampedStr = ZeroAllocStringCache.Get(clamped);
                if (digitsOnly != clampedStr)
                {
                    _cardQtyInputs[itemIndex].SetValueWithoutNotify(clampedStr);
                }

                UpdateCardLineTotal(itemIndex);
            }
        }

        /// <summary>
        /// Resets the card input to minimum 1 if the user leaves the text field empty or invalid.
        /// </summary>
        private void OnCardQtyFocusOut(int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cardSelectedQuantities.Length) return;
            if (_cardQtyInputs[itemIndex] == null) return;

            if (!int.TryParse(_cardQtyInputs[itemIndex].value, out int parsed) || parsed < 1)
            {
                _cardSelectedQuantities[itemIndex] = 1;
                _cardQtyInputs[itemIndex].SetValueWithoutNotify("1");
                UpdateCardLineTotal(itemIndex);
            }
            else
            {
                int clamped = Mathf.Clamp(parsed, 1, 32);
                _cardSelectedQuantities[itemIndex] = clamped;
                _cardQtyInputs[itemIndex].SetValueWithoutNotify(ZeroAllocStringCache.Get(clamped));
                UpdateCardLineTotal(itemIndex);
            }
        }

        /// <summary>
        /// Updates the quantity input and line total for catalog card <paramref name="itemIndex"/>.
        /// </summary>
        private void UpdateCardLineTotal(int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= k_MockCatalog.Length) return;

            int qty = _cardSelectedQuantities[itemIndex];
            double lineTotal = qty * k_MockCatalog[itemIndex].UnitPrice;

            if (itemIndex < _cardQtyInputs.Length && _cardQtyInputs[itemIndex] != null)
            {
                string qtyStr = ZeroAllocStringCache.Get(qty);
                if (_cardQtyInputs[itemIndex].value != qtyStr)
                {
                    _cardQtyInputs[itemIndex].SetValueWithoutNotify(qtyStr);
                }
            }
            else if (itemIndex < _cardQtyLabels.Length && _cardQtyLabels[itemIndex] != null)
            {
                _cardQtyLabels[itemIndex].text = ZeroAllocStringCache.Get(qty);
            }

            if (itemIndex < _cardLineTotalLabels.Length && _cardLineTotalLabels[itemIndex] != null)
            {
                _cardLineTotalLabels[itemIndex].text = $"${lineTotal.ToString("N2", CultureInfo.InvariantCulture)}";
            }
        }

        /// <summary>
        /// Adds the current card's selected amount to the global shopping cart (clamped to max 32).
        /// Refreshes the floating pill and updates the slide-over drawer.
        /// </summary>
        private void OnAddToCartClicked(ClickEvent evt, int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= k_MockCatalog.Length || itemIndex >= _cartQuantities.Length) return;

            int qty = _cardSelectedQuantities[itemIndex];
            _cartQuantities[itemIndex] = Mathf.Clamp(_cartQuantities[itemIndex] + qty, 1, 32);

            RefreshCartUI();

            Debug.Log(
                $"[IronOS Market] Added {qty}x {k_MockCatalog[itemIndex].Name} to cart. " +
                $"Item Total: {_cartQuantities[itemIndex]}x, Cart Total: ${_cartSubtotal.ToString("N2", CultureInfo.InvariantCulture)} ({_cartTotalItems} items).");
        }

        // ── Drawer Stepper Handlers ──────────────────────────────────────────────

        /// <summary>
        /// Decrements cart quantity for item <paramref name="itemIndex"/>.
        /// If quantity reaches 0, the item row is hidden from the cart drawer.
        /// </summary>
        private void OnDrawerMinusClicked(ClickEvent evt, int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cartQuantities.Length) return;

            _cartQuantities[itemIndex] = Mathf.Max(0, _cartQuantities[itemIndex] - 1);
            RefreshCartUI();
        }

        /// <summary>
        /// Increments cart quantity for item <paramref name="itemIndex"/> up to limit (32).
        /// </summary>
        private void OnDrawerPlusClicked(ClickEvent evt, int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cartQuantities.Length) return;

            if (_cartQuantities[itemIndex] < 32)
            {
                _cartQuantities[itemIndex]++;
                RefreshCartUI();
            }
        }

        /// <summary>
        /// Handles interactive quantity text changes in the cart drawer.
        /// Parses input, strips any non-digit characters (paste/IME defense),
        /// and clamps strictly between 1 and 32, immediately refreshing the cart subtotal and total due.
        /// </summary>
        private void OnCartDrawerQtyInputChanged(ChangeEvent<string> evt, int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cartQuantities.Length) return;
            if (_drawerRowQtyInputs[itemIndex] == null) return;

            string raw = evt.newValue ?? string.Empty;
            string digitsOnly = string.Empty;
            for (int j = 0; j < raw.Length; j++)
            {
                if (char.IsDigit(raw[j]))
                {
                    digitsOnly += raw[j];
                }
            }

            // If non-digit characters were entered (e.g. pasted or IME), immediately strip them
            if (raw != digitsOnly)
            {
                string fallback = digitsOnly.Length > 0
                    ? digitsOnly
                    : (!string.IsNullOrEmpty(evt.previousValue) ? evt.previousValue : "1");
                _drawerRowQtyInputs[itemIndex].SetValueWithoutNotify(fallback);
                digitsOnly = fallback;
            }

            if (string.IsNullOrEmpty(digitsOnly))
            {
                return;
            }

            if (int.TryParse(digitsOnly, out int parsedValue))
            {
                int clamped = Mathf.Clamp(parsedValue, 1, 32);
                _cartQuantities[itemIndex] = clamped;

                string clampedStr = ZeroAllocStringCache.Get(clamped);
                if (digitsOnly != clampedStr)
                {
                    _drawerRowQtyInputs[itemIndex].SetValueWithoutNotify(clampedStr);
                }

                RefreshCartUI();
            }
        }

        /// <summary>
        /// Resets the cart row quantity to minimum 1 if the user leaves the text field empty or invalid.
        /// </summary>
        private void OnCartDrawerQtyFocusOut(int itemIndex)
        {
            if (itemIndex < 0 || itemIndex >= _cartQuantities.Length) return;
            if (_drawerRowQtyInputs[itemIndex] == null) return;

            if (!int.TryParse(_drawerRowQtyInputs[itemIndex].value, out int parsed) || parsed < 1)
            {
                _cartQuantities[itemIndex] = 1;
                _drawerRowQtyInputs[itemIndex].SetValueWithoutNotify("1");
                RefreshCartUI();
            }
            else
            {
                int clamped = Mathf.Clamp(parsed, 1, 32);
                _cartQuantities[itemIndex] = clamped;
                _drawerRowQtyInputs[itemIndex].SetValueWithoutNotify(ZeroAllocStringCache.Get(clamped));
                RefreshCartUI();
            }
        }

        // ── Floating Cart Pill & Drawer Controls ─────────────────────────────────

        /// <summary>
        /// Toggles the slide-over Cart Drawer visibility on the right side of the screen.
        /// </summary>
        private void OnFloatingCartClicked(ClickEvent evt)
        {
            ToggleCartDrawer();
        }

        /// <summary>
        /// Backward-compatible alias for header pill click.
        /// </summary>
        private void OnCartPillClicked(ClickEvent evt)
        {
            OnFloatingCartClicked(evt);
        }

        /// <summary>
        /// Closes the slide-over Cart Drawer.
        /// </summary>
        private void OnCartDrawerCloseClicked(ClickEvent evt)
        {
            CloseCartDrawer();
        }

        public void ToggleCartDrawer()
        {
            _isDrawerOpen = !_isDrawerOpen;
            if (_marketCartDrawer != null)
            {
                _marketCartDrawer.style.display = _isDrawerOpen ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_isDrawerOpen)
            {
                RefreshCartUI();
            }
        }

        public void OpenCartDrawer()
        {
            _isDrawerOpen = true;
            if (_marketCartDrawer != null)
            {
                _marketCartDrawer.style.display = DisplayStyle.Flex;
            }
            RefreshCartUI();
        }

        public void CloseCartDrawer()
        {
            _isDrawerOpen = false;
            if (_marketCartDrawer != null)
            {
                _marketCartDrawer.style.display = DisplayStyle.None;
            }
        }

        // ── Cart State Refresh & Zero-GC Telemetry ───────────────────────────────

        /// <summary>
        /// Synchronizes the Floating Cart Pill, Cart Drawer Header, Pre-instantiated Item Rows,
        /// Drawer Empty Notice, and Drawer Footer Total & Buy CTA.
        /// Zero managed allocations during updates.
        /// </summary>
        public void RefreshCartUI()
        {
            double grandTotal = 0.0;
            int totalItems = 0;

            int catalogLength = k_MockCatalog.Length;
            for (int i = 0; i < catalogLength; i++)
            {
                int qty = (i < _cartQuantities.Length) ? _cartQuantities[i] : 0;
                double lineCost = qty * k_MockCatalog[i].UnitPrice;
                grandTotal += lineCost;
                totalItems += qty;

                if (i < _drawerRowRoots.Length && _drawerRowRoots[i] != null)
                {
                    if (qty > 0)
                    {
                        _drawerRowRoots[i].style.display = DisplayStyle.Flex;
                        if (_drawerRowQtyInputs[i] != null)
                        {
                            string qtyStr = ZeroAllocStringCache.Get(qty);
                            if (_drawerRowQtyInputs[i].value != qtyStr)
                            {
                                _drawerRowQtyInputs[i].SetValueWithoutNotify(qtyStr);
                            }
                        }
                        else if (_drawerRowQuantities[i] != null)
                        {
                            _drawerRowQuantities[i].text = $"{qty}x";
                        }

                        if (_drawerRowSubtotals[i] != null)
                        {
                            _drawerRowSubtotals[i].text = $"${lineCost.ToString("N2", CultureInfo.InvariantCulture)}";
                        }
                    }
                    else
                    {
                        _drawerRowRoots[i].style.display = DisplayStyle.None;
                    }
                }
            }

            _cartSubtotal   = grandTotal;
            _cartTotalItems = totalItems;

            // 1. Floating Cart Pill Telemetry
            if (_floatingCartTotal != null)
            {
                _floatingCartTotal.text = $"${grandTotal.ToString("N2", CultureInfo.InvariantCulture)}";
            }

            if (_floatingCartBadge != null)
            {
                _floatingCartBadge.text = totalItems <= 99
                    ? ZeroAllocStringCache.Get(totalItems)
                    : "99+";
            }

            // 2. Slide-over Drawer Header & Empty Notice
            if (_cartDrawerItemCount != null)
            {
                _cartDrawerItemCount.text = $"({totalItems} {(totalItems == 1 ? "Item" : "Items")})";
            }

            if (_cartEmptyNotice != null)
            {
                _cartEmptyNotice.style.display = totalItems == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // 3. Drawer Footer Total Due & Buy Button
            if (_cartDrawerTotalDue != null)
            {
                _cartDrawerTotalDue.text = $"${grandTotal.ToString("N2", CultureInfo.InvariantCulture)}";
            }

            if (_buyOrderBtn != null)
            {
                _buyOrderBtn.text = $"BUY ORDER (${grandTotal.ToString("N2", CultureInfo.InvariantCulture)})";
            }
        }

        // ── Central Economy Balance Subscription & Live Header Update ───────────

        private void HandleBalanceChanged(int newBalance, int delta)
        {
            UpdatePlayerBalanceDisplay(newBalance);
        }

        /// <summary>
        /// Updates the sub-nav balance container (PlayerBalanceDisplay) using ZeroAllocCurrencyFormatter
        /// to display the exact formatted balance ($3,500.00) in high-contrast Win10 Excel Green (#107C41)
        /// on the #FFFFFF readout pill (LAW 2). Zero-GC bounded ring caching eliminates runtime heap allocations.
        /// </summary>
        private void UpdatePlayerBalanceDisplay(int balance = -1)
        {
            if (balance < 0)
            {
                balance = EconomyManager.Instance != null ? EconomyManager.Instance.CurrentBalance : 2500;
            }

            if (_playerBalanceDisplay != null)
            {
                Label symbolLabel = _playerBalanceSymbol
                                 ?? _playerBalanceDisplay.parent?.Q<Label>(null, "sim-balance-readout__symbol")
                                 ?? _playerBalanceDisplay.parent?.Q<Label>(null, "sim-balance-symbol");

                if (symbolLabel != null)
                {
                    symbolLabel.text = "$";
                    symbolLabel.style.color = new StyleColor(new Color32(16, 124, 65, 255));          // Win10 Excel Green #107C41
                    _playerBalanceDisplay.style.color = new StyleColor(new Color32(16, 124, 65, 255)); // Win10 Excel Green #107C41
                    ZeroAllocCurrencyFormatter.FormatAmount(_playerBalanceDisplay, balance);
                }
                else
                {
                    _playerBalanceDisplay.style.color = new StyleColor(new Color32(16, 124, 65, 255)); // Win10 Excel Green #107C41
                    ZeroAllocCurrencyFormatter.FormatCurrency(_playerBalanceDisplay, balance);
                }
            }
        }

        // ── Order Checkout Execution ─────────────────────────────────────────────

        /// <summary>
        /// Executes checkout for all items currently in the cart:
        ///   1. Validates funds against central EconomyManager authority.
        ///   2. Deducts cost via EconomyManager.Instance.Spend(totalCost, "Supplies Requisition").
        ///   3. Dispatches order to DeliveryManager.
        ///   4. Refreshes Floating Pill, Drawer, and Player Balance label without modifying local state if insufficient.
        /// </summary>
        private void OnBuyOrderClicked(ClickEvent evt)
        {
            if (_cartTotalItems <= 0)
            {
                Debug.Log("[IronOS Market] Cart is empty. Add items from the catalog first.");
                return;
            }

            int totalCost = (int)Math.Round(_cartSubtotal);

            // Check funds directly against EconomyManager single source of truth
            bool hasFunds = EconomyManager.Instance != null && EconomyManager.Instance.HasFunds(totalCost);

            if (hasFunds)
            {
                bool spendSuccess = EconomyManager.Instance.Spend(totalCost, "Supplies Requisition");
                if (!spendSuccess)
                {
                    Debug.LogWarning($"[IronOS Market] Spend failed for total {totalCost}.");
                    return;
                }

                int itemsPurchased = _cartTotalItems;

                // Build order delivery list before clearing cart
                List<CartItem> orderItems = null;
                if (DeliveryManager.Instance != null)
                {
                    orderItems = new List<CartItem>(k_MockCatalog.Length);
                    for (int i = 0; i < k_MockCatalog.Length; i++)
                    {
                        if (_cartQuantities[i] > 0)
                        {
                            MaterialType matType = (i == 1 || i == 2) ? MaterialType.Steel : MaterialType.Iron;
                            orderItems.Add(new CartItem(matType, _cartQuantities[i], (int)k_MockCatalog[i].UnitPrice));
                        }
                    }
                }

                // Clear cart quantities
                Array.Clear(_cartQuantities, 0, _cartQuantities.Length);

                // Synchronize UI
                RefreshCartUI();
                UpdatePlayerBalanceDisplay(EconomyManager.Instance.CurrentBalance);

                Debug.Log(
                    $"[IronOS Market] BUY ORDER EXECUTED! Purchased {itemsPurchased} items for ${totalCost}. " +
                    $"Remaining Balance: ${EconomyManager.Instance.CurrentBalance}.");

                // Dispatch order to logistics delivery manager
                if (DeliveryManager.Instance != null && orderItems != null && orderItems.Count > 0)
                {
                    DeliveryManager.Instance.SubmitOrder(orderItems);
                }
            }
            else
            {
                int available = EconomyManager.Instance != null ? EconomyManager.Instance.CurrentBalance : 0;
                Debug.LogWarning(
                    $"[IronOS Market] Insufficient funds for buy order! " +
                    $"Total Due: ${totalCost}, Available: ${available}.");

                // Existing visual rejection feedback without modifying local state
                if (_cartDrawerTotalDue != null)
                {
                    _cartDrawerTotalDue.style.color = new StyleColor(new Color32(248, 113, 113, 255)); // Red
                    _cartDrawerTotalDue.schedule.Execute(() =>
                    {
                        if (_cartDrawerTotalDue != null)
                            _cartDrawerTotalDue.style.color = new StyleColor(new Color32(16, 185, 129, 255)); // Emerald
                    }).StartingIn(600);
                }
            }
        }

        // ── Teardown ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Unregisters all events and prevents memory leaks (Lapsed Listener compliance).
        /// </summary>
        protected override void OnDispose()
        {
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
            }

            // Sever dock navigation callbacks
            _eventRegistry.Dispose();

            // Sever window controls callback
            _windowRegistry?.Dispose();
            _windowRegistry = null;

            // Sever card and drawer callbacks
            _marketCardRegistry?.Dispose();
            _marketCardRegistry = null;

            if (_mainContentArea != null)
            {
                _mainContentArea.Clear();
                _mainContentArea = null;
            }

            if (_currentActiveButton != null)
            {
                _currentActiveButton.RemoveFromClassList(NavButtonActiveClass);
                _currentActiveButton = null;
            }

            _btnMarket            = null;
            _btnManagement        = null;
            _btnBank              = null;
            _btnStart             = null;
            _clockLabel           = null;
            _currentViewId        = null;

            ClearMarketReferences();
            ClearManagementReferences();
            ClearBankReferences();
        }
    }
}
