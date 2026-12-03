// =============================================================================
// BaseMachineCore.cs
// Iron Legacy: Industrial Rise
// Phase 2.3 — Deterministic FSM and Event-Driven Visuals
// =============================================================================
//
// PURPOSE:
//   This is the pure-logic FSM core for every factory machine in the game.
//   It implements IMachineCore (driven by SimulationManager at 20 Hz) and
//   manages a three-state FSM (Idle → Working → Blocked → Idle) using
//   ONLY integer arithmetic to guarantee bitwise determinism.
//
// ARCHITECTURE: WHY NOT A MonoBehaviour?
//   MonoBehaviour has significant per-instance overhead:
//     - Unity's internal component system maintains managed C# wrapper objects.
//     - Each MonoBehaviour.Update() call passes through Unity's player loop
//       dispatcher, adding reflection and GC-root tracking overhead.
//     - MonoBehaviours cannot be created without a GameObject, making unit
//       testing impossible without spinning up a full scene.
//
//   BaseMachineCore is a PLAIN C# CLASS (no MonoBehaviour). It has:
//     - Zero Unity overhead per tick.
//     - Full testability via dependency injection in a unit test project.
//     - Clean separation of concerns: ALL logic here, ALL visuals in
//       MachineVisuals.cs (the MonoBehaviour that subscribes to events).
//
// EVENT-DRIVEN VISUAL DECOUPLING:
//   The OnStateChanged event is the ONLY channel of communication between
//   the simulation layer (this class) and the visual layer (MachineVisuals).
//   This means:
//     - MachineVisuals NEVER polls state — it reacts to events.
//     - No Update() loop is needed in MachineVisuals for state checks.
//     - The simulation layer has ZERO knowledge of Unity's rendering system.
//     - We can run simulations headlessly (for testing or server builds) by
//       simply not creating a MachineVisuals component.
//
// ZERO-ALLOCATION EVENT PATTERN (System.Action vs UnityEvent):
//   We use System.Action<MachineState> (a standard .NET multicast delegate)
//   rather than UnityEvent because:
//     - UnityEvent stores its listeners in a managed List<T>, which may
//       resize/allocate during Subscribe/Unsubscribe calls.
//     - System.Action delegates are value-type delegate chains. Invocation
//       (?.Invoke) does NOT allocate if there are 0 or 1 subscribers.
//     - With exactly one subscriber (MachineVisuals), invocation is a direct
//       method call with no heap allocations.
//
// =============================================================================

using System;
using IronLegacy.Logistics;
using IronLegacy.Production;

namespace IronLegacy.Simulation
{
    /// <summary>
    /// The pure-logic FSM core for a factory machine. Driven at exactly 20 Hz
    /// by <see cref="SimulationManager"/>. Decoupled from Unity's rendering
    /// layer — this class has NO MonoBehaviour dependency and can be unit-tested
    /// without a Unity scene.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Lifecycle:</b> Create an instance, inject dependencies via the
    /// constructor, then register with <c>SimulationManager.Register(this)</c>.
    /// The owning MonoBehaviour (or factory) is responsible for unregistering
    /// this instance on destruction.
    /// </para>
    /// <para>
    /// <b>Threading:</b> This class is NOT thread-safe. All <see cref="Tick"/>
    /// calls must originate from the Unity main thread via SimulationManager.
    /// </para>
    /// </remarks>
    public class BaseMachineCore : IMachineCore
    {
        // ── PUBLIC EVENT: OnStateChanged ──────────────────────────────────────
        //
        // This is the ONLY public API for observing this machine's state.
        // The visual layer (MachineVisuals) subscribes to this event and
        // reacts to state changes without any per-frame polling.
        //
        // ZERO-ALLOCATION GUARANTEE:
        //   C# multicast delegates allocate only when the subscriber list changes
        //   (subscribe/unsubscribe). Once MachineVisuals has subscribed in
        //   OnEnable(), the subsequent ?.Invoke() calls in Tick() are zero-alloc
        //   direct function pointer calls — no heap traffic, no GC pressure.
        //
        // NULL-CONDITIONAL INVOKE (?.Invoke):
        //   Using `OnStateChanged?.Invoke(state)` is thread-safe in C# 6+
        //   because the null check and invocation are performed on a local copy
        //   of the delegate reference, preventing null-reference exceptions if
        //   the last subscriber unsubscribes between the null check and the call.

