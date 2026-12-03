# AGENTS.md — Authoritative Architecture & Technical Laws

> **Project**: Iron Legacy: Industrial Rise  
> **Engine**: Unity 6000.5.9f1 | Universal Render Pipeline (URP 17.x) | New Input System 1.20.0  
> **Scope**: System Architecture, Simulation Engine, DOTS/BRG Logistics, UI Toolkit Guidelines, and Interaction Contracts.

---

# 1. Core Engine & Pipeline Constraints

- **Unity Engine Version**: Unity **6000.5.9f1** — do not upgrade editor version or package dependencies without explicit sign-off.
- **Render Pipeline**: **URP 17.x** (Universal Render Pipeline) — built-in RP shaders and materials are forbidden. Dedicated pipeline assets reside in `Assets/Settings/` (`PC_RPAsset` / `PC_Renderer` and `Mobile_RPAsset` / `Mobile_Renderer`).
- **Input System**: **New Input System (`com.unity.inputsystem 1.20.0`)** exclusively, configured via `Assets/InputSystem_Actions.inputactions`.
  - All gameplay scripts must read input via `InputActionReference` (e.g. `WasPressedThisFrame()`) or the `StarterAssetsInputs` event pattern.
  - Legacy `UnityEngine.Input` (e.g. `Input.GetKeyDown`, `Input.GetAxis`, `Input.mousePosition`) is **strictly forbidden** anywhere in the project.
- **Camera Stack**: **Cinemachine 3.x** API exclusivity. Use `CinemachineCamera` components. Legacy Cinemachine 2.x APIs (such as `CinemachineVirtualCamera`) are obsolete and forbidden.
- **Player Controller**: First-person locomotion is driven exclusively by `CharacterController` via `StarterAssets.FirstPersonController`. Never attach a `Rigidbody` to the player root.
- **Change Safety & Repository Rules**:
  - **Asset Metas**: Every asset file must maintain its companion `.meta` file. Never delete, recreate, or rename `.meta` files manually.
  - **Serialization**: Scene and asset files must maintain YAML text serialization (`Force Text`).
  - **Serialized Fields**: Never rename `[SerializeField]` private or protected field names without explicit migration (`[FormerlySerializedAs]`), as this silently breaks scene and prefab bindings.
  - **Package Manifest**: `Packages/manifest.json` and `Packages/packages-lock.json` must remain synchronized; never manually edit `packages-lock.json`.
  - **Namespaces**: Custom code must reside in designated architectural namespaces: `IronLegacy.Simulation`, `IronLegacy.Visuals`, `IronLegacy.Production`, `IronLegacy.Logistics`, and `IronLegacy.UI` (Stage 3 IronOS UI Toolkit / MVP scripts use the sub-namespaces `IronLegacy.UI.IronOS.Core`, `IronLegacy.UI.IronOS.Views`, and `IronLegacy.UI.IronOS.Presenters`). Do not pollute the `StarterAssets` namespace.

---

# 2. High-Performance Simulation & Zero-GC Laws [Mandatory]

Factory simulation, logistics processing, and rendering pipes execute on aggressive real-time budgets with **zero tolerance for Garbage Collection pressure**:

- **Zero-Allocation Hot Paths**:
  - **No LINQ**: Prohibited in all update loops, job schedules, conveyor ticks, and culling callbacks.
  - **No `foreach` over Managed Collections**: Prohibited on `List<T>`, `Dictionary<K,V>`, or `HashSet<T>` in hot paths (use indexed `for` loops over flat arrays).
  - **Zero String Allocations**: Prohibited runtime string interpolation (`$""`), concatenation (`+`), or `.ToString()` inside tick routines. Utilize pre-allocated buffers, `FixedString64Bytes`, or `ZeroAllocStringCache`.
  - **Native & Stack Allocations**: Use `NativeArray<T>`, `NativeList<T>`, or `Span<T>` with `Allocator.Temp` or `Allocator.TempJob` for transient simulation buffers.
