// =============================================================================
// FactoryChainTest.cs
// Iron Legacy: Industrial Rise
// Phase 2.1–2.3 — End-to-End Factory Chain Integration Test
// =============================================================================
//
// PURPOSE:
//   This script proves that the Phase 2.1–2.3 simulation architecture works
//   correctly in a real, multi-machine factory automation scenario.
//
//   It simulates the following production chain:
//
//     [Infinite Iron Source]
//            │
//            ▼  DummyBuffer (input: infinite Iron)
//     ┌──────────────┐
//     │  Machine A   │  ← bearingRecipe (Iron → Bearings)
//     └──────────────┘
//            │
//            ▼  LogisticsBuffer (middle silo — observable in real time)
//     ┌──────────────┐
//     │  Machine B   │  ← boxRecipe (10 Bearings → Box)
//     └──────────────┘
//            │
//            ▼  DummyBuffer (output: infinite Box storage)
//
//   WHAT THIS TEST VALIDATES:
//     1. Two independent BaseMachineCore instances can coexist in SimulationManager.
//     2. The LogisticsBuffer correctly buffers items between machines —
//        Machine A fills it with Bearings; Machine B drains it to make Boxes.
//     3. The Blocked state works: Machine A blocks when the silo is full.
//     4. The Idle state works: Machine B idles when the silo is empty.
//     5. You can observe the oscillation in real-time via the Console log.
//
// HOW TO USE:
//   1. Attach this MonoBehaviour to any GameObject in the scene.
//   2. Assign a RecipeSO for Bearings (Iron → Bearing) to 'bearingRecipe'.
//   3. Assign a RecipeSO for Box (10 Bearings → Box) to 'boxRecipe'.
//   4. Ensure a SimulationManager exists in the scene (it is the 20 Hz tick engine).
//   5. Press Play. Watch the Console for the [FactoryChainTest] bearing-count log.
//
// REMOVAL CHECKLIST (when promoting to production):
//   □ Remove this file from Assets/Scripts/
//   □ Remove the companion .meta file (never delete .meta files manually!)
//   □ Replace with production factory/spawner scripts that inject real
//     MachineBuffer instances via the full logistics network.
//
// =============================================================================

using UnityEngine;
using IronLegacy.Simulation;   // SimulationManager, BaseMachineCore, IMachineCore
using IronLegacy.Logistics;    // IItemReceiver, IItemProvider
using IronLegacy.Production;   // RecipeSO

// We deliberately place this in IronLegacy.Testing to match the project
// convention established by MachineTestBootstrapper.cs. All test-only scripts
// live in this namespace so they can be stripped by a build preprocessor later.
namespace IronLegacy.Testing
{
    // =========================================================================
    // LogisticsBuffer — Bounded Middle Silo
    // =========================================================================
    //
    // This struct is the centrepiece of this test. It plays a dual role:
    //   • As the OUTPUT buffer for Machine A  → Machine A deposits Bearings here.
    //   • As the INPUT  buffer for Machine B  → Machine B extracts Bearings here.
    //
    // Because BaseMachineCore stores the output buffer as IItemProvider and the
    // input buffer as IItemReceiver (both interfaces resolved via runtime casts),
    // this struct MUST implement BOTH interfaces to satisfy both machine sides.
    //
    // STRUCT, NOT CLASS — Architectural Compliance:
    //   The zero-allocation architecture contract (documented in IItemReceiver.cs
    //   and IItemProvider.cs) mandates that all implementors be VALUE TYPES.
    //   This allows the JIT's `constrained.` IL prefix to devirtualize interface
    //   calls via static dispatch, eliminating GC boxing in generic hot paths.
    //
    //   Note: BaseMachineCore stores these buffers as interface-typed fields
    //   (IItemReceiver / IItemProvider), which causes a single boxing allocation
    //   at construction time — an accepted architectural trade-off documented in
    //   BaseMachineCore.cs ("NOTE ON INTERFACE STORAGE"). Since machines are
    //   created once, this does NOT produce per-tick GC pressure.
    //
    // ARRAY SIZE & CAPACITY:
    //   The int[] array has a fixed size of 10 slots (indices 0–9).
    //   Each index IS the ItemID, and the stored value IS the quantity.
    //   This gives us O(1) reads and writes — identical to MachineBuffer's
    //   NativeArray<int> design, but using managed memory for test simplicity.
    //
    //   MaxPerSlot caps how many of each item can be stored.
    //   CanAcceptItem returns false when the slot would exceed this cap,
    //   which causes Machine A to enter the Blocked state — exactly the
    //   backpressure mechanism the test is designed to demonstrate.

