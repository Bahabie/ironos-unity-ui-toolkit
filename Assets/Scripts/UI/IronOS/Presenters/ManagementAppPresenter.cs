// =============================================================================
// ManagementAppPresenter.cs
// Iron Legacy: Industrial Rise
// Phase 4.1 — MANAGEMENT.app Window Shell, Sidebar, and Telemetry Header
// Phase 4.2 — Facility Overview Dashboard (2x2 Interactive Tycoon Grid)
// Phase 4.3 — Device Manager (Micro-Management & Overclocking Console)
// Phase 4.4 — License Grid (3-Column Store-Simulator Tab Bar & Card Grid)
// =============================================================================
//
// PURPOSE:
//   Presenter driving the MANAGEMENT.app facility operations console.
//   Coordinates subsystem tab selection, telemetry synchronization,
//   workshop tier progression, operational power shifter, order fulfillment,
//   machine directory filtering, micro-telemetry inspection, overclock tuning,
//   license category tab switching, and license purchase authorization.
//
// LAPSED LISTENER COMPLIANCE (LAW 4):
//   Subscribes in Initialize() to EconomyManager.Instance.OnBalanceChanged
//   and view callbacks. Unsubscribes cleanly in OnDispose().
//
// ZERO-GC:
//   Uses pre-cached balance strings, precomputed overclock calculation tables,
//   pre-allocated license price strings, and ZeroAllocStringCache /
//   ZeroAllocCurrencyFormatter to prevent heap allocations.
//
// =============================================================================