- **20 Hz Deterministic Tick Engine**:
  - `SimulationManager.cs` is the **sole authoritative driver** of factory and machine state transitions, operating at a fixed 20 Hz tick rate (50 ms steps) with Spiral of Death clamping (max 3 ticks/frame).
  - All machine logic must implement `IMachineCore` and execute via `IMachineCore.Tick(int currentTick)`.
  - `MonoBehaviour.Update()` is **strictly forbidden** for machine state, production progress, or logistics calculations. `Update()` is reserved solely for input polling and visual interpolation.
- **Deterministic Integer Timers**:
  - **No `Time.deltaTime` or `Time.time` in Simulation**: Never accumulate `float` values for machine cycles, belt speeds, or cooldowns. Float accumulation causes IEEE 754 precision drift over long sessions.
  - **Integer `ProcessingTicks`**: All processing durations, recipe timers, and delay windows must be expressed in whole integer simulation ticks (multiples of 50 ms).
- **Lapsed Listener Event Safety**:
  - Event-driven visual components (`MachineVisuals`, UI views) must subscribe (`+=`) to simulation events exclusively in `OnEnable()` and unsubscribe (`-=`) exclusively in `OnDisable()`.
  - Subscribing in `Awake()` or `Start()` without symmetrical unsubscription in `OnDisable()` is strictly forbidden; it creates persistent delegate references that leak destroyed `GameObject` instances across scene transitions.

---

# 3. DOTS, Burst & BatchRendererGroup (BRG) Architecture

- **Dumb Data Logistics**:
  - Conveyor items are lightweight 4-byte structs (`BeltItem`) tracking a single 1D scalar (`float distance`).
  - Belt items have **no GameObject, Transform, Rigidbody, or Collider representation**.
  - Belt lanes are flat `NativeArray<BeltItem>` buffers housed inside `BeltSegmentData`.
- **Reverse-Crawling Conveyor Algorithm**:
  - Conveyor logistics jobs process lanes strictly in **reverse order** (end to start, descending index).
  - Collision clamping is implicit: each item's advance distance is evaluated as `math.min(forward_advance, predecessor_distance - item_radius)`. No secondary collision passes are permitted.
- **Burst Compilation Standard**:
  - Every `IJob`, `IJobFor`, and `IJobParallelFor` operating on simulation or belt data must declare:
    ```csharp
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Fast, FloatPrecision = FloatPrecision.Standard)]
    ```
  - `CompileSynchronously = true` forces Burst compilation at editor time, surfacing code generation errors immediately rather than deferring to runtime.
- **SIMD Enforcement**:
  - Use `math.nlerp` instead of `math.slerp` for all rotation and direction blending in jobs — `nlerp` is branchless and SIMD-friendly; `slerp` forces trigonometric branching and disables auto-vectorization.
  - In all hot inner loops processing belt items or transform matrices, enforce vectorization:
    ```csharp
    Unity.Burst.CompilerServices.Loop.ExpectVectorized();
    ```
- **BRG Memory Layout & Sentinel Slot**:
  - Transform matrices uploaded to the GPU must be packed strictly into **48-byte `float3x4`** column-major matrices (position stored in column 3). Never upload 64-byte `float4x4` or `Matrix4x4` structs.
  - **Sentinel Slot `[0]`**: Slot `[0]` of every BRG `GraphicsBuffer` is a reserved null sentinel and must remain zeroed at all times. Live instances begin at index `[1]` (instance index `i` maps to buffer slot `i + 1`).
