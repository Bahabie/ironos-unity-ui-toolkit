# Iron Legacy: Industrial Rise — Progress Tracker

> **Project**: Iron Legacy: Industrial Rise  
> **Engine**: Unity 6000.5.9f1 | Universal Render Pipeline (URP 17.x) | New Input System 1.20.0  
> **Current Milestone**: Stage 3 (Phase 5 — Manual Production Mini-Games: Metal Wire Cutting & Nail Head Shaping)  
> **Status**: Active Development

---

## 🎯 Project Overview & Roadmap

| Stage | Focus Area | Status | Key Systems |
|---|---|---|---|
| **Stage 1** | Core Mechanics & Player Foundation | ✅ **Complete** | FirstPersonController, Greybox, PlayerInteractor Patch A, Crosshair, Holdable Broom |
| **Stage 2** | Tick Simulation & Automation Engine | ✅ **Complete** | SimulationManager 20 Hz, IMachineCore FSM, Burst Conveyors, BRGManager, LAW 6 |
| **Stage 3** | IronOS Desktop & Tycoon Applications | 🟡 **In Progress** | Desktop Metaphor, `SUPPLIES.app`, `MANAGEMENT.app`, `BANK.app`, Mini-Games |
| **Stage 4** | Factory Logistics & Industrial Automation | ⏳ **Upcoming** | Belt Placer, Machine Snapping, Power Grid Simulation, Material Pipelines |
| **Stage 5** | Expansion, Economy Balancing & Polish | ⏳ **Upcoming** | Facility Expansion, Corporate Contracts, Audio/VFX Polish, Save/Load System |

---

## ✅ Stage 1: Core Mechanics (Complete)

All fundamental player controls, interaction interfaces, and first-person mechanics have been implemented and validated:

- **First-Person Controller**: Integrated and configured `StarterAssets.FirstPersonController` with Apple Silicon support, Cinemachine 3.x camera rig, and `CharacterController`-based movement.
- **Greybox Environment**: Built the initial industrial workshop testing space (Plane, walls, prop anchors).
- **Interaction Contract (`IInteractable.cs`)**: Standardized interface supporting `GetInteractionPrompt()`, `IsPickupable`, `OnInteract()`, `OnHold()`, and `OnDrop()`.
- **`PlayerInteractor` Optimization (Patch A — Fully Applied)**:
  - **F1 (New Input System)**: Replaced legacy input with `InputActionReference` (`WasPressedThisFrame()`) wired to the `Interact` action with clean `OnEnable`/`OnDisable` lifecycle handling.
  - **F2 (Raycast Hit Caching)**: Cached `GetComponent<IInteractable>()` lookups by collider instance ID (`_lastHitInstanceId`), eliminating 60–144 redundant lookups per second when looking at stationary objects.
  - **F3 (Rigidbody & Collider Caching)**: Cached `Rigidbody` and `Collider` on pickup; disabled collider while held to eliminate `CharacterController` prop-surfing; invoked `Rigidbody.WakeUp()` on drop to prevent kinematic-to-dynamic sleep bugs.
  - **F12 (Transform Parenting)**: Parented carried objects directly to `holdPosition`, replacing per-frame Transform writes with engine-native hierarchy updates.
- **HUD Crosshair & Prompts**: Screen-center crosshair dot and dynamic TextMeshPro interaction prompt ("Press E to Pick Up").
- **First-Person Carry Mechanics & Holdable Broom**:
  - **Hand Pivot Architecture**: Offset components (`HoldableSettings`) apply translation/rotation to the `holdPosition` parent rather than the carried object, keeping local coordinates clean for animation.
  - **Debris Cleanup (`CleaningTool.cs`)**: Non-allocating sweep queries via `Physics.OverlapSphereNonAlloc` feeding `WorkshopManager` cleanliness tracking.
  - **Architectural Wins (F20 & F21)**: Native C++ `Animator` driven by `BroomSweep.anim` with explicit `Awake/OnInteract/OnDrop` enabled lifecycle management, resolving Animator vs. Rigidbody physics conflicts with zero per-frame managed overhead.
  - **Safe Drop Physics**: Camera-to-object `Physics.SphereCast` check pulls drop position backward when near walls to prevent geometry tunneling.

---

## ✅ Stage 2: Tick Simulation & Automation Engine (Complete)