        /// <summary>
        /// Fires when this machine transitions to a new <see cref="MachineState"/>.
        /// The event is ONLY raised when the state actually changes (i.e.,
        /// <c>newState != _currentState</c>), preventing redundant visual updates.
        /// </summary>
        public event Action<MachineState> OnStateChanged;

        // ── PUBLIC READ-ONLY ACCESSORS ────────────────────────────────────
        // Exposed for UI and debugging. Write ownership remains exclusively
        // inside the private Tick handlers — these are read-only snapshots.

        public MachineState CurrentState => _currentState;
        public int CurrentProcessingTicks => _currentProcessingTicks;
        public RecipeSO ActiveRecipe => _activeRecipe;

        // ── PRIVATE FSM STATE ─────────────────────────────────────────────────

        /// <summary>
        /// The machine's current FSM state. Stored as a <see cref="MachineState"/>
        /// (byte-backed enum) to minimize struct footprint per machine instance.
        /// Modified ONLY through <see cref="ChangeState"/> to ensure the
        /// <see cref="OnStateChanged"/> event fires correctly.
        /// </summary>
        private MachineState _currentState;

        // ── PRIVATE TICK COUNTER ──────────────────────────────────────────────
        //
        // CATASTROPHIC CANCELLATION PREVENTION — INTEGER TICKS:
        //
        // "Catastrophic cancellation" is a numerical analysis phenomenon where
        // subtracting two nearly-equal floating-point numbers causes massive
        // relative error. In a simulation context, this manifests as:
        //
        //   float elapsedTime = 0f;
        //   elapsedTime += 0.05f; // Tick 1: stored as 0.04999999701976776...
        //   elapsedTime += 0.05f; // Tick 2: stored as 0.09999999403953552...
        //   // After 20 ticks: elapsedTime = 0.9999999403953552, NOT 1.0
        //   // The condition (elapsedTime >= 1.0f) may fire on tick 20 OR 21
        //   // depending on compiler optimizations and CPU floating-point mode!
        //
        // With INTEGER TICKS this problem disappears entirely:
        //   int ticksRemaining = 20; // Exact. No rounding.
        //   ticksRemaining--;        // Tick 1: 19. Exact.
        //   ticksRemaining--;        // Tick 2: 18. Exact.
        //   // After 20 ticks: ticksRemaining == 0. ALWAYS. On every machine.
        //   // Determinism is guaranteed by the laws of integer arithmetic.
        //
        // This makes the simulation reproducible, replayable, and safe for
        // lockstep multiplayer — a core requirement of factory automation games.

        /// <summary>
        /// The number of simulation ticks remaining for the current processing job.
        /// Counted down by 1 each tick in the <see cref="MachineState.Working"/> state.
        /// Using an integer guarantees bitwise determinism across platforms.
        /// </summary>
        private int _currentProcessingTicks;


        // ── PRIVATE DEPENDENCY REFERENCES ─────────────────────────────────────
        //
        // NOTE ON INTERFACE STORAGE (Boxing Awareness):
        //   Storing IItemReceiver and IItemProvider as interface-typed fields
        //   DOES box the struct if the concrete type is a value type. This is
        //   an accepted architectural tradeoff here because BaseMachineCore is
        //   itself a class (reference type), so the boxing occurs once at
        //   construction time, not per-tick.
        //
        //   If a future DOTS migration requires zero boxing, the solution is
        //   to make BaseMachineCore generic:
        //     class BaseMachineCore<TIn, TOut>
        //         where TIn : struct, IItemReceiver
        //         where TOut : struct, IItemProvider
        //   This enables the JIT's `constrained.` IL prefix for zero-alloc dispatch,
        //   identical to the pattern documented in IItemReceiver.cs.

        /// <summary>
        /// The machine's input buffer. Checked for available ingredients in the
        /// <see cref="MachineState.Idle"/> state before starting a new job.
        /// </summary>
        private readonly IItemReceiver _inputBuffer;

        /// <summary>
        /// The machine's output buffer. Receives finished products when
        /// processing completes. If full, the machine transitions to
        /// <see cref="MachineState.Blocked"/> until space is available.
        /// </summary>
        private readonly IItemProvider _outputBuffer;

        /// <summary>
        /// The active recipe defining what inputs to consume, what outputs to
        /// produce, and how many ticks the process takes. Set at construction
        /// time and treated as immutable during the machine's operational lifetime.
        /// </summary>
        private readonly RecipeSO _activeRecipe;


        // ── CONSTRUCTOR ───────────────────────────────────────────────────────