- **Double-Buffered DMA Transfers**:
  - Matrix uploads must utilize double-buffering via `GraphicsBuffer.LockBufferForWrite<float3x4>`:
    ```csharp
    var writeBuffer = _graphicsBuffers[_writeIndex];
    var mapped = writeBuffer.LockBufferForWrite<float3x4>(0, instanceCount + 1);
    // ... populate mapped NativeArray ...
    writeBuffer.UnlockBufferAfterWrite<float3x4>(instanceCount + 1);
    ```
  - **Never invoke `JobHandle.Complete()` inside `OnPerformCulling`**. All compute jobs must be scheduled from the main thread prior to the culling invocation to avoid stalling the render thread.

---

# 4. Unity 6 UI Toolkit Guidelines (Laws 1 through 7)

Every UI screen, kiosk terminal, and HUD overlay in IronOS must strictly obey these seven non-negotiable architectural laws:

### LAW 1 — The PanelRenderer Trap
**NEVER** replace `UIDocument` with `PanelRenderer` for screen-space HUDs, terminals, or overlays in URP.
- `PanelRenderer` is a world-space mesh renderer designed for in-world 3D quads. In URP Game View, camera positioning causes world-space panels to render completely invisible with zero console errors.
- `UIDocument` paired with `PanelSettings.renderMode = PanelScaleMode.ScreenSpaceOverlay` is the sole authorized architecture for 2D overlays. Ignore Inspector deprecation warnings.

### LAW 2 — The CSS `var()` Transparency Bug
Unity 6 resolves `var(--token)` only after the `ThemeStyleSheet` asset has fully resolved into the `PanelSettings`. A missing or delayed theme resolves all CSS variables to `rgba(0,0,0,0)`, causing UI elements to render 100% transparent without errors.
- **Rule**: All critical structural properties (backgrounds, borders, window frames, card surfaces) must declare **100% literal hex colors** in USS (`#0F2C4C`, `#E5E7EB`, `#F8F9FA`, `#0078D7`, `#107C41`). Zero CSS `var()` variables are permitted in core stylesheets.

### LAW 3 — Strict XML Namespaces
Unity 6's UXML parser is a strict XML parser. Using `xsi:` attributes (such as `xsi:noNamespaceSchemaLocation`) without declaring the XML Schema Instance namespace causes the parser to **silently abort parsing and produce an empty visual tree** (`rootVisualElement.childCount == 0`).
- **Rule**: Every UXML template must declare:
  ```xml
  <ui:UXML xmlns:ui="UnityEngine.UIElements"
           xmlns:uie="UnityEditor.UIElements"
           xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  ```
  Always assert `_root.childCount > 0` in `BindUIElements()`.

### LAW 4 — Lifecycle Race Conditions (`AttachToPanelEvent` vs `OnEnable`)
In Unity 6, `UIDocument.rootVisualElement` may already be attached to its panel before `MonoBehaviour.OnEnable()` fires. Registering `AttachToPanelEvent` without verification causes the event to never trigger, permanently stalling UI initialization.
- **Rule**: In `OnEnable()`, verify `if (_root.panel != null)` and invoke `InitializeMVP()` synchronously.
- **Rule**: All `BaseView<TPresenter>` MonoBehaviours must specify `[DefaultExecutionOrder(100)]` ensuring `UIDocument` (order 0) fully clones the visual tree before view bindings occur.

### LAW 5 — UI Input Lock & Action Map Switching
UI Toolkit panels do not intercept Input System events automatically. Failing to transition input maps leaves the player frozen.
- **Rule**: Terminal opening must execute:
  ```csharp
  _playerInput.SwitchCurrentActionMap("UI");
  Cursor.lockState = CursorLockMode.None;
  Cursor.visible = true;
  ```
- **Rule**: Terminal closing must execute:
  ```csharp
  _playerInput.SwitchCurrentActionMap("Player");
  Cursor.lockState = CursorLockMode.Locked;
  Cursor.visible = false;
  ```
- **Rule**: The single authoritative exit pathway is `TerminalManager.CloseTerminal()`, which fires `TerminalInteractable.RaiseTerminalClosed()`.