The deterministic high-performance backend, data-oriented recipes, Burst-compiled conveyor physics, and BatchRendererGroup (BRG) renderer are fully operational:

- **Phase 2.1 — Central Simulation Manager**:
  - `SimulationManager.cs`: 64-bit double-precision time accumulator driving a fixed 20 Hz tick rate (50 ms steps) with Spiral of Death clamping (max 3 ticks/frame).
  - `IMachineCore.cs`: Zero-allocation tick execution interface (`Tick(int currentTick)`).
  - `ConveyorInterpolationJob`: Burst-compiled job (`[NoAlias]`) interpolating visual positions between simulation ticks.
  - Unmanaged memory lifecycle management ensuring clean disposal of buffers in `OnDestroy`.
- **Phase 2.2 — Data-Oriented Recipes & Storage**:
  - `IItemReceiver.cs` and `IItemProvider.cs`: High-throughput transfer interfaces preventing structural boxing.
  - Blittable `RecipeComponent` and `RecipeSO` ScriptableObjects with load-time string hashing and 20 Hz tick alignment.
  - `MachineBuffer` struct backed by flat arrays for O(1) slot lookups, replacing managed dictionaries and LINQ.
- **Phase 2.3 — Deterministic FSM & Event-Driven Visuals**:
  - Cache-friendly `MachineState` byte enum and integer-tick `BaseMachineCore` state machine.
  - Event-driven `MachineVisuals` adhering strictly to the Lapsed Listener rule (`+=` in `OnEnable`, `-=` in `OnDisable`).
- **Phase 2.4 — Core Conveyor Logistics**:
  - Dumb-data structs: `BeltItem` (4-byte 1D scalar `distance` struct) and `BeltSegment` (DAG logic).
  - `ConveyorAdvanceJob`: Burst-compiled reverse-crawling algorithm (descending index order) with implicit collision avoidance and `Loop.ExpectVectorized()`.
- **Phase 2.5 & 2.6 — Asynchronous BRG Translation & Memory Safety**:
  - `ConveyorTranslationJob`: Branchless `math.nlerp` rotation blending and 48-byte `float3x4` matrix packing.
  - `ConveyorLogisticsSystem` & `BRGManager`: Double-buffered `GraphicsBuffer` DMA transfers via `LockBufferForWrite`, asynchronous culling (`OnPerformCulling`), and reserved sentinel slot `[0]`.
  - Spline baking (`SplineBaker.cs`) with arc-length parameterization and hemisphere-aligned quaternions.
  - NativeContainer Domain Reload Safety (**AGENTS.md LAW 6**): `AssemblyReloadEvents.beforeAssemblyReload` disposal hooks and self-healing allocators (`EnsureBuffersAllocated`) preventing editor hot-reload leaks.

---

## 💻 Stage 3: IronOS Desktop & Tycoon Applications (In Progress)

Phases 3.x and 4.x successfully migrated the project from legacy Canvas to Unity 6 UI Toolkit, establishing the IronOS desktop operating system and its three core single-responsibility applications:

### 1. UI Toolkit Architecture & Non-Negotiable Laws
- **Passive View MVP Architecture**: Clean separation between Views (`BaseView<TPresenter>`), Presenters (`BasePresenter`), and Models under `IronLegacy.UI` (`IronLegacy.UI.IronOS.Core`, `IronLegacy.UI.IronOS.Views`, `IronLegacy.UI.IronOS.Presenters`) with zero-allocation `EventRegistry`.
- **Render Engine Stability**:
  - **LAW 1**: `UIDocument` + `ScreenSpaceOverlay` permanently retained; `PanelRenderer` world-space trap rejected.
  - **LAW 2**: 100% literal hex styling across all USS rules (`#0F2C4C`, `#E5E7EB`, `#F8F9FA`, `#0078D7`, `#107C41`, etc.); zero CSS `var()` variables to eliminate silent transparent rendering bugs.
  - **LAW 3**: Strict XML namespace declarations (`xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"`) on all UXML assets.
  - **LAW 4**: Synchronous panel-attachment checks in `OnEnable` combined with `[DefaultExecutionOrder(100)]` to defeat race conditions.
  - **LAW 5**: Authoritative terminal session lifecycle via `TerminalManager.CloseTerminal()` and input action map switching (`Player ↔ UI`).