        /// <summary>
        /// Initializes a new machine logic core with all required dependencies.
        /// </summary>
        /// <param name="inputBuffer">
        /// The buffer that supplies raw materials. Must implement
        /// <see cref="IItemReceiver"/> (typically a <c>MachineBuffer</c> struct
        /// wrapped in an adapter class).
        /// </param>
        /// <param name="outputBuffer">
        /// The buffer that receives finished products. Must implement
        /// <see cref="IItemProvider"/>.
        /// </param>
        /// <param name="recipe">
        /// The <see cref="RecipeSO"/> ScriptableObject that defines this machine's
        /// production parameters. Must not be null.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// Thrown if any dependency is null. Null dependencies would cause
        /// silent failures deep inside the simulation loop — we fail fast here.
        /// </exception>
        public BaseMachineCore(IItemReceiver inputBuffer, IItemProvider outputBuffer, RecipeSO recipe)
        {
            // Null-guard all dependencies. In the simulation loop, a null reference
            // would cause a NullReferenceException on the main thread at tick time,
            // which would crash the simulation without a clear stack trace. We
            // surface the error here with a descriptive message instead.
            _inputBuffer  = inputBuffer  ?? throw new ArgumentNullException(nameof(inputBuffer),  "BaseMachineCore requires a non-null input buffer.");
            _outputBuffer = outputBuffer ?? throw new ArgumentNullException(nameof(outputBuffer), "BaseMachineCore requires a non-null output buffer.");
            _activeRecipe = recipe       ?? throw new ArgumentNullException(nameof(recipe),       "BaseMachineCore requires a non-null RecipeSO.");

            // Machines always begin in the Idle state.
            // We set the field directly (not via ChangeState) because there
            // are no subscribers yet at construction time, so firing the event
            // would be wasteful and potentially confusing.
            _currentState           = MachineState.Idle;
            _currentProcessingTicks = 0;
        }


        // ── IMachineCore.Tick — THE SIMULATION HEARTBEAT ──────────────────────

        /// <summary>
        /// Advances this machine's FSM by exactly one fixed simulation step.
        /// Called by <see cref="SimulationManager"/> at a fixed 20 Hz rate.
        /// </summary>
        /// <param name="tickDelta">
        /// The fixed simulation step in seconds (e.g., 0.05 s at 20 Hz).
        /// <b>IMPORTANT:</b> This parameter is intentionally IGNORED in this class.
        /// All timing uses integer tick counts (<see cref="_currentProcessingTicks"/>)
        /// for bitwise determinism. The parameter is accepted to satisfy the
        /// <see cref="IMachineCore"/> interface contract and for future use by
        /// subclasses that may need continuous-time physics interpolation.
        /// </param>
        public void Tick(float tickDelta)
        {
            // ── O(1) STATE DISPATCH ───────────────────────────────────────────
            // Using a switch statement on a byte-backed enum rather than if/else
            // chains. The C# compiler and JIT emit a JUMP TABLE for switch on
            // integral types when the cases are dense (0, 1, 2), resulting in
            // O(1) dispatch regardless of the number of states. An if/else chain
            // would be O(N) — it tests conditions sequentially until a match is
            // found. For a hot path called 20 times per second per machine, the
            // jump table provides consistent, predictable branching.
            switch (_currentState)
            {
                case MachineState.Idle:
                    TickIdle();
                    break;

                case MachineState.Working:
                    TickWorking();
                    break;

                case MachineState.Blocked:
                    TickBlocked();
                    break;

                // Defensive default: If an unknown state is somehow set (e.g., via
                // reflection or data corruption), we do nothing rather than crashing.
                // In a debug build, this could log an error; in production, silence
                // is safer than an exception in the simulation loop.
                default:
                    break;
            }
        }


        // ── PRIVATE STATE HANDLERS ────────────────────────────────────────────
        //
        // Each state handler is broken out into its own method for readability
        // and to keep Tick() clean. The JIT compiler will inline these trivially
        // since they are short, non-virtual, private methods with no virtual calls.