### LAW 6 — NativeContainer Domain Reload & Unmanaged Buffer Lifecycle
`NativeArray<T>` with `Allocator.Persistent` and `GraphicsBuffer` live in unmanaged memory. During Unity Domain Reloads (script recompilation during play mode), Mono instances are cleared but `OnDestroy()` is not called on active scene objects, triggering native memory leaks and subsequent null `AtomicSafetyHandle` exceptions.
- **Rule**: All MonoBehaviours managing unmanaged buffers must register `AssemblyReloadEvents.beforeAssemblyReload` in Editor builds to cleanly dispose buffers before domain unload.
- **Rule**: Implement self-healing allocators (`EnsureBuffersAllocated()`) at the entry of `OnEnable()` and `Update()` to safely reconstitute buffers post-reload.

### LAW 7 — IronOS Three-App Separation & Single Responsibility
The IronOS desktop ecosystem strictly enforces a single-responsibility UX architecture across its three core applications:
- **`SUPPLIES.app`**: Dedicated exclusively to raw material ordering, requisition cart staging, and physical loading dock delivery via `DeliveryManager`.
- **`BANK.app`**: Dedicated exclusively to corporate credit lines, commercial loans, amortization schedules, and debt repayments via `BankManager`.
- **`MANAGEMENT.app`**: Dedicated exclusively to the 4 core factory progression pillars:
  1. `BLUEPRINTS`: Unlocking metallurgical fastener manufacturing permits.
  2. `MACHINERY`: Procuring and installing heavy industrial factory equipment.
  3. `FACILITY`: Purchasing real estate expansions, utility bays, and factory halls.
  4. `AUTOMATION`: Commissioning conveyor networks, diverter gates, and packaging robotics.
  * Duplicate store or financial tabs in `MANAGEMENT.app` (e.g. legacy `MATERIALS` and `FINANCES`) are permanently prohibited.
- **Blueprint-to-Order Seam**:
  - Unlocking permits in `MANAGEMENT.app` (`ManagementAppPresenter.CompleteBlueprintPurchase`) must strictly call `OrderManager.Instance.UnlockBlueprintTier(tierIndex)`.
  - `OrderManager` unlocks the corresponding tier in its 6-tier procedural contract pool (`AvailableOrders`), auto-activates the newly unlocked contract via `AcceptOrder()` when idle (`ActiveOrder == null`), and raises `OnBlueprintTierUnlocked` for runtime systems without introducing a fourth IronOS application outside `SUPPLIES.app`, `BANK.app`, and `MANAGEMENT.app`.

---

# 5. Gameplay & Interaction Contracts

- **`IInteractable` Contract**:
  - All interactable scene entities must implement `IInteractable` (`Assets/Scripts/IInteractable.cs`):
    * `string GetInteractionPrompt()`: Returns context readout (e.g. `"Press E to Pick Up"`).
    * `bool IsPickupable { get; }`: Distinguishes carriable physical objects (`true`) from fixed terminal/machine props (`false`).
    * `void OnInteract()`: Invoked on interaction trigger.
    * `void OnHold()`: Invoked continuously while carried in hand.
    * `void OnDrop()`: Invoked when the object is released or dropped.
- **Hand Pivot Architecture**:
  - For carriable items with specific grip alignments, offset data (`HoldableSettings`) **must be applied exclusively to the `holdPosition` parent Transform**, never to the carried object itself:
    ```
    [CameraRig]
      └── [holdPosition]   ← Apply HoldableSettings localPosition and localRotation HERE
            └── [Carried]   ← Reset to (0,0,0) and Quaternion.identity. Animator freely owns this space.
    ```
  - This prevents conflicts where an object's `Animator` overwrites carry offsets every frame via Write Defaults.
