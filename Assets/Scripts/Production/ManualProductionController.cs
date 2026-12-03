// =============================================================================
// ManualProductionController.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — Manual Nail Production Controller (MonoBehaviour)
// =============================================================================
//
// ARCHITECTURE OVERVIEW
// ---------------------
//
//   SimulationManager (20 Hz fixed tick)
//         │
//         └─► ManualProductionController.Tick(int currentTick)
//                   │
//                   ├─► EvaluateWireDrawing()  ──► WireDrawingState (struct)
//                   ├─► EvaluateHeading()      ──► HeadingState     (struct)
//                   └─► EvaluateCutting()      ──► CuttingState     (struct)
//
// INPUT WIRING (New Input System)
// --------------------------------
//  • _mouseDeltaAction   → <Mouse>/delta          (Vector2, sampled each frame)
//  • _drawLeftAction     → A key / left stick −X  (held = draw left)
//  • _drawRightAction    → D key / left stick +X  (held = draw right)
//  • _headingAction      → Space / gamepad South   (performed = heading trigger)
//
//  Raw input is accumulated into the state structs in Update() every Unity
//  frame.  The Tick() method (called by SimulationManager at 20 Hz) then
//  evaluates accumulated data deterministically, advances the state machine,
//  and clears per-tick input buffers.
//
// ZERO-GC GUARANTEE
// -----------------
//  All state is held in value-type structs on the stack / in managed fields.
//  No LINQ, no boxing, no string concatenation in hot paths.
//  Input polling uses ReadValue<T>() which is allocation-free.
//
// =============================================================================

using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Mathematics;

namespace IronLegacy.Production
{
    /// <summary>
    /// MonoBehaviour that bridges the New Input System and the three manual nail
    /// production mini-game state machines (Wire Drawing, Heading, Cutting).
    ///
    /// <para>
    /// Input is read every Unity frame in <see cref="Update"/> and accumulated
    /// into the per-tick input buffers inside each state struct.
    /// </para>
    /// <para>
    /// The <see cref="Tick"/> method is called once per 20 Hz simulation tick
    /// by the <c>SimulationManager</c>; it evaluates the accumulated input,
    /// advances each state machine deterministically, and clears buffers.
    /// </para>
    /// </summary>
    public sealed class ManualProductionController : MonoBehaviour
    {
        // ─────────────────────── Inspector / Config ───────────────────────────

        [Header("Material")]
        [Tooltip("Steel alloy used for the current production run.")]
        [SerializeField] private NailMaterialType _material = NailMaterialType.StandardLowCarbon;

        [Header("Input Actions")]
        [Tooltip("Mouse delta — used for wire drawing direction and cutting blade steering.")]
        [SerializeField] private InputActionReference _mouseDeltaAction;

        [Tooltip("Draw-left action (A key / gamepad left stick −X).")]
        [SerializeField] private InputActionReference _drawLeftAction;

        [Tooltip("Draw-right action (D key / gamepad left stick +X).")]
        [SerializeField] private InputActionReference _drawRightAction;

        [Tooltip("Heading trigger action (Space / gamepad South button).")]
        [SerializeField] private InputActionReference _headingAction;

        [Header("Wire Drawing Config")]
        [Tooltip("Number of ticks of valid draw movement needed to complete a wire draw.")]
        [SerializeField] private int _requiredDrawTicks = 20;

        [Tooltip("Minimum normalised mouse-delta magnitude to register as active drawing.")]
        [SerializeField, Range(0.01f, 0.5f)] private float _drawMinDelta = 0.05f;

        [Tooltip("Maximum tension before the wire snaps [0..1]. Exceeding this triggers a failure.")]
        [SerializeField, Range(0.5f, 1f)] private float _snapTensionLimit = 0.95f;

        [Header("Cutting Config")]
        [Tooltip("Minimum normalised mouse X-delta to count as active blade motion.")]
        [SerializeField, Range(0.01f, 0.5f)] private float _cutMinDelta = 0.05f;

        // ─────────────────────── Runtime State ────────────────────────────────

        /// <summary>Snapshot of the Wire Drawing mini-game for the current tick.</summary>
        public WireDrawingState WireDrawing { get; private set; }

        /// <summary>Snapshot of the Heading mini-game for the current tick.</summary>
        public HeadingState     Heading     { get; private set; }

        /// <summary>Snapshot of the Cutting mini-game for the current tick.</summary>
        public CuttingState     Cutting     { get; private set; }

        // ── HUD / Visual Event Delegates ──────────────────────────────────────
        // Fired at the end of Tick() whenever the phase of a mini-game changes.
        // MinigameHUD subscribes in OnEnable and unsubscribes in OnDisable,
        // satisfying the Lapsed Listener Rule from AGENTS.md.

        /// <summary>
        /// Fired when the Wire Drawing phase or tension changes this tick.
        /// Parameter is a copy of the updated <see cref="WireDrawingState"/>.
        /// </summary>
        public System.Action<WireDrawingState> OnWireDrawingChanged;

        /// <summary>
        /// Fired when the Heading phase or cue elapsed ticks change this tick.
        /// Parameter is a copy of the updated <see cref="HeadingState"/>.
        /// </summary>
        public System.Action<HeadingState> OnHeadingChanged;

        /// <summary>
        /// Fired when the Cutting phase, blade progress, or deviation changes this tick.
        /// Parameter is a copy of the updated <see cref="CuttingState"/>.
        /// </summary>
        public System.Action<CuttingState> OnCuttingChanged;

        // ── Phase snapshot fields for change-detection ─────────────────────────
        // Storing the previous phase lets Tick() fire delegates only when the
        // state actually transitions — never on every tick unconditionally.

        private WireDrawingPhase _prevWirePhase   = (WireDrawingPhase)255;
        private HeadingPhase     _prevHeadPhase   = (HeadingPhase)255;
        private CuttingPhase     _prevCutPhase    = (CuttingPhase)255;

        // ── Per-frame input accumulators (written in Update, consumed in Tick) ─

        private float2  _accumulatedMouseDelta;   // sum of all frame deltas this tick
        private bool    _headingTriggeredThisTick; // latched until next Tick()
        private float   _drawAxisThisTick;         // net draw direction (−1 left, +1 right)

        // ── Lifecycle flags ────────────────────────────────────────────────────
        private bool _initialised;

        // ─────────────────────── Unity Lifecycle ──────────────────────────────

        private void Awake()
        {
            // Initialise all three state machines for the configured material.
            WireDrawing = WireDrawingState.Create(_material, _requiredDrawTicks);
            Heading     = HeadingState.Create(_material);
            Cutting     = CuttingState.Create(_material, _cutMinDelta);
            _initialised = true;
        }

        private void OnEnable()
        {
            EnableAction(_mouseDeltaAction);
            EnableAction(_drawLeftAction);
            EnableAction(_drawRightAction);

            if (_headingAction != null && _headingAction.action != null)
            {
                _headingAction.action.Enable();
                // Subscribe to the performed callback so heading is latched even
                // if the button is pressed and released within a single Update frame
                // (common at high frame rates when the tick window is 50 ms).
                _headingAction.action.performed += OnHeadingPerformed;
            }
        }

        private void OnDisable()
        {
            DisableAction(_mouseDeltaAction);
            DisableAction(_drawLeftAction);
            DisableAction(_drawRightAction);

            if (_headingAction != null && _headingAction.action != null)
            {
                _headingAction.action.performed -= OnHeadingPerformed;
                _headingAction.action.Disable();
            }
        }

        // ─────────────────────── Frame-Rate Input Sampling ────────────────────

        /// <summary>
        /// Accumulates raw input every Unity frame into per-tick buffers.
        /// This ensures no input event is missed regardless of frame rate vs
        /// simulation tick rate mismatch.
        /// </summary>
        private void Update()
        {
            if (!_initialised) return;

            // ── Mouse delta ────────────────────────────────────────────────────
            if (_mouseDeltaAction != null && _mouseDeltaAction.action != null)
            {
                Vector2 rawDelta = _mouseDeltaAction.action.ReadValue<Vector2>();
                _accumulatedMouseDelta += new float2(rawDelta.x, rawDelta.y);
            }

            // ── Draw axis (A / D keys) ─────────────────────────────────────────
            float drawLeft  = (_drawLeftAction  != null && _drawLeftAction.action  != null)
                              ? _drawLeftAction.action.ReadValue<float>()  : 0f;
            float drawRight = (_drawRightAction != null && _drawRightAction.action != null)
                              ? _drawRightAction.action.ReadValue<float>() : 0f;

            // Net draw direction: right is positive, left is negative.
            _drawAxisThisTick = drawRight - drawLeft;
        }

        // ─────────────────────── Heading Callback ─────────────────────────────

        /// <summary>
        /// Latches the heading trigger flag.  Called via the InputAction
        /// performed event so it is never missed by the tick accumulator.
        /// </summary>
        private void OnHeadingPerformed(InputAction.CallbackContext ctx)
        {
            _headingTriggeredThisTick = true;
        }

        // ─────────────────────── 20 Hz Tick Entry Point ───────────────────────

        /// <summary>
        /// Called exactly once per 20 Hz simulation tick by the
        /// <c>SimulationManager</c>.  Evaluates all accumulated input, advances
        /// each mini-game state machine deterministically, then clears buffers.
        /// </summary>
        /// <param name="currentTick">
        /// The absolute simulation tick index — monotonically increasing,
        /// same value passed to all registered <c>IMachineCore</c> instances
        /// in the same tick.
        /// </param>
        public void Tick(int currentTick)
        {
            if (!_initialised) return;

            EvaluateWireDrawing(currentTick);
            EvaluateHeading(currentTick);
            EvaluateCutting(currentTick);

            FireChangedDelegates();
            ClearTickBuffers();
        }

        /// <summary>
        /// Fires the three HUD delegates when their respective phases have changed
        /// since the last tick.  Comparing phase enums is a single integer compare —
        /// zero allocation.  Delegates that have no subscribers are null-checked
        /// with the ?. operator (also allocation-free on value-type parameters).
        /// </summary>
        private void FireChangedDelegates()
        {
            // Wire Drawing — fire on any phase change.
            if (WireDrawing.Phase != _prevWirePhase)
            {
                _prevWirePhase = WireDrawing.Phase;
                OnWireDrawingChanged?.Invoke(WireDrawing);
            }
            // Also fire every tick while Drawing so the tension bar updates live.
            else if (WireDrawing.Phase == WireDrawingPhase.Drawing)
            {
                OnWireDrawingChanged?.Invoke(WireDrawing);
            }

            // Heading — fire on any phase change OR every tick while cue is active
            // so the countdown arc animation is smooth.
            if (Heading.Phase != _prevHeadPhase)
            {
                _prevHeadPhase = Heading.Phase;
                OnHeadingChanged?.Invoke(Heading);
            }
            else if (Heading.Phase == HeadingPhase.CueActive)
            {
                OnHeadingChanged?.Invoke(Heading);
            }

            // Cutting — fire on any phase change OR every tick while blade is moving.
            if (Cutting.Phase != _prevCutPhase)
            {
                _prevCutPhase = Cutting.Phase;
                OnCuttingChanged?.Invoke(Cutting);
            }
            else if (Cutting.Phase == CuttingPhase.Cutting)
            {
                OnCuttingChanged?.Invoke(Cutting);
            }
        }

        // ─────────────────────── Wire Drawing Evaluation ──────────────────────

        /// <summary>
        /// Advances the <see cref="WireDrawing"/> state machine by one tick.
        ///
        /// <para>
        /// Normalised tension is computed from mouse delta magnitude scaled by
        /// the material resistance factor.  A delta above _drawMinDelta is
        /// considered active drawing; below it counts as a stall tick.
        /// </para>
        /// </summary>
        private void EvaluateWireDrawing(int currentTick)
        {
            WireDrawingState s = WireDrawing; // copy — avoids repeated property access

            float deltaMag = math.length(_accumulatedMouseDelta);
            s.RawDeltaMagnitude = deltaMag;

            switch (s.Phase)
            {
                case WireDrawingPhase.Idle:
                    // Begin drawing on any valid mouse movement.
                    if (deltaMag >= _drawMinDelta)
                    {
                        s.Phase         = WireDrawingPhase.Drawing;
                        s.DrawStartTick = currentTick;
                    }
                    break;

                case WireDrawingPhase.Drawing:
                    // Compute normalised tension from delta × material resistance.
                    float resistance = NailMinigameSettings.GetWireDrawingResistance(s.Material);
                    s.NormalisedTension = math.clamp(deltaMag * resistance * 0.1f, 0f, 2f);

                    if (s.NormalisedTension >= _snapTensionLimit)
                    {
                        // Wire snapped — fail immediately.
                        s.Phase         = WireDrawingPhase.Failed;
                        s.ResultPending = true;
                        break;
                    }

                    if (deltaMag >= _drawMinDelta)
                    {
                        s.DrawProgressTicks++;
                        s.StallTicks = 0;

                        if (s.DrawProgressTicks >= s.RequiredDrawTicks)
                        {
                            s.Phase         = WireDrawingPhase.Complete;
                            s.ResultPending = true;
                        }
                    }
                    else
                    {
                        s.StallTicks++;
                        // Use CuttingStandardTicks as stall timeout proxy (generous for wire draw).
                        int timeout = NailMinigameSettings.GetCuttingTimeoutTicks(s.Material);
                        if (s.StallTicks >= timeout)
                        {
                            s.Phase         = WireDrawingPhase.Failed;
                            s.ResultPending = true;
                        }
                    }
                    break;

                // Terminal states — no further evaluation until externally reset.
                case WireDrawingPhase.Complete:
                case WireDrawingPhase.Failed:
                    break;
            }

            WireDrawing = s; // write back
        }

        // ─────────────────────── Heading Evaluation ───────────────────────────

        /// <summary>
        /// Advances the <see cref="Heading"/> state machine by one tick.
        ///
        /// <para>
        /// In the Idle phase, the caller (or SimulationManager event) is
        /// responsible for triggering cue appearance by calling
        /// <see cref="ActivateHeadingCue"/>.
        /// </para>
        /// </summary>
        private void EvaluateHeading(int currentTick)
        {
            HeadingState s = Heading;

            switch (s.Phase)
            {
                case HeadingPhase.Idle:
                    // Nothing to evaluate — wait for ActivateHeadingCue().
                    break;

                case HeadingPhase.CueActive:
                    s.CueElapsedTicks++;

                    if (_headingTriggeredThisTick)
                    {
                        // Determine quality tier from time-within-window.
                        s.LastHeadQuality = s.CueElapsedTicks <= s.PerfectThresholdTick
                            ? HeadQuality.Perfect
                            : HeadQuality.Good;

                        s.Phase         = HeadingPhase.StrikeExecuted;
                        s.ResultPending = true;
                    }
                    else if (s.CueElapsedTicks >= s.CueWindowTicks)
                    {
                        // Window expired without a strike — scrap.
                        s.LastHeadQuality = HeadQuality.Scrap;
                        s.Phase           = HeadingPhase.Missed;
                        s.ResultPending   = true;
                    }
                    break;

                case HeadingPhase.StrikeExecuted:
                    // One-tick grace for animation, then move to Complete.
                    s.Phase = HeadingPhase.Complete;
                    break;

                case HeadingPhase.Complete:
                case HeadingPhase.Missed:
                    break;
            }

            Heading = s;
        }

        // ─────────────────────── Cutting Evaluation ───────────────────────────

        /// <summary>
        /// Advances the <see cref="Cutting"/> state machine by one tick.
        ///
        /// <para>
        /// Mouse X-delta drives blade progress.  Mouse Y-delta accumulates as
        /// lateral deviation.  Stalling for <see cref="CuttingState.MaxStallTicks"/>
        /// consecutive ticks triggers failure.
        /// </para>
        /// </summary>
        private void EvaluateCutting(int currentTick)
        {
            CuttingState s = Cutting;

            // Write accumulated deltas into the state struct for this tick.
            s.CurrentDeltaX = _accumulatedMouseDelta.x;
            s.CurrentDeltaY = _accumulatedMouseDelta.y;

            switch (s.Phase)
            {
                case CuttingPhase.Idle:
                    if (math.abs(s.CurrentDeltaX) >= s.MinDeltaThreshold)
                    {
                        s.Phase        = CuttingPhase.Cutting;
                        s.CutStartTick = currentTick;
                    }
                    break;

                case CuttingPhase.Cutting:
                    float absDeltaX = math.abs(s.CurrentDeltaX);

                    if (absDeltaX >= s.MinDeltaThreshold)
                    {
                        s.StallTicks = 0;

                        // Advance blade proportionally to positive X-delta.
                        // Normalise against a reference delta of 1.0 (full swipe).
                        s.BladeProgressNorm += math.clamp(absDeltaX * 0.1f, 0f, 0.25f);

                        // Accumulate lateral deviation from Y component.
                        s.AccumulatedDeviationDeg += math.abs(s.CurrentDeltaY);

                        if (s.BladeProgressNorm >= 1f)
                        {
                            s.BladeProgressNorm = 1f;
                            s.LastCutQuality    = DetermineCutQuality(s.AccumulatedDeviationDeg);
                            s.Phase             = CuttingPhase.Complete;
                            s.ResultPending     = true;
                        }
                    }
                    else
                    {
                        s.StallTicks++;
                        if (s.StallTicks >= s.MaxStallTicks)
                        {
                            s.LastCutQuality = CutQuality.Rough;
                            s.Phase          = CuttingPhase.Failed;
                            s.ResultPending  = true;
                        }
                    }
                    break;

                case CuttingPhase.Complete:
                case CuttingPhase.Failed:
                    break;
            }

            Cutting = s;
        }

