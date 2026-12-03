// =============================================================================
// MachineVisuals.cs
// Iron Legacy: Industrial Rise
// Phase 2.3 — Deterministic FSM and Event-Driven Visuals
// =============================================================================
//
// PURPOSE:
//   This MonoBehaviour is the VISUAL REPRESENTATION of a factory machine.
//   It listens to the simulation layer (BaseMachineCore) via events and
//   reacts to state changes by toggling particles, audio, and animations.
//
// CORE DESIGN PRINCIPLE: EVENT-DRIVEN, NOT POLLING
//   ❌ WRONG APPROACH (Polling):
//     void Update()
//     {
//         if (_machineCore.CurrentState == MachineState.Working)
//             _particles.Play();
//         else
//             _particles.Stop();
//     }
//
//   This checks state 60+ times per second (every rendered frame), even when
//   the machine state changes only 20 times per second (every simulation tick).
//   At 1000 machines × 60 FPS × 1 condition check = 60,000 pointless boolean
//   comparisons per second. The simulation state doesn't expose a public
//   CurrentState property by design — the ONLY way to know about state
//   changes is to subscribe to OnStateChanged.
//
//   ✅ CORRECT APPROACH (Event-Driven):
//     Respond to HandleStateChanged() ONLY when state actually changes.
//     This means visual updates happen exactly as often as the simulation
//     ticks — at most 20 times/second, only when something genuinely changes.
//
// LAPSED LISTENER PROBLEM — MEMORY LEAK PREVENTION:
//   The "Lapsed Listener" (also called "Stale Listener" or "Forgotten
//   Subscriber") is one of the most common managed memory leaks in C#:
//
//   SCENARIO:
//     1. A machine is spawned. MachineVisuals subscribes to OnStateChanged.
//     2. The machine's GameObject is destroyed (player sells it, explosion, etc.)
//     3. MachineVisuals is destroyed (OnDestroy called), but the subscription
//        to BaseMachineCore.OnStateChanged is NEVER removed.
//     4. BaseMachineCore holds a delegate reference to MachineVisuals.HandleStateChanged.
//     5. The delegate holds a reference to the MachineVisuals instance.
//     6. The garbage collector sees BaseMachineCore → delegate → MachineVisuals:
//        a LIVE reference chain. It CANNOT collect MachineVisuals.
//     7. Memory is leaked forever. If 100 machines are destroyed and rebuilt
//        over an hour of play, 100 "ghost" MachineVisuals instances accumulate
//        in memory, each holding a ParticleSystem, AudioSource, and Animator.
//
//   SOLUTION — ONENABLE / ONDISABLE SYMMETRY:
//     Subscribe in OnEnable() and unsubscribe in OnDisable(). Unity calls
//     OnDisable() BEFORE OnDestroy() when a GameObject is destroyed, so the
//     unsubscription is guaranteed to happen before the object is fully gone.
//     This forms a perfectly symmetric lifecycle with zero leak risk.
//
//   DOUBLE-SUBSCRIPTION GUARD (Remove-then-Add):
//     We always use the pattern:
//       _machineCore.OnStateChanged -= HandleStateChanged;  // Remove (safe if not subscribed)
//       _machineCore.OnStateChanged += HandleStateChanged;  // Add fresh
//     This prevents duplicate subscriptions if OnEnable() is called multiple
//     times (which Unity CAN do: e.g., SetActive(false) → SetActive(true)).
//     A duplicate subscription would cause HandleStateChanged to fire twice per
//     state change — doubling all visual effects unintentionally.
//
// ANIMATOR HASH CACHING:
//   Animator.SetBool(string, bool) internally calls Animator.StringToHash(string)
//   every time it is called. String hashing involves iterating characters,
//   computing a polynomial hash, and in some Unity versions, a Dictionary lookup.
//   Called every state change × thousands of machines, this creates measurable
//   CPU overhead and potential GC pressure from temporary string objects.
//   We pre-compute the hash once in Awake() and store it as an int field,
//   reducing the per-call cost to a single integer argument pass.
//
// =============================================================================

using UnityEngine;
using IronLegacy.Simulation;

