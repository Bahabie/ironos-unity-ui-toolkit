// =============================================================================
// ManagementAppView.cs
// Iron Legacy: Industrial Rise
// Phase 4.1 — MANAGEMENT.app Window Shell, Sidebar, and Telemetry Header
// Phase 4.2 — Facility Overview Dashboard (2x2 Interactive Tycoon Grid)
// Phase 4.3 — Device Manager (Micro-Management & Overclocking Console)
// Phase 4.4 — License Grid (3-Column Store-Simulator Tab Bar & Card Grid)
// =============================================================================
//
// PURPOSE:
//   Passive View for the MANAGEMENT.app facility operations console.
//   Owns no business logic. Queries all VisualElement references ONCE during
//   BindUIElements() and exposes an imperative API driven by ManagementAppPresenter.
//
// UI TOOLKIT COMPLIANCE:
//   LAW 1: Operates on cloned VisualElement subtree; retains UIDocument ScreenSpaceOverlay.
//   LAW 2: 100% literal hex colors in USS, zero CSS variables.
//   LAW 3: Verifies child count > 0 after CloneTree.
//   LAW 4: ManagementAppPresenter owns event lifecycle and clean disposal.
//   Zero-GC: Zero runtime allocations in event callbacks or element queries.
//
// =============================================================================