using System;
using System.Globalization;
using UnityEngine;
using IronLegacy.Economy;
using IronLegacy.Logistics;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.UI.IronOS.Views;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Operational status of an individual factory device.
    /// </summary>
    public enum MachineOperationalStatus : byte
    {
        Running = 0,
        Blocked = 1,
        Idle    = 2,
        Offline = 3
    }

    /// <summary>
    /// Telemetry and specification data for a factory device.
    /// </summary>
    public struct MachineTelemetryData
    {
        public string                   Name;
        public string                   Serial;
        public MachineOperationalStatus Status;
        public float                    BasePowerKw;
        public string                   BaseCycleText;
        public string                   HeatWearText;
        public int                      BufferCurrent;
        public int                      BufferMax;
        public int                      ClockPercent;
    }

    /// <summary>
    /// Static data record for a store license card.
    /// </summary>
    public struct LicenseData
    {
        public int    Price;
        public int    RequiredLevel;
        public bool   IsPurchased;
    }

    /// <summary>
    /// Static data record for an industrial manufacturing machine card.
    /// </summary>
    public struct MachineryItemData
    {
        public string Name;
        public int    Price;
        public int    RequiredTier;
        public bool   IsOwned;
    }

    /// <summary>
    /// Static data record for an industrial real estate and workshop facility expansion card.
    /// </summary>
    public struct FacilityExpansionData
    {
        public string Name;
        public int    Price;
        public int    RequiredTier;
        public bool   IsOwned;
    }

    /// <summary>
    /// Static data record for an industrial factory automation and conveyor technology card.
    /// </summary>
    public struct AutomationTechData
    {
        public string Name;
        public int    Price;
        public int    RequiredTier;
        public bool   IsOwned;
    }


    /// <summary>
    /// Presenter driving the MANAGEMENT.app window shell and navigation tabs.
    /// Extends <see cref="BasePresenter"/> for strict lifecycle enforcement.
    /// </summary>
    public sealed class ManagementAppPresenter : BasePresenter
    {
        private readonly ManagementAppView _view;
        private ManagementTabId            _currentTab = ManagementTabId.Blueprints;

        // Tycoon State
        private int             _currentWorkshopTier = 1;
        private const int       k_UpgradeCost        = 1000;
        private OperationalMode _currentMode         = OperationalMode.Normal;
        private int             _orderUnits          = 34;
        private const int       k_TargetOrderUnits   = 50;
        private const int       k_DispatchReward     = 450;
        private bool            _isOrderDispatched   = false;

        // Phase 4.3 — Device Manager State
        private readonly MachineTelemetryData[] _machines = new MachineTelemetryData[4];
        private int                             _selectedMachineIndex = 0;
        private DeviceFilterMode                _currentFilterMode    = DeviceFilterMode.All;
        private int                             _currentSliderValue   = 100;

        // Phase 4.4 — Blueprint / License Grid State
        private LicenseTabId                    _currentLicenseTab = LicenseTabId.Blueprints;
        public const int                        k_BlueprintCount   = 6;
        public const int                        k_LicenseCardCount = k_BlueprintCount;
        private readonly LicenseData[]          _licenses          = new LicenseData[k_BlueprintCount];

        // Phase 4.4 — Workshop Machinery State
        public const int                        k_MachineryCount   = 6;
        private readonly MachineryItemData[]    _machinery         = new MachineryItemData[k_MachineryCount];

        // Phase 4.5 — Workshop Facility Expansion State
        public const int                         k_FacilityCount    = 6;
        private readonly FacilityExpansionData[] _facilities        = new FacilityExpansionData[k_FacilityCount];

        // Phase 4.6 — Factory Automation Technology State
        public const int                         k_AutomationCount  = 6;
        private readonly AutomationTechData[]   _automation        = new AutomationTechData[k_AutomationCount];


        /// <summary>
        /// Gets the currently active subsystem tab.
        /// </summary>
        public ManagementTabId CurrentTab => _currentTab;

        /// <summary>
        /// Gets the current facility workshop progression tier.
        /// </summary>
        public int CurrentWorkshopTier => _currentWorkshopTier;

        /// <summary>
        /// Gets the current facility operational power mode.
        /// </summary>
        public OperationalMode CurrentOperationalMode => _currentMode;

        /// <summary>
        /// Gets the current units finished in the active batch work order.
        /// </summary>
        public int OrderUnits => _orderUnits;

        /// <summary>
        /// Gets whether the active work order batch has been dispatched.
        /// </summary>
        public bool IsOrderDispatched => _isOrderDispatched;

        /// <summary>
        /// Gets the index of the currently selected machine (0 to 3).
        /// </summary>
        public int SelectedMachineIndex => _selectedMachineIndex;

        /// <summary>
        /// Gets the active device directory filter mode.
        /// </summary>
        public DeviceFilterMode CurrentFilterMode => _currentFilterMode;

        /// <summary>
        /// Gets the current overclock slider frequency setting for the selected machine.
        /// </summary>
        public int CurrentSliderValue => _currentSliderValue;

        /// <summary>
        /// Gets the currently active license category tab.
        /// </summary>
        public LicenseTabId CurrentLicenseTab => _currentLicenseTab;

        /// <summary>
        /// Retrieves telemetry state for a machine by index.
        /// </summary>
        public MachineTelemetryData GetMachine(int index) => _machines[index];

        /// <summary>
        /// Retrieves license purchase state for a card by index.
        /// </summary>
        public LicenseData GetLicense(int index) => _licenses[index];

        /// <summary>
        /// Checks whether a blueprint has been unlocked.
        /// </summary>
        public bool IsBlueprintUnlocked(int index) => index >= 0 && index < k_BlueprintCount && _licenses[index].IsPurchased;

        /// <summary>
        /// Retrieves machinery data for a card by index.
        /// </summary>
        public MachineryItemData GetMachinery(int index) => _machinery[index];

        /// <summary>
        /// Checks whether a workshop machine has been acquired.
        /// </summary>
        public bool IsMachineOwned(int index) => index >= 0 && index < k_MachineryCount && _machinery[index].IsOwned;

        /// <summary>
        /// Retrieves facility expansion data for a card by index.
        /// </summary>
        public FacilityExpansionData GetFacility(int index) => _facilities[index];

        /// <summary>
        /// Checks whether a facility expansion has been acquired.
        /// </summary>
        public bool IsFacilityOwned(int index) => index >= 0 && index < k_FacilityCount && _facilities[index].IsOwned;

        /// <summary>
        /// Retrieves automation technology data for a card by index.
        /// </summary>
        public AutomationTechData GetAutomation(int index) => _automation[index];

        /// <summary>
        /// Checks whether an automation technology has been acquired.
        /// </summary>
        public bool IsAutomationOwned(int index) => index >= 0 && index < k_AutomationCount && _automation[index].IsOwned;


        /// <summary>
        /// Raised when the active subsystem tab changes.
        /// </summary>
        public event Action<ManagementTabId> OnTabChanged;

        /// <summary>
        /// Raised when the facility tier is upgraded.
        /// </summary>
        public event Action<int> OnWorkshopTierUpgraded;

        /// <summary>
        /// Raised when the operational power mode changes.
        /// </summary>
        public event Action<OperationalMode> OnOperationalModeChanged;

        /// <summary>
        /// Raised when a completed work order batch is dispatched.
        /// </summary>
        public event Action<int> OnBatchDispatched;

        /// <summary>
        /// Raised when the window close button is pressed.
        /// </summary>
        public event Action OnCloseRequested;

        // Phase 4.3 Device Manager Events
        /// <summary>
        /// Raised when a machine is selected in the directory list.
        /// </summary>
        public event Action<int> OnDeviceSelected;

        /// <summary>
        /// Raised when a clock frequency tuning configuration is committed.
        /// </summary>
        public event Action<int, int> OnDeviceTuningApplied;

        /// <summary>
        /// Raised when a machine's power state is toggled (emergency shutdown / restore).
        /// </summary>
        public event Action<int, MachineOperationalStatus> OnDevicePowerToggled;

        /// <summary>
        /// Raised when a machine's output buffer is flushed.
        /// </summary>
        public event Action<int> OnDeviceBufferFlushed;

        /// <summary>
        /// Raised when the machine directory filter mode changes.
        /// </summary>
        public event Action<DeviceFilterMode> OnDeviceFilterChanged;

        // Phase 4.4 License & Machinery Grid Events
        /// <summary>
        /// Raised when the license category tab changes.
        /// </summary>
        public event Action<LicenseTabId> OnLicenseTabChanged;

        /// <summary>
        /// Raised when a license is successfully purchased.
        /// </summary>
        public event Action<int> OnLicensePurchased;

        /// <summary>
        /// Raised when a fastener blueprint is successfully unlocked.
        /// </summary>
        public event Action<int> OnBlueprintUnlocked;

        /// <summary>
        /// Raised when a workshop machine is successfully acquired.
        /// </summary>
        public event Action<int> OnMachinePurchased;

        /// <summary>
        /// Raised when a facility expansion is successfully acquired.
        /// </summary>
        public event Action<int> OnFacilityPurchased;

        /// <summary>
        /// Raised when an automation technology is successfully acquired.
        /// </summary>
        public event Action<int> OnAutomationPurchased;


        // ── Bounded Ring Cache for Formatted Currency Strings (Zero-GC) ──────
        private const int k_BalanceRingSize = 32;
        private static readonly int[]    s_cachedBalanceKeys    = new int[k_BalanceRingSize];
        private static readonly string[] s_cachedBalanceStrings = new string[k_BalanceRingSize];
        private static int s_balanceRingPtr = 0;

        // ── Phase 4.3 Pre-Allocated String Tables (Zero-GC) ─────────────────
        private static readonly float[]    s_machineBasePowers      = new float[4] { 45.0f, 65.0f, 90.0f, 30.0f };
        private static readonly string[]   s_targetSpeedStrings     = new string[151];
        private static readonly string[,]  s_estPowerStrings        = new string[4, 151];
        private static readonly string[]   s_clockStrings           = new string[151];
        private static readonly string[,]  s_powerRowStrings        = new string[4, 151];
        private static readonly string[]   s_bufferRowStrings       = new string[17];
        private static readonly string[]   s_bufferInspectorStrings = new string[17];

        // ── Phase 4.4 Pre-Allocated Blueprint Unlock Price Strings (Zero-GC) ─
        private static readonly string[] s_licenseBuyStrings = new string[k_BlueprintCount];
        private static readonly int[]    s_licensePrices     = new int[k_BlueprintCount]
            { 350, 1200, 2400, 5500, 8200, 15000 };
        private static readonly int[]    s_licenseLevelReqs  = new int[k_BlueprintCount]
            { 1, 2, 2, 3, 3, 4 };

        // ── Phase 4.4 Pre-Allocated Machinery Price & Specification Tables (Zero-GC)
        private static readonly string[] s_machineryBuyStrings = new string[k_MachineryCount];
        private static readonly int[]    s_machineryPrices     = new int[k_MachineryCount]
            { 850, 1400, 3200, 6000, 11500, 18000 };
        private static readonly int[]    s_machineryTierReqs   = new int[k_MachineryCount]
            { 1, 1, 2, 2, 3, 3 };
        private static readonly string[] s_machineryNames      = new string[k_MachineryCount]
        {
            "AUTOMATIC WIRE STRAIGHTENER WS-02",
            "HIGH-SPEED WIRE CUTTER NC-100",
            "HEAVY MECHANICAL FORGING PRESS FP-01",
            "INDUCTION HEAT-TREATING KILN HT-40",
            "CONTINUOUS GALVANIZING BATH GB-12",
            "ROTARY TUMBLING & PACKING LINE PK-05"
        };

        // ── Phase 4.5 Pre-Allocated Facility Expansion Price & Specification Tables (Zero-GC)
        private static readonly string[] s_facilityBuyStrings = new string[k_FacilityCount];
        private static readonly int[]    s_facilityPrices     = new int[k_FacilityCount]
            { 1500, 3500, 7200, 12000, 20000, 45000 };
        private static readonly int[]    s_facilityTierReqs   = new int[k_FacilityCount]
            { 1, 2, 2, 3, 3, 4 };
        private static readonly string[] s_facilityNames      = new string[k_FacilityCount]
        {
            "BAY-02: HEAVY FORGING HALL",
            "HIGH-VOLTAGE SUBSTATION T-01",
            "BAY-03: GALVANIZING & FINISHING WING",
            "HYDRAULIC LOADING DOCK A-02",
            "AUTOMATED RAW SPOOL STORAGE YARD",
            "METROPOLITAN INDUSTRIAL PARK TITLE"
        };

        // ── Phase 4.6 Pre-Allocated Automation Price & Specification Tables (Zero-GC)
        private static readonly string[] s_automationBuyStrings = new string[k_AutomationCount];
        private static readonly int[]    s_automationPrices     = new int[k_AutomationCount]
            { 1100, 2200, 4800, 9500, 16500, 32000 };
        private static readonly int[]    s_automationTierReqs   = new int[k_AutomationCount]
            { 1, 1, 2, 2, 3, 3 };
        private static readonly string[] s_automationNames      = new string[k_AutomationCount]
        {
            "SERIES-1 CONVEYOR NETWORKS (MK-1)",
            "PNEUMATIC DEFECT DIVERTER GATE",
            "OVERHEAD MAGNETIC GANTRY HOIST",
            "SERIES-2 ACCELERATOR ROLLERS (MK-2)",
            "LASER SCANNING PROFILER & QC RIG",
            "ROBOTIC PALLETIZING CELL RP-60"
        };


        // ── Interned String Constants (Zero-GC) ──────────────────────────────
        private const string k_Tier1Title           = "WORKSHOP PROGRESSION // TIER 1";
        private const string k_Tier1Badge           = "EXPANDABLE";
        private const string k_Tier1Status          = "Level 1: Veteran Apprentice Workshop";
        private const string k_Tier1Xp              = "EXPERIENCE PROGRESSION: 75%";
        private const string k_Tier1CapitalNeed     = "Required Capital: $1,200.00 / $1,000.00";
        private const string k_Tier1BtnText         = "UPGRADE FACILITY ($1,000.00)";

        private const string k_Tier2Title           = "WORKSHOP PROGRESSION // TIER 2";
        private const string k_Tier2Badge           = "ADVANCED";
        private const string k_Tier2Status          = "Level 2: Automated Assembly Hub";
        private const string k_Tier2Xp              = "EXPERIENCE PROGRESSION: 100% (MAX)";
        private const string k_Tier2CapitalMet      = "Required Capital: MET [✓]";
        private const string k_Tier2BtnText         = "MAX TIER ACTIVE";

        private const string k_OrderSummary         = "Hardware Depot: Standard 0.4mm Construction Nails";
        private const string k_OrderQuotaInitial    = "34 / 50 Units Finished (68%)";
        private const string k_OrderBadgeInitial    = "IN PROGRESS";
        private const string k_OrderBtnInitial      = "DISPATCH FINISHED CRATE ($450.00)";

        private const string k_OrderQuotaComplete   = "50 / 50 Units Finished (100%)";
        private const string k_OrderBadgeComplete   = "COMPLETED";
        private const string k_OrderBtnComplete     = "CRATE DISPATCHED (+$450.00)";

        private const string k_EcoHeader            = "ENERGY LOAD // 384 kW / 600 kW";
        private const string k_EcoBadge             = "64% LOAD";
        private const string k_EcoCost              = "EST. RUNNING COST: $68.00 / CYCLE";

        private const string k_NormalHeader         = "ENERGY LOAD // 480 kW / 600 kW";
        private const string k_NormalBadge          = "80% LOAD";
        private const string k_NormalCost           = "EST. RUNNING COST: $85.00 / CYCLE";

        private const string k_OverclockHeader      = "ENERGY LOAD // 570 kW / 600 kW";
        private const string k_OverclockBadge       = "95% LOAD (OVERLOAD RISK)";
        private const string k_OverclockCost        = "EST. RUNNING COST: $136.00 / CYCLE";

        private const string k_LicensePurchased     = "PURCHASED";

        static ManagementAppPresenter()
        {
            for (int i = 0; i < k_BalanceRingSize; i++)
            {
                s_cachedBalanceKeys[i] = -1;
            }

            // Pre-allocate Phase 4.3 strings for clocks 50% to 200% (151 values)
            for (int i = 0; i <= 150; i++)
            {
                int clock = 50 + i;
                float multiplier = clock / 100f;
                s_targetSpeedStrings[i] = string.Format(CultureInfo.InvariantCulture, "TARGET SPEED: {0}% ({1:F2}x)", clock, multiplier);
                s_clockStrings[i]       = string.Format(CultureInfo.InvariantCulture, "CLOCK: {0}%", clock);

                float powFactor = Mathf.Pow(multiplier, 1.6f);
                for (int m = 0; m < 4; m++)
                {
                    float baseP = s_machineBasePowers[m];
                    float estP  = baseP * powFactor;
                    s_estPowerStrings[m, i] = string.Format(CultureInfo.InvariantCulture, "EST. POWER CONSUMPTION: {0:F1} kW (Base) → {1:F1} kW", baseP, estP);
                    s_powerRowStrings[m, i] = string.Format(CultureInfo.InvariantCulture, "POWER: {0} kW", Mathf.RoundToInt(estP));
                }
            }

            // Pre-allocate buffer strings for 0 to 16 units
            for (int b = 0; b <= 16; b++)
            {
                s_bufferRowStrings[b]       = string.Format(CultureInfo.InvariantCulture, "BUFFER: {0}/16", b);
                s_bufferInspectorStrings[b] = string.Format(CultureInfo.InvariantCulture, "{0} / 16 Units", b);
            }

            // Pre-allocate Phase 4.4 blueprint unlock button text strings
            for (int i = 0; i < k_BlueprintCount; i++)
            {
                s_licenseBuyStrings[i] = string.Format(CultureInfo.InvariantCulture, "${0:N2} Unlock", s_licensePrices[i]);
            }

            // Pre-allocate Phase 4.4 machinery buy button text strings
            for (int i = 0; i < k_MachineryCount; i++)
            {
                s_machineryBuyStrings[i] = string.Format(CultureInfo.InvariantCulture, "${0:N2} Buy", s_machineryPrices[i]);
            }

            // Pre-allocate Phase 4.5 facility buy button text strings
            for (int i = 0; i < k_FacilityCount; i++)
            {
                s_facilityBuyStrings[i] = string.Format(CultureInfo.InvariantCulture, "${0:N2} Expand", s_facilityPrices[i]);
            }

            // Pre-allocate Phase 4.6 automation buy button text strings
            for (int i = 0; i < k_AutomationCount; i++)
            {
                s_automationBuyStrings[i] = string.Format(CultureInfo.InvariantCulture, "${0:N2} Unlock", s_automationPrices[i]);
            }

        }

        // ── Constructor ──────────────────────────────────────────────────────

        /// <summary>
        /// Constructs a presenter for the specified <paramref name="view"/>.
        /// </summary>
        public ManagementAppPresenter(ManagementAppView view)
        {
            _view = view;

            // Initialize Phase 4.3 Machine Telemetry Database
            _machines[0] = new MachineTelemetryData
            {
                Name          = "WIRE STRAIGHTENER WS-01",
                Serial        = "SERIAL: WS-01-8841-URP",
                Status        = MachineOperationalStatus.Running,
                BasePowerKw   = 45.0f,
                BaseCycleText = "2.5 sec",
                HeatWearText  = "32°C [STABLE]",
                BufferCurrent = 8,
                BufferMax     = 16,
                ClockPercent  = 100
            };

            _machines[1] = new MachineTelemetryData
            {
                Name          = "CUTTING PRESS CP-02",
                Serial        = "SERIAL: CP-02-4102-URP",
                Status        = MachineOperationalStatus.Blocked,
                BasePowerKw   = 65.0f,
                BaseCycleText = "1.8 sec",
                HeatWearText  = "48°C [ELEVATED]",
                BufferCurrent = 16,
                BufferMax     = 16,
                ClockPercent  = 100
            };

            _machines[2] = new MachineTelemetryData
            {
                Name          = "SHAPING FORGE SF-01",
                Serial        = "SERIAL: SF-01-1904-URP",
                Status        = MachineOperationalStatus.Running,
                BasePowerKw   = 90.0f,
                BaseCycleText = "3.2 sec",
                HeatWearText  = "38°C [STABLE]",
                BufferCurrent = 4,
                BufferMax     = 16,
                ClockPercent  = 100
            };

            _machines[3] = new MachineTelemetryData
            {
                Name          = "GALVANIZING BATH GB-01",
                Serial        = "SERIAL: GB-01-7719-URP",
                Status        = MachineOperationalStatus.Idle,
                BasePowerKw   = 30.0f,
                BaseCycleText = "4.0 sec",
                HeatWearText  = "24°C [COLD]",
                BufferCurrent = 0,
                BufferMax     = 16,
                ClockPercent  = 100
            };

            // Initialize Phase 4.4 Blueprint Data
            for (int i = 0; i < k_BlueprintCount; i++)
            {
                _licenses[i] = new LicenseData
                {
                    Price         = s_licensePrices[i],
                    RequiredLevel = s_licenseLevelReqs[i],
                    IsPurchased   = false
                };
            }

            // Initialize Phase 4.4 Machinery Data
            for (int i = 0; i < k_MachineryCount; i++)
            {
                _machinery[i] = new MachineryItemData
                {
                    Name         = s_machineryNames[i],
                    Price        = s_machineryPrices[i],
                    RequiredTier = s_machineryTierReqs[i],
                    IsOwned      = false
                };
            }

            // Initialize Phase 4.5 Facility Expansion Data
            for (int i = 0; i < k_FacilityCount; i++)
            {
                _facilities[i] = new FacilityExpansionData
                {
                    Name         = s_facilityNames[i],
                    Price        = s_facilityPrices[i],
                    RequiredTier = s_facilityTierReqs[i],
                    IsOwned      = false
                };
            }

            // Initialize Phase 4.6 Automation Data
            for (int i = 0; i < k_AutomationCount; i++)
            {
                _automation[i] = new AutomationTechData
                {
                    Name         = s_automationNames[i],
                    Price        = s_automationPrices[i],
                    RequiredTier = s_automationTierReqs[i],
                    IsOwned      = false
                };
            }

        }

        // ── Presenter Lifecycle ──────────────────────────────────────────────

        /// <summary>
        /// Initializes the presenter, binds view events, and connects to EconomyManager.
        /// Strict Lapsed Listener compliance: all subscriptions mirror OnDispose().
        /// </summary>
        public override void Initialize()
        {
            base.Initialize();

            if (_view == null) return;

            // Wire view callbacks
            _view.OnTabSelected              += HandleTabSelected;
            _view.OnCloseClicked             += HandleCloseClicked;
            _view.OnUpgradeFacilityClicked   += HandleUpgradeFacilityClicked;
            _view.OnOpenDeviceManagerClicked += HandleOpenDeviceManagerClicked;
            _view.OnModeChanged              += HandleModeChanged;
            _view.OnDispatchBatchClicked     += HandleDispatchBatchClicked;

            // Wire Phase 4.3 Device Manager callbacks
            _view.OnDeviceRowClicked         += HandleDeviceRowClicked;
            _view.OnDeviceFilterClicked      += HandleDeviceFilterClicked;
            _view.OnOverclockSliderChanged   += HandleOverclockSliderChanged;
            _view.OnTogglePowerClicked       += HandleTogglePowerClicked;
            _view.OnFlushBufferClicked       += HandleFlushBufferClicked;
            _view.OnApplyTuningClicked       += HandleApplyTuningClicked;

            // Wire Phase 4.4, 4.5 & 4.6 License, Blueprint, Machinery, Facility, and Automation callbacks
            _view.OnLicenseTabSelected       += HandleLicenseTabSelected;
            _view.OnBlueprintBuyClicked      += HandleBlueprintBuyClicked;
            _view.OnMachineBuyClicked        += HandleMachineBuyClicked;
            _view.OnFacilityBuyClicked       += HandleFacilityBuyClicked;
            _view.OnAutomationBuyClicked     += HandleAutomationBuyClicked;

            // Initialize Phase 4.4 Category Tab (Blueprints is active by default)
            _currentLicenseTab = LicenseTabId.Blueprints;
            _currentTab = ManagementTabId.Blueprints;
            _view.ShowTab(_currentLicenseTab);

            // Initialize Card A Workshop Tier State
            bool hasUpgradeFunds = (EconomyManager.Instance != null)
                ? EconomyManager.Instance.HasFunds(k_UpgradeCost)
                : true;

            _view.UpdateFacilityTier(
                k_Tier1Title,
                k_Tier1Badge,
                k_Tier1Status,
                75f,
                k_Tier1Xp,
                k_Tier1CapitalNeed,
                hasUpgradeFunds,
                k_Tier1BtnText);

            // Initialize Card C Power Grid State (Normal Mode default)
            _view.SetOperationalMode(OperationalMode.Normal);
            _view.UpdatePowerGrid(k_NormalHeader, k_NormalBadge, 80f, k_NormalCost, false);

            // Initialize Card D Active Order State
            _view.UpdateActiveOrder(k_OrderSummary, k_OrderQuotaInitial, 68f, k_OrderBadgeInitial, true, k_OrderBtnInitial);

            // Initialize Phase 4.3 Device Manager Visuals
            for (int i = 0; i < 4; i++)
            {
                UpdateRowVisuals(i);
            }
            _view.SetSelectedDeviceRow(_selectedMachineIndex);
            _view.SetDeviceFilterMode(_currentFilterMode);
            RefreshInspectorForSelectedMachine();

            // Connect to EconomyManager for live balance updates
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged += HandleBalanceChanged;
                UpdateBalance(EconomyManager.Instance.CurrentBalance);
            }
            else
            {
                // Standalone or mock fallback balance ($12,450.00)
                UpdateBalance(12450);
            }
        }

        /// <summary>
        /// Cleans up event listeners and severs strong references to prevent memory leaks.
        /// </summary>
        protected override void OnDispose()
        {
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
            }

            if (_view != null)
            {
                _view.OnTabSelected              -= HandleTabSelected;
                _view.OnCloseClicked             -= HandleCloseClicked;
                _view.OnUpgradeFacilityClicked   -= HandleUpgradeFacilityClicked;
                _view.OnOpenDeviceManagerClicked -= HandleOpenDeviceManagerClicked;
                _view.OnModeChanged              -= HandleModeChanged;
                _view.OnDispatchBatchClicked     -= HandleDispatchBatchClicked;

                _view.OnDeviceRowClicked         -= HandleDeviceRowClicked;
                _view.OnDeviceFilterClicked      -= HandleDeviceFilterClicked;
                _view.OnOverclockSliderChanged   -= HandleOverclockSliderChanged;
                _view.OnTogglePowerClicked       -= HandleTogglePowerClicked;
                _view.OnFlushBufferClicked       -= HandleFlushBufferClicked;
                _view.OnApplyTuningClicked       -= HandleApplyTuningClicked;

                _view.OnLicenseTabSelected       -= HandleLicenseTabSelected;
                _view.OnBlueprintBuyClicked      -= HandleBlueprintBuyClicked;
                _view.OnMachineBuyClicked        -= HandleMachineBuyClicked;
                _view.OnFacilityBuyClicked       -= HandleFacilityBuyClicked;
                _view.OnAutomationBuyClicked     -= HandleAutomationBuyClicked;

                _view.Dispose();
            }

            OnTabChanged             = null;
            OnWorkshopTierUpgraded   = null;
            OnOperationalModeChanged = null;
            OnBatchDispatched        = null;
            OnCloseRequested         = null;

            OnDeviceSelected         = null;
            OnDeviceTuningApplied    = null;
            OnDevicePowerToggled     = null;
            OnDeviceBufferFlushed    = null;
            OnDeviceFilterChanged    = null;

            OnLicenseTabChanged      = null;
            OnLicensePurchased       = null;
            OnBlueprintUnlocked      = null;
            OnMachinePurchased       = null;
            OnFacilityPurchased      = null;
            OnAutomationPurchased    = null;
        }

        // ── Tab Navigation ───────────────────────────────────────────────────

        /// <summary>
        /// Switches the active subsystem tab and notifies listeners.
        /// </summary>
        public void SetTab(ManagementTabId tab)
        {
            if (tab == ManagementTabId.Blueprints)
            {
                SetLicenseTab(LicenseTabId.Blueprints);
                return;
            }
            if (tab == ManagementTabId.Machinery)
            {
                SetLicenseTab(LicenseTabId.Machinery);
                return;
            }
            if (tab == ManagementTabId.Facility || tab == ManagementTabId.RealEstate)
            {
                SetLicenseTab(LicenseTabId.Facility);
                return;
            }
            if (tab == ManagementTabId.Automation)
            {
                SetLicenseTab(LicenseTabId.Automation);
                return;
            }

            if (_currentTab == tab) return;

            _currentTab = tab;
            _view?.ShowTab(tab);
            OnTabChanged?.Invoke(tab);
        }

        private void HandleTabSelected(ManagementTabId tab)
        {
            SetTab(tab);
        }

        private void HandleOpenDeviceManagerClicked()
        {
            SetTab(ManagementTabId.DeviceManager);
        }

        // ── Phase 4.4 License & Machinery Tab Navigation ─────────────────────

        /// <summary>
        /// Switches the active license/machinery category tab.
        /// </summary>
        public void SetLicenseTab(LicenseTabId tab)
        {
            if (_currentLicenseTab == tab && _currentTab == (ManagementTabId)(byte)tab) return;
            _currentLicenseTab = tab;
            _currentTab        = (ManagementTabId)(byte)tab;
            _view?.ShowTab(tab);
            OnLicenseTabChanged?.Invoke(tab);
        }

        private void HandleLicenseTabSelected(LicenseTabId tab)
        {
            SetLicenseTab(tab);
        }

        // ── Phase 4.4 License & Blueprint Purchase ──────────────────────────

        public void HandleBlueprintBuyClicked(int cardIndex)
        {
            if (cardIndex < 0 || cardIndex >= k_BlueprintCount) return;
            if (_licenses[cardIndex].IsPurchased) return;

            int price = _licenses[cardIndex].Price;
            Debug.Log($"[ManagementPresenter] Purchase clicked: tab={_currentTab}, index={cardIndex}, price={price}");

            if (EconomyManager.Instance != null)
            {
                if (EconomyManager.Instance.HasFunds(price))
                {
                    bool spent = EconomyManager.Instance.Spend(price, "Blueprint Unlock");
                    if (spent)
                    {
                        CompleteBlueprintPurchase(cardIndex);
                    }
                }
                else
                {
                    Debug.LogWarning($"[IronOS] Blueprint unlock blocked — insufficient funds. Required ${price}.");
                    _view?.FlashBalanceRejection();
                }
            }
            else
            {
                // Mock standalone fallback — directly mark purchased
                CompleteBlueprintPurchase(cardIndex);
            }
        }

        private void HandleLicensePurchaseClicked(int cardIndex) => HandleBlueprintBuyClicked(cardIndex);

        private void CompleteBlueprintPurchase(int cardIndex)
        {
            _licenses[cardIndex].IsPurchased = true;
            _view?.SetBlueprintUnlocked(cardIndex);

            if (OrderManager.Instance != null)
            {
                OrderManager.Instance.UnlockBlueprintTier(cardIndex);
            }
            Debug.Log($"[IronOS] Blueprint {cardIndex} unlocked. OrderManager notified for new contract generation.");

            OnLicensePurchased?.Invoke(cardIndex);
            OnBlueprintUnlocked?.Invoke(cardIndex);
        }

        private void CompleteLicensePurchase(int cardIndex) => CompleteBlueprintPurchase(cardIndex);

        // ── Phase 4.4 Workshop Machinery Purchase ───────────────────────────

        private void HandleMachineBuyClicked(int machineIndex)
        {
            if (machineIndex < 0 || machineIndex >= k_MachineryCount) return;
            if (_machinery[machineIndex].IsOwned) return;

            int price = _machinery[machineIndex].Price;
            Debug.Log($"[ManagementPresenter] Purchase clicked: tab={_currentTab}, index={machineIndex}, price={price}");

            if (EconomyManager.Instance != null)
            {
                if (EconomyManager.Instance.HasFunds(price))
                {
                    bool spent = EconomyManager.Instance.Spend(price, $"Machinery Acquisition: {_machinery[machineIndex].Name}");
                    if (spent)
                    {
                        CompleteMachinePurchase(machineIndex);
                    }
                }
                else
                {
                    Debug.LogWarning($"[IronOS] Machine {machineIndex + 1} purchase blocked — insufficient funds. Required ${price}.");
                    _view?.FlashMachineButtonRejection(machineIndex);
                    _view?.FlashBalanceRejection();
                }
            }
            else
            {
                // Mock standalone fallback — directly mark owned
                CompleteMachinePurchase(machineIndex);
            }
        }

        private void CompleteMachinePurchase(int machineIndex)
        {
            _machinery[machineIndex].IsOwned = true;
            _view?.SetMachineOwned(machineIndex);
            OnMachinePurchased?.Invoke(machineIndex);
            Debug.Log($"[IronOS] Machine {machineIndex} acquired!");
        }

        // ── Phase 4.5 Workshop Facility Expansion Purchase ───────────────────

        private void HandleFacilityBuyClicked(int facilityIndex)
        {
            if (facilityIndex < 0 || facilityIndex >= k_FacilityCount) return;
            if (_facilities[facilityIndex].IsOwned) return;

            int price = _facilities[facilityIndex].Price;
            Debug.Log($"[ManagementPresenter] Purchase clicked: tab={_currentTab}, index={facilityIndex}, price={price}");

            if (EconomyManager.Instance != null)
            {
                if (EconomyManager.Instance.HasFunds(price))
                {
                    bool spent = EconomyManager.Instance.Spend(price, $"Facility Expansion: {_facilities[facilityIndex].Name}");
                    if (spent)
                    {
                        CompleteFacilityPurchase(facilityIndex);
                    }
                }
                else
                {
                    Debug.LogWarning($"[IronOS] Facility expansion {facilityIndex + 1} purchase blocked — insufficient funds. Required ${price}.");
                    _view?.FlashFacilityButtonRejection(facilityIndex);
                    _view?.FlashBalanceRejection();
                }
            }
            else
            {
                // Mock standalone fallback — directly mark owned
                CompleteFacilityPurchase(facilityIndex);
            }
        }

        private void CompleteFacilityPurchase(int facilityIndex)
        {
            _facilities[facilityIndex].IsOwned = true;
            _view?.SetFacilityOwned(facilityIndex);
            OnFacilityPurchased?.Invoke(facilityIndex);
            Debug.Log($"[IronOS] Facility Expansion {facilityIndex} acquired!");
        }

        // ── Phase 4.6 Factory Automation Purchase ────────────────────────────

        private void HandleAutomationBuyClicked(int automationIndex)
        {
            if (automationIndex < 0 || automationIndex >= k_AutomationCount) return;
            if (_automation[automationIndex].IsOwned) return;

            int price = _automation[automationIndex].Price;
            Debug.Log($"[ManagementPresenter] Purchase clicked: tab={_currentTab}, index={automationIndex}, price={price}");

            if (EconomyManager.Instance != null)
            {
                if (EconomyManager.Instance.HasFunds(price))
                {
                    bool spent = EconomyManager.Instance.Spend(price, $"Automation Technology: {_automation[automationIndex].Name}");
                    if (spent)
                    {
                        CompleteAutomationPurchase(automationIndex);
                    }
                }
                else
                {
                    Debug.LogWarning($"[IronOS] Automation tech {automationIndex + 1} purchase blocked — insufficient funds. Required ${price}.");
                    _view?.FlashAutomationButtonRejection(automationIndex);
                    _view?.FlashBalanceRejection();
                }
            }
            else
            {
                // Mock standalone fallback — directly mark owned
                CompleteAutomationPurchase(automationIndex);
            }
        }

        private void CompleteAutomationPurchase(int automationIndex)
        {
            _automation[automationIndex].IsOwned = true;
            _view?.SetAutomationOwned(automationIndex);
            OnAutomationPurchased?.Invoke(automationIndex);
            Debug.Log($"[IronOS] Automation Tech {automationIndex} unlocked!");
        }


        // ── Workshop Progression (Card A) ────────────────────────────────────

        private void HandleUpgradeFacilityClicked()
        {
            if (_currentWorkshopTier >= 2) return;

            if (EconomyManager.Instance != null)
            {
                if (EconomyManager.Instance.HasFunds(k_UpgradeCost))
                {
                    bool spent = EconomyManager.Instance.Spend(k_UpgradeCost, "Facility Workshop Upgrade (Tier 2)");
                    if (spent)
                    {
                        AdvanceWorkshopTier();
                    }
                }
                else
                {
                    Debug.LogWarning($"[ManagementAppPresenter] Upgrade blocked — insufficient capital. Required ${k_UpgradeCost}.");
                }
            }
            else
            {
                // Mock standalone fallback
                AdvanceWorkshopTier();
            }
        }

        private void AdvanceWorkshopTier()
        {
            _currentWorkshopTier = 2;
            _view?.UpdateFacilityTier(
                k_Tier2Title,
                k_Tier2Badge,
                k_Tier2Status,
                100f,
                k_Tier2Xp,
                k_Tier2CapitalMet,
                false,
                k_Tier2BtnText);

            OnWorkshopTierUpgraded?.Invoke(_currentWorkshopTier);
            Debug.Log("[ManagementAppPresenter] Workshop successfully upgraded to Tier 2 (Level 2: Automated Assembly Hub).");
        }

        // ── Power Grid & Operational Shifter (Card C) ────────────────────────

        private void HandleModeChanged(OperationalMode mode)
        {
            _currentMode = mode;
            _view?.SetOperationalMode(mode);

            switch (mode)
            {
                case OperationalMode.Eco:
                    _view?.UpdatePowerGrid(k_EcoHeader, k_EcoBadge, 64f, k_EcoCost, false);
                    break;

                case OperationalMode.Normal:
                    _view?.UpdatePowerGrid(k_NormalHeader, k_NormalBadge, 80f, k_NormalCost, false);
                    break;

                case OperationalMode.Overclock:
                    _view?.UpdatePowerGrid(k_OverclockHeader, k_OverclockBadge, 95f, k_OverclockCost, true);
                    break;
            }

            OnOperationalModeChanged?.Invoke(mode);
            Debug.Log($"[ManagementAppPresenter] Operational Power Mode switched to {mode}.");
        }

        // ── Active Order Fulfillment & Dispatch (Card D) ─────────────────────

        private void HandleDispatchBatchClicked()
        {
            if (_isOrderDispatched) return;

            _isOrderDispatched = true;
            _orderUnits = k_TargetOrderUnits;

            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.Earn(k_DispatchReward, "Work Order Delivery Payout: Standard Nails");
            }

            _view?.UpdateActiveOrder(
                k_OrderSummary,
                k_OrderQuotaComplete,
                100f,
                k_OrderBadgeComplete,
                false,
                k_OrderBtnComplete);

            OnBatchDispatched?.Invoke(k_DispatchReward);
            Debug.Log($"[ManagementAppPresenter] Work order batch dispatched! Payout +${k_DispatchReward}.00 awarded.");
        }

        // ── Phase 4.3 Device Manager Handlers ────────────────────────────────

        /// <summary>
        /// Selects an active machine by index and populates the inspector.
        /// </summary>
        public void SelectDevice(int index)
        {
            if (index < 0 || index >= 4) return;

            _selectedMachineIndex = index;
            _currentSliderValue   = _machines[index].ClockPercent;
            _view?.SetSelectedDeviceRow(index);
            RefreshInspectorForSelectedMachine();
            OnDeviceSelected?.Invoke(index);
        }

        private void HandleDeviceRowClicked(int index)
        {
            SelectDevice(index);
        }

        private void HandleOverclockSliderChanged(int newValue)
        {
            int clamped = Mathf.Clamp(newValue, 50, 200);
            _currentSliderValue = clamped;
            int clockIdx = clamped - 50;

            _view?.UpdateOverclockReadout(
                s_targetSpeedStrings[clockIdx],
                s_estPowerStrings[_selectedMachineIndex, clockIdx]);
        }

        private void HandleApplyTuningClicked()
        {
            _machines[_selectedMachineIndex].ClockPercent = _currentSliderValue;
            UpdateRowVisuals(_selectedMachineIndex);
            OnDeviceTuningApplied?.Invoke(_selectedMachineIndex, _currentSliderValue);
            Debug.Log($"[ManagementAppPresenter] Committed tuning config for {_machines[_selectedMachineIndex].Name}: Clock {_currentSliderValue}%.");
        }

        private void HandleTogglePowerClicked()
        {
            ref var machine = ref _machines[_selectedMachineIndex];
            if (machine.Status == MachineOperationalStatus.Offline)
            {
                machine.Status = MachineOperationalStatus.Running;
            }
            else
            {
                machine.Status = MachineOperationalStatus.Offline;
            }

            UpdateRowVisuals(_selectedMachineIndex);
            RefreshInspectorForSelectedMachine();
            ApplyFilterVisibility();
            OnDevicePowerToggled?.Invoke(_selectedMachineIndex, machine.Status);
            Debug.Log($"[ManagementAppPresenter] Toggled power for {machine.Name}: Status is now {machine.Status}.");
        }

        private void HandleFlushBufferClicked()
        {
            ref var machine = ref _machines[_selectedMachineIndex];
            machine.BufferCurrent = 0;
            if (machine.Status == MachineOperationalStatus.Blocked)
            {
                machine.Status = MachineOperationalStatus.Running;
            }

            UpdateRowVisuals(_selectedMachineIndex);
            RefreshInspectorForSelectedMachine();
            ApplyFilterVisibility();
            OnDeviceBufferFlushed?.Invoke(_selectedMachineIndex);
            Debug.Log($"[ManagementAppPresenter] Flushed output buffer for {machine.Name}. Buffer cleared.");
        }

        /// <summary>
        /// Sets the active directory filter mode and adjusts row visibility.
        /// </summary>
        public void SetDeviceFilter(DeviceFilterMode mode)
        {
            _currentFilterMode = mode;
            _view?.SetDeviceFilterMode(mode);
            ApplyFilterVisibility();
            OnDeviceFilterChanged?.Invoke(mode);
        }

        private void HandleDeviceFilterClicked(DeviceFilterMode mode)
        {
            SetDeviceFilter(mode);
        }

        private void ApplyFilterVisibility()
        {
            for (int i = 0; i < 4; i++)
            {
                bool visible = _currentFilterMode switch
                {
                    DeviceFilterMode.All     => true,
                    DeviceFilterMode.Running => _machines[i].Status == MachineOperationalStatus.Running,
                    DeviceFilterMode.Blocked => _machines[i].Status == MachineOperationalStatus.Blocked,
                    _                        => true
                };

                _view?.SetDeviceRowVisibility(i, visible);
            }
        }

        private void UpdateRowVisuals(int index)
        {
            if (index < 0 || index >= 4) return;

            var machine = _machines[index];
            int clockIdx = Mathf.Clamp(machine.ClockPercent - 50, 0, 150);
            int bufIdx   = Mathf.Clamp(machine.BufferCurrent, 0, 16);

            string statusText       = GetStatusText(machine.Status);
            string statusBadgeClass = GetStatusBadgeClass(machine.Status);
            string clockText        = s_clockStrings[clockIdx];
            string powerText        = s_powerRowStrings[index, clockIdx];
            string bufferText       = s_bufferRowStrings[bufIdx];

            _view?.UpdateDeviceRow(index, machine.Name, statusText, statusBadgeClass, clockText, powerText, bufferText);
        }

        private void RefreshInspectorForSelectedMachine()
        {
            var machine = _machines[_selectedMachineIndex];
            int clockIdx = Mathf.Clamp(_currentSliderValue - 50, 0, 150);
            int bufIdx   = Mathf.Clamp(machine.BufferCurrent, 0, 16);

            string statusText       = GetStatusText(machine.Status);
            string statusBadgeClass = GetStatusBadgeClass(machine.Status);
            string basePowerText    = string.Format(CultureInfo.InvariantCulture, "{0:F1} kW", machine.BasePowerKw);
            string toggleBtnText    = (machine.Status == MachineOperationalStatus.Offline)
                ? "RESTORE POWER"
                : "EMERGENCY SHUTDOWN";

            _view?.UpdateInspector(
                machine.Name,
                machine.Serial,
                statusText,
                statusBadgeClass,
                basePowerText,
                machine.BaseCycleText,
                machine.HeatWearText,
                s_bufferInspectorStrings[bufIdx],
                _currentSliderValue,
                s_targetSpeedStrings[clockIdx],
                s_estPowerStrings[_selectedMachineIndex, clockIdx],
                toggleBtnText);
        }



        private static string GetStatusText(MachineOperationalStatus status) => status switch
        {
            MachineOperationalStatus.Running => "RUNNING",
            MachineOperationalStatus.Blocked => "BLOCKED",
            MachineOperationalStatus.Idle    => "IDLE",
            MachineOperationalStatus.Offline => "OFFLINE",
            _                                => "UNKNOWN"
        };

        private static string GetStatusBadgeClass(MachineOperationalStatus status) => status switch
        {
            MachineOperationalStatus.Running => ManagementAppView.DeviceStatusRunningClass,
            MachineOperationalStatus.Blocked => ManagementAppView.DeviceStatusBlockedClass,
            MachineOperationalStatus.Idle    => ManagementAppView.DeviceStatusIdleClass,
            MachineOperationalStatus.Offline => ManagementAppView.DeviceStatusOfflineClass,
            _                                => ManagementAppView.DeviceStatusOfflineClass
        };

        // ── Close Request ────────────────────────────────────────────────────

        private void HandleCloseClicked()
        {
            if (OnCloseRequested != null)
            {
                OnCloseRequested.Invoke();
            }
            else
            {
                // Fallback: Authoritative terminal close sequence
                TerminalInteractable.RaiseTerminalClosed();
            }
        }

        // ── Balance Tracking (Zero-GC) ───────────────────────────────────────

        private void HandleBalanceChanged(int newBalance, int delta)
        {
            UpdateBalance(newBalance);

            // Re-evaluate upgrade button accessibility in Tier 1
            if (_currentWorkshopTier == 1)
            {
                bool canAfford = (newBalance >= k_UpgradeCost);
                _view?.UpdateFacilityTier(
                    k_Tier1Title,
                    k_Tier1Badge,
                    k_Tier1Status,
                    75f,
                    k_Tier1Xp,
                    k_Tier1CapitalNeed,
                    canAfford,
                    k_Tier1BtnText);
            }
        }

        /// <summary>
        /// Formats and updates the balance display with zero heap allocation.
        /// </summary>
        public void UpdateBalance(int amount)
        {
            if (_view == null) return;

            string formatted = GetFormattedBalance(amount);
            _view.UpdateBalance(formatted);
        }

        /// <summary>
        /// Returns a pre-allocated or ring-cached string representation of <paramref name="amount"/>.
        /// Avoids managed heap allocations during repeated frame updates.
        /// </summary>
        private static string GetFormattedBalance(int amount)
        {
            if (amount >= 0 && amount < 1000)
            {
                return ZeroAllocStringCache.Get(amount);
            }

            for (int i = 0; i < k_BalanceRingSize; i++)
            {
                if (s_cachedBalanceKeys[i] == amount && s_cachedBalanceStrings[i] != null)
                {
                    return s_cachedBalanceStrings[i];
                }
            }

            string formatted = amount.ToString("N2", CultureInfo.InvariantCulture);
            s_cachedBalanceKeys[s_balanceRingPtr]    = amount;
            s_cachedBalanceStrings[s_balanceRingPtr] = formatted;
            s_balanceRingPtr = (s_balanceRingPtr + 1) % k_BalanceRingSize;
            return formatted;
        }
    }
}