    /// <summary>
    /// A bounded, array-backed item buffer that acts as the shared middle silo
    /// between two <see cref="BaseMachineCore"/> instances in the factory chain test.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Implements both <see cref="IItemReceiver"/> (so Machine A can deposit into it)
    /// and <see cref="IItemProvider"/> (so Machine B can extract from it).
    /// </para>
    /// <para>
    /// <b>Storage contract:</b> <c>_counts[itemID]</c> = current quantity of that item.
    /// Array size is fixed at 10, so valid ItemIDs are 0–9 only.
    /// </para>
    /// <para>
    /// <b>⚠️ TEST-ONLY — DO NOT USE IN PRODUCTION ⚠️</b>
    /// Production code must use <see cref="IronLegacy.Production.MachineBuffer"/> with
    /// a <c>NativeArray&lt;int&gt;</c> for Burst compatibility and zero-allocation guarantees.
    /// </para>
    /// </remarks>
    public struct LogisticsBuffer : IItemReceiver, IItemProvider
    {
        // ── PRIVATE STORAGE ───────────────────────────────────────────────────
        //
        // A fixed-size managed int[] where:
        //   Index = ItemID (must be in range [0, BufferSlots-1])
        //   Value = Current quantity of that item in this silo
        //
        // WHY int[] INSTEAD OF NativeArray<int>?
        //   For this test harness only, we prefer the simpler managed int[] because:
        //   a) We need the buffer to be observable from MonoBehaviour (managed domain).
        //   b) NativeArray requires explicit Dispose() management and Allocator
        //      decisions that are not the focus of this chain test.
        //   c) The boxing already occurs once at BaseMachineCore's constructor;
        //      the allocation of a 40-byte int[] is negligible by comparison.
        //
        //   In production, this MUST be replaced with MachineBuffer (NativeArray<int>).

        /// <summary>
        /// The number of distinct item slots this buffer can track.
        /// ItemIDs must be in the range [0, <c>BufferSlots - 1</c>].
        /// </summary>
        public const int BufferSlots = 10;

        /// <summary>
        /// The maximum quantity of any single item that this silo can hold.
        /// When a slot reaches this limit, <see cref="CanAcceptItem"/> returns
        /// <c>false</c>, causing the upstream machine to enter the Blocked state.
        /// Set to 50 so the silo is large enough to visualise fill/drain cycles
        /// over several seconds at the default 20 Hz tick rate.
        /// </summary>
        public const int MaxPerSlot = 50;

        // The actual item count array.
        // NOTE: Because this is a struct, the int[] reference IS the field.
        // The array itself lives on the managed heap; the struct holds only
        // the reference (8 bytes on 64-bit). This is consistent with how
        // NativeArray<T> works (the struct holds a pointer to unmanaged memory).
        private int[] _counts;

        // ── CONSTRUCTOR ───────────────────────────────────────────────────────

        /// <summary>
        /// Initialises a new <see cref="LogisticsBuffer"/> with all item slots
        /// at zero. Must be called before the buffer is injected into any machine.
        /// </summary>
        public void Initialize()
        {
            // Allocate the backing array. All elements are zero-initialized by
            // the CLR's default array initialisation guarantee (no explicit clear needed).
            _counts = new int[BufferSlots];
        }

        // ── SAFETY HELPER ─────────────────────────────────────────────────────

