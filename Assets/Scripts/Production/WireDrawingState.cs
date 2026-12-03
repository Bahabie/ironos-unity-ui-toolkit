// =============================================================================
// WireDrawingState.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — Wire Drawing Mini-Game Blittable State
// =============================================================================
//
// BLITTABLE CONTRACT
// ------------------
//  This struct contains ONLY:
//    • primitive value types (int, float, bool, enum-backed-by-primitive)
//  No managed references, no strings, no arrays, no Unity object refs.
//  Unity.Burst will treat it as a plain-old-data layout, allowing it to live
//  inside NativeArray<WireDrawingState> and be scheduled in Burst jobs.
//
//  The layout is kept as compact as possible to avoid cache-line pressure
//  when the SimulationManager iterates over many concurrent sessions.
//
// STATE MACHINE
// -------------
//
//  Idle ──► Drawing ──► Complete
//                  └──► Failed (tension snap or timeout)
//
// =============================================================================

using Unity.Burst;

namespace IronLegacy.Production
{
    /// <summary>High-level phase of a Wire Drawing session.</summary>
    public enum WireDrawingPhase : byte
    {
        /// <summary>Awaiting player to engage the draw die.</summary>
        Idle      = 0,

        /// <summary>Player is actively drawing wire through the die.</summary>
        Drawing   = 1,

        /// <summary>Required wire length successfully drawn.</summary>
        Complete  = 2,

        /// <summary>Wire snapped (over-tension) or draw speed dropped to zero too long.</summary>
        Failed    = 3
    }

    /// <summary>
    /// Zero-GC, Burst-compatible snapshot of one Wire Drawing mini-game session.
    /// Evaluated once per 20 Hz simulation tick by <see cref="ManualProductionController"/>.
    /// </summary>
    [BurstCompile]
    public struct WireDrawingState
    {
        // ── Identity / Config ─────────────────────────────────────────────────

        /// <summary>Material being drawn — controls resistance curve and failure thresholds.</summary>
        public NailMaterialType Material;

        /// <summary>Total ticks required to complete a full draw at nominal speed.</summary>
        public int              RequiredDrawTicks;

        // ── Live Simulation State ─────────────────────────────────────────────

        /// <summary>Current high-level phase of the mini-game.</summary>
        public WireDrawingPhase Phase;

        /// <summary>
        /// Accumulated ticks during which the player maintained valid draw speed.
        /// Counts up toward <see cref="RequiredDrawTicks"/>.
        /// </summary>
        public int              DrawProgressTicks;

        /// <summary>
        /// Consecutive ticks with mouse delta below the minimum draw threshold.
        /// Resets to zero on any valid movement.  Session fails when this
        /// reaches the stall timeout defined in NailMinigameSettings.
        /// </summary>
        public int              StallTicks;

        /// <summary>
        /// Accumulated normalised mouse-delta magnitude sampled this tick.
        /// Written by ManualProductionController from raw New Input System data
        /// and consumed by the tick evaluation to determine valid draw speed.
        /// Range: [0, ∞) — clamped in practice to a reasonable upper bound.
        /// </summary>
        public float            RawDeltaMagnitude;

        /// <summary>
        /// Smoothed tension value in the wire for the current tick [0 .. 1].
        /// Derived from RawDeltaMagnitude and the material's resistance curve.
        /// Exceeding 1.0 triggers a snap failure.
        /// </summary>
        public float            NormalisedTension;

        /// <summary>
        /// Tick index (absolute simulation tick) when the current Drawing phase
        /// started.  Used to compute elapsed draw time for UI feedback.
        /// </summary>
        public int              DrawStartTick;

        // ── Outcome ───────────────────────────────────────────────────────────

        /// <summary>
        /// True when the session ended in Complete or Failed and the result
        /// has not yet been consumed by the production pipeline.
        /// </summary>
        public bool             ResultPending;

        // ── Factory Method ────────────────────────────────────────────────────

        /// <summary>
        /// Returns a fresh <see cref="WireDrawingState"/> in the Idle phase
        /// for the specified material and required draw duration.
        /// </summary>
        public static WireDrawingState Create(NailMaterialType material, int requiredDrawTicks) =>
            new WireDrawingState
            {
                Material          = material,
                RequiredDrawTicks = requiredDrawTicks,
                Phase             = WireDrawingPhase.Idle,
                DrawProgressTicks = 0,
                StallTicks        = 0,
                RawDeltaMagnitude = 0f,
                NormalisedTension = 0f,
                DrawStartTick     = -1,
                ResultPending     = false
            };
    }
}
