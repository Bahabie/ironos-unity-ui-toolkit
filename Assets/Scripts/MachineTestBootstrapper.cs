// =============================================================================
// MachineTestBootstrapper.cs
// Iron Legacy: Industrial Rise
// Phase 2.3 — Greybox Integration Test Bootstrapper
// =============================================================================
//
// PURPOSE:
//   A temporary test-only "glue" script that wires together the decoupled
//   simulation and visual layers WITHOUT requiring a fully-built logistics
//   network or real MachineBuffer instances.
//
//   This bootstrapper exists exclusively for Phase 2.3 greybox validation.
//   It is NOT intended for production use. Once real machine prefabs are
//   authored with proper MachineBuffer-backed logistics, this script should
//   be removed and replaced by the production factory spawner.
//
// WHAT IT TESTS:
//   ┌─────────────────────────────────────────────────────────────────────┐
//   │  [MachineTestBootstrapper]                                          │
//   │         │                                                            │
//   │         ▼  new BaseMachineCore(dummyBuffer, dummyBuffer, recipe)    │
//   │  [BaseMachineCore]  ──── OnStateChanged ───► [MachineVisuals]       │
//   │         │                                                            │
//   │         ▼  SimulationManager.Instance.Register(core)                │
//   │  [SimulationManager]  ─── Tick(0.05f) at 20 Hz ──► [BaseMachineCore]│
//   └─────────────────────────────────────────────────────────────────────┘
//
// DUMMY BUFFER DESIGN:
//   DummyBuffer is a zero-allocation struct implementing both IItemReceiver
//   and IItemProvider. It simulates an infinite supply of all items AND
//   infinite storage capacity, so the FSM can run through its full
//   Idle → Working → Idle cycle without any logistics constraint.
//   This isolates the test to the FSM + Visuals pipeline only.
//
// REMOVAL CHECKLIST (when promoting to production):
//   □ Remove this file from Assets/Scripts/
//   □ Remove the companion .meta file
//   □ Replace with production factory/spawner scripts that inject real
//     MachineBuffer instances via the logistics network
//
// =============================================================================

using UnityEngine;
using IronLegacy.Simulation;
using IronLegacy.Visuals;
using IronLegacy.Production;
using IronLegacy.Logistics;

namespace IronLegacy.Testing
{
    // =========================================================================
    // DummyBuffer — Infinite Supply & Infinite Storage Stub
    // =========================================================================
    //
    // STRUCT, NOT CLASS — Architectural Compliance:
    //   The IItemReceiver and IItemProvider interfaces mandate that all
    //   implementors be VALUE TYPES (structs). This is documented in both
    //   IItemReceiver.cs and IItemProvider.cs to prevent GC boxing when these
    //   types are used with generic constrained methods (where T : struct, IItemReceiver).
    //   See the "CRITICAL ARCHITECTURAL NOTE" headers in those files for the full
    //   IL `constrained.` devirtualization explanation.
    //
    //   In BaseMachineCore's constructor, the buffer is stored as interface-typed
    //   fields (IItemReceiver / IItemProvider). This DOES cause a single box
    //   allocation at construction time — which is an accepted trade-off
    //   (documented in BaseMachineCore.cs, "NOTE ON INTERFACE STORAGE").
    //   Since this is test-only code, there is no production concern here.

    /// <summary>
    /// A test-only stub that implements both <see cref="IItemReceiver"/> and
    /// <see cref="IItemProvider"/>. Simulates an infinite supply of all items
    /// and infinite output capacity so the <see cref="BaseMachineCore"/> FSM
    /// can cycle freely without real logistics constraints.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>⚠️ TEST-ONLY — DO NOT USE IN PRODUCTION ⚠️</b>
    /// </para>
    /// <para>
    /// Must be a struct to comply with the zero-allocation architecture contract
    /// defined in <c>IItemReceiver.cs</c> and <c>IItemProvider.cs</c>.
    /// </para>
    /// </remarks>
    public struct DummyBuffer : IItemReceiver, IItemProvider
    {
        // ── IItemReceiver Implementation ──────────────────────────────────────

        /// <summary>
        /// Always returns <c>true</c>, simulating infinite output storage
        /// capacity. The machine will never enter the <c>Blocked</c> state
        /// due to a full output buffer during this greybox test.
        /// </summary>
        /// <param name="itemID">Ignored. All items are always accepted.</param>
        /// <param name="amount">Ignored. Any quantity is always accepted.</param>
        /// <returns>Always <c>true</c>.</returns>
        public bool CanAcceptItem(int itemID, int amount) => true;

        /// <summary>
        /// No-op. The dummy buffer discards all received items, simulating
        /// an infinite sink. Item counts are not tracked in this test stub.
        /// </summary>
        /// <param name="itemID">Ignored.</param>
        /// <param name="amount">Ignored.</param>
        public void ReceiveItem(int itemID, int amount) { /* intentional no-op: infinite sink */ }