using System;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Core;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Byte-sized identifier for the primary subsystem tabs in MANAGEMENT.app.
    /// </summary>
    public enum ManagementTabId : byte
    {
        Blueprints    = 0,
        Machinery     = 1,
        Facility      = 2,
        Automation    = 3,
        Overview      = 4,
        TechTree      = 5,
        RealEstate    = 6,
        DeviceManager = 7,

        // Backwards-compatible aliases
        Licenses      = 0,
        Upgrades      = 1,
        Expansion     = 2,
        Logistics     = 3
    }

    /// <summary>
    /// Byte-sized identifier for the horizontal category tabs in the Blueprint / Progression Grid.
    /// </summary>
    public enum LicenseTabId : byte
    {
        Blueprints = 0,
        Machinery  = 1,
        Facility   = 2,
        Automation = 3,

        // Backwards-compatible aliases
        Licenses   = 0,
        Upgrades   = 1,
        Expansion  = 2,
        Logistics  = 3
    }

    /// <summary>
    /// Operational power modes for the factory facility in Card C.
    /// </summary>
    public enum OperationalMode : byte
    {
        Eco       = 0,
        Normal    = 1,
        Overclock = 2
    }

    /// <summary>
    /// Filter mode for the Device Manager machine list.
    /// </summary>
    public enum DeviceFilterMode : byte
    {
        All     = 0,
        Running = 1,
        Blocked = 2
    }

    /// <summary>
    /// Passive View for the IronOS Facility Management window.
    /// Plain C# class implementing <see cref="IView"/> and <see cref="IDisposable"/>.
    /// </summary>
    public sealed class ManagementAppView : IView, IDisposable
    {
        // ── Root Container ───────────────────────────────────────────────────
        public VisualElement Root { get; private set; }

        // ── Window Chrome Elements ────────────────────────────────────────────
        private Button        _btnClose;

        // ── Phase 4.4 — Horizontal Category Tab Bar Elements ─────────────────
        private Button        _tabBtnBlueprints;
        private Button        _tabBtnMachinery;
        private Button        _tabBtnFacility;
        private Button        _tabBtnAutomation;

        // ── Phase 4.4, 4.5 & 4.6 — Blueprints, Machinery, Facility & Automation (6 Cards Each) ─
        public const int                   k_BlueprintCardCount  = 6;
        public const int                   k_MachineCardCount    = 6;
        public const int                   k_FacilityCardCount   = 6;
        public const int                   k_AutomationCardCount = 6;
        private VisualElement              _licenseGridContainer;
        private VisualElement              _gridBlueprints;
        private VisualElement              _gridMachinery;
        private VisualElement              _gridFacility;
        private VisualElement              _gridAutomation;
        private readonly Button[]          _blueprintBuyBtns     = new Button[k_BlueprintCardCount];
        private Button[]                   _blueprintUnlockBtns  => _blueprintBuyBtns;
        private readonly Button[]          _machineBuyBtns       = new Button[k_MachineCardCount];
        private readonly Button[]          _facilityBuyBtns      = new Button[k_FacilityCardCount];
        private readonly Button[]          _automationBuyBtns    = new Button[k_AutomationCardCount];

        // ── Inset Treasury Balance Readout ───────────────────────────────────
        private Label         _lblBalanceDisplay;
        private Label         _lblBalanceSymbol;

        // ── Device Manager Container ─────────────────────────────────────────
        private VisualElement _deviceManagerContainer;

        // Card A — Workshop Tier Elements
        private Label         _workshopTierTitle;
        private Label         _workshopTierBadge;
        private Label         _workshopLevelStatus;
        private VisualElement _workshopXpFill;
        private Label         _workshopXpLabel;
        private Label         _milestoneOrdersLabel;
        private Label         _milestoneCleanlinessLabel;
        private Label         _milestoneCapitalLabel;
        private Button        _btnUpgradeFacility;

        // Card B — Live Production Diagnostics Elements
        private Label         _diagnosticsBadge;
        private Button        _btnOpenDeviceManager;

        // Card C — Power Grid Elements
        private Label         _powerGridHeader;
        private Label         _powerGridBadge;
        private VisualElement _powerGridFill;
        private Button        _btnModeEco;
        private Button        _btnModeNormal;
        private Button        _btnModeOverclock;
        private Label         _powerGridCost;

        // Card D — Active Order Elements
        private Label         _activeOrderBadge;
        private Label         _activeOrderSummary;
        private VisualElement _activeOrderFill;
        private Label         _activeOrderQuotaLabel;
        private Button        _btnDispatchBatch;

        // ── Phase 4.3 — Device Manager Elements ──────────────────────────────
        // Left Column: Machine Directory
        private Button                   _filterBtnAll;
        private Button                   _filterBtnRunning;
        private Button                   _filterBtnBlocked;
        private readonly VisualElement[] _deviceRows  = new VisualElement[4];
        private readonly Label[]         _rowNames    = new Label[4];
        private readonly Label[]         _rowStatuses = new Label[4];
        private readonly Label[]         _rowClocks   = new Label[4];
        private readonly Label[]         _rowPowers   = new Label[4];
        private readonly Label[]         _rowBuffers  = new Label[4];

        // Right Column: Inspector & Overclocking Console
        private Label         _inspectorMachineName;
        private Label         _inspectorSerialCode;
        private Label         _inspectorStatusBadge;
        private Label         _inspectorStatBasePower;
        private Label         _inspectorStatBaseCycle;
        private Label         _inspectorStatHeatWear;
        private Label         _inspectorStatBufferLoad;
        private SliderInt     _overclockSlider;
        private Label         _targetSpeedLabel;
        private Label         _estPowerLabel;
        private Button        _btnTogglePower;
        private Button        _btnFlushBuffer;
        private Button        _btnApplyTuning;

        private EventRegistry _eventRegistry;
        private bool          _isDisposed;

        // ── Events to Presenter ──────────────────────────────────────────────
        public event Action<ManagementTabId>   OnTabSelected;
        public event Action                    OnCloseClicked;
        public event Action                    OnUpgradeFacilityClicked;
        public event Action                    OnOpenDeviceManagerClicked;
        public event Action<OperationalMode>   OnModeChanged;
        public event Action                    OnDispatchBatchClicked;

        // Phase 4.4, 4.5 & 4.6 License, Blueprint, Machinery, Facility & Automation Events
        public event Action<LicenseTabId>      OnLicenseTabSelected;
        public event Action<int>               OnLicensePurchaseClicked;
        public event Action<int>               OnBlueprintUnlockClicked;
        public event Action<int>               OnBlueprintBuyClicked;
        public event Action<int>               OnMachineBuyClicked;
        public event Action<int>               OnFacilityBuyClicked;
        public event Action<int>               OnAutomationBuyClicked;

        // Device Manager Specific Events
        public event Action<int>              OnDeviceRowClicked;
        public event Action<DeviceFilterMode> OnDeviceFilterClicked;
        public event Action<int>              OnOverclockSliderChanged;
        public event Action                   OnTogglePowerClicked;
        public event Action                   OnFlushBufferClicked;
        public event Action                   OnApplyTuningClicked;

        // ── CSS Class Constants (Literal / Interned) ─────────────────────────
        public const string NavBtnClass              = "management-nav-btn";
        public const string NavBtnActiveClass        = "management-nav-btn--active";
        public const string PillBtnActiveClass       = "management-pill-btn--active";
        public const string BadgeGreenClass          = "management-card__badge--green";
        public const string BadgeAmberClass          = "management-card__badge--amber";
        public const string BadgeRedClass            = "management-card__badge--red";
        public const string BadgeBlueClass           = "management-card__badge--blue";
        public const string FillAmberClass           = "management-progress-fill--amber";
        public const string FillBlueClass            = "management-progress-fill--blue";
        public const string DotAmberClass            = "management-telemetry-dot--amber";
        public const string DotGreenClass            = "management-telemetry-dot--green";

        // Phase 4.4 License Tab CSS Classes
        public const string TabBtnClass              = "management-tab-btn";
        public const string TabBtnActiveClass        = "management-tab-btn--active";
        public const string BuyBtnPurchasedClass     = "management-license-card__buy-btn--unlocked";
        public const string BuyBtnUnlockedClass      = "management-license-card__buy-btn--unlocked";
        public const string BuyBtnOwnedClass         = "management-license-card__buy-btn--owned";
        public const string GridHiddenClass          = "management-grid--hidden";

        // Device Manager CSS Classes
        public const string DeviceFilterActiveClass  = "device-filter-btn--active";
        public const string DeviceRowSelectedClass   = "device-row--selected";
        public const string DeviceStatusRunningClass = "device-status-badge--running";
        public const string DeviceStatusBlockedClass = "device-status-badge--blocked";
        public const string DeviceStatusIdleClass    = "device-status-badge--idle";
        public const string DeviceStatusOfflineClass = "device-status-badge--offline";

        /// <summary>
        /// Public accessor for the Blueprint card grid container.
        /// </summary>
        public VisualElement GridBlueprints => _gridBlueprints;

        /// <summary>
        /// Public accessor for the Machinery card grid container.
        /// </summary>
        public VisualElement GridMachinery => _gridMachinery;

        /// <summary>
        /// Public accessor for the Facility card grid container.
        /// </summary>
        public VisualElement GridFacility => _gridFacility;

        /// <summary>
        /// Public accessor for the Automation card grid container.
        /// </summary>
        public VisualElement GridAutomation => _gridAutomation;

        public Button TabBtnBlueprints => _tabBtnBlueprints;
        public Button TabBtnMachinery  => _tabBtnMachinery;
        public Button TabBtnFacility   => _tabBtnFacility;
        public Button TabBtnAutomation => _tabBtnAutomation;

        public Button[] BlueprintBuyButtons  => _blueprintBuyBtns;
        public Button[] MachineBuyButtons    => _machineBuyBtns;
        public Button[] FacilityBuyButtons   => _facilityBuyBtns;
        public Button[] AutomationBuyButtons => _automationBuyBtns;

        // ── Constructors ─────────────────────────────────────────────────────

        /// <summary>
        /// Constructs a <see cref="ManagementAppView"/> from a pre-instantiated root <see cref="VisualElement"/>.
        /// </summary>
        public ManagementAppView(VisualElement root)
        {
            if (root == null)
            {
                Debug.LogError("[ManagementAppView] Root VisualElement is null. LAW 3 violation.");
                return;
            }

            Root = root;
            BindUIElements(root);
        }

        /// <summary>
        /// Constructs a <see cref="ManagementAppView"/> by cloning a <see cref="VisualTreeAsset"/> into <paramref name="parent"/>.
        /// </summary>
        public ManagementAppView(VisualElement parent, VisualTreeAsset template)
        {
            if (template == null)
            {
                Debug.LogError("[ManagementAppView] VisualTreeAsset template is null. LAW 3 violation.");
                return;
            }

            VisualElement container = template.CloneTree();
            if (container.childCount == 0)
            {
                Debug.LogError("[ManagementAppView] CloneTree produced empty visual tree. LAW 3 violation.");
                return;
            }

            Root = container;
            if (parent != null)
            {
                container.style.flexGrow = 1f;
                container.style.width    = Length.Percent(100);
                container.style.height   = Length.Percent(100);
                parent.Add(container);
            }

            BindUIElements(Root);
        }

        // ── Element Binding ──────────────────────────────────────────────────

        /// <summary>
        /// Queries all named elements once and registers Zero-GC input callbacks.
        /// Strict Zero per-frame Q&lt;&gt; queries contract.
        /// </summary>
        public void BindUIElements(VisualElement root)
        {
            if (root == null) return;

            _eventRegistry?.Dispose();
            _eventRegistry = new EventRegistry();

            // NOTE: Legacy sidebar nav buttons (NavTab_Overview, etc.) have been purged from UXML.

            // Query Window Close Button
            _btnClose         = root.Q<Button>("WindowCloseBtn");

            // Query Phase 4.4 Horizontal Tab Bar Buttons (Rebranded)
            _tabBtnBlueprints = root.Q<Button>("TabBtn_Blueprints") ?? root.Q<Button>("TabBtn_Licenses");
            _tabBtnMachinery  = root.Q<Button>("TabBtn_Machinery")  ?? root.Q<Button>("TabBtn_Upgrades");
            _tabBtnFacility   = root.Q<Button>("TabBtn_Facility")   ?? root.Q<Button>("TabBtn_Expansion");
            _tabBtnAutomation = root.Q<Button>("TabBtn_Automation") ?? root.Q<Button>("TabBtn_Logistics");

            if (_tabBtnBlueprints == null) Debug.LogError("[ManagementAppView] TabBtn_Blueprints element not found in UXML.");
            if (_tabBtnMachinery == null)  Debug.LogError("[ManagementAppView] TabBtn_Machinery element not found in UXML.");
            if (_tabBtnFacility == null)   Debug.LogError("[ManagementAppView] TabBtn_Facility element not found in UXML.");
            if (_tabBtnAutomation == null) Debug.LogError("[ManagementAppView] TabBtn_Automation element not found in UXML.");

            // Query Phase 4.4 Container Visibility Targets
            _licenseGridContainer = root.Q<VisualElement>("LicenseGridContainer");
            _gridBlueprints       = root.Q<VisualElement>("Grid_Blueprints") ?? root.Q<VisualElement>("LicenseCardGrid");
            _gridMachinery        = root.Q<VisualElement>("Grid_Machinery");
            _gridFacility         = root.Q<VisualElement>("Grid_Facility");
            _gridAutomation       = root.Q<VisualElement>("Grid_Automation");

            if (_gridBlueprints == null) Debug.LogError("[ManagementAppView] Grid_Blueprints element not found in UXML.");
            if (_gridMachinery == null)  Debug.LogError("[ManagementAppView] Grid_Machinery element not found in UXML.");
            if (_gridFacility == null)   Debug.LogError("[ManagementAppView] Grid_Facility element not found in UXML.");
            if (_gridAutomation == null) Debug.LogError("[ManagementAppView] Grid_Automation element not found in UXML.");

            // Query Phase 4.4 Industrial Fastener Blueprint Unlock Buttons (6 Cards)
            for (int i = 0; i < k_BlueprintCardCount; i++)
            {
                _blueprintBuyBtns[i] = root.Q<Button>($"BtnUnlock_Permit{i + 1}")
                                    ?? root.Q<Button>($"LicenseBuyBtn_{i}");
            }

            // Query Phase 4.4 Workshop Machinery Buy Buttons (6 Cards)
            for (int i = 0; i < k_MachineCardCount; i++)
            {
                _machineBuyBtns[i] = root.Q<Button>($"BtnBuy_Machine{i + 1}");
            }

            // Query Phase 4.5 Workshop Facility Expansion Buy Buttons (6 Cards)
            for (int i = 0; i < k_FacilityCardCount; i++)
            {
                _facilityBuyBtns[i] = root.Q<Button>($"BtnBuy_Facility{i + 1}");
            }

            // Query Phase 4.6 Workshop Automation Buy Buttons (6 Cards)
            for (int i = 0; i < k_AutomationCardCount; i++)
            {
                _automationBuyBtns[i] = root.Q<Button>($"BtnBuy_Automation{i + 1}");
            }

            // Query Player Balance Display
            _lblBalanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            _lblBalanceSymbol  = root.Q<Label>(null, "sim-balance-readout__symbol")
                              ?? root.Q<Label>(null, "sim-balance-symbol");

            // Query Device Manager Container
            _deviceManagerContainer = root.Q<VisualElement>("DeviceManagerContainer");

            // Query Card A Elements
            _workshopTierTitle         = root.Q<Label>("WorkshopTierTitle");
            _workshopTierBadge         = root.Q<Label>("WorkshopTierBadge");
            _workshopLevelStatus       = root.Q<Label>("WorkshopLevelStatus");
            _workshopXpFill            = root.Q<VisualElement>("WorkshopXpFill");
            _workshopXpLabel           = root.Q<Label>("WorkshopXpLabel");
            _milestoneOrdersLabel      = root.Q<Label>("MilestoneOrdersLabel");
            _milestoneCleanlinessLabel = root.Q<Label>("MilestoneCleanlinessLabel");
            _milestoneCapitalLabel     = root.Q<Label>("MilestoneCapitalLabel");
            _btnUpgradeFacility        = root.Q<Button>("BtnUpgradeFacility");

            // Query Card B Elements
            _diagnosticsBadge          = root.Q<Label>("DiagnosticsBadge");
            _btnOpenDeviceManager      = root.Q<Button>("BtnOpenDeviceManager");

            // Query Card C Elements
            _powerGridHeader           = root.Q<Label>("PowerGridHeaderLabel");
            _powerGridBadge            = root.Q<Label>("PowerGridBadge");
            _powerGridFill             = root.Q<VisualElement>("PowerGridFill");
            _btnModeEco                = root.Q<Button>("BtnModeEco");
            _btnModeNormal             = root.Q<Button>("BtnModeNormal");
            _btnModeOverclock          = root.Q<Button>("BtnModeOverclock");
            _powerGridCost             = root.Q<Label>("PowerGridCostLabel");

            // Query Card D Elements
            _activeOrderBadge          = root.Q<Label>("ActiveOrderBadge");
            _activeOrderSummary        = root.Q<Label>("ActiveOrderSummary");
            _activeOrderFill           = root.Q<VisualElement>("ActiveOrderFill");
            _activeOrderQuotaLabel     = root.Q<Label>("ActiveOrderQuotaLabel");
            _btnDispatchBatch          = root.Q<Button>("BtnDispatchBatch");

            // Query Phase 4.3 Device Manager Left Column
            _filterBtnAll     = root.Q<Button>("FilterBtn_All");
            _filterBtnRunning = root.Q<Button>("FilterBtn_Running");
            _filterBtnBlocked = root.Q<Button>("FilterBtn_Blocked");

            for (int i = 0; i < 4; i++)
            {
                _deviceRows[i]  = root.Q<VisualElement>($"DeviceRow_{i}");
                _rowNames[i]    = root.Q<Label>($"DeviceRowName_{i}");
                _rowStatuses[i] = root.Q<Label>($"DeviceRowStatus_{i}");
                _rowClocks[i]   = root.Q<Label>($"DeviceRowClock_{i}");
                _rowPowers[i]   = root.Q<Label>($"DeviceRowPower_{i}");
                _rowBuffers[i]  = root.Q<Label>($"DeviceRowBuffer_{i}");
            }

            // Query Phase 4.3 Device Manager Right Column (Inspector)
            _inspectorMachineName    = root.Q<Label>("InspectorMachineName");
            _inspectorSerialCode     = root.Q<Label>("InspectorSerialCode");
            _inspectorStatusBadge    = root.Q<Label>("InspectorStatusBadge");
            _inspectorStatBasePower  = root.Q<Label>("InspectorStatBasePower");
            _inspectorStatBaseCycle  = root.Q<Label>("InspectorStatBaseCycle");
            _inspectorStatHeatWear   = root.Q<Label>("InspectorStatHeatWear");
            _inspectorStatBufferLoad = root.Q<Label>("InspectorStatBufferLoad");
            _overclockSlider         = root.Q<SliderInt>("OverclockSlider");
            _targetSpeedLabel        = root.Q<Label>("TargetSpeedLabel");
            _estPowerLabel           = root.Q<Label>("EstPowerLabel");
            _btnTogglePower          = root.Q<Button>("BtnTogglePower");
            _btnFlushBuffer          = root.Q<Button>("BtnFlushBuffer");
            _btnApplyTuning          = root.Q<Button>("BtnApplyTuning");

            // Enforce vibrant mint green on currency symbol
            if (_lblBalanceSymbol != null)
            {
                _lblBalanceSymbol.style.color = new StyleColor(new Color32(16, 124, 65, 255)); // Win10 Excel Green #107C41 (LAW 2)
            }

            // ── Register Named Callbacks via EventRegistry (Zero-GC, Lapsed Listener safe) ──

            // NOTE: Legacy sidebar navigation callbacks have been purged (Phase 4.8f).

            // Window Chrome
            if (_btnClose != null)
                _eventRegistry.Register<ClickEvent>(_btnClose, OnCloseButtonClicked);

            // Phase 4.4 Horizontal Tab Bar Callbacks (Zero-GC via UserArgs)
            if (_tabBtnBlueprints != null)
                _eventRegistry.Register<ClickEvent, LicenseTabId>(_tabBtnBlueprints, OnLicenseTabClickedCallback, LicenseTabId.Blueprints);
            else
                Debug.LogError("[ManagementAppView] TabBtn_Blueprints not found in UXML.");

            if (_tabBtnMachinery != null)
                _eventRegistry.Register<ClickEvent, LicenseTabId>(_tabBtnMachinery, OnLicenseTabClickedCallback, LicenseTabId.Machinery);
            else
                Debug.LogError("[ManagementAppView] TabBtn_Machinery not found in UXML.");

            if (_tabBtnFacility != null)
                _eventRegistry.Register<ClickEvent, LicenseTabId>(_tabBtnFacility, OnLicenseTabClickedCallback, LicenseTabId.Facility);
            else
                Debug.LogError("[ManagementAppView] TabBtn_Facility not found in UXML.");

            if (_tabBtnAutomation != null)
                _eventRegistry.Register<ClickEvent, LicenseTabId>(_tabBtnAutomation, OnLicenseTabClickedCallback, LicenseTabId.Automation);
            else
                Debug.LogError("[ManagementAppView] TabBtn_Automation not found in UXML.");

            // Phase 4.4 Industrial Fastener Blueprint Unlock Callbacks (Zero-GC via UserArgs)
            for (int i = 0; i < k_BlueprintCardCount; i++)
            {
                if (_blueprintBuyBtns[i] != null)
                {
                    _eventRegistry.Register<ClickEvent, int>(_blueprintBuyBtns[i], OnBlueprintUnlockClickedCallback, i);
                }
            }

            // Phase 4.4 Workshop Machinery Buy Callbacks (Zero-GC via UserArgs)
            for (int i = 0; i < k_MachineCardCount; i++)
            {
                if (_machineBuyBtns[i] != null)
                {
                    _eventRegistry.Register<ClickEvent, int>(_machineBuyBtns[i], OnMachineBuyClickedCallback, i);
                }
            }

            // Phase 4.5 Workshop Facility Expansion Buy Callbacks (Zero-GC via UserArgs)
            for (int i = 0; i < k_FacilityCardCount; i++)
            {
                if (_facilityBuyBtns[i] != null)
                {
                    _eventRegistry.Register<ClickEvent, int>(_facilityBuyBtns[i], OnFacilityBuyClickedCallback, i);
                }
            }

            // Phase 4.6 Workshop Automation Buy Callbacks (Zero-GC via UserArgs)
            for (int i = 0; i < k_AutomationCardCount; i++)
            {
                if (_automationBuyBtns[i] != null)
                {
                    _eventRegistry.Register<ClickEvent, int>(_automationBuyBtns[i], OnAutomationBuyClickedCallback, i);
                }
            }

            // Overview Dashboard Buttons
            if (_btnUpgradeFacility != null)
                _eventRegistry.Register<ClickEvent>(_btnUpgradeFacility, OnUpgradeFacilityButtonClicked);

            if (_btnOpenDeviceManager != null)
                _eventRegistry.Register<ClickEvent>(_btnOpenDeviceManager, OnOpenDeviceManagerButtonClicked);

            if (_btnModeEco != null)
                _eventRegistry.Register<ClickEvent>(_btnModeEco, OnModeEcoClicked);

            if (_btnModeNormal != null)
                _eventRegistry.Register<ClickEvent>(_btnModeNormal, OnModeNormalClicked);

            if (_btnModeOverclock != null)
                _eventRegistry.Register<ClickEvent>(_btnModeOverclock, OnModeOverclockClicked);

            if (_btnDispatchBatch != null)
                _eventRegistry.Register<ClickEvent>(_btnDispatchBatch, OnDispatchBatchButtonClicked);

            // Register Device Manager Callbacks (Zero Closure Allocation via UserArgs)
            if (_filterBtnAll != null)
                _eventRegistry.Register<ClickEvent, DeviceFilterMode>(_filterBtnAll, OnFilterClickedCallback, DeviceFilterMode.All);

            if (_filterBtnRunning != null)
                _eventRegistry.Register<ClickEvent, DeviceFilterMode>(_filterBtnRunning, OnFilterClickedCallback, DeviceFilterMode.Running);

            if (_filterBtnBlocked != null)
                _eventRegistry.Register<ClickEvent, DeviceFilterMode>(_filterBtnBlocked, OnFilterClickedCallback, DeviceFilterMode.Blocked);

            for (int i = 0; i < 4; i++)
            {
                if (_deviceRows[i] != null)
                {
                    _eventRegistry.Register<ClickEvent, int>(_deviceRows[i], OnDeviceRowClickedCallback, i);
                }
            }

            if (_overclockSlider != null)
                _eventRegistry.Register<ChangeEvent<int>>(_overclockSlider, OnOverclockSliderValueChanged);

            if (_btnTogglePower != null)
                _eventRegistry.Register<ClickEvent>(_btnTogglePower, OnTogglePowerClickedCallback);

            if (_btnFlushBuffer != null)
                _eventRegistry.Register<ClickEvent>(_btnFlushBuffer, OnFlushBufferClickedCallback);

            if (_btnApplyTuning != null)
                _eventRegistry.Register<ClickEvent>(_btnApplyTuning, OnApplyTuningClickedCallback);
        }

        // ── Public Imperative API ────────────────────────────────────────────

        /// <summary>
        /// Displays the specified subsystem or horizontal grid tab.
        /// </summary>
        public void ShowTab(ManagementTabId tab)
        {
            if (tab == ManagementTabId.Blueprints || tab == ManagementTabId.Machinery ||
                tab == ManagementTabId.Facility   || tab == ManagementTabId.Automation)
            {
                // Remove active from all 4 tabs
                _tabBtnBlueprints?.RemoveFromClassList(TabBtnActiveClass);
                _tabBtnMachinery?.RemoveFromClassList(TabBtnActiveClass);
                _tabBtnFacility?.RemoveFromClassList(TabBtnActiveClass);
                _tabBtnAutomation?.RemoveFromClassList(TabBtnActiveClass);

                // Add active to selected tab
                if (tab == ManagementTabId.Blueprints) _tabBtnBlueprints?.AddToClassList(TabBtnActiveClass);
                else if (tab == ManagementTabId.Machinery) _tabBtnMachinery?.AddToClassList(TabBtnActiveClass);
                else if (tab == ManagementTabId.Facility) _tabBtnFacility?.AddToClassList(TabBtnActiveClass);
                else if (tab == ManagementTabId.Automation) _tabBtnAutomation?.AddToClassList(TabBtnActiveClass);

                // Explicitly set style.display and hidden class for all 4 grids
                if (_gridBlueprints != null)
                {
                    bool show = (tab == ManagementTabId.Blueprints);
                    _gridBlueprints.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                    if (show) _gridBlueprints.RemoveFromClassList(GridHiddenClass);
                    else _gridBlueprints.AddToClassList(GridHiddenClass);
                }

                if (_gridMachinery != null)
                {
                    bool show = (tab == ManagementTabId.Machinery);
                    _gridMachinery.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                    if (show) _gridMachinery.RemoveFromClassList(GridHiddenClass);
                    else _gridMachinery.AddToClassList(GridHiddenClass);
                }

                if (_gridFacility != null)
                {
                    bool show = (tab == ManagementTabId.Facility);
                    _gridFacility.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                    if (show) _gridFacility.RemoveFromClassList(GridHiddenClass);
                    else _gridFacility.AddToClassList(GridHiddenClass);
                }

                if (_gridAutomation != null)
                {
                    bool show = (tab == ManagementTabId.Automation);
                    _gridAutomation.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                    if (show) _gridAutomation.RemoveFromClassList(GridHiddenClass);
                    else _gridAutomation.AddToClassList(GridHiddenClass);
                }

                if (_licenseGridContainer != null)
                {
                    _licenseGridContainer.style.display = DisplayStyle.Flex;
                }

                if (_deviceManagerContainer != null)
                {
                    _deviceManagerContainer.style.display = DisplayStyle.None;
                }
            }
            else if (tab == ManagementTabId.DeviceManager)
            {
                SetActiveTab(tab);
            }
        }

        /// <summary>
        /// Displays the specified horizontal store category tab.
        /// </summary>
        public void ShowTab(LicenseTabId tab)
        {
            ShowTab((ManagementTabId)(byte)tab);
        }

        /// <summary>
        /// Sets the active horizontal category tab and toggles container visibility.
        /// </summary>
        public void SetActiveLicenseTab(LicenseTabId tab)
        {
            ShowTab((ManagementTabId)(byte)tab);
        }

        /// <summary>
        /// Marks a blueprint card as unlocked by swapping button text to "UNLOCKED",
        /// disabling interaction, and applying the unlocked styling class.
        /// </summary>
        public void SetBlueprintUnlocked(int index)
        {
            if (index < 0 || index >= k_BlueprintCardCount) return;

            if (_blueprintUnlockBtns[index] != null)
            {
                _blueprintUnlockBtns[index].text = "UNLOCKED";
                _blueprintUnlockBtns[index].SetEnabled(false);
                _blueprintUnlockBtns[index].AddToClassList(BuyBtnUnlockedClass);
            }
        }

        /// <summary>
        /// Alias to SetBlueprintUnlocked for standard store API compatibility.
        /// </summary>
        public void SetBlueprintOwned(int index) => SetBlueprintUnlocked(index);

        /// <summary>
        /// Marks a workshop machine card as owned by updating button text to "OWNED",
        /// disabling interaction, and applying the owned styling class.
        /// </summary>
        public void SetMachineOwned(int index)
        {
            if (index < 0 || index >= k_MachineCardCount) return;

            if (_machineBuyBtns[index] != null)
            {
                _machineBuyBtns[index].text = "OWNED";
                _machineBuyBtns[index].SetEnabled(false);
                _machineBuyBtns[index].AddToClassList(BuyBtnOwnedClass);
            }
        }

        /// <summary>
        /// Flashes the machine buy button red when a purchase is rejected due to insufficient funds.
        /// </summary>
        public void FlashMachineButtonRejection(int index)
        {
            if (index < 0 || index >= k_MachineCardCount) return;
            var btn = _machineBuyBtns[index];
            if (btn == null) return;

            btn.style.backgroundColor = new StyleColor(new Color32(239, 68, 68, 255));
            btn.schedule.Execute(() =>
            {
                if (btn != null)
                {
                    btn.style.backgroundColor = new StyleColor(new Color32(16, 185, 129, 255));
                }
            }).StartingIn(500);
        }

        /// <summary>
        /// Marks a facility expansion card as acquired by updating button text to "OWNED",
        /// disabling interaction, and applying the owned styling class.
        /// </summary>
        public void SetFacilityOwned(int index)
        {
            if (index < 0 || index >= k_FacilityCardCount) return;

            if (_facilityBuyBtns[index] != null)
            {
                _facilityBuyBtns[index].text = "OWNED";
                _facilityBuyBtns[index].SetEnabled(false);
                _facilityBuyBtns[index].AddToClassList(BuyBtnOwnedClass);
            }
        }

        /// <summary>
        /// Flashes the facility buy button red when an expansion purchase is rejected due to insufficient funds.
        /// </summary>
        public void FlashFacilityButtonRejection(int index)
        {
            if (index < 0 || index >= k_FacilityCardCount) return;
            var btn = _facilityBuyBtns[index];
            if (btn == null) return;

            btn.style.backgroundColor = new StyleColor(new Color32(239, 68, 68, 255));
            btn.schedule.Execute(() =>
            {
                if (btn != null)
                {
                    btn.style.backgroundColor = new StyleColor(new Color32(16, 185, 129, 255));
                }
            }).StartingIn(500);
        }

        /// <summary>
        /// Marks an automation tech card as acquired by updating button text to "OWNED",
        /// disabling interaction, and applying the owned styling class.
        /// </summary>
        public void SetAutomationOwned(int index)
        {
            if (index < 0 || index >= k_AutomationCardCount) return;

            if (_automationBuyBtns[index] != null)
            {
                _automationBuyBtns[index].text = "OWNED";
                _automationBuyBtns[index].SetEnabled(false);
                _automationBuyBtns[index].AddToClassList(BuyBtnOwnedClass);
            }
        }

        /// <summary>
        /// Flashes the automation buy button red when a purchase is rejected due to insufficient funds.
        /// </summary>
        public void FlashAutomationButtonRejection(int index)
        {
            if (index < 0 || index >= k_AutomationCardCount) return;
            var btn = _automationBuyBtns[index];
            if (btn == null) return;

            btn.style.backgroundColor = new StyleColor(new Color32(239, 68, 68, 255));
            btn.schedule.Execute(() =>
            {
                if (btn != null)
                {
                    btn.style.backgroundColor = new StyleColor(new Color32(16, 185, 129, 255));
                }
            }).StartingIn(500);
        }



        /// <summary>
        /// Flashes the balance readout red when an attempted purchase exceeds available funds.
        /// </summary>
        public void FlashBalanceRejection()
        {
            if (_lblBalanceDisplay != null)
            {
                _lblBalanceDisplay.style.color = new StyleColor(new Color32(239, 68, 68, 255));
                _lblBalanceDisplay.schedule.Execute(() =>
                {
                    if (_lblBalanceDisplay != null)
                    {
                        _lblBalanceDisplay.style.color = new StyleColor(new Color32(16, 124, 65, 255)); // Win10 Excel Green #107C41 (LAW 2)
                    }
                }).StartingIn(500);
            }
        }

        /// <summary>
        /// Marks a license card as purchased by swapping button text and applying disabled styling.
        /// </summary>
        public void SetLicensePurchased(int cardIndex)
        {
            SetBlueprintUnlocked(cardIndex);
        }

        /// <summary>
        /// Updates a blueprint card's buy button text (e.g., for price formatting).
        /// </summary>
        public void SetLicenseBuyButtonText(int cardIndex, string text)
        {
            if (cardIndex < 0 || cardIndex >= k_BlueprintCardCount) return;
            if (_blueprintUnlockBtns[cardIndex] != null && text != null)
            {
                _blueprintUnlockBtns[cardIndex].text = text;
            }
        }

        /// <summary>
        /// Sets the enabled/disabled state of a blueprint unlock button.
        /// </summary>
        public void SetLicenseBuyButtonEnabled(int cardIndex, bool enabled)
        {
            if (cardIndex < 0 || cardIndex >= k_BlueprintCardCount) return;
            _blueprintUnlockBtns[cardIndex]?.SetEnabled(enabled);
        }

        /// <summary>
        /// Toggles subsystem container visibility for Device Manager.
        /// Post-Phase 4.8f: Legacy sidebar/overview containers have been purged.
        /// </summary>
        public void SetActiveTab(ManagementTabId tab)
        {
            if (tab == ManagementTabId.DeviceManager)
            {
                if (_licenseGridContainer != null)
                    _licenseGridContainer.style.display = DisplayStyle.None;

                if (_deviceManagerContainer != null)
                    _deviceManagerContainer.style.display = DisplayStyle.Flex;
            }
            else
            {
                // Default: show the store grids, hide Device Manager
                if (_licenseGridContainer != null)
                    _licenseGridContainer.style.display = DisplayStyle.Flex;

                if (_deviceManagerContainer != null)
                    _deviceManagerContainer.style.display = DisplayStyle.None;
            }
        }

        /// <summary>
        /// Updates operational mode pill switcher active styles.
        /// </summary>
        public void SetOperationalMode(OperationalMode mode)
        {
            if (_btnModeEco       != null) _btnModeEco.RemoveFromClassList(PillBtnActiveClass);
            if (_btnModeNormal    != null) _btnModeNormal.RemoveFromClassList(PillBtnActiveClass);
            if (_btnModeOverclock != null) _btnModeOverclock.RemoveFromClassList(PillBtnActiveClass);

            switch (mode)
            {
                case OperationalMode.Eco:
                    _btnModeEco?.AddToClassList(PillBtnActiveClass);
                    break;
                case OperationalMode.Normal:
                    _btnModeNormal?.AddToClassList(PillBtnActiveClass);
                    break;
                case OperationalMode.Overclock:
                    _btnModeOverclock?.AddToClassList(PillBtnActiveClass);
                    break;
            }
        }

        /// <summary>
        /// Updates Card C Power Grid telemetry and visual indicators.
        /// </summary>
        public void UpdatePowerGrid(string headerText, string badgeText, float loadPct, string costText, bool isWarning)
        {
            if (_powerGridHeader != null && headerText != null) _powerGridHeader.text = headerText;
            if (_powerGridBadge  != null && badgeText != null)  _powerGridBadge.text  = badgeText;
            if (_powerGridCost   != null && costText != null)   _powerGridCost.text   = costText;

            if (_powerGridFill != null)
            {
                _powerGridFill.style.width = Length.Percent(loadPct);
                if (isWarning)
                {
                    _powerGridFill.RemoveFromClassList(FillBlueClass);
                    _powerGridFill.AddToClassList(FillAmberClass);
                }
                else
                {
                    _powerGridFill.RemoveFromClassList(FillAmberClass);
                    _powerGridFill.AddToClassList(FillBlueClass);
                }
            }

            if (_powerGridBadge != null)
            {
                if (isWarning)
                {
                    _powerGridBadge.RemoveFromClassList(BadgeBlueClass);
                    _powerGridBadge.AddToClassList(BadgeAmberClass);
                }
                else
                {
                    _powerGridBadge.RemoveFromClassList(BadgeAmberClass);
                    _powerGridBadge.AddToClassList(BadgeBlueClass);
                }
            }


        }

        /// <summary>
        /// Updates Card A Workshop Tier progression elements.
        /// </summary>
        public void UpdateFacilityTier(
            string tierTitle,
            string badgeText,
            string levelStatus,
            float  xpPct,
            string xpLabel,
            string capitalMilestone,
            bool   canUpgrade,
            string buttonText)
        {
            if (_workshopTierTitle     != null && tierTitle != null)     _workshopTierTitle.text     = tierTitle;
            if (_workshopTierBadge     != null && badgeText != null)     _workshopTierBadge.text     = badgeText;
            if (_workshopLevelStatus   != null && levelStatus != null)   _workshopLevelStatus.text   = levelStatus;
            if (_workshopXpFill        != null)                          _workshopXpFill.style.width = Length.Percent(xpPct);
            if (_workshopXpLabel       != null && xpLabel != null)       _workshopXpLabel.text       = xpLabel;
            if (_milestoneCapitalLabel != null && capitalMilestone != null) _milestoneCapitalLabel.text = capitalMilestone;

            if (_btnUpgradeFacility != null)
            {
                _btnUpgradeFacility.SetEnabled(canUpgrade);
                if (buttonText != null) _btnUpgradeFacility.text = buttonText;
            }
        }

        /// <summary>
        /// Updates Card D Active Requisition Order elements.
        /// </summary>
        public void UpdateActiveOrder(
            string summary,
            string quotaText,
            float  progressPct,
            string badgeText,
            bool   canDispatch,
            string dispatchBtnText)
        {
            if (_activeOrderSummary    != null && summary != null)        _activeOrderSummary.text    = summary;
            if (_activeOrderQuotaLabel != null && quotaText != null)      _activeOrderQuotaLabel.text = quotaText;
            if (_activeOrderFill       != null)                           _activeOrderFill.style.width= Length.Percent(progressPct);
            if (_activeOrderBadge      != null && badgeText != null)      _activeOrderBadge.text      = badgeText;

            if (_btnDispatchBatch != null)
            {
                _btnDispatchBatch.SetEnabled(canDispatch);
                if (dispatchBtnText != null) _btnDispatchBatch.text = dispatchBtnText;
            }
        }

        /// <summary>
        /// Updates the treasury balance readout using a pre-formatted zero-GC string reference.
        /// </summary>
        public void UpdateBalance(string formattedAmount)
        {
            if (_lblBalanceDisplay != null)
            {
                _lblBalanceDisplay.text = formattedAmount;
            }
        }

        /// <summary>
        /// Updates the treasury balance readout directly with zero heap allocations.
        /// </summary>
        public void UpdateBalance(int amount)
        {
            if (_lblBalanceDisplay != null)
            {
                ZeroAllocCurrencyFormatter.FormatSingle(_lblBalanceDisplay, amount);
            }
        }



        // ── Device Manager Imperative Methods ────────────────────────────────

        /// <summary>
        /// Sets active style on the selected machine row and deselects all others.
        /// </summary>
        public void SetSelectedDeviceRow(int selectedIndex)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_deviceRows[i] == null) continue;
                if (i == selectedIndex)
                {
                    _deviceRows[i].AddToClassList(DeviceRowSelectedClass);
                }
                else
                {
                    _deviceRows[i].RemoveFromClassList(DeviceRowSelectedClass);
                }
            }
        }

        /// <summary>
        /// Sets active filter button style across All, Running, and Blocked filters.
        /// </summary>
        public void SetDeviceFilterMode(DeviceFilterMode filter)
        {
            _filterBtnAll?.RemoveFromClassList(DeviceFilterActiveClass);
            _filterBtnRunning?.RemoveFromClassList(DeviceFilterActiveClass);
            _filterBtnBlocked?.RemoveFromClassList(DeviceFilterActiveClass);

            switch (filter)
            {
                case DeviceFilterMode.All:
                    _filterBtnAll?.AddToClassList(DeviceFilterActiveClass);
                    break;
                case DeviceFilterMode.Running:
                    _filterBtnRunning?.AddToClassList(DeviceFilterActiveClass);
                    break;
                case DeviceFilterMode.Blocked:
                    _filterBtnBlocked?.AddToClassList(DeviceFilterActiveClass);
                    break;
            }
        }

        /// <summary>
        /// Sets the visibility of a machine directory row in the list view.
        /// </summary>
        public void SetDeviceRowVisibility(int rowIndex, bool isVisible)
        {
            if (rowIndex >= 0 && rowIndex < 4 && _deviceRows[rowIndex] != null)
            {
                _deviceRows[rowIndex].style.display = isVisible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>
        /// Updates the telemetry text and status badge for a single machine directory row.
        /// </summary>
        public void UpdateDeviceRow(
            int    index,
            string name,
            string statusText,
            string statusBadgeClass,
            string clockText,
            string powerText,
            string bufferText)
        {
            if (index < 0 || index >= 4) return;

            if (_rowNames[index] != null && name != null)
                _rowNames[index].text = name;

            if (_rowStatuses[index] != null && statusText != null)
            {
                _rowStatuses[index].text = statusText;
                _rowStatuses[index].RemoveFromClassList(DeviceStatusRunningClass);
                _rowStatuses[index].RemoveFromClassList(DeviceStatusBlockedClass);
                _rowStatuses[index].RemoveFromClassList(DeviceStatusIdleClass);
                _rowStatuses[index].RemoveFromClassList(DeviceStatusOfflineClass);

                if (statusBadgeClass != null)
                {
                    _rowStatuses[index].AddToClassList(statusBadgeClass);
                }
            }

            if (_rowClocks[index]  != null && clockText != null)  _rowClocks[index].text  = clockText;
            if (_rowPowers[index]  != null && powerText != null)  _rowPowers[index].text  = powerText;
            if (_rowBuffers[index] != null && bufferText != null) _rowBuffers[index].text = bufferText;
        }

        /// <summary>
        /// Fully populates the Hero Inspection Card for the currently selected machine.
        /// </summary>
        public void UpdateInspector(
            string name,
            string serial,
            string statusText,
            string statusBadgeClass,
            string basePower,
            string baseCycle,
            string heatWear,
            string bufferLoad,
            int    sliderValue,
            string speedText,
            string estPowerText,
            string toggleBtnText)
        {
            if (_inspectorMachineName != null && name != null)
                _inspectorMachineName.text = name;

            if (_inspectorSerialCode != null && serial != null)
                _inspectorSerialCode.text = serial;

            UpdateInspectorStatus(statusText, statusBadgeClass, toggleBtnText);

            if (_inspectorStatBasePower  != null && basePower != null)  _inspectorStatBasePower.text  = basePower;
            if (_inspectorStatBaseCycle  != null && baseCycle != null)  _inspectorStatBaseCycle.text  = baseCycle;
            if (_inspectorStatHeatWear   != null && heatWear != null)   _inspectorStatHeatWear.text   = heatWear;
            if (_inspectorStatBufferLoad != null && bufferLoad != null) _inspectorStatBufferLoad.text = bufferLoad;

            if (_overclockSlider != null)
            {
                _overclockSlider.SetValueWithoutNotify(sliderValue);
            }

            UpdateOverclockReadout(speedText, estPowerText);
        }

        /// <summary>
        /// Updates the real-time speed and power consumption prediction labels.
        /// </summary>
        public void UpdateOverclockReadout(string speedText, string estPowerText)
        {
            if (_targetSpeedLabel != null && speedText != null)     _targetSpeedLabel.text = speedText;
            if (_estPowerLabel    != null && estPowerText != null) _estPowerLabel.text    = estPowerText;
        }

        /// <summary>
        /// Updates the inspector status badge and emergency power button label.
        /// </summary>
        public void UpdateInspectorStatus(string statusText, string statusBadgeClass, string toggleBtnText)
        {
            if (_inspectorStatusBadge != null && statusText != null)
            {
                _inspectorStatusBadge.text = statusText;
                _inspectorStatusBadge.RemoveFromClassList(DeviceStatusRunningClass);
                _inspectorStatusBadge.RemoveFromClassList(DeviceStatusBlockedClass);
                _inspectorStatusBadge.RemoveFromClassList(DeviceStatusIdleClass);
                _inspectorStatusBadge.RemoveFromClassList(DeviceStatusOfflineClass);

                if (statusBadgeClass != null)
                {
                    _inspectorStatusBadge.AddToClassList(statusBadgeClass);
                }
            }

            if (_btnTogglePower != null && toggleBtnText != null)
            {
                _btnTogglePower.text = toggleBtnText;
            }
        }

        /// <summary>
        /// Updates the inspector buffer load metric readout.
        /// </summary>
        public void UpdateInspectorBuffer(string bufferLoad)
        {
            if (_inspectorStatBufferLoad != null && bufferLoad != null)
            {
                _inspectorStatBufferLoad.text = bufferLoad;
            }
        }

        // ── Named Callbacks (Routing to Presenter) ────────────────────────────

        // NOTE: Legacy sidebar tab callbacks (OnOverviewTabClicked, etc.) purged in Phase 4.8f.

        private void OnCloseButtonClicked(ClickEvent evt)
        {
            OnCloseClicked?.Invoke();
        }

        private void OnUpgradeFacilityButtonClicked(ClickEvent evt)
        {
            OnUpgradeFacilityClicked?.Invoke();
        }

        private void OnOpenDeviceManagerButtonClicked(ClickEvent evt)
        {
            OnOpenDeviceManagerClicked?.Invoke();
        }

        private void OnModeEcoClicked(ClickEvent evt)
        {
            OnModeChanged?.Invoke(OperationalMode.Eco);
        }

        private void OnModeNormalClicked(ClickEvent evt)
        {
            OnModeChanged?.Invoke(OperationalMode.Normal);
        }

        private void OnModeOverclockClicked(ClickEvent evt)
        {
            OnModeChanged?.Invoke(OperationalMode.Overclock);
        }

        private void OnDispatchBatchButtonClicked(ClickEvent evt)
        {
            OnDispatchBatchClicked?.Invoke();
        }


        public void OnTabClicked(ManagementTabId tab)
        {
            OnTabSelected?.Invoke(tab);
            if (tab == ManagementTabId.Blueprints || tab == ManagementTabId.Machinery ||
                tab == ManagementTabId.Facility   || tab == ManagementTabId.Automation)
            {
                OnLicenseTabSelected?.Invoke((LicenseTabId)(byte)tab);
            }
        }

        // Phase 4.4 License Tab UserArgs Callback
        private void OnLicenseTabClickedCallback(ClickEvent evt, LicenseTabId tabId)
        {
            OnLicenseTabSelected?.Invoke(tabId);
            OnTabSelected?.Invoke((ManagementTabId)(byte)tabId);
        }

        // Phase 4.4 Fastener Blueprint Unlock UserArgs Callback
        private void OnBlueprintUnlockClickedCallback(ClickEvent evt, int cardIndex)
        {
            OnBlueprintBuyClicked?.Invoke(cardIndex);
            OnBlueprintUnlockClicked?.Invoke(cardIndex);
            OnLicensePurchaseClicked?.Invoke(cardIndex);
        }

        // Phase 4.4 Workshop Machinery Buy UserArgs Callback
        private void OnMachineBuyClickedCallback(ClickEvent evt, int machineIndex)
        {
            OnMachineBuyClicked?.Invoke(machineIndex);
        }

        // Phase 4.5 Workshop Facility Buy UserArgs Callback
        private void OnFacilityBuyClickedCallback(ClickEvent evt, int facilityIndex)
        {
            OnFacilityBuyClicked?.Invoke(facilityIndex);
        }

        // Phase 4.6 Workshop Automation Buy UserArgs Callback
        private void OnAutomationBuyClickedCallback(ClickEvent evt, int automationIndex)
        {
            OnAutomationBuyClicked?.Invoke(automationIndex);
        }



        // Device Manager UserArgs Callbacks
        private void OnFilterClickedCallback(ClickEvent evt, DeviceFilterMode mode)
        {
            OnDeviceFilterClicked?.Invoke(mode);
        }

        private void OnDeviceRowClickedCallback(ClickEvent evt, int rowIndex)
        {
            OnDeviceRowClicked?.Invoke(rowIndex);
        }

        private void OnOverclockSliderValueChanged(ChangeEvent<int> evt)
        {
            OnOverclockSliderChanged?.Invoke(evt.newValue);
        }

        private void OnTogglePowerClickedCallback(ClickEvent evt)
        {
            OnTogglePowerClicked?.Invoke();
        }

        private void OnFlushBufferClickedCallback(ClickEvent evt)
        {
            OnFlushBufferClicked?.Invoke();
        }

        private void OnApplyTuningClickedCallback(ClickEvent evt)
        {
            OnApplyTuningClicked?.Invoke();
        }

        // ── Teardown ─────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            _eventRegistry?.Dispose();
            _eventRegistry = null;

            OnTabSelected              = null;
            OnCloseClicked             = null;
            OnUpgradeFacilityClicked   = null;
            OnOpenDeviceManagerClicked = null;
            OnModeChanged              = null;
            OnDispatchBatchClicked     = null;

            OnLicenseTabSelected       = null;
            OnLicensePurchaseClicked   = null;
            OnBlueprintUnlockClicked   = null;
            OnBlueprintBuyClicked      = null;
            OnMachineBuyClicked        = null;
            OnFacilityBuyClicked       = null;
            OnAutomationBuyClicked     = null;

            OnDeviceRowClicked         = null;
            OnDeviceFilterClicked      = null;
            OnOverclockSliderChanged   = null;
            OnTogglePowerClicked       = null;
            OnFlushBufferClicked       = null;
            OnApplyTuningClicked       = null;

            _btnClose                  = null;
            _lblBalanceDisplay         = null;
            _lblBalanceSymbol          = null;
            _deviceManagerContainer    = null;


            _tabBtnBlueprints          = null;
            _tabBtnMachinery           = null;
            _tabBtnFacility            = null;
            _tabBtnAutomation          = null;
            _licenseGridContainer      = null;
            _gridBlueprints            = null;
            _gridMachinery             = null;
            _gridFacility              = null;
            _gridAutomation            = null;

            for (int i = 0; i < k_BlueprintCardCount; i++)
            {
                _blueprintUnlockBtns[i] = null;
            }

            for (int i = 0; i < k_MachineCardCount; i++)
            {
                _machineBuyBtns[i] = null;
            }

            for (int i = 0; i < k_FacilityCardCount; i++)
            {
                _facilityBuyBtns[i] = null;
            }

            for (int i = 0; i < k_AutomationCardCount; i++)
            {
                _automationBuyBtns[i] = null;
            }

            _workshopTierTitle         = null;
            _workshopTierBadge         = null;
            _workshopLevelStatus       = null;
            _workshopXpFill            = null;
            _workshopXpLabel           = null;
            _milestoneOrdersLabel      = null;
            _milestoneCleanlinessLabel = null;
            _milestoneCapitalLabel     = null;
            _btnUpgradeFacility        = null;

            _diagnosticsBadge          = null;
            _btnOpenDeviceManager      = null;

            _powerGridHeader           = null;
            _powerGridBadge            = null;
            _powerGridFill             = null;
            _btnModeEco                = null;
            _btnModeNormal             = null;
            _btnModeOverclock          = null;
            _powerGridCost             = null;

            _activeOrderBadge          = null;
            _activeOrderSummary        = null;
            _activeOrderFill           = null;
            _activeOrderQuotaLabel     = null;
            _btnDispatchBatch          = null;

            _filterBtnAll              = null;
            _filterBtnRunning          = null;
            _filterBtnBlocked          = null;

            for (int i = 0; i < 4; i++)
            {
                _deviceRows[i]  = null;
                _rowNames[i]    = null;
                _rowStatuses[i] = null;
                _rowClocks[i]   = null;
                _rowPowers[i]   = null;
                _rowBuffers[i]  = null;
            }

            _inspectorMachineName      = null;
            _inspectorSerialCode       = null;
            _inspectorStatusBadge      = null;
            _inspectorStatBasePower    = null;
            _inspectorStatBaseCycle    = null;
            _inspectorStatHeatWear     = null;
            _inspectorStatBufferLoad   = null;
            _overclockSlider           = null;
            _targetSpeedLabel          = null;
            _estPowerLabel             = null;
            _btnTogglePower            = null;
            _btnFlushBuffer            = null;
            _btnApplyTuning            = null;

            Root                       = null;
        }
    }
}