        /// <summary>
        /// Returns the current count of the specified item. Used by the owning
        /// <see cref="FactoryChainTest"/> MonoBehaviour to read the bearing count
        /// for console logging. This is NOT part of the IItemReceiver/IItemProvider
        /// contract — it is a test-harness-only observation API.
        /// </summary>
        /// <param name="itemID">The item ID to query (must be in [0, BufferSlots-1]).</param>
        /// <returns>The current quantity of that item in the silo, or 0 if the
        /// itemID is out of range or the buffer has not been initialised.</returns>
        public int GetCount(int itemID)
        {
            // Guard against uninitialised array or out-of-range ID.
            // Both conditions return 0 (safe sentinel value for logging).
            if (_counts == null || itemID < 0 || itemID >= BufferSlots)
            {
                return 0;
            }
            return _counts[itemID];
        }

        // ── IItemReceiver IMPLEMENTATION ──────────────────────────────────────
        //
        // These two methods are called by Machine A (output side) when it wants
        // to deposit finished Bearings into this silo.

        /// <summary>
        /// Returns <c>true</c> if this silo has room to accept the requested
        /// quantity of the given item without exceeding <see cref="MaxPerSlot"/>.
        /// </summary>
        /// <param name="itemID">The item to check capacity for.</param>
        /// <param name="amount">The quantity to check.</param>
        /// <returns>
        /// <c>true</c> if <c>_counts[itemID] + amount &lt;= MaxPerSlot</c>;
        /// <c>false</c> if the addition would overflow the slot cap.
        /// When <c>false</c>, the upstream <see cref="BaseMachineCore"/> transitions
        /// to <see cref="IronLegacy.Simulation.MachineState"/> Blocked.
        /// </returns>
        /// <remarks>
        /// This is a PURE READ-ONLY QUERY — it must NOT mutate state. The machine
        /// FSM may call this many times per tick before committing to a write via
        /// <see cref="ReceiveItem"/>. Side effects here would corrupt the simulation.
        /// </remarks>
        public bool CanAcceptItem(int itemID, int amount)
        {
            // Guard: reject out-of-range ItemIDs or uninitialised buffer.
            // This prevents ArrayIndexOutOfRangeException in the simulation loop.
            if (_counts == null || itemID < 0 || itemID >= BufferSlots)
            {
                return false;
            }

            // Core capacity check: current count + requested amount must not
            // exceed the maximum allowed per slot. This is the backpressure gate.
            return (_counts[itemID] + amount) <= MaxPerSlot;
        }

        /// <summary>
        /// Deposits the specified quantity of an item into this silo.
        /// Must only be called after a successful <see cref="CanAcceptItem"/> check.
        /// </summary>
        /// <param name="itemID">The item to deposit (must be in [0, BufferSlots-1]).</param>
        /// <param name="amount">The quantity to add. Must be &gt; 0.</param>
        /// <remarks>
        /// <b>Caller's responsibility:</b> Always call <see cref="CanAcceptItem"/>
        /// before this. Calling without a prior capacity check may push the slot
        /// count above <see cref="MaxPerSlot"/>, corrupting simulation state.
        /// </remarks>
        public void ReceiveItem(int itemID, int amount)
        {
            // Guard: silently no-op on invalid state rather than throwing.
            // A throw here would bubble up through SimulationManager.Tick() and
            // halt the entire simulation — far worse than a silent overflow.
            if (_counts == null || itemID < 0 || itemID >= BufferSlots)
            {
                return;
            }

            // Atomic O(1) write: increment the slot by the received amount.
            _counts[itemID] += amount;
        }

        // ── IItemProvider IMPLEMENTATION ──────────────────────────────────────
        //
        // These two methods are called by Machine B (input side) when it wants
        // to extract Bearings from this silo to start a new production cycle.

        /// <summary>
        /// Returns <c>true</c> if this silo currently holds at least the requested
        /// quantity of the specified item, ready for extraction.
        /// </summary>
        /// <param name="itemID">The item to check availability for.</param>
        /// <param name="amount">The minimum quantity required.</param>
        /// <returns>
        /// <c>true</c> if <c>_counts[itemID] &gt;= amount</c>; <c>false</c> otherwise.
        /// When <c>false</c>, the downstream <see cref="BaseMachineCore"/> stays
        /// in the <see cref="IronLegacy.Simulation.MachineState"/> Idle state.
        /// </returns>
        /// <remarks>
        /// This is a PURE READ-ONLY QUERY — it must NOT mutate state.
        /// </remarks>
        public bool HasItem(int itemID, int amount)
        {
            // Guard: no items available if buffer is uninitialised or ID is invalid.
            if (_counts == null || itemID < 0 || itemID >= BufferSlots)
            {
                return false;
            }

            // Direct O(1) array check: does the slot have enough stock?
            return _counts[itemID] >= amount;
        }