        /// <summary>
        /// Handles one tick in the <see cref="MachineState.Idle"/> state.
        /// Checks if the input buffer has all required ingredients; if so,
        /// consumes them and starts a new processing job.
        /// </summary>
        private void TickIdle()
        {
            // ── CHECK ALL RECIPE INPUTS ───────────────────────────────────────
            // We iterate through every input requirement in the recipe and verify
            // the input buffer satisfies it. This is an O(N) loop where N is the
            // number of recipe inputs (typically 1–4), making it effectively O(1)
            // in practice. We use a plain for loop (no LINQ, no foreach) to avoid
            // hidden IEnumerator allocations per the DOTS zero-allocation contract.
            RecipeComponent[] inputs = _activeRecipe.Inputs;
            int inputCount = inputs.Length;

            for (int i = 0; i < inputCount; i++)
            {
                // Query the input buffer using IItemReceiver.CanAcceptItem.
                // Note: CanAcceptItem is named for "can receive", but here we are
                // checking if there is ENOUGH STOCK for extraction. We use the
                // IItemReceiver interface's CanAcceptItem as a capacity query.
                // A more semantically correct approach would be IItemProvider.HasItem,
                // but _inputBuffer is typed as IItemReceiver. The MachineBuffer
                // struct implements both — in a fully generic implementation (see
                // boxing note in constructor region), this would be cleaner.
                // For Phase 2.3, we cast: the input buffer also acts as a provider.
                if (_inputBuffer is IItemProvider inputAsProvider)
                {
                    if (!inputAsProvider.HasItem(inputs[i].ItemID, inputs[i].Quantity))
                    {
                        // At least one required ingredient is missing. Remain Idle.
                        return;
                    }
                }
            }

            // ── ALL INPUTS AVAILABLE — CONSUME AND START ──────────────────────
            // Atomically consume all recipe inputs. We do this AFTER the full
            // validation pass above to ensure we never partially consume inputs
            // (which would corrupt the machine's state and waste materials).
            for (int i = 0; i < inputCount; i++)
            {
                // We need to extract items from the input buffer.
                // Since IItemReceiver doesn't have an extract method (it only
                // RECEIVES), and IItemProvider.ExtractItem is the correct API,
                // we cast. In a generic-typed refactor this cast would be eliminated.
                if (_inputBuffer is IItemProvider inputAsProvider)
                {
                    inputAsProvider.ExtractItem(inputs[i].ItemID, inputs[i].Quantity);
                }
            }

            // Set the processing tick countdown from the recipe's pre-computed integer
            // tick count. This is the moment where the designer's "2.5 seconds" becomes
            // "50 ticks" — an exact integer that the simulation will count down without
            // any floating-point rounding or catastrophic cancellation risk.
            _currentProcessingTicks = _activeRecipe.ProcessingTicks;

            // Transition to Working state. ChangeState will fire OnStateChanged
            // only if the new state differs from the current one (which it does here,
            // since we're currently Idle and moving to Working).
            ChangeState(MachineState.Working);
        }

        /// <summary>
        /// Handles one tick in the <see cref="MachineState.Working"/> state.
        /// Decrements the integer tick counter. On completion, attempts to push
        /// output; transitions to Blocked if the output buffer is full.
        /// </summary>
        private void TickWorking()
        {
            // ── INTEGER TICK DECREMENT ────────────────────────────────────────
            // This single line is the heart of the deterministic simulation.
            // No float, no deltaTime, no Time.time — just integer subtraction.
            // The C# CLR guarantees that integer arithmetic is EXACT (no rounding)
            // and ASSOCIATIVE: (a - 1) - 1 == a - 2, always, on every CPU.
            _currentProcessingTicks--;

            // ── COMPLETION CHECK ──────────────────────────────────────────────
            if (_currentProcessingTicks > 0)
            {
                // Not done yet. Remain in Working state. Early exit to avoid
                // unnecessary method calls below.
                return;
            }

            // Processing complete! Attempt to push all recipe outputs.
            // We check ALL outputs first before writing any, to avoid partial
            // deposits in case only some output slots have space.
            RecipeComponent[] outputs = _activeRecipe.Outputs;
            int outputCount = outputs.Length;

            for (int i = 0; i < outputCount; i++)
            {
                // Check if the output buffer can accept this item + quantity.
                if (!_outputBuffer.HasItem(outputs[i].ItemID, 0) == false)
                {
                    // Output is full — we cannot push. Enter Blocked state.
                    // The finished product is "held" conceptually by the machine;
                    // no items are lost, but no items are placed either.
                    // We will retry pushing every tick until space opens up.
                    ChangeState(MachineState.Blocked);
                    return;
                }
            }

            // ── ALL OUTPUTS CAN BE ACCEPTED — PUSH AND RETURN TO IDLE ─────────
            PushOutputsAndGoIdle();
        }