- **Animator / Rigidbody Lifecycle Rule**:
  - Any entity possessing both an `Animator` and a `Rigidbody` must implement the strict lifecycle state machine:
    * `Awake()`: `_animator.enabled = false` (Rigidbody owns transform; prevents Animator Idle state from zeroing physics rotation).
    * `OnInteract()`: `_animator.enabled = true` (Arms animator before Rigidbody becomes kinematic).
    * `OnDrop()`: `_animator.ResetTrigger(hash); _animator.enabled = false;` (Releases transform back to dynamic Rigidbody immediately).
- **Manual Production Mini-Games**:
  - **Metal Wire Cutting Station**:
    * Triggered via Cutting Machine station (`IsPickupable => false`).
    * Mouse tracing stencil; reads continuous mouse delta exclusively via New Input System `<Mouse>/delta`.
    * Normalized accuracy scored against target path; minimum pass threshold `CuttingMinAccuracy = 0.75`.
    * Deterministic simulation budget: `CuttingTimeoutTicks = 60` ticks (3.0 s at 20 Hz). Auto-scraps workpiece on timeout or abort.
  - **Nail Head Shaping Press**:
    * Triggered via Shaping Press station (`IsPickupable => false`).
    * A-D rhythmic keystroke alternation driven by `ShapeLeft` and `ShapeRight` actions in the `MiniGame` action map.
    * Cue window duration enforced via integer ticks (`CueWindowTicks = 6` ticks / 300 ms).
    * Progresses along integer counter `[0, MaxHits]`; scraps workpiece upon reaching `MaxMisses = 3`.
    * Emits zero-allocation `Action<ShapingResult>` completion event with blittable struct payload.
- **Workshop Cleaning System**:
  - Cleanliness is tracked as an integer score `[0, MaxCleanliness]` on the `WorkshopManager` singleton.
  - Cleaning tool executes non-allocating queries via `Physics.OverlapSphereNonAlloc` into a pre-allocated `Collider[]` buffer.
  - Full cleanliness (`WorkshopManager.IsClean == true`) gates player authorization to accept terminal orders.

---

# 6. Real Engine Pitfalls & Gotchas (Curated & Active)

1. **Cinemachine 3.x API Divergence**:
   Cinemachine 3.x replaces virtual cameras with `CinemachineCamera`. Code examples referencing `CinemachineVirtualCamera` or Cinemachine 2.x extension classes will fail compilation. Always reference the Cinemachine 3.x namespace and API contracts.
2. **`math.slerp` Vectorization Penalty**:
   Using `math.slerp` inside Burst jobs silently breaks SIMD auto-vectorization across both AVX2 and ARM Neon targets. Always use branchless `math.nlerp` for rotation and directional blending.
3. **`GraphicsBuffer.Target.Raw` 4-Byte Stride Requirement**:
   Raw `GraphicsBuffer` instances require total buffer byte capacity to be an exact multiple of 4 bytes. Allocating uneven byte counts causes silent GPU DMA read faults.
4. **BRG Sentinel Slot Zero-Clearing**:
   Unity does not zero-initialize native graphics buffers upon creation. The reserved BRG sentinel slot `[0]` must be explicitly cleared to zero upon initialization to prevent the GPU Resident Drawer from reading corrupt instance counts.
5. **PanelSettings Corrupt GUID Serialization**:
   Modifying scene YAML or `PanelSettings` asset references directly can corrupt GUID links, causing `ThemeStyleSheet` assets to silently fail runtime binding even when populated in the Inspector. The only reliable resolution is programmatic re-instantiation via Editor utility (`ScriptableObject.CreateInstance<PanelSettings>()`) and re-binding via `AssetDatabase`.
6. **Assembly Definition (`.asmdef`) UI Toolkit Linkage**:
   Custom assembly definitions (such as `IronLegacy.asmdef`) must explicitly declare a reference to `Unity.UI` to resolve UI Toolkit types (`UIDocument`, `VisualElement`, `PanelSettings`). Without this reference, compilation succeeds in default global assemblies but fails in custom modules with ambiguous type errors.