        // ── IItemProvider Implementation ──────────────────────────────────────

        /// <summary>
        /// Always returns <c>true</c>, simulating infinite raw material supply.
        /// The machine will never remain in the <c>Idle</c> state waiting for
        /// inputs during this greybox test — it will immediately begin Working.
        /// </summary>
        /// <param name="itemID">Ignored. All items are always considered available.</param>
        /// <param name="amount">Ignored. Any quantity is always available.</param>
        /// <returns>Always <c>true</c>.</returns>
        public bool HasItem(int itemID, int amount) => true;

        /// <summary>
        /// No-op. The dummy buffer has conceptually infinite supply; nothing
        /// is actually removed. Item counts are not tracked in this test stub.
        /// </summary>
        /// <param name="itemID">Ignored.</param>
        /// <param name="amount">Ignored.</param>
        public void ExtractItem(int itemID, int amount) { /* intentional no-op: infinite source */ }
    }


    // =========================================================================
    // MachineTestBootstrapper — MonoBehaviour Test Harness
    // =========================================================================

    /// <summary>
    /// A temporary test harness that bootstraps a <see cref="BaseMachineCore"/>
    /// with a <see cref="DummyBuffer"/> and wires it to both a
    /// <see cref="MachineVisuals"/> component and the <see cref="SimulationManager"/>
    /// for Phase 2.3 greybox integration testing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Usage:</b> Attach this component to a GameObject that also has a
    /// <see cref="MachineVisuals"/> component (or assign one via the Inspector).
    /// Assign a valid <see cref="RecipeSO"/> to <see cref="testRecipe"/> in the
    /// Inspector. Ensure a <see cref="SimulationManager"/> is present in the scene.
    /// </para>
    /// <para>
    /// <b>Expected Behaviour:</b> Because <see cref="DummyBuffer"/> always reports
    /// infinite supply and capacity, the machine will immediately transition from
    /// <c>Idle</c> → <c>Working</c> on the first tick. After
    /// <see cref="RecipeSO.ProcessingTicks"/> ticks (at 20 Hz), it will deliver
    /// its output and cycle back to <c>Idle</c>, repeating indefinitely.
    /// </para>
    /// <para>
    /// <b>⚠️ TEST-ONLY — Remove before shipping ⚠️</b>
    /// </para>
    /// </remarks>
    public class MachineTestBootstrapper : MonoBehaviour
    {
        // ── INSPECTOR-EXPOSED FIELDS ──────────────────────────────────────────

        [Header("Test Configuration")]

        [Tooltip("The recipe the test machine will process. Must not be null. " +
                 "The machine will cycle through this recipe indefinitely using " +
                 "the DummyBuffer's infinite supply/storage.")]
        public RecipeSO testRecipe;

        [Tooltip("The MachineVisuals component that will display the FSM state " +
                 "changes (particles, audio, animation, warning light). " +
                 "Can be on this GameObject or any other in the scene.")]
        public MachineVisuals visuals;


        // ── PRIVATE STATE ─────────────────────────────────────────────────────

        /// <summary>
        /// The pure-logic FSM core instantiated and owned by this bootstrapper.
        /// Registered with <see cref="SimulationManager"/> in <see cref="Start"/>
        /// and unregistered in <see cref="OnDestroy"/>.
        /// </summary>
        private BaseMachineCore _machineCore;


        // ── UNITY LIFECYCLE: Start ────────────────────────────────────────────