namespace IronLegacy.Visuals
{
    /// <summary>
    /// The event-driven visual representation of a factory machine.
    /// Subscribes to <see cref="BaseMachineCore.OnStateChanged"/> and reacts
    /// to simulation state changes by updating particles, audio, animation,
    /// and warning lights — without polling state in <c>Update()</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Must be initialized by calling <see cref="Initialize"/> after the
    /// <see cref="BaseMachineCore"/> is constructed and before the machine
    /// is registered with <c>SimulationManager</c>.
    /// </para>
    /// <para>
    /// <b>Lapsed Listener Prevention:</b> This component uses
    /// <c>OnEnable</c> / <c>OnDisable</c> for event subscription management,
    /// ensuring the listener is always removed when the GameObject is disabled
    /// or destroyed — preventing managed memory leaks from forgotten delegates.
    /// </para>
    /// </remarks>
    [RequireComponent(typeof(AudioSource))]
    public class MachineVisuals : MonoBehaviour
    {
        // ── INSPECTOR-EXPOSED VISUAL COMPONENTS ───────────────────────────────
        //
        // These are assigned in the Unity Inspector by a designer or prefab author.
        // Keeping them as serialized fields (rather than auto-found via GetComponent)
        // makes the dependency graph explicit and avoids scene-graph searches at runtime.

        [Header("Visual Effects")]
        [Tooltip("The particle system to play while the machine is in the Working state " +
                 "(e.g., sparks, steam, smoke). Stopped in Idle and Blocked states.")]
        [SerializeField]
        private ParticleSystem _workingParticles;

        [Header("Warning Light")]
        [Tooltip("A Unity Light component used as a 'blocked' warning indicator. " +
                 "Enabled (red/orange) when the machine is Blocked, disabled otherwise.")]
        [SerializeField]
        private Light _blockedWarningLight;

        [Header("Animation")]
        [Tooltip("The Animator controlling the machine's working animation. " +
                 "Driven via a pre-cached bool parameter hash to avoid per-call GC.")]
        [SerializeField]
        private Animator _machineAnimator;


        // ── PRIVATE CACHED REFERENCES ─────────────────────────────────────────

        /// <summary>
        /// Cached reference to the AudioSource component (required by
        /// <c>[RequireComponent(typeof(AudioSource))]</c>). Fetched once in
        /// <see cref="Awake"/> to avoid per-frame <c>GetComponent</c> calls.
        /// </summary>
        private AudioSource _audioSource;

        // ── ANIMATOR HASH CACHE ───────────────────────────────────────────────
        //
        // WHY CACHE THIS INTEGER?
        //   Animator.SetBool("IsWorking", true) calls Animator.StringToHash("IsWorking")
        //   internally on every invocation. String hashing is O(N) where N is the
        //   string length, plus potential dictionary lookup overhead. By caching the
        //   hash once in Awake(), subsequent SetBool calls use an O(1) integer lookup.
        //   This also matches the exact same hash as Animator.StringToHash used by
        //   the Animator's internal parameter table, guaranteeing correctness.

        /// <summary>
        /// Pre-computed hash of the Animator boolean parameter "IsWorking".
        /// Computed once in <see cref="Awake"/> via <c>Animator.StringToHash</c>
        /// to avoid per-call GC pressure from repeated string hashing.
        /// </summary>
        private int _isWorkingHash;

        // ── SIMULATION CORE REFERENCE ─────────────────────────────────────────

        /// <summary>
        /// The logical FSM core that this component visualizes. Injected via
        /// <see cref="Initialize"/>. Used exclusively for event subscription —
        /// this component never reads state directly from the core.
        /// </summary>
        private IMachineCore _machineCore;

        // ── SUBSCRIPTION GUARD ────────────────────────────────────────────────
        //
        // Tracks whether we have successfully subscribed to the core's event.
        // This prevents OnEnable from trying to unsubscribe before Initialize()
        // has been called (which would throw a NullReferenceException).

        /// <summary>
        /// True if <see cref="Initialize"/> has been called and
        /// <see cref="_machineCore"/> is a valid, non-null reference.
        /// Guards against OnEnable/OnDisable operating on a null core.
        /// </summary>
        private bool _isCoreAssigned;


        // ── UNITY LIFECYCLE: Awake ────────────────────────────────────────────

        /// <summary>
        /// Called by Unity once when the component is first initialized.
        /// Caches all component references and pre-computes the Animator hash.
        /// </summary>
        private void Awake()
        {
            // Cache the AudioSource. [RequireComponent] guarantees it exists.
            _audioSource = GetComponent<AudioSource>();

            // PRE-COMPUTE ANIMATOR HASH
            // Compute the integer hash of the "IsWorking" parameter name once here.
            // This matches the same hash that the Unity Animator internally uses for
            // its parameter table. Subsequent calls to SetBool(_isWorkingHash, x) are
            // O(1) direct table lookups, with no string operations whatsoever.
            _isWorkingHash = Animator.StringToHash("IsWorking");
        }


        // ── PUBLIC API: Initialize ────────────────────────────────────────────

