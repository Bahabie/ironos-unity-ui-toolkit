// =============================================================================
// NailMinigameSettings.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — Manual Nail Production Mini-Game Settings
// =============================================================================
//
// ARCHITECTURE NOTE
// -----------------
//  All timing constants are expressed as integer tick counts rather than
//  float seconds.  The simulation runs at a fixed 20 Hz (1 tick = 50 ms),
//  so integer arithmetic is exact and fully deterministic — no floating-point
//  drift, no frame-rate dependency.
//
//  Mapping to real-world industrial tolerances:
//    • HeadingStandardTicks  = 8  ticks = 400 ms  (SAE 1008 soft wire)
//    • HeadingHeavyDutyTicks = 4  ticks = 200 ms  (SAE 1022 high-carbon)
//    • CuttingStandardTicks  = 12 ticks = 600 ms
//    • CuttingHeavyDutyTicks = 7  ticks = 350 ms
//
// =============================================================================

namespace IronLegacy.Production
{
    /// <summary>
    /// Identifies the steel alloy used for a nail production run.
    /// Stored as a byte so the value fits inside a blittable struct without
    /// padding waste and remains Burst-compatible.
    /// </summary>
    public enum NailMaterialType : byte
    {
        /// <summary>SAE 1008 low-carbon wire — easier to form, wider cue window.</summary>
        StandardLowCarbon  = 0,

        /// <summary>SAE 1022 high-carbon wire — harder alloy, tighter tolerances.</summary>
        HeavyDutySAE1022   = 1
    }

    /// <summary>
    /// Deterministic 20 Hz tick constants mapped from real-world industrial
    /// tolerances for the three manual nail mini-games (Wire Drawing, Heading,
    /// Cutting).  1 Tick = 50 ms.
    /// </summary>
    /// <remarks>
    /// This is a static class — no instances, no heap allocation.
    /// Every field is a compile-time constant that the Burst compiler can fold
    /// directly into generated machine code.
    /// </remarks>
    public static class NailMinigameSettings
    {
        // ── Heading (Cue Window Ticks) ────────────────────────────────────────
        // The player must trigger the heading action within this window after
        // the cue appears.  Heavy-duty wire requires faster reactions because
        // the die contact window is physically shorter on high-carbon stock.

        /// <summary>400 ms heading cue window for SAE 1008 standard wire.</summary>
        public const int HeadingStandardTicks  = 8;   // 8 × 50 ms = 400 ms

        /// <summary>200 ms heading cue window for SAE 1022 heavy-duty wire.</summary>
        public const int HeadingHeavyDutyTicks = 4;   // 4 × 50 ms = 200 ms

        // ── Cutting (Mouse-Delta Timeout Ticks) ───────────────────────────────
        // If the player's mouse delta falls below the threshold for this many
        // consecutive ticks the cut is considered a mis-cut (blade wander).

        /// <summary>600 ms cutting timeout for SAE 1008 standard wire.</summary>
        public const int CuttingStandardTicks  = 12;  // 12 × 50 ms = 600 ms

        /// <summary>350 ms cutting timeout for SAE 1022 heavy-duty wire.</summary>
        public const int CuttingHeavyDutyTicks = 7;   // 7 × 50 ms = 350 ms

        // ── Wire Drawing (Drag Resistance Scale) ──────────────────────────────
        // Unitless multiplier applied to the analogue drag feedback force.
        // Heavy-duty wire has ~40 % higher tensile resistance than standard.

        /// <summary>Baseline drag resistance multiplier for SAE 1008.</summary>
        public const float WireDrawingStandardResistance  = 1.00f;

        /// <summary>Elevated drag resistance multiplier for SAE 1022 (~40 % harder).</summary>
        public const float WireDrawingHeavyDutyResistance = 1.40f;

        // ── Lookup Helpers ────────────────────────────────────────────────────

        /// <summary>
        /// Returns the correct heading cue-window tick count for the given
        /// nail material.  Inlined by the JIT / Burst at callsites.
        /// </summary>
        public static int GetHeadingCueTicks(NailMaterialType type) =>
            type == NailMaterialType.HeavyDutySAE1022 ? HeadingHeavyDutyTicks : HeadingStandardTicks;

        /// <summary>
        /// Returns the correct cutting timeout tick count for the given
        /// nail material.  Inlined by the JIT / Burst at callsites.
        /// </summary>
        public static int GetCuttingTimeoutTicks(NailMaterialType type) =>
            type == NailMaterialType.HeavyDutySAE1022 ? CuttingHeavyDutyTicks : CuttingStandardTicks;

        /// <summary>
        /// Returns the drag resistance multiplier for the given nail material.
        /// </summary>
        public static float GetWireDrawingResistance(NailMaterialType type) =>
            type == NailMaterialType.HeavyDutySAE1022 ? WireDrawingHeavyDutyResistance : WireDrawingStandardResistance;
    }
}