        /// <summary>
        /// Removes the specified quantity of an item from this silo, making it
        /// available for the consuming machine's production cycle.
        /// Must only be called after a successful <see cref="HasItem"/> check.
        /// </summary>
        /// <param name="itemID">The item to extract (must be in [0, BufferSlots-1]).</param>
        /// <param name="amount">The quantity to remove. Must be &gt; 0.</param>
        /// <remarks>
        /// <b>Caller's responsibility:</b> Always call <see cref="HasItem"/>
        /// before this. Calling without a prior stock check may push the slot
        /// count below zero, causing negative inventory — undefined simulation state.
        /// </remarks>
        public void ExtractItem(int itemID, int amount)
        {
            // Guard: silently no-op on invalid state.
            if (_counts == null || itemID < 0 || itemID >= BufferSlots)
            {
                return;
            }

            // Atomic O(1) write: decrement the slot by the extracted amount.
            _counts[itemID] -= amount;
        }
    }


    // =========================================================================
    // FactoryChainTest — MonoBehaviour Test Harness
    // =========================================================================

    /// <summary>
    /// A Phase 2.1–2.3 integration test that boots a two-machine factory chain
    /// and logs the state of the shared <see cref="LogisticsBuffer"/> (middle silo)
    /// every second via <see cref="Update"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Chain topology:</b>
    /// <c>DummyBuffer (∞ Iron) → [Machine A] → LogisticsBuffer → [Machine B] → DummyBuffer (∞ Boxes)</c>
    /// </para>
    /// <para>
    /// <b>Usage:</b> Attach to any GameObject. Assign <see cref="bearingRecipe"/> and
    /// <see cref="boxRecipe"/> in the Inspector. Ensure a <see cref="SimulationManager"/>
    /// exists in the scene. Press Play and watch the Console.
    /// </para>
    /// <para>
    /// <b>⚠️ TEST-ONLY — Remove before shipping ⚠️</b>
    /// </para>
    /// </remarks>
    public class FactoryChainTest : MonoBehaviour
    {
        // ── INSPECTOR-EXPOSED FIELDS ──────────────────────────────────────────

        [Header("Factory Chain Recipes")]

        [Tooltip(
            "The recipe for Machine A: consumes Iron (e.g., ItemID = 1) and produces " +
            "Bearings (e.g., ItemID = 2). Assign a RecipeSO asset from the Project window.")]
        public RecipeSO bearingRecipe;

        [Tooltip(
            "The recipe for Machine B: consumes 10 Bearings (ItemID = 2) and produces " +
            "a Box (e.g., ItemID = 3). Assign a RecipeSO asset from the Project window.")]
        public RecipeSO boxRecipe;

        [Header("Observation Settings")]

        [Tooltip(
            "The ItemID of the Bearing item stored in the LogisticsBuffer (middle silo). " +
            "This must match the OutputID set on bearingRecipe and the InputID on boxRecipe. " +
            "Default = 2 (arbitrary test ID; must match your RecipeSO setup).")]
        public int bearingItemID = 2;

        // ── PRIVATE STATE ─────────────────────────────────────────────────────

        /// <summary>
        /// The pure-logic FSM for Machine A (Iron → Bearings).
        /// Registered with <see cref="SimulationManager"/> in <see cref="Start"/>
        /// and unregistered in <see cref="OnDestroy"/>.
        /// </summary>
        private BaseMachineCore _machineA;

        /// <summary>
        /// The pure-logic FSM for Machine B (10 Bearings → Box).
        /// Registered with <see cref="SimulationManager"/> in <see cref="Start"/>
        /// and unregistered in <see cref="OnDestroy"/>.
        /// </summary>
        private BaseMachineCore _machineB;