        /// <summary>
        /// Bootstraps the test machine by wiring all layers together:
        /// <see cref="DummyBuffer"/> → <see cref="BaseMachineCore"/> →
        /// <see cref="MachineVisuals"/> → <see cref="SimulationManager"/>.
        /// </summary>
        private void Start()
        {
            // ── STEP 0: Guard against missing Inspector assignments ────────────
            // Fail loudly with contextual errors rather than producing cryptic
            // NullReferenceExceptions deep in the simulation loop.
            if (testRecipe == null)
            {
                Debug.LogError(
                    "[MachineTestBootstrapper] 'testRecipe' is not assigned in the Inspector. " +
                    "Bootstrapper will not run. Assign a RecipeSO asset to this field.", this);
                return;
            }

            if (visuals == null)
            {
                Debug.LogError(
                    "[MachineTestBootstrapper] 'visuals' is not assigned in the Inspector. " +
                    "Bootstrapper will not run. Assign a MachineVisuals component to this field.", this);
                return;
            }

            if (SimulationManager.Instance == null)
            {
                Debug.LogError(
                    "[MachineTestBootstrapper] SimulationManager.Instance is null. " +
                    "Ensure a SimulationManager GameObject exists and has been Awake()d " +
                    "before this bootstrapper's Start() runs.", this);
                return;
            }

            // ── STEP 1: Instantiate DummyBuffer ──────────────────────────────
            // DummyBuffer is a struct (value type). We create a local variable here;
            // BaseMachineCore's constructor accepts it via the IItemReceiver /
            // IItemProvider interface parameters, which will box it once (see the
            // "NOTE ON INTERFACE STORAGE" comment in BaseMachineCore.cs).
            // This single box allocation at Start() time is intentional and acceptable.
            DummyBuffer dummyBuffer = new DummyBuffer();

            // ── STEP 2: Create the BaseMachineCore ───────────────────────────
            // The same DummyBuffer instance is passed for BOTH input and output.
            // This is valid because DummyBuffer implements both IItemReceiver (input)
            // and IItemProvider (output), and its no-op methods mean there is no
            // logical conflict in reusing a single instance for both roles.
            _machineCore = new BaseMachineCore(
                inputBuffer:  dummyBuffer,  // IItemReceiver: always has infinite supply
                outputBuffer: dummyBuffer,  // IItemProvider: always has infinite capacity
                recipe:       testRecipe
            );

            Debug.Log(
                $"[MachineTestBootstrapper] BaseMachineCore created for recipe " +
                $"'{testRecipe.name}' (ProcessingTicks: {testRecipe.ProcessingTicks}).", this);

            // ── STEP 3: Initialize MachineVisuals with the core ───────────────
            // MachineVisuals.Initialize() injects the core reference so the visual
            // component can subscribe to BaseMachineCore.OnStateChanged.
            //
            // ORDERING CONTRACT (from MachineVisuals.cs docs):
            //   Initialize() MUST be called before the machine is registered with
            //   SimulationManager. If the SimulationManager ticks the core before
            //   MachineVisuals has subscribed, the very first state-change event
            //   (Idle → Working on tick 1) will be missed and visuals will be stale.
            //   Calling Initialize() here — before Register() below — guarantees
            //   the subscription is in place before any ticks occur.
            visuals.Initialize(_machineCore);

            Debug.Log(
                "[MachineTestBootstrapper] MachineVisuals initialized and subscribed " +
                "to BaseMachineCore.OnStateChanged.", this);

            // ── STEP 4: Register the core with SimulationManager ──────────────
            // From this point forward, SimulationManager.Update() will call
            // _machineCore.Tick(_tickRate) at a fixed 20 Hz rate. The machine
            // is now "live" in the simulation.
            SimulationManager.Instance.Register(_machineCore);

            Debug.Log(
                "[MachineTestBootstrapper] BaseMachineCore registered with " +
                "SimulationManager. Machine is now ticking at " +
                $"{1f / SimulationManager.Instance.TickRate:F0} Hz.", this);
        }


        // ── UNITY LIFECYCLE: OnDestroy ────────────────────────────────────────

        /// <summary>
        /// Safely unregisters the machine core from the <see cref="SimulationManager"/>
        /// when this test object is destroyed. Prevents memory leaks from a
        /// "ghost" <see cref="BaseMachineCore"/> continuing to receive ticks after
        /// its owning <see cref="GameObject"/> is gone.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The null checks on both <see cref="SimulationManager.Instance"/> and
        /// <see cref="_machineCore"/> are intentional belt-and-suspenders safety:
        /// </para>
        /// <list type="bullet">
        /// <item>
        ///   <description>
        ///   <c>SimulationManager.Instance</c> may be <c>null</c> if the manager
        ///   was destroyed first (e.g., during editor Play-mode exit, where Unity's
        ///   destruction order is scene-graph-dependent and not guaranteed).
        ///   </description>
        /// </item>
        /// <item>
        ///   <description>
        ///   <c>_machineCore</c> may be <c>null</c> if <see cref="Start"/> returned
        ///   early due to a missing Inspector assignment (recipe or visuals were null).
        ///   </description>
        /// </item>
        /// </list>
        /// </remarks>
        private void OnDestroy()
        {
            // Null-check SimulationManager.Instance: it may already be destroyed
            // (e.g., editor Play mode exit, or this GO outliving the manager).
            if (SimulationManager.Instance == null)
            {
                // The manager is already gone; no unregistration is needed because
                // the manager's OnDestroy() will have already cleared its machine list.
                return;
            }

            // Null-check _machineCore: it will be null if Start() returned early
            // due to a missing testRecipe or visuals reference.
            if (_machineCore == null)
            {
                return;
            }

            // Unregister the core to remove it from the SimulationManager's tick list.
            // SimulationManager.Unregister() uses List.Remove() — a safe O(N) call.
            // If the core was never registered (e.g., Start() failed mid-way), Remove()
            // is a benign no-op (List.Remove returns false when the item is not found).
            SimulationManager.Instance.Unregister(_machineCore);

            Debug.Log(
                "[MachineTestBootstrapper] BaseMachineCore unregistered from " +
                "SimulationManager on destroy. No tick-after-destroy leaks.", this);
        }
    }
}
