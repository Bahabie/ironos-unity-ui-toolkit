# IronOS — Unity 6 UI Toolkit Diegetic Desktop OS

[![Unity](https://img.shields.io/badge/Unity-6000.5.9f1-000000?logo=unity)](https://unity.com/)
[![URP](https://img.shields.io/badge/URP-17.x-0078D7)](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.5/manual/index.html)
[![C#](https://img.shields.io/badge/Language-C%23-239120?logo=csharp)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![UI Toolkit](https://img.shields.io/badge/UI-UI%20Toolkit-0F2C4C)](https://docs.unity3d.com/Manual/UIElements.html)
[![Input System](https://img.shields.io/badge/New%20Input%20System-1.20.0-107C41)](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.20/manual/index.html)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

## Overview & Scope

**IronOS** is a standalone technical showcase and playable vertical slice of a diegetic, in-game industrial desktop operating system built with **Unity 6 UI Toolkit**, originally architected for *Iron Legacy: Industrial Rise*.

Rather than relying on legacy uGUI Canvas hierarchies or CSS variable indirection, IronOS demonstrates a production-hardened **Passive View MVP** UI architecture styled in a minimalist **Windows 10 Fluent / Metro Flat OS** aesthetic (`#0F2C4C` desktop workspace, `#1F1F1F` taskbar, `#E5E7EB` window surfaces, `#0078D7` accent discipline, and `#107C41` financial readouts). It pairs a complete interactive 3-app desktop shell and centralized treasury synchronization with a deterministic 20 Hz factory simulation engine, Burst-compiled reverse-crawling conveyor jobs, and a double-buffered `BatchRendererGroup` (BRG) rendering backend.

---

## Visual Showcase

### IronOS Desktop Workspace
![IronOS Desktop Workspace](docs/media/desktop.png)
*Minimalist Windows 10 Flat OS desktop (`#0F2C4C`) with `#1F1F1F` taskbar, Start Menu launcher, system tray, zero-GC digital clock, and vector launchers for `SUPPLIES.app`, `MANAGEMENT.app`, and `BANK.app`.*

### Core Applications

| `SUPPLIES.app` — Raw Materials Procurement | `MANAGEMENT.app` — 4-Pillar Progression |
|---|---|
| ![SUPPLIES.app Catalog and Requisition Cart](docs/media/supplies-app.png) | ![MANAGEMENT.app Blueprints Progression Grid](docs/media/management-app.png) |
| Split-column catalog cards, `[1, 32]` clamped numeric steppers, `#107C41` live treasury balance readout, and floating cart pill. | Single-responsibility progression console spanning `BLUEPRINTS`, `MACHINERY`, `FACILITY`, and `AUTOMATION` with Blueprint-to-Order unlocks. |

| `BANK.app` — Commercial Loan Tiers (`[LOANS]`) | `BANK.app` — Amortization Ledger (`[PAYMENTS]`) |
|---|---|
| ![BANK.app 3-Tier Commercial Loan Deck](docs/media/bank-loans.png) | ![BANK.app Active Debt Amortization Ledger](docs/media/bank-payments.png) |
| 3-tier corporate credit packages (`$1,000` / `$5,000` / `$20,000`) with daily payment, payback, term, and interest specs. | Live debt telemetry tiles (`TOTAL ACTIVE DEBT`, `NEXT DAILY INSTALLMENT`, `CREDIT STANDING`), real-time treasury sync, and installment / full payoff actions. |

---

## Core Applications (Single-Responsibility 3-App Architecture)

IronOS enforces strict single-responsibility boundaries across three dedicated desktop applications hosted inside the `IronOS_KioskUI` shell (`IronOSKioskView`, `IronOSKioskPresenter`, `IronOS_Kiosk.uxml`, `IronOS_Kiosk.uss`):

### 1. `SUPPLIES.app` — Raw Materials Procurement & Logistics
* **Catalog Grid & Card Contract (`IronOS_KioskMarket.uxml`, `SupplyItemCard.uxml`)**: Responsive split-column product cards featuring a 1:1 `110px × 110px` icon container, metadata rows (`Storage`, `Unit Price`, `Batch`), and 8 runtime C#-queried elements (`ItemName`, `ItemSubtitle`, `UnitPriceLabel`, `BtnMinus`, `BtnPlus`, `CardQtyInput`, `LineTotalLabel`, `AddToCartBtn`).
* **Clamped `[1, 32]` Numeric Input Defense**: `<ui:TextField name="CardQtyInput">` supports both direct keyboard entry and `-/+` steppers, protected by `TrickleDown.TrickleDown` `KeyDownEvent` non-digit filtering, `maxLength="2"`, paste sanitization, and `FocusOutEvent` clamping.
* **Slide-Over Requisition Cart (`CartItem.uxml`)**: Pre-instantiated zero-GC recycling rows paired with a live `#FloatingCartBtn` badge and cost readout.
* **Real-Time Economy Sync & Physical Delivery**: Subscribes directly to `EconomyManager.Instance.OnBalanceChanged` so loans disbursed in `BANK.app` immediately reflect in `SUPPLIES.app` without reopening windows. Checkout validates `EconomyManager.Instance.HasFunds(totalCost)`, commits spending via `EconomyManager.Instance.Spend(...)`, and dispatches physical crates to the loading dock through `DeliveryManager`.

### 2. `BANK.app` — Corporate Credit & Debt Amortization
* **3 Commercial Loan Tiers (`[LOANS]` Tab)**:
  * **Tier 1 — Starter Facility**: `$1,000` principal · `1.0%` daily interest · `$1,150` total return · `15-day` term (`$77.00 / DAY`)
  * **Tier 2 — Equipment Expansion**: `$5,000` principal · `1.5%` daily interest · `$6,125` total return · `30-day` term (`$205.00 / DAY`)
  * **Tier 3 — Industrial Syndicate**: `$20,000` principal · `2.0%` daily interest · `$26,000` total return · `45-day` term (`$578.00 / DAY`)
* **Daily Amortization Ledger (`[PAYMENTS]` Tab)**: 3-tile telemetry cluster (`TOTAL ACTIVE DEBT`, `NEXT DAILY INSTALLMENT`, `CREDIT STANDING`), progress-tracked active loan cards, and tactical repayment controls (`PAY INSTALLMENT` and `SETTLE FULL BALANCE`) backed by `BankManager` and `BankLoanRecord`.

### 3. `MANAGEMENT.app` — Factory Progression & Operations Console
* **4 Factory Progression Pillars**:
  1. **`BLUEPRINTS`**: 6 metallurgical fastener manufacturing permits (Basic Fasteners through Aerospace Alloy).
  2. **`MACHINERY`**: 6 industrial production machines (Wire Straightener, High-Speed Wire Cutter, Forging Press, Heat-Treating Kiln, Galvanizing Bath, Tumbling & Packing Line).
  3. **`FACILITY`**: 6 factory hall, utility bay, and real estate expansions.
  4. **`AUTOMATION`**: 6 logistics robotics upgrades (Conveyor Networks, Pneumatic Defect Diverter Gate, Overhead Gantry Hoist, Accelerator Rollers, Laser Scanning Profiler, Robotic Palletizing Cell).
* **Blueprint-to-Order Progression Seam**: Unlocking permits in `ManagementAppPresenter.CompleteBlueprintPurchase` invokes `OrderManager.Instance.UnlockBlueprintTier(tierIndex)`, unlocking higher-tier procedural contracts in `OrderManager.AvailableOrders`, auto-accepting when idle (`ActiveOrder == null`), and raising `OnBlueprintTierUnlocked` for downstream runtime systems without adding a redundant fourth desktop app.

---

## Engineering Highlights

### Passive View MVP Architecture
All IronOS UI code is isolated under dedicated namespaces inside `IronLegacy.asmdef`:
* `IronLegacy.UI.IronOS.Core` — `IView`, `IPresenter`, `EventRegistry`, `ZeroAllocStringCache`, `ZeroAllocCurrencyFormatter`
* `IronLegacy.UI.IronOS.Views` — `BaseView<TPresenter>`, `IronOSKioskView`, `SuppliesAppView`, `BankAppView`, `ManagementAppView`, `ShopItemCardView`, plus modular shell views (`DesktopView`, `WindowManagerView`, `WindowDragger`, `MainTerminalView`, `FinancesAppView`, `SettingsAppView`, `WorkshopAppView`)
* `IronLegacy.UI.IronOS.Presenters` — `BasePresenter`, `IronOSKioskPresenter`, `SuppliesAppPresenter`, `BankAppPresenter`, `ManagementAppPresenter`, `ShopItemCardPresenter`, and companion presenters

Views hold zero business logic and expose pure visual query/update methods; Presenters own state subscriptions, input validation, and domain coordination.

### The 7 Unity 6 UI Toolkit Architectural Laws (`LAW 1–7`)
Codified in [AGENTS.md](AGENTS.md) to eliminate real-world Unity 6 UI Toolkit failure modes:

| Law | Rule | Engineering Rationale |
|---|---|---|
| **LAW 1** | **UIDocument Overlay vs. `PanelRenderer` Trap** | Screen-space terminals/HUDs strictly use `UIDocument` + `PanelScaleMode.ScreenSpaceOverlay`; world-space `PanelRenderer` renders invisibly in URP Game View with zero errors. |
| **LAW 2** | **100% Literal HEX Styling (No CSS `var()`)** | Unresolved `ThemeStyleSheet` tokens silently evaluate `var(--token)` to `rgba(0,0,0,0)`. Core stylesheets (`IronOS_Kiosk.uss`) use 100% literal hex colors (`#0F2C4C`, `#E5E7EB`, `#F8F9FA`, `#0078D7`, `#107C41`). |
| **LAW 3** | **Strict XML Namespaces** | Every UXML file declares `xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"` to prevent Unity 6's strict XML parser from silently aborting into an empty visual tree; `BindUIElements()` asserts `_root.childCount > 0`. |
| **LAW 4** | **Lifecycle Race-Condition Guards** | `OnEnable()` checks `if (_root.panel != null)` to run `InitializeMVP()` synchronously if already attached, paired with `[DefaultExecutionOrder(100)]` on `BaseView<TPresenter>`. |
| **LAW 5** | **Input System Action Map Switching** | Entering the terminal switches `PlayerInput` from `"Player"` to `"UI"` and unlocks the cursor; `TerminalManager.CloseTerminal()` is the single authoritative exit restoring `"Player"` and locking the cursor. |
| **LAW 6** | **Domain Reload & Unmanaged Buffer Safety** | All persistent `NativeArray<T>` and `GraphicsBuffer` owners hook `AssemblyReloadEvents.beforeAssemblyReload` in Editor builds and expose self-healing `EnsureBuffersAllocated()` guards. |
| **LAW 7** | **Three-App Single Responsibility** | Strictly separates procurement (`SUPPLIES.app`), corporate credit (`BANK.app`), and factory progression (`MANAGEMENT.app`) with an explicit Blueprint-to-Order seam. |

### Zero-GC Runtime Infrastructure
* **`ZeroAllocStringCache`**: Pre-allocated 10,000-entry integer lookup table (`[0, 9999]`) eliminating `.ToString()` heap pressure in UI updates.
* **`ZeroAllocCurrencyFormatter`**: 64-entry ring buffer formatting `$#,##0.00` and `$#,##0.00 / DAY` strings directly into UI Toolkit `Label` elements with zero runtime allocations.
* **Zero-GC Taskbar Clock**: Pre-allocated 86,400-entry `HH:mm:ss` string table updated at 1 Hz.
* **Lapsed Listener Hygiene**: Strict symmetrical event registration (`OnEnable`/`OnDisable` for MonoBehaviours and `Initialize`/`OnDispose` for Presenters via `EventRegistry`), verified by automated disposal unit tests.

### High-Performance Simulation & Logistics Backend
* **20 Hz Deterministic Tick Engine**: `SimulationManager` drives a fixed 50 ms step via a 64-bit accumulator with Spiral of Death clamping (max 3 ticks/frame). Machines implement `IMachineCore` (`BaseMachineCore`, `MachineBuffer`, `RecipeSO`) using integer `ProcessingTicks` rather than floating-point `Time.deltaTime`.
* **Burst-Compiled Reverse-Crawling Conveyors**: 4-byte `BeltItem` scalars processed in descending index order by `ConveyorAdvanceJob`, `ConveyorInterpolationJob`, and `ConveyorTranslationJob` (`[BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Fast)]`, `math.nlerp`, `Loop.ExpectVectorized()`, and arc-length parameterized `SplineBaker`).
* **Double-Buffered `BatchRendererGroup` (BRG) DMA**: `BRGManager` and `ConveyorLogisticsSystem` pack transforms into 48-byte `float3x4` matrices, reserve zero-cleared sentinel slot `[0]`, and upload asynchronously via `GraphicsBuffer.LockBufferForWrite<float3x4>` without stalling `OnPerformCulling`.

---

## Automated Test Suite

The repository includes **50 verified Unity EditMode unit tests** under `Assets/Scripts/Editor/` (`IronLegacy.Editor.asmdef`), plus runtime factory integration harnesses:

| Test Suite | Namespace | Tests | Verified Coverage |
|---|---|---|---|
| `IronOSSuppliesSyncTests.cs` | `IronLegacy.Editor` | **8** | `IronOS_KioskMarket.uxml`, `SupplyItemCard.uxml`, and `CartItem.uxml` loading/cloning; `ZeroAllocCurrencyFormatter`; live `EconomyManager` balance sync across `BANK.app` loans; Lapsed Listener presenter disposal |
| `ManagementAppTests.cs` | `IronLegacy.Editor` | **32** | All 4 progression grids (`BLUEPRINTS`, `MACHINERY`, `FACILITY`, `AUTOMATION`), tab switching, purchase deductions & state transitions, Overview Dashboard cards, Device Manager overclocking & buffer flush |
| `BankAppTests.cs` | `IronLegacy.Editor` | **9** | `IronOS_KioskBank.uxml` cloning, loan disbursement via `BankManager`, installment & early payoff math, debt telemetry UI updates, Lapsed Listener cleanup |
| `OrderManagerTests.cs` | `IronLegacy.Editor` | **1** | Blueprint tier unlock progression seam enabling higher-tier contracts in `OrderManager` |

Additional runtime/sandbox harnesses on disk:
* `Assets/Scripts/FactoryChainTest.cs` — End-to-end deterministic factory & conveyor chain harness
* `Assets/Scripts/MachineTestBootstrapper.cs` — Machine FSM & recipe buffer bootstrapper

---

## Project Structure

```text
ironos-unity-ui-toolkit/
├── Assets/
│   ├── Scenes/
│   │   └── SampleScene.unity              # Playable workshop & IronOS kiosk terminal scene
│   ├── Scripts/
│   │   ├── Economy/                       # EconomyManager, BankManager, BankLoanRecord
│   │   ├── Editor/                        # 4 EditMode test suites + IronOS validators & setup menus
│   │   ├── Environment/                   # WorkshopManager, CleaningTool, Debris
│   │   ├── Logistics/                     # TerminalManager, TerminalInteractable, DeliveryManager, OrderManager
│   │   ├── Production/                    # Manual production mini-game states & HUD
│   │   ├── UI/IronOS/
│   │   │   ├── Core/                      # IView, IPresenter, EventRegistry, ZeroAlloc* utilities
│   │   │   ├── Icons/                     # 32-bit minimalist OS glyphs & crosshairs
│   │   │   ├── Presenters/                # IronOSKioskPresenter, Supplies/Bank/Management presenters
│   │   │   ├── USS/                       # IronOS_Kiosk.uss (100% literal HEX), IronOSTokens.uss
│   │   │   ├── UXML/                      # Kiosk shell, 3 app views, card & cart templates
│   │   │   └── Views/                     # BaseView<T>, IronOSKioskView, Supplies/Bank/Management views
│   │   ├── BRGManager.cs                  # Double-buffered BatchRendererGroup DMA renderer
│   │   ├── ConveyorAdvanceJob.cs          # Burst reverse-crawling conveyor physics
│   │   ├── SimulationManager.cs           # 20 Hz deterministic tick driver
│   │   └── IronLegacy.asmdef
│   ├── Settings/                          # URP 17.x PC/Mobile pipeline & renderer assets
│   ├── StarterAssets/                     # Unity FirstPerson Controller (third-party)
│   ├── TextMesh Pro/                      # Unity TextMesh Pro resources (third-party)
│   └── UI Toolkit/                        # PanelSettings & runtime theme assets
├── Packages/                              # manifest.json & packages-lock.json
├── ProjectSettings/                       # Unity 6000.5.9f1 project configuration
├── Tools/Icons/                           # Python scripts for procedural icon & crosshair generation
├── docs/media/                            # Showcase screenshots & demo GIFs
├── AGENTS.md                              # Authoritative engineering architecture & Laws 1–7
├── OPTIMIZATIONS.md                       # Profiling audit & performance backlog
├── PROGRESS.MD                            # Milestone & development log
└── LICENSE
```

---

## Quick Start

### Prerequisites
* **Unity Hub** with **Unity `6000.5.9f1`** installed
* No Git LFS required (lightweight ~10 MB repository)

### Run the Showcase
1. Clone the repository:
   ```bash
   git clone https://github.com/Bahabie/ironos-unity-ui-toolkit.git
   ```
2. Open the cloned `ironos-unity-ui-toolkit` folder in **Unity Hub** using **Unity `6000.5.9f1`**.
3. Open `Assets/Scenes/SampleScene.unity`.
4. Enter **Play Mode**.
5. Walk to the workstation terminal (`WASD` + mouse look) and press **`E`** (`Interact`) to boot **IronOS** (automatically switches `PlayerInput` from `"Player"` to `"UI"` and unlocks the cursor).
6. Launch **`SUPPLIES.app`**, **`BANK.app`**, and **`MANAGEMENT.app`** from the desktop or taskbar — try taking a commercial loan in `BANK.app` and watch your capital synchronize immediately in `SUPPLIES.app`.
7. Press **`Esc`** or click the desktop power/close controls to invoke `TerminalManager.CloseTerminal()` and return seamlessly to first-person movement.

### Run Automated EditMode Tests
1. In the Unity Editor, open **Window → General → Test Runner**.
2. Select the **EditMode** tab.
3. Click **Run All** to execute all 50 tests across `IronOSSuppliesSyncTests`, `ManagementAppTests`, `BankAppTests`, and `OrderManagerTests`.

---

## Third-Party Attribution & License

* **First-Party Code & Assets**: All custom C# scripts, UXML/USS stylesheets, iconography, tools, and documentation authored for IronOS / Iron Legacy are licensed under the **MIT License** — see [LICENSE](LICENSE).
* **Third-Party Unity Assets**:
  * `Assets/StarterAssets/` — **Unity Starter Assets - FirstPerson** by Unity Technologies, provided under the **Unity Companion License** (remains subject to Unity's license terms).
  * `Assets/TextMesh Pro/` — **TextMesh Pro** essential resources by Unity Technologies, provided under Unity's respective license terms.