- **Zero-GC Runtime Infrastructure**:
  - `ZeroAllocStringCache`: Pre-allocated 10,000-entry integer string cache `[0, 9999]`.
  - `ZeroAllocCurrencyFormatter`: 64-entry ring buffer providing zero-allocation `$#,##0.00` and `$#,##0.00 / DAY` formatting.

### 2. IronOS Desktop Metaphor & Operating System Shell
- **Active Kiosk OS Pipeline (`IronOS_KioskUI`)**:
  - Driven by `IronOSKioskView.cs`, `IronOSKioskPresenter.cs`, `IronOS_Kiosk.uxml`, and `IronOS_Kiosk.uss`.
  - Calm dark slate-blue desktop workspace (`#0F2C4C`) paired with a matte `#1F1F1F` bottom taskbar, Start Menu button, system tray, and application window host (`MainContentArea`).
  - Vector brand launcher icons: 32-bit transparent minimalist white glyphs for `SUPPLIES.app` (isometric crate), `MANAGEMENT.app` (industrial gear), and `BANK.app` (currency seal).
- **Zero-GC Digital Clock**: Pre-allocated 86,400-entry time string table (`HH:mm:ss`) updated at 1 Hz with zero heap allocation.
- **Window Controls & Legacy Shell Components**: Diegetic window chrome with flat red close buttons (`WindowCloseBtn`); earlier multi-window floating shell components (`IronOS_Desktop.uxml`, `WindowManagerView.cs`, `WindowManagerPresenter.cs`) remain superseded by the active `IronOS_KioskUI` pipeline.

