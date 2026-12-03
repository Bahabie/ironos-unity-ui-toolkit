// =============================================================================
// CuttingState.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — Cutting Mini-Game Blittable State
// =============================================================================
//
// BLITTABLE CONTRACT
// ------------------
//  Primitives only.  No managed references.  Burst- and NativeArray-safe.
//
// GAME DESIGN CONTEXT
// -------------------
//  Cutting severs the headed wire blank to the correct nail length.
//  In the mini-game the player steers a circular blade along a guide line
//  using horizontal mouse movement (mapped to <Mouse>/delta.x):
//
//    • Moving the mouse applies forward blade progress.
//    • If the mouse delta falls below MinDeltaThreshold for more than
//      NailMinigameSettings.GetCuttingTimeoutTicks() consecutive ticks,
//      the blade wanders off the guide and the blank is scrapped.
//    • Accuracy is tracked by how closely the cumulative blade angle
//      follows the ideal straight-cut angle (0 degrees deviation).
//
// ACCURACY SCORING
// ----------------
//  AccumulatedDeviationDeg accumulates |lateral Y-axis delta| each tick.
//  The final deviation bucketed into quality tiers:
//    • ≤ 5 °  → Perfect  (clean face)
//    • ≤ 15 ° → Good     (minor burr)
//    • >  15 ° → Rough   (reject at QC or downgrade to cut-nail tier)
//
// =============================================================================

using Unity.Burst;

namespace IronLegacy.Production
{
    /// <summary>High-level phase of a Cutting session.</summary>
    public enum CuttingPhase : byte
    {
        /// <summary>Awaiting blade engagement.</summary>
        Idle      = 0,

        /// <summary>Blade is in contact and moving forward.</summary>
        Cutting   = 1,

        /// <summary>Full cut depth reached — result ready.</summary>
        Complete  = 2,

        /// <summary>Blade stalled too long or deviated past recovery limit.</summary>
        Failed    = 3
    }

    /// <summary>Surface quality of the severed nail tip.</summary>
    public enum CutQuality : byte
    {
        /// <summary>No quality determined yet.</summary>
        None    = 0,

        /// <summary>Deviation ≤ 5 ° — clean face, no burr.</summary>
        Perfect = 1,

        /// <summary>Deviation ≤ 15 ° — minor burr, still within spec.</summary>
        Good    = 2,

        /// <summary>Deviation > 15 ° — rough face, fails quality control.</summary>
        Rough   = 3
    }

    /// <summary>
    /// Zero-GC, Burst-compatible snapshot of one Cutting mini-game session.
    /// Evaluated once per 20 Hz simulation tick by <see cref="ManualProductionController"/>.
    /// </summary>
    [BurstCompile]
    public struct CuttingState
    {
        // ── Cutting accuracy degree thresholds ────────────────────────────────
        public const float PerfectDeviationDeg = 5f;
        public const float GoodDeviationDeg    = 15f;

        // ── Identity / Config ─────────────────────────────────────────────────

        /// <summary>Material being cut — controls stall timeout.</summary>
        public NailMaterialType Material;

        /// <summary>
        /// Maximum consecutive stall ticks before failure, pre-computed from
        /// NailMinigameSettings.GetCuttingTimeoutTicks(Material).
        /// </summary>
        public int              MaxStallTicks;

        /// <summary>
        /// Minimum normalised mouse delta magnitude considered an active cut.
        /// Deltas below this threshold count as stall ticks.
        /// </summary>
        public float            MinDeltaThreshold;

        // ── Live Simulation State ─────────────────────────────────────────────

        /// <summary>Current phase of the cutting mini-game.</summary>
        public CuttingPhase     Phase;

        /// <summary>
        /// Fraction of total blade travel completed [0 .. 1].
        /// Incremented each tick proportional to valid mouse X-delta.
        /// Session enters Complete when this reaches 1.0.
        /// </summary>
        public float            BladeProgressNorm;

        /// <summary>
        /// Consecutive ticks with mouse X-delta below MinDeltaThreshold.
        /// Triggers failure when it reaches MaxStallTicks.
        /// </summary>
        public int              StallTicks;

        /// <summary>
        /// Running sum of |mouse Y-delta| across all cutting ticks.
        /// Represents lateral deviation of the blade from the guide line.
        /// Lower is better — determines CutQuality at session end.
        /// </summary>
        public float            AccumulatedDeviationDeg;

        /// <summary>
        /// Raw normalised mouse X-delta for the current tick.
        /// Written by ManualProductionController; consumed by Tick().
        /// Positive values = forward blade motion.
        /// </summary>
        public float            CurrentDeltaX;

        /// <summary>
        /// Raw normalised mouse Y-delta for the current tick.
        /// Used to accumulate lateral deviation in AccumulatedDeviationDeg.
        /// </summary>
        public float            CurrentDeltaY;

        /// <summary>Absolute simulation tick when the Cutting phase started.</summary>
        public int              CutStartTick;

        // ── Outcome ───────────────────────────────────────────────────────────

        /// <summary>Quality of the cut surface determined at session end.</summary>
        public CutQuality       LastCutQuality;

        /// <summary>
        /// True when the session ended (Complete or Failed) and the result
        /// has not yet been consumed by the production pipeline.
        /// </summary>
        public bool             ResultPending;

        // ── Factory Method ────────────────────────────────────────────────────

        /// <summary>
        /// Returns a fresh <see cref="CuttingState"/> in the Idle phase
        /// for the specified material.
        /// </summary>
        /// <param name="material">Nail alloy type.</param>
        /// <param name="minDeltaThreshold">
        /// Minimum normalised mouse delta to be treated as active cutting.
        /// Recommended default: 0.05f.
        /// </param>
        public static CuttingState Create(NailMaterialType material, float minDeltaThreshold = 0.05f) =>
            new CuttingState
            {
                Material                 = material,
                MaxStallTicks            = NailMinigameSettings.GetCuttingTimeoutTicks(material),
                MinDeltaThreshold        = minDeltaThreshold,
                Phase                    = CuttingPhase.Idle,
                BladeProgressNorm        = 0f,
                StallTicks               = 0,
                AccumulatedDeviationDeg  = 0f,
                CurrentDeltaX            = 0f,
                CurrentDeltaY            = 0f,
                CutStartTick             = -1,
                LastCutQuality           = CutQuality.None,
                ResultPending            = false
            };
    }
}