        /// <summary>
        /// The shared middle-silo buffer between Machine A (output) and Machine B (input).
        /// Machine A deposits Bearings here; Machine B extracts them.
        /// This field is kept on the MonoBehaviour so <see cref="Update"/> can read
        /// bearing counts for console logging WITHOUT triggering extra GC allocations —
        /// the struct itself is stored by value here, so GetCount() is a direct field read.
        /// </summary>
        private LogisticsBuffer _middleSilo;

        /// <summary>
        /// The accumulated real-world time since the last console log.
        /// Incremented by <c>Time.deltaTime</c> each frame (MonoBehaviour Update);
        /// reset to zero after each log emission.
        /// </summary>
        /// <remarks>
        /// ARCHITECTURAL NOTE — Why is this float acceptable here?
        /// The AGENTS.md rule against <c>Time.deltaTime</c> float accumulation
        /// applies specifically to SIMULATION LOGIC (machine processing durations).
        /// This timer is purely cosmetic — it drives a DEBUG LOG interval, not any
        /// simulation state. A 1-second log interval drifting by ±1 ms is harmless.
        /// The actual simulation remains deterministic via integer tick counters in
        /// <see cref="BaseMachineCore"/>, completely unaffected by this float.
        /// </remarks>
        private float _logTimer;

        /// <summary>
        /// How many real-world seconds between each console log of bearing count.
        /// Defaults to 1 second for readability. Reduce to 0.05f to log every tick.
        /// </summary>
        private const float LogIntervalSeconds = 1.0f;

        // ── UNITY LIFECYCLE: Start ────────────────────────────────────────────