### 3. `SUPPLIES.app` (Raw Materials Procurement & Logistics)
- **Procurement Catalog Grid & Card Layout (`IronOS_KioskMarket.uxml`, `SupplyItemCard.uxml`)**:
  - Responsive split-column product cards (`46%` left column with balanced 1:1 `110px × 110px` square icon slot and 3 metadata rows — `Storage`, `Unit Price`, `Batch`; `50%` right column with quantity stepper and baseline-aligned `Add To Cart` CTA).
  - Declarative USS sizing (`.sim-market-grid > TemplateContainer` with `overflow: visible; height: auto;` and no imperative C# height overrides), preserving all 8 runtime C#-queried named elements (`ItemName`, `ItemSubtitle`, `UnitPriceLabel`, `BtnMinus`, `BtnPlus`, `CardQtyInput`, `LineTotalLabel`, `AddToCartBtn`).
- **Interactive Numeric Quantity Input**:
  - Clamped `<ui:TextField name="CardQtyInput">` (`[1, 32]`) supporting direct typing alongside steppers.
  - Multi-layered input defense: `TrickleDown.TrickleDown` `KeyDownEvent` blocking of non-digits, `maxLength="2"`, paste sanitization, and `FocusOutEvent` normalization.
- **Requisition Cart Drawer (`CartItem.uxml`)**:
  - Slide-over drawer with pre-instantiated zero-GC recycling rows, 40×40px product icon containers, live quantity updates, and line subtotals.
  - Floating Cart Status Pill (`#FloatingCartBtn`) with live badge counter and total cost summary.
- **Centralized Balance Synchronization & Purchase Authority**:
  - Eliminated disconnected local `_playerBalance` fields in `IronOSKioskPresenter.cs` and `SuppliesAppPresenter.cs`; subscribed both presenters directly to `EconomyManager.Instance.OnBalanceChanged` with strict Lapsed Listener compliance (`Initialize()` / `OnDispose()`).
  - Commercial loans acquired in `BANK.app` immediately update the `SUPPLIES.app` balance readout via `ZeroAllocCurrencyFormatter.FormatAmount()` without window reloads or manual tab switching.
  - Checkout verifies `EconomyManager.Instance.HasFunds(totalCost)`, deducts capital via `EconomyManager.Instance.Spend(totalCost, "Supplies Requisition")`, dispatches physics-based crates at the loading dock via `DeliveryManager`, and displays non-destructive visual rejection feedback on insufficient funds without modifying local state.
- **Automated Regression Suite (`IronOSSuppliesSyncTests.cs`)**:
  - Validates UXML loading and cloning across `IronOS_KioskMarket.uxml`, `SupplyItemCard.uxml`, and `CartItem.uxml`.
  - Verifies Zero-GC currency formatting, immediate balance updates upon loan acquisition and debt repayment, and Lapsed Listener lifecycle adherence on presenter disposal.

### 4. `MANAGEMENT.app` (Factory Progression & Operations Console)
- **Unified 4-Pillar Industrial Architecture (Single Responsibility)**:
  - Purged redundant `MATERIALS` and `FINANCES` tabs to enforce single responsibility across the three IronOS apps.
  - Structured strictly around 4 core manufacturing pillars:
    1. **`BLUEPRINTS`**: 6 metallurgical fastener permits (Basic Fasteners, Construction Framing, Precision Pins, Galvanized Line, Rail Spikes, Aerospace Alloy).
    2. **`MACHINERY`**: 6 authentic industrial machines (WS-02 Wire Straightener, NC-100 High-Speed Wire Cutter, FP-01 Forging Press, HT-40 Heat-Treating Kiln, GB-12 Galvanizing Bath, PK-05 Tumbling & Packing Line).
    3. **`FACILITY`**: 6 real estate expansions (Bay-02 Heavy Forging Hall, High-Voltage Substation, Bay-03 Finishing Wing, Hydraulic Loading Dock, Raw Spool Storage Yard, Metropolitan Industrial Park).
    4. **`AUTOMATION`**: 6 logistics robotics systems (Series-1 Conveyor Networks, Pneumatic Defect Diverter Gate, Overhead Gantry Hoist, Series-2 Accelerator Rollers, Laser Scanning Profiler, Robotic Palletizing Cell RP-60).
- **3-Column Store Card Grid**:
  - Standardized cards (`width: 31.5%`) with recessed spec boxes, level requirement badges, and dynamic CTA state transitions (`BUY` → `OWNED` / `UNLOCKED`), harmonized under the active Minimalist Windows 10 Flat OS palette.
- **Blueprint-to-Order Requisition Seam**:
  - Unlocking permits in `MANAGEMENT.app` (`ManagementAppPresenter.CompleteBlueprintPurchase`) notifies `OrderManager.Instance.UnlockBlueprintTier(tierIndex)`.
  - Automatically unlocks the corresponding tier in `OrderManager.AvailableOrders`, activates the newly unlocked contract via `AcceptOrder()` when idle (`ActiveOrder == null`), and fires `OnBlueprintTierUnlocked` for downstream runtime systems while preserving the strict 3-app IronOS architecture (`SUPPLIES.app`, `BANK.app`, `MANAGEMENT.app`).
- **Legacy Sub-Panels & Test Coverage**: Overview Dashboard (2×2 interactive tycoon cards) and Device Manager (two-column machine inspector with exponential overclocking slider) preserved under clean tab controls; verified by `ManagementAppTests.cs` and `OrderManagerTests.cs`.

### 5. `BANK.app` (Corporate Credit & Debt Amortization Console)
- **Commercial Loan Deck (`[LOANS]` Tab)**:
  - 3-column loan grid featuring authentic industrial credit packages:
    * **Tier 1 (Starter Facility)**: $1,000 principal | 1.0% daily interest | $1,150 total return | 15-day term ($77.00/day).
    * **Tier 2 (Equipment Expansion)**: $5,000 principal | 1.5% daily interest | $6,125 total return | 30-day term ($205.00/day).
    * **Tier 3 (Industrial Syndicate)**: $20,000 principal | 2.0% daily interest | $26,000 total return | 45-day term ($578.00/day).
  - High-visibility loan cards: Structured tier badges (`TIER 1` pill & tier name in `#0078D7`), 28px bold hero principal amount in Win10 Excel Green (`#107C41`), two-column financial spec boxes, amortization schedule details, and full-width flat `#0078D7` `Take Loan` CTA buttons.
- **Corporate Debt Amortization Ledger (`[PAYMENTS]` Tab)**:
  - 3-tile telemetry summary cluster: `TOTAL ACTIVE DEBT` ($0.00 / formatted), `NEXT DAILY INSTALLMENT`, and `CREDIT STANDING` (`AAA PRIME RATED` in `#107C41` / `ACTIVE GOOD STANDING` in `#F59E0B`).
  - Active debt contract cards with live remaining balance, daily deduction, term schedule, and `#107C41` visual progress bar.
  - Tactical repayment buttons: neutral Win10 `PAY INSTALLMENT ($...)` and flat `#0078D7` `SETTLE FULL BALANCE ($...)`.
  - Clean debt-free empty state with quick-action `[ VIEW AVAILABLE LOANS ]` navigation button.
- **Treasury & Manager Authority (`BankManager.cs`, `BankAppTests.cs`)**: Singleton handling loan origination, daily installment amortization, early total payoff, and seamless `EconomyManager` transaction disbursement and deductions, validated by automated unit tests in `BankAppTests.cs`.

### 6. Active UI Specification — Minimalist Windows 10 Flat OS Design (100% Literal HEX, LAW 2 Compliant)
- **Design Philosophy**: `IronOS_Kiosk.uss` implements a clean, minimal, eye-friendly Windows 10 Fluent / Metro Flat interface across `SUPPLIES`, `MANAGEMENT`, `BANK`, and Desktop. Zero visual clutter, zero neon colors, zero 3D bevels, zero hover scale animations, crisp 1px borders, and sharp 2px Win10 geometry.
- **Desktop & Taskbar**:
  * Desktop wallpaper canvas (`.iron-kiosk-root`, `.iron-desktop-workspace`) styled with calm dark slate-blue (`#0F2C4C`, `background-image: none;`) ensuring desktop icons and `#FFFFFF` labels are clean and legible.
  * Taskbar styled in classic dark matte `#1F1F1F` with `1px solid #333333` top border, `#FFFFFF` clock/text, and 2px flat hover affordances.
- **Window Chrome & Command Bar (Cross-App Harmonization)**:
  * `.sim-window` features soft ash-gray canvas (`#E5E7EB`) with crisp `1px solid #0078D7` window frame and sharp `0px` radius.
  * Dark title bar (`#2B2B2B` with `1px solid #1F1F1F` bottom border) and flat red close button (`#E81123` with `#FFFFFF` text/icon, hover `#F1707A`, active `#C50F1F`).
  * Unified command bar (`.sim-subnav`, `.bank-tab-bar`, `.management-tab-bar` in `#F3F4F6` with `1px solid #D1D5DB`) across all 7 app views (`PRODUCTS`, `MACHINERY`, `BLUEPRINTS`, `FACILITY`, `AUTOMATION`, `LOANS`, `PAYMENTS`).
  * Inactive tabs: `#E5E7EB` / `#374151` with `1px solid #D1D5DB`; Active tabs: Windows 10 Accent Blue (`#0078D7` / `#FFFFFF` bold with `1px solid #005A9E`); Hover: `#D1D5DB` / `#111827`.
  * Sub-nav balance & filter readout: `#FFFFFF` pill with `1px solid #D1D5DB` border, `#4B5563` label, and bold Win10 Excel Green (`#107C41`) value.
- **Minimalist Neutral Surfaces & Single Accent Color Discipline**:
  * Workspace/catalog backgrounds styled in soft ash-gray (`#E5E7EB`) across all windows to eliminate white screen glare while keeping the interface bright and calm.
  * Product, facility, and debt cards styled in matte paper off-white (`#F8F9FA`) with `1px solid #D1D5DB` borders, `2px` radius, and hover border highlight `#0078D7` (no scale transforms).
  * Card headers and 1:1 icon boxes set to soft light gray (`#EEF0F2`) with dark charcoal `#1F2937` typography and 3px `#0078D7` vertical accent bar, eliminating heavy dark boxes.
  * **High-Visibility `[ICON]` Fix**: Explicitly styled `.sim-card__image-box`, `.sim-card__image-placeholder`, and child `Label` elements with `#4B5563` bold typography, eliminating dim or invisible placeholder text under all parent scope rules.
  * Neutral Win10 gray stepper buttons (`#E5E7EB` / `#1F2937`; hover `#E5F1FB` with `#0078D7` border; active `#CCE4F7` depression) and white input fields (`#FFFFFF` with `#CCCCCC` border).
  * Primary CTAs across all apps (`AddToCartBtn`, `#BuyOrderBtn`, `bank-loan-btn`, `management-cta-btn`) unified to flat Windows 10 Accent Blue (`#0078D7; hover #106EBE; active #005A9E; color #FFFFFF;`).
  * Financial totals and readouts highlighted in calm Win10 Excel Green (`#107C41`).
- **Floating Cart & Cart Drawer**:
  * `#FloatingCartBtn` styled in `#FFFFFF` with `1px solid #0078D7`, `#1F2937` text, and `#0078D7` badge.
  * Slide-over cart drawer styled in `#F8F9FA` with `#D1D5DB` border, `#FFFFFF` item rows (`1px solid #E5E7EB`), `#1F2937` text, and `#0078D7` checkout button.
- **Orphan Cleanup & Strict Compliance**:
  * Removed unreferenced experimental prototypes (`SuppliesView.uxml`, `IndustrialChassisFrame.cs`) and their `.meta` files while preserving all active runtime assets (`IronOS_Kiosk*`, `SupplyItemCard.uxml`, `App_Supplies.uxml`, `IronOSTokens.uss`).
  * 100% literal HEX styling throughout `IronOS_Kiosk.uss` with zero CSS `var()` usage (`AGENTS.md` LAW 2 compliant), strict `xmlns:xsi` declarations (LAW 3), and zero broken background-image warnings.

### 7. Archived UI Theme Iterations
- **Light Tycoon Aesthetic (Phase 3.x — Superseded)**: Initial off-white workspace canvas with drop-shadow white store cards, electric-blue steppers, and mint-green scale-animated CTAs; replaced by Minimalist Windows 10 Flat OS.
- **Dark Industrial Slate-Charcoal / Palette 1 (Phase 4.8 — Superseded)**: Dark slate-charcoal viewport with recessed dark cards, cyan hover-scale borders, and mint-green CTAs; functional balance-sync, 1:1 square icon slot geometry, and test coverage retained while visual styling was replaced.
- **FICSIT Hybrid Terminal Palette (Phase 4.0b — Superseded)**: Matte gunmetal window chrome with light titanium cards and safety-orange accents; active `IronOS_KioskUI` pipeline authority and 8-element `SupplyItemCard.uxml` C# query contract retained while visual styling was replaced.

---

## ⏳ Up Next (Active Horizon — Stage 3 Phase 5 & Beyond)

With the IronOS desktop ecosystem, store catalog, management progression, and banking ledger stabilized and verified, active development proceeds to the interactive manual production mini-games and workpiece logistics:

- [ ] **Manual Production Mini-Game 1: Metal Wire Cutting**
  - **Station Trigger**: Interaction prompt on the Manual Cutting Machine prop (`IsPickupable => false`; `OnInteract()` launches UI modal).
  - **Mechanic**: Mouse tracing stencil; player guides the cutting tool along the indicated wire guideline.
  - **Input**: Continuous mouse delta tracking via New Input System (`<Mouse>/delta`) — never legacy `Input.mousePosition` or `Input.GetAxis`.
  - **Scoring & Accuracy**: Normalized accuracy calculation against target path geometry; threshold gated at `CuttingMinAccuracy = 0.75`.
  - **Deterministic Tick Budget**: Simulation-safe timeout budget (`CuttingTimeoutTicks = 60` ticks / 3.0 s at 20 Hz); auto-scraps workpiece if time expires or on manual abort (Escape).
  - **Handoff**: Successful cuts spawn cut wire blanks into the station output buffer ready for the shaping forge.

- [ ] **Manual Production Mini-Game 2: Nail Head Shaping**
  - **Station Trigger**: Interaction prompt on the Manual Shaping Press (`IsPickupable => false`).
  - **Mechanic**: A-D rhythmic keystroke alternation synchronized with visual impact cues to forge fastener heads.
  - **Input**: Dedicated `ShapeLeft` and `ShapeRight` actions registered under the `MiniGame` action map in `InputSystem_Actions.inputactions`.
  - **Timing Window**: Cue window duration enforced via integer simulation ticks (`CueWindowTicks = 6` ticks / 300 ms).
  - **Hit Progression & Scrap Rules**: Tracks progress across `[0, MaxHits]` (default 8 hits); mistake counter increments on mistimed or wrong keys; scraps workpiece immediately upon 3 misses (`MaxMisses = 3`).
  - **Event Dispatch**: Zero-allocation `Action<ShapingResult>` completion event with blittable struct payload (`hits`, `misses`, `success`).

- [ ] **Finished Workpiece Crate Packaging & Truck Dispatch Pipeline**
  - **Packaging Station**: Assembly point where shaped nails/fasteners are boxed into standardized shipping crates.
  - **Loading Dock Conveyor & Truck Dispatch**: Physical delivery belt conveying packed crates to the exterior loading dock; interactive dispatch button to ship completed orders.
  - **Contract Fulfillment**: Hooks into `OrderManager` to match order IDs, award contract revenue via `EconomyManager.Instance.Earn()`, and increment workshop progression.