// =============================================================================
// HeadingState.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — Heading Mini-Game Blittable State
// =============================================================================
//
// BLITTABLE CONTRACT
// ------------------
//  Primitives only.  No managed references.  Burst- and NativeArray-safe.
//
// GAME DESIGN CONTEXT
// -------------------
//  Heading is the process of forming the flat nail head by striking the wire
//  blank with a heading die.  In the mini-game:
//
//    1. A cue appears on screen at a randomised tick offset.
//    2. The player must press the heading trigger (mapped InputAction) within
//       NailMinigameSettings.GetHeadingCueTicks() ticks of the cue appearing.
//    3. The quality of the head (Perfect / Good / Poor) is determined by how
//       many ticks into the cue window the player pressed:
//         • [0 .. Perfect]   → Perfect
//         • (Perfect .. Max] → Good
//         • (Max .. ∞)       → Missed (cue window expired, blank is scrapped)
//
// =============================================================================

using Unity.Burst;

namespace IronLegacy.Production
{
    /// <summary>High-level phase of a Heading session.</summary>
    public enum HeadingPhase : byte
    {
        /// <summary>Waiting for the SimulationManager to schedule the next cue.</summary>
        Idle           = 0,

        /// <summary>Cue is visible; player must respond within the cue window.</summary>
        CueActive      = 1,

        /// <summary>Player triggered within window — animation + result computation pending.</summary>
        StrikeExecuted = 2,

        /// <summary>Cue window expired without a strike — blank is scrapped.</summary>
        Missed         = 3,

        /// <summary>Full heading cycle complete; result ready for consumption.</summary>
        Complete       = 4
    }

    /// <summary>Quality tier of the formed nail head.</summary>
    public enum HeadQuality : byte
    {
        /// <summary>No quality determined yet (Idle / CueActive phases).</summary>
        None    = 0,

        /// <summary>Strike in the first quarter of the cue window — ideal die contact.</summary>
        Perfect = 1,

        /// <summary>Strike in the remaining window — acceptable but not optimal.</summary>
        Good    = 2,

        /// <summary>Window expired — blank scrapped, no nail head formed.</summary>
        Scrap   = 3
    }

    /// <summary>
    /// Zero-GC, Burst-compatible snapshot of one Heading mini-game session.
    /// Evaluated once per 20 Hz simulation tick by <see cref="ManualProductionController"/>.
    /// </summary>
    [BurstCompile]
    public struct HeadingState
    {
        // ── Identity / Config ─────────────────────────────────────────────────

        /// <summary>Material being headed — controls cue window duration.</summary>
        public NailMaterialType Material;

        /// <summary>
        /// Total tick-window size for this session, pre-computed from
        /// NailMinigameSettings.GetHeadingCueTicks(Material).
        /// </summary>
        public int              CueWindowTicks;

        /// <summary>
        /// Ticks into the cue window at which the quality tier drops from
        /// Perfect to Good.  Currently defined as CueWindowTicks / 4.
        /// </summary>
        public int              PerfectThresholdTick;

        // ── Live Simulation State ─────────────────────────────────────────────

        /// <summary>Current phase of the heading mini-game.</summary>
        public HeadingPhase     Phase;

        /// <summary>Absolute simulation tick when the cue appeared on screen.</summary>
        public int              CueStartTick;

        /// <summary>
        /// Ticks elapsed since the cue appeared.
        /// Incremented each tick while Phase == CueActive.
        /// </summary>
        public int              CueElapsedTicks;

        /// <summary>
        /// True if the player's heading InputAction fired this tick.
        /// Written by ManualProductionController; consumed and cleared by Tick().
        /// </summary>
        public bool             HeadingTriggeredThisTick;

        // ── Outcome ───────────────────────────────────────────────────────────

        /// <summary>Quality of the nail head formed during the last complete cycle.</summary>
        public HeadQuality      LastHeadQuality;

        /// <summary>
        /// True when the session ended (Complete or Missed) and the result
        /// has not yet been consumed by the production pipeline.
        /// </summary>
        public bool             ResultPending;

        // ── Factory Method ────────────────────────────────────────────────────

        /// <summary>
        /// Returns a fresh <see cref="HeadingState"/> in the Idle phase
        /// for the specified material.
        /// </summary>
        public static HeadingState Create(NailMaterialType material)
        {
            int window    = NailMinigameSettings.GetHeadingCueTicks(material);
            int threshold = window / 4; // Perfect zone = first 25 % of window

            return new HeadingState
            {
                Material                  = material,
                CueWindowTicks            = window,
                PerfectThresholdTick      = threshold,
                Phase                     = HeadingPhase.Idle,
                CueStartTick              = -1,
                CueElapsedTicks           = 0,
                HeadingTriggeredThisTick  = false,
                LastHeadQuality           = HeadQuality.None,
                ResultPending             = false
            };
        }
    }
}