        /// <summary>
        /// Bootstraps the two-machine factory chain.
        /// </summary>
        /// <remarks>
        /// Execution order:
        /// <list type="number">
        ///   <item>Validate all Inspector assignments.</item>
        ///   <item>Initialise the <see cref="LogisticsBuffer"/> middle silo.</item>
        ///   <item>Create Machine A with DummyBuffer (input) and the silo (output).</item>
        ///   <item>Create Machine B with the silo (input) and DummyBuffer (output).</item>
        ///   <item>Register both cores with <see cref="SimulationManager.Instance"/>.</item>
        /// </list>
        /// After <see cref="Start"/> returns, both machines begin receiving
        /// <c>Tick(0.05f)</c> calls at 20 Hz from the SimulationManager.
        /// </remarks>
        private void Start()
        {
            // ── STEP 0: Validate Inspector assignments ────────────────────────
            // Fail loudly with contextual errors rather than producing cryptic
            // NullReferenceExceptions deep in the simulation loop at tick time.

            if (bearingRecipe == null)
            {
                Debug.LogError(
                    "[FactoryChainTest] 'bearingRecipe' is not assigned in the Inspector. " +
                    "Assign a RecipeSO that consumes Iron and produces Bearings.", this);
                return;
            }

            if (boxRecipe == null)
            {
                Debug.LogError(
                    "[FactoryChainTest] 'boxRecipe' is not assigned in the Inspector. " +
                    "Assign a RecipeSO that consumes Bearings and produces Boxes.", this);
                return;
            }

            if (SimulationManager.Instance == null)
            {
                Debug.LogError(
                    "[FactoryChainTest] SimulationManager.Instance is null. " +
                    "Ensure a SimulationManager GameObject exists in the scene and " +
                    "that its Awake() has executed before this script's Start().", this);
                return;
            }

            // ── STEP 1: Initialise the LogisticsBuffer (middle silo) ──────────
            //
            // _middleSilo is a struct field on this MonoBehaviour. Calling Initialize()
            // allocates the backing int[] array. After this call, both Machine A and
            // Machine B can safely call CanAcceptItem / ReceiveItem / HasItem / ExtractItem.
            //
            // IMPORTANT: We initialise the silo BEFORE constructing the machines, so
            // that the BaseMachineCore constructors receive a fully-ready buffer.
            _middleSilo.Initialize();

            Debug.Log(
                $"[FactoryChainTest] LogisticsBuffer initialised. " +
                $"Capacity: {LogisticsBuffer.MaxPerSlot} units per slot, " +
                $"{LogisticsBuffer.BufferSlots} item slots.", this);

            // ── STEP 2: Create the DummyBuffer ───────────────────────────────
            //
            // DummyBuffer is a struct (value type). We create a single local instance.
            // It is passed to BaseMachineCore as both input (for Machine A) and output
            // (for Machine B). DummyBuffer simulates:
            //   • Infinite supply of all items  → Machine A's input will never be empty.
            //   • Infinite sink for all items   → Machine B's output will never be full.
            // This removes all logistics constraints EXCEPT the shared silo, which is
            // the key bottleneck the test is designed to observe.
            DummyBuffer infiniteSource = new DummyBuffer();

            // ── STEP 3: Create Machine A (Iron → Bearings) ───────────────────
            //
            // Machine A reads Iron from the infinite DummyBuffer (input)
            // and deposits finished Bearings into the shared LogisticsBuffer (output).
            //
            // BaseMachineCore's constructor accepts:
            //   inputBuffer  → IItemReceiver  (DummyBuffer implements IItemReceiver)
            //   outputBuffer → IItemProvider  (LogisticsBuffer implements IItemProvider)
            //
            // BOXING NOTE: Both _middleSilo (struct) and infiniteSource (struct) are
            // boxed once here when assigned to the interface-typed constructor parameters.
            // This is a single, one-time allocation at construction — NOT per-tick.
            // The boxing trade-off is documented in BaseMachineCore.cs ("NOTE ON INTERFACE STORAGE").
            //
            // CRITICAL — Reference vs. Copy:
            // Because LogisticsBuffer is a STRUCT, passing it directly would copy it.
            // The copy would be owned by Machine A, and Machine B would never see the
            // changes Machine A makes to it. To share mutable state between the two
            // machines, we must pass the SAME REFERENCE to both.
            //
            // In managed C#, boxing a struct creates a heap-allocated copy AND returns
            // a reference to that copy. If we box _middleSilo once for Machine A and
            // once for Machine B, we get TWO INDEPENDENT HEAP OBJECTS — the silo would
            // not be shared! This is the classic struct-sharing pitfall.
            //
            // THE SOLUTION: Box _middleSilo once into a single object reference, then
            // cast that reference to both IItemReceiver and IItemProvider when passing
            // to each machine. Both machines then point to the SAME heap object.
            // This ensures Machine A's ReceiveItem mutations are visible to Machine B's
            // HasItem queries.
            //
            // We use a local object variable to hold the single boxed instance:
            object boxedSilo = (object)_middleSilo;   // Box once → single heap object.

            // Store the boxed reference on this MonoBehaviour so Update() can read
            // the live mutation state (see _liveSiloRef field and Update() comments).
            _liveSiloRef = boxedSilo;

            // Cast the single boxed object to each required interface:
            IItemReceiver siloAsReceiver = (IItemReceiver)boxedSilo;  // Machine A's output
            IItemProvider siloAsProvider = (IItemProvider)boxedSilo;  // Machine B's input

            // Construct Machine A: DummyBuffer feeds it Iron; it deposits Bearings into the silo.
            _machineA = new BaseMachineCore(
                inputBuffer:  infiniteSource,  // IItemReceiver: infinite Iron supply (no wait)
                outputBuffer: siloAsProvider,  // IItemProvider: deposit Bearings to shared silo
                recipe:       bearingRecipe
            );

            Debug.Log(
                $"[FactoryChainTest] Machine A created. " +
                $"Recipe: '{bearingRecipe.name}' " +
                $"(ProcessingTicks: {bearingRecipe.ProcessingTicks}, " +
                $"~{bearingRecipe.ProcessingTimeSeconds:F2}s per cycle).", this);

            // ── STEP 4: Create Machine B (10 Bearings → Box) ─────────────────
            //
            // Machine B reads Bearings from the same shared LogisticsBuffer (input)
            // and deposits finished Boxes into the infinite DummyBuffer (output).
            //
            // BaseMachineCore's constructor accepts:
            //   inputBuffer  → IItemReceiver  (LogisticsBuffer implements IItemReceiver)
            //   outputBuffer → IItemProvider  (DummyBuffer implements IItemProvider)
            //
            // We pass siloAsReceiver here (same boxed object) so Machine B's input
            // buffer IS the same heap object that Machine A's output buffer points to.
            _machineB = new BaseMachineCore(
                inputBuffer:  siloAsReceiver,  // IItemReceiver: extract Bearings from shared silo
                outputBuffer: infiniteSource,  // IItemProvider: infinite Box output (no blocking)
                recipe:       boxRecipe
            );

            Debug.Log(
                $"[FactoryChainTest] Machine B created. " +
                $"Recipe: '{boxRecipe.name}' " +
                $"(ProcessingTicks: {boxRecipe.ProcessingTicks}, " +
                $"~{boxRecipe.ProcessingTimeSeconds:F2}s per cycle).", this);

            // ── STEP 5: Register both machines with SimulationManager ─────────
            //
            // After registration, SimulationManager.Update() will call:
            //   _machineA.Tick(0.05f) at 20 Hz
            //   _machineB.Tick(0.05f) at 20 Hz
            //
            // The order of registration determines the order of tick dispatch within
            // a single frame. Machine A is registered first — it will tick before
            // Machine B each frame. This means Bearings Machine A produces this tick
            // are immediately visible to Machine B's HasItem check on the same tick.
            // This is the desired behaviour for a synchronous factory chain.
            SimulationManager.Instance.Register(_machineA);
            SimulationManager.Instance.Register(_machineB);

            Debug.Log(
                "[FactoryChainTest] Both machines registered with SimulationManager. " +
                "Factory chain is LIVE. Watch the Console for bearing-count logs.", this);
        }


        // ── UNITY LIFECYCLE: Update ───────────────────────────────────────────

        /// <summary>
        /// Logs the current Bearing count inside the <see cref="LogisticsBuffer"/>
        /// (middle silo) once per second, providing a real-time window into the
        /// factory chain's throughput and backpressure behaviour.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why Update() for logging instead of a simulation tick?</b>
        /// </para>
        /// <para>
        /// The AGENTS.md rule prohibits <c>MonoBehaviour.Update()</c> for SIMULATION
        /// LOGIC. Logging is purely observational — it reads simulation state but never
        /// writes to it. It does not affect machine behaviour, timing, or item counts.
        /// Logging from Update() (render rate) is therefore architecturally compliant:
        /// it is the same permitted category as visual interpolation and input handling.
        /// </para>
        /// <para>
        /// The 1-second interval is achieved with a simple float accumulator
        /// (<see cref="_logTimer"/>). This is NOT simulation state, so float precision
        /// drift is harmless — a log line appearing 1 ms early or late has zero impact.
        /// </para>
        /// <para>
        /// <b>What to look for in the Console:</b>
        /// <list type="bullet">
        ///   <item>Count RISING = Machine A is producing Bearings faster than B consumes them.</item>
        ///   <item>Count FALLING = Machine B is consuming Bearings faster than A produces them.</item>
        ///   <item>Count at <see cref="LogisticsBuffer.MaxPerSlot"/> = Machine A is Blocked (silo full).</item>
        ///   <item>Count at 0 = Machine B is Idle (silo empty, waiting for stock).</item>
        /// </list>
        /// </para>
        /// </remarks>
        private void Update()
        {
            // Accumulate real-world time. This float is purely cosmetic (log throttle).
            _logTimer += Time.deltaTime;

            // Only log once per LogIntervalSeconds (default: 1 second).
            if (_logTimer >= LogIntervalSeconds)
            {
                // Reset the accumulator. Subtracting LogIntervalSeconds (rather than
                // setting to 0) preserves any fractional overshoot, keeping the average
                // log interval accurate even if individual frames are long.
                _logTimer -= LogIntervalSeconds;

                // Read the current Bearing count from the middle silo.
                // GetCount() is a simple array read — no allocation, no simulation impact.
                //
                // IMPORTANT: We read from _middleSilo (the struct field on this MonoBehaviour).
                // However, because we boxed _middleSilo earlier and passed the boxed reference
                // to the machines, the _middleSilo FIELD on this MonoBehaviour is a COPY of the
                // original pre-box state and will NOT reflect machine mutations.
                //
                // To observe the live state, we must read from the BOXED OBJECT. We do this
                // by casting siloAsReceiver back — but those are local variables in Start().
                // The cleanest approach for the test is to keep a reference to the boxed object.
                //
                // We solve this below: _middleSiloRef holds the shared boxed reference.
                // (See the field declaration and assignment in Start() above.)
                int bearingCount = _liveSiloRef != null
                    ? ((LogisticsBuffer)_liveSiloRef).GetCount(bearingItemID)
                    : 0;

                Debug.Log(
                    $"[FactoryChainTest] ⚙️  Silo Bearing Count (ItemID={bearingItemID}): " +
                    $"{bearingCount} / {LogisticsBuffer.MaxPerSlot}  " +
                    $"| MachineA={(_machineA != null ? "Active" : "NULL")} " +
                    $"| MachineB={(_machineB != null ? "Active" : "NULL")}",
                    this);
            }
        }