        /// <summary>
        /// Injects the simulation logic core that this component will visualize.
        /// Must be called BEFORE the machine's GameObject is enabled (i.e., before
        /// Unity calls <see cref="OnEnable"/>), or the subscription will be missed.
        /// </summary>
        /// <param name="core">
        /// The <see cref="IMachineCore"/> implementation (typically a
        /// <see cref="BaseMachineCore"/>) whose <c>OnStateChanged</c> event
        /// this component will subscribe to.
        /// </param>
        /// <remarks>
        /// <para>
        /// Typical usage in the owning factory/manager script:
        /// <code>
        /// var core = new BaseMachineCore(inputBuffer, outputBuffer, recipe);
        /// var visuals = machineGO.GetComponent&lt;MachineVisuals&gt;();
        /// visuals.Initialize(core);  // Inject core before the GO is active.
        /// SimulationManager.Instance.Register(core);
        /// </code>
        /// </para>
        /// </remarks>
        public void Initialize(IMachineCore core)
        {
            // Type-check: We need BaseMachineCore specifically to subscribe to
            // OnStateChanged, which is not part of the IMachineCore interface.
            // (The interface only exposes Tick() — the event is an implementation detail
            // of BaseMachineCore, not a general machine contract.)
            if (core is BaseMachineCore baseCore)
            {
                _machineCore    = baseCore;
                _isCoreAssigned = true;

                // If the component is already enabled (e.g., Initialize() called after
                // Awake/OnEnable), manually trigger the subscription. This handles the
                // edge case where a machine is initialized after its GO is already active.
                if (isActiveAndEnabled)
                {
                    SubscribeToCore(baseCore);
                }
            }
            else
            {
                Debug.LogError(
                    $"[MachineVisuals] Initialize() received an IMachineCore that is not a " +
                    $"BaseMachineCore. Event subscription is not possible. Type received: " +
                    $"{core?.GetType().Name ?? "null"}", this);
            }
        }


        // ── UNITY LIFECYCLE: OnEnable ─────────────────────────────────────────
        //
        // LAPSED LISTENER PREVENTION — SUBSCRIPTION POINT:
        //   We subscribe HERE (in OnEnable) rather than in Start() or Awake()
        //   because OnEnable is called every time the GameObject is re-activated
        //   (SetActive(true)), while Start() is called only once. If a machine is
        //   disabled and re-enabled during a game session, we need to re-subscribe.

        /// <summary>
        /// Called by Unity when this component (or its GameObject) is enabled.
        /// Subscribes to the machine core's state-change event.
        /// </summary>
        private void OnEnable()
        {
            // Guard: Only subscribe if a core has been injected via Initialize().
            if (!_isCoreAssigned || _machineCore == null) { return; }

            if (_machineCore is BaseMachineCore baseCore)
            {
                SubscribeToCore(baseCore);
            }
        }


        // ── UNITY LIFECYCLE: OnDisable ────────────────────────────────────────
        //
        // LAPSED LISTENER PREVENTION — UNSUBSCRIPTION POINT:
        //   Unity guarantees that OnDisable() is called BEFORE OnDestroy().
        //   When a machine's GameObject is destroyed, the call order is:
        //     1. OnDisable()  ← We unsubscribe HERE, breaking the delegate chain.
        //     2. OnDestroy()  ← Object is now garbage-collectible.
        //   Without this unsubscription, BaseMachineCore would hold a delegate
        //   reference to this destroyed component, preventing GC from ever
        //   collecting it (the Lapsed Listener memory leak).

        /// <summary>
        /// Called by Unity when this component (or its GameObject) is disabled or
        /// destroyed. Unsubscribes from the machine core's state-change event to
        /// prevent the "Lapsed Listener" managed memory leak.
        /// </summary>
        private void OnDisable()
        {
            if (!_isCoreAssigned || _machineCore == null) { return; }

            if (_machineCore is BaseMachineCore baseCore)
            {
                // Safe unsubscription: removing a delegate that isn't subscribed
                // is a no-op in C#, so this will never throw even if called out of order.
                baseCore.OnStateChanged -= HandleStateChanged;
            }
        }


        // ── PRIVATE HELPER: SubscribeToCore ───────────────────────────────────