        // ─────────────────────── Helpers ──────────────────────────────────────

        /// <summary>
        /// Clears all per-tick input accumulators.  Called at the end of every
        /// <see cref="Tick"/> so values do not bleed across simulation ticks.
        /// </summary>
        private void ClearTickBuffers()
        {
            _accumulatedMouseDelta    = float2.zero;
            _headingTriggeredThisTick = false;
            _drawAxisThisTick         = 0f;
        }

        /// <summary>
        /// Maps accumulated lateral deviation degrees to a cut quality tier.
        /// </summary>
        private static CutQuality DetermineCutQuality(float totalDeviationDeg)
        {
            if (totalDeviationDeg <= CuttingState.PerfectDeviationDeg) return CutQuality.Perfect;
            if (totalDeviationDeg <= CuttingState.GoodDeviationDeg)    return CutQuality.Good;
            return CutQuality.Rough;
        }

        // ─────────────────────── Public API ───────────────────────────────────

        /// <summary>
        /// Signals that the heading cue has appeared on screen.
        /// Call this from the SimulationManager or a dedicated UI event at the
        /// tick when the cue becomes visible.
        /// </summary>
        /// <param name="currentTick">Current absolute simulation tick.</param>
        public void ActivateHeadingCue(int currentTick)
        {
            if (Heading.Phase != HeadingPhase.Idle) return;

            HeadingState s = Heading;
            s.Phase          = HeadingPhase.CueActive;
            s.CueStartTick   = currentTick;
            s.CueElapsedTicks = 0;
            Heading          = s;
        }

        /// <summary>
        /// Resets all three mini-game state machines to Idle for the given material.
        /// Call between production runs or on recipe change.
        /// </summary>
        /// <param name="material">New material for the next production run.</param>
        public void ResetForNewRun(NailMaterialType material)
        {
            _material   = material;
            WireDrawing = WireDrawingState.Create(material, _requiredDrawTicks);
            Heading     = HeadingState.Create(material);
            Cutting     = CuttingState.Create(material, _cutMinDelta);
            ClearTickBuffers();
        }

        /// <summary>
        /// Consumes and returns the Wire Drawing result, clearing the pending flag.
        /// Returns <c>false</c> if no result is available this tick.
        /// </summary>
        public bool TryConsumeWireDrawingResult(out WireDrawingPhase phase)
        {
            if (!WireDrawing.ResultPending) { phase = WireDrawingPhase.Idle; return false; }

            phase = WireDrawing.Phase;
            WireDrawingState s = WireDrawing;
            s.ResultPending    = false;
            WireDrawing        = s;
            return true;
        }

        /// <summary>
        /// Consumes and returns the Heading result, clearing the pending flag.
        /// Returns <c>false</c> if no result is available this tick.
        /// </summary>
        public bool TryConsumeHeadingResult(out HeadQuality quality)
        {
            if (!Heading.ResultPending) { quality = HeadQuality.None; return false; }

            quality = Heading.LastHeadQuality;
            HeadingState s  = Heading;
            s.ResultPending = false;
            Heading         = s;
            return true;
        }

        /// <summary>
        /// Consumes and returns the Cutting result, clearing the pending flag.
        /// Returns <c>false</c> if no result is available this tick.
        /// </summary>
        public bool TryConsumeCuttingResult(out CutQuality quality)
        {
            if (!Cutting.ResultPending) { quality = CutQuality.None; return false; }

            quality = Cutting.LastCutQuality;
            CuttingState s  = Cutting;
            s.ResultPending = false;
            Cutting         = s;
            return true;
        }

        // ─────────────────────── Static Helpers ───────────────────────────────

        private static void EnableAction(InputActionReference actionRef)
        {
            if (actionRef != null && actionRef.action != null)
                actionRef.action.Enable();
        }

        private static void DisableAction(InputActionReference actionRef)
        {
            if (actionRef != null && actionRef.action != null)
                actionRef.action.Disable();
        }
    }
}