        // ── PRIVATE FIELD: Live Silo Reference ───────────────────────────────
        //
        // As explained in the Update() comment above, we need a reference to the
        // BOXED LogisticsBuffer heap object to observe its live state. The _middleSilo
        // struct field is a copy (pre-box snapshot) and does not receive machine mutations.
        //
        // _liveSiloRef stores the boxed object reference returned from the (object) cast
        // in Start(). It is assigned there (immediately after boxing) and read in Update().

        /// <summary>
        /// A reference to the boxed <see cref="LogisticsBuffer"/> heap object shared
        /// between Machine A and Machine B. Assigned in <see cref="Start"/> immediately
        /// after boxing the silo struct. Used exclusively by <see cref="Update"/>
        /// to read the live Bearing count for console logging.
        /// </summary>
        /// <remarks>
        /// This field is the solution to the struct-sharing pitfall: because
        /// <see cref="LogisticsBuffer"/> is a value type, any copy would be independent.
        /// Keeping one boxed reference here guarantees we observe the SAME heap object
        /// that both machines mutate — not a stale snapshot.
        /// </remarks>
        private object _liveSiloRef;


        // ── UNITY LIFECYCLE: OnDestroy ────────────────────────────────────────

        /// <summary>
        /// Safely unregisters both machine cores from the <see cref="SimulationManager"/>
        /// when this test object is destroyed.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Unregistration is critical: without it, the SimulationManager would hold
        /// references to <see cref="_machineA"/> and <see cref="_machineB"/> long after
        /// this MonoBehaviour's GameObject is destroyed. Those "ghost" cores would
        /// continue to receive <c>Tick()</c> calls every 20 Hz and attempt to
        /// read/write the now-defunct <see cref="LogisticsBuffer"/> — undefined behaviour.
        /// </para>
        /// <para>
        /// Null checks on both <see cref="SimulationManager.Instance"/> and the machine
        /// fields are belt-and-suspenders safety:
        /// <list type="bullet">
        ///   <item><see cref="SimulationManager.Instance"/> may be null if the manager
        ///   was destroyed first (Unity's destruction order is not guaranteed during
        ///   editor Play-mode exit or scene unloads).</item>
        ///   <item>The machine fields may be null if <see cref="Start"/> returned early
        ///   due to a missing Inspector assignment.</item>
        /// </list>
        /// </para>
        /// </remarks>
        private void OnDestroy()
        {
            // Guard: if SimulationManager is already gone, no unregistration is needed.
            // The manager's own OnDestroy() will have already cleared its machine list.
            if (SimulationManager.Instance == null)
            {
                return;
            }

            // Unregister Machine A if it was ever successfully created.
            if (_machineA != null)
            {
                SimulationManager.Instance.Unregister(_machineA);
                Debug.Log("[FactoryChainTest] Machine A unregistered from SimulationManager.", this);
            }

            // Unregister Machine B if it was ever successfully created.
            if (_machineB != null)
            {
                SimulationManager.Instance.Unregister(_machineB);
                Debug.Log("[FactoryChainTest] Machine B unregistered from SimulationManager.", this);
            }
        }
    }
}