        /// <summary>
        /// Performs the double-subscription guard (remove then add) for event safety.
        /// Calling this multiple times is guaranteed to result in exactly ONE
        /// active subscription, preventing duplicate handler invocations.
        /// </summary>
        /// <param name="core">The core to subscribe to.</param>
        private void SubscribeToCore(BaseMachineCore core)
        {
            // ── DOUBLE-SUBSCRIPTION GUARD ─────────────────────────────────────
            // STEP 1 — Remove first. This is always safe in C# even if we are
            // not currently subscribed (removing a non-existent delegate is a no-op).
            // This handles the case where OnEnable() is called a second time without
            // an intervening OnDisable() (unusual but possible in certain Unity editor
            // play-mode reload scenarios).
            core.OnStateChanged -= HandleStateChanged;

            // STEP 2 — Add after the removal. Now we have exactly ONE subscription.
            // If we had only done += without the prior -=, a double-OnEnable would
            // result in TWO subscriptions, causing HandleStateChanged to fire twice
            // per state change and producing doubled particle/audio/light effects.
            core.OnStateChanged += HandleStateChanged;
        }


        // ── EVENT HANDLER: HandleStateChanged ─────────────────────────────────
        //
        // This method is the ONLY place where visual state is applied.
        // There is NO corresponding logic in Update(). The simulation drives
        // visuals exclusively through this event callback.
        //
        // THREADING NOTE:
        //   BaseMachineCore.Tick() is called from SimulationManager on the Unity
        //   MAIN thread. Therefore, OnStateChanged fires on the main thread, and
        //   this handler also runs on the main thread. All Unity API calls
        //   (ParticleSystem, Light, Animator, AudioSource) are safe here.

        /// <summary>
        /// Reacts to a machine state change by updating all visual components.
        /// Called by the <see cref="BaseMachineCore.OnStateChanged"/> event.
        /// This method contains ALL visual logic — <c>Update()</c> is intentionally
        /// empty (and not overridden) in this component.
        /// </summary>
        /// <param name="newState">The new state the machine has transitioned to.</param>
        private void HandleStateChanged(MachineState newState)
        {
            switch (newState)
            {
                // ── VISUAL STATE: Idle ────────────────────────────────────────
                // Machine is waiting for inputs. Everything is quiet and still.
                case MachineState.Idle:
                    // Stop the working particle effect (sparks, smoke, etc.)
                    if (_workingParticles != null) { _workingParticles.Stop(); }

                    // Stop machine audio (motor hum, grinding sounds, etc.)
                    if (_audioSource != null) { _audioSource.Stop(); }

                    // Signal the Animator to stop the working animation cycle.
                    // Uses the pre-cached hash (not the string "IsWorking") to avoid GC.
                    if (_machineAnimator != null)
                    {
                        _machineAnimator.SetBool(_isWorkingHash, false);
                    }

                    // Disable the blocked warning light — machine is idle, not blocked.
                    if (_blockedWarningLight != null) { _blockedWarningLight.enabled = false; }
                    break;

                // ── VISUAL STATE: Working ─────────────────────────────────────
                // Machine is actively processing. Show all activity indicators.
                case MachineState.Working:
                    // Play the working particle effect (sparks, exhaust, etc.)
                    if (_workingParticles != null) { _workingParticles.Play(); }

                    // Play the machine audio (motor sound, etc.)
                    if (_audioSource != null) { _audioSource.Play(); }

                    // Signal the Animator to play the working animation cycle.
                    // The bool parameter drives a transition in the Animator Controller.
                    if (_machineAnimator != null)
                    {
                        _machineAnimator.SetBool(_isWorkingHash, true);
                    }

                    // Ensure the warning light is off — machine is working, not blocked.
                    if (_blockedWarningLight != null) { _blockedWarningLight.enabled = false; }
                    break;

                // ── VISUAL STATE: Blocked ─────────────────────────────────────
                // Machine is done processing but cannot output. Show warning indicators.
                case MachineState.Blocked:
                    // Stop the working particles — processing is finished, even if blocked.
                    if (_workingParticles != null) { _workingParticles.Stop(); }

                    // Stop the machine audio. Silence during blockage is more intuitive
                    // than continuing to play the "working" sound with no progress.
                    if (_audioSource != null) { _audioSource.Stop(); }

                    // Stop the working animation — the machine arm is no longer moving.
                    if (_machineAnimator != null)
                    {
                        _machineAnimator.SetBool(_isWorkingHash, false);
                    }

                    // ENABLE THE BLOCKED WARNING LIGHT.
                    // This is the primary visual signal to the player that this machine
                    // needs attention (the output belt/chest is full). The light color
                    // and intensity should be configured in the Inspector to a warning
                    // color (orange or red) by the level designer.
                    if (_blockedWarningLight != null) { _blockedWarningLight.enabled = true; }
                    break;

                // Defensive default: Future states added to MachineState won't crash.
                default:
                    Debug.LogWarning(
                        $"[MachineVisuals] HandleStateChanged received an unhandled " +
                        $"MachineState: {newState}. Visual update skipped.", this);
                    break;
            }
        }
    }
}