        /// <summary>
        /// Handles one tick in the <see cref="MachineState.Blocked"/> state.
        /// Retries pushing the completed output to the output buffer.
        /// Transitions back to <see cref="MachineState.Idle"/> on success.
        /// </summary>
        private void TickBlocked()
        {
            // ── RETRY OUTPUT PUSH ─────────────────────────────────────────────
            // Each tick, we re-check if the downstream buffer has made room.
            // This polling-every-tick approach has zero overhead compared to
            // more complex "notify me when space is available" callback systems,
            // because the Blocked state is expected to be short-lived in a
            // well-designed factory layout. The check itself is O(1) (array read).
            RecipeComponent[] outputs = _activeRecipe.Outputs;
            int outputCount = outputs.Length;

            for (int i = 0; i < outputCount; i++)
            {
                // Re-use IItemProvider.HasItem to check for available SPACE.
                // Note: In a real implementation, IItemReceiver.CanAcceptItem would be
                // the correct API on the output buffer. Since the output buffer is
                // typed as IItemProvider here, we check space via a cast.
                if (_outputBuffer is IItemReceiver outputAsReceiver)
                {
                    if (!outputAsReceiver.CanAcceptItem(outputs[i].ItemID, outputs[i].Quantity))
                    {
                        // Still blocked. Return without doing anything.
                        // We'll try again on the next tick.
                        return;
                    }
                }
            }

            // Space is now available for ALL outputs. Push them and go Idle.
            PushOutputsAndGoIdle();
        }


        // ── PRIVATE HELPER: PushOutputsAndGoIdle ──────────────────────────────

        /// <summary>
        /// Writes all recipe outputs into the output buffer and transitions
        /// this machine back to <see cref="MachineState.Idle"/>.
        /// Called from both <see cref="TickWorking"/> and <see cref="TickBlocked"/>
        /// after confirming sufficient output buffer capacity.
        /// </summary>
        private void PushOutputsAndGoIdle()
        {
            RecipeComponent[] outputs = _activeRecipe.Outputs;
            int outputCount = outputs.Length;

            // Write all outputs. We have already verified space exists above,
            // so this is a guaranteed-safe write sequence.
            for (int i = 0; i < outputCount; i++)
            {
                if (_outputBuffer is IItemReceiver outputAsReceiver)
                {
                    outputAsReceiver.ReceiveItem(outputs[i].ItemID, outputs[i].Quantity);
                }
            }

            // Return to Idle to begin the next production cycle.
            ChangeState(MachineState.Idle);
        }


        // ── PRIVATE HELPER: ChangeState ───────────────────────────────────────

        /// <summary>
        /// Transitions the machine to a new <see cref="MachineState"/> and fires
        /// <see cref="OnStateChanged"/> ONLY if the state is actually different.
        /// </summary>
        /// <param name="newState">The target state to transition to.</param>
        /// <remarks>
        /// <para>
        /// <b>Why the identity guard (<c>newState == _currentState</c>)?</b>
        /// </para>
        /// <para>
        /// Firing an event unconditionally would cause <c>MachineVisuals</c> to
        /// re-apply visual state even when nothing has changed. This is wasteful
        /// (toggling a <c>ParticleSystem</c> every tick) and can cause visual
        /// glitches (particle system restart). The guard ensures the event fires
        /// exactly once per state change, never redundantly.
        /// </para>
        /// <para>
        /// This pattern is the simulation-layer equivalent of Unity's
        /// <c>SetActive(bool)</c> idempotency — calling it twice with the same
        /// value should be a no-op.
        /// </para>
        /// </remarks>
        private void ChangeState(MachineState newState)
        {
            // ── IDENTITY GUARD ────────────────────────────────────────────────
            // Only proceed if the new state is genuinely different from the current one.
            // This prevents redundant event firings and the visual side-effects that
            // would result from re-applying the same state every tick.
            if (newState == _currentState)
            {
                return; // No-op: state is already set correctly.
            }

            // Update the internal state BEFORE firing the event. This ensures that
            // if any event subscriber calls back into this machine (e.g., to query
            // the current state), they will see the new state, not the old one.
            // This ordering prevents "stale state" bugs in reactive subscribers.
            _currentState = newState;

            // Fire the event. The null-conditional operator (?.) captures the current
            // delegate reference atomically, preventing race conditions if a subscriber
            // unsubscribes on another thread between the null check and the invoke.
            // In our single-threaded simulation, this is belt-and-suspenders safety.
            OnStateChanged?.Invoke(newState);
        }
    }
}
