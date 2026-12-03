// ============================================================================
// FILE: RecipeSO.cs
// NAMESPACE: IronLegacy.Production
// PURPOSE: A designer-friendly ScriptableObject that defines a complete
//          production recipe (inputs → outputs, with timing). At edit-time,
//          the designer edits human-readable strings; at runtime, the system
//          uses only pre-hashed integers and pre-calculated tick counts.
//
// ─── DESIGN PRINCIPLES ───────────────────────────────────────────────────────
//
// 1. STRING HASHING (Animator.StringToHash):
//    String comparisons in C# are O(N) operations that allocate temporary
//    objects and create GC pressure. At runtime, every recipe lookup, every
//    tick comparison, must be O(1). We solve this by converting the designer's
//    human-readable string (e.g., "IronPlate_Recipe") into a stable 32-bit
//    integer hash via Animator.StringToHash() once at edit-time (OnValidate).
//    The hash is then serialized into RecipeIDHash and used exclusively at
//    runtime. String fields are NEVER compared at runtime.
//
// 2. TICK ALIGNMENT (Catastrophic Cancellation Prevention):
//    If we stored processing time as a raw float (e.g., 2.5 seconds) and
//    computed ticks each frame via: ticks = time * 20.0f, floating-point
//    rounding errors would compound across millions of ticks. This is called
//    "catastrophic cancellation" — accumulated rounding errors cause machines
//    to desync by fractional ticks, making multiplayer reconciliation and
//    deterministic replay impossible.
//
//    SOLUTION: ProcessingTicks = Mathf.Max(1, Mathf.CeilToInt(seconds * 20f))
//    This converts the float duration to an ABSOLUTE INTEGER TICK COUNT once
//    at edit-time. At runtime, the SimulationManager compares integer counters
//    (ticksElapsed >= recipe.ProcessingTicks), which is exact and deterministic.
//    CeilToInt ensures at least 1 tick (no zero-duration recipes) and rounds UP
//    to the nearest tick boundary, which is safer than rounding DOWN for
//    avoiding underflow in production completion logic.
//
// ─────────────────────────────────────────────────────────────────────────────
// ============================================================================

using UnityEngine;

namespace IronLegacy.Production
{
    /// <summary>
    /// A <see cref="ScriptableObject"/> asset that fully defines a production
    /// recipe: what items it consumes, what items it produces, and how long
    /// it takes (expressed as both seconds for designers and integer ticks
    /// for the deterministic simulation runtime).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Create instances of this asset via the Unity menu:
    /// <b>Assets → Create → IronLegacy → Production → Recipe</b>
    /// </para>
    /// <para>
    /// The workflow is:
    /// <list type="number">
    ///   <item>Designer fills in <see cref="RecipeIdentifier"/> (a readable name).</item>
    ///   <item><see cref="OnValidate"/> auto-hashes it into <see cref="RecipeIDHash"/>.</item>
    ///   <item>Designer sets inputs, outputs, and <see cref="ProcessingTimeSeconds"/>.</item>
    ///   <item>Runtime code reads only <see cref="RecipeIDHash"/> and <see cref="ProcessingTicks"/>.</item>
    /// </list>
    /// </para>
    /// </remarks>
    [CreateAssetMenu(fileName = "NewRecipe", menuName = "IronLegacy/Production/Recipe")]
    public class RecipeSO : ScriptableObject
    {
        // ── DESIGNER-FACING FIELDS ────────────────────────────────────────────

        [Header("Recipe Identity")]
        [Tooltip("A human-readable name for this recipe (e.g., 'IronPlate_2x1'). " +
                 "Automatically hashed into RecipeIDHash on save. NEVER used at runtime.")]
        /// <summary>
        /// The human-readable name of this recipe, used exclusively by designers
        /// in the Unity Inspector and asset browser. This string is hashed into
        /// <see cref="RecipeIDHash"/> by <see cref="OnValidate"/> and is
        /// <b>never used for comparisons at runtime</b>.
        /// </summary>
        public string RecipeIdentifier;

        [Tooltip("Auto-generated from RecipeIdentifier via Animator.StringToHash(). " +
                 "This is the ONLY identifier used at runtime. Do not edit manually.")]
        /// <summary>
        /// The stable 32-bit integer hash of <see cref="RecipeIdentifier"/>,
        /// generated via <c>Animator.StringToHash()</c>. This is the sole
        /// runtime identifier for this recipe, enabling O(1) dictionary lookups
        /// and NativeHashMap entries without any string allocations.
        /// </summary>
        public int RecipeIDHash;

        [Header("Inputs & Outputs")]
        [Tooltip("The item(s) this machine consumes per production cycle.")]
        /// <summary>
        /// The array of item-quantity pairs that this recipe requires as input.
        /// Each entry maps to a <c>MachineBuffer.Inventory</c> slot via its
        /// <see cref="RecipeComponent.ItemID"/>.
        /// </summary>
        public RecipeComponent[] Inputs;

        [Tooltip("The item(s) this machine produces per production cycle.")]
        /// <summary>
        /// The array of item-quantity pairs that this recipe produces as output.
        /// These are written directly into the output <c>MachineBuffer</c>.
        /// </summary>
        public RecipeComponent[] Outputs;

        [Header("Timing")]
        [Tooltip("Production time in real-world seconds. The system will automatically " +
                 "align this to the nearest 20Hz tick boundary via ProcessingTicks.")]
        [Min(0.05f)] // Enforce a minimum to prevent zero-tick recipes in the Inspector.
        /// <summary>
        /// The desired production duration in real-world seconds. This is the
        /// designer-facing value. At runtime, use <see cref="ProcessingTicks"/>
        /// instead to avoid floating-point accumulation errors.
        /// </summary>
        public float ProcessingTimeSeconds = 1.0f;

        // ── RUNTIME-COMPUTED PROPERTY ─────────────────────────────────────────

        /// <summary>
        /// The production duration expressed as an absolute integer tick count
        /// at the simulation's fixed 20 Hz rate (1 tick = 0.05 seconds).
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why integer ticks instead of floats?</b>
        /// </para>
        /// <para>
        /// Floating-point arithmetic is NOT associative. The expression
        /// <c>(a + b) + c ≠ a + (b + c)</c> for floats due to rounding.
        /// If the simulation tracked time as <c>float elapsedSeconds</c> and
        /// compared it to <c>ProcessingTimeSeconds</c>, accumulated rounding
        /// errors (catastrophic cancellation) would cause machines to complete
        /// their recipes at slightly different times on different hardware,
        /// making deterministic replay and lockstep multiplayer impossible.
        /// </para>
        /// <para>
        /// Integer addition and comparison is EXACT. By converting once with
        /// <c>CeilToInt(seconds * tickRate)</c>, all runtime timing logic
        /// reduces to: <c>if (ticksElapsed &gt;= recipe.ProcessingTicks)</c>
        /// — a single integer comparison that is fully deterministic.
        /// </para>
        /// <para>
        /// <c>Mathf.Max(1, ...)</c> ensures no recipe ever has zero ticks,
        /// which would cause an instant-complete loop and undefined behavior.
        /// <c>CeilToInt</c> is used instead of <c>RoundToInt</c> to always
        /// round UP to the next tick boundary, preventing early completions.
        /// </para>
        /// </remarks>
        public int ProcessingTicks
        {
            get
            {
                // TICK RATE CONSTANT: Our SimulationManager runs at exactly 20Hz,
                // meaning each tick represents exactly 1/20 = 0.05 seconds.
                // Multiplying by 20f converts seconds → ticks.
                // CeilToInt rounds UP to the nearest integer tick boundary.
                // Max(1, ...) clamps the minimum to 1 tick (prevents instant loops).
                return Mathf.Max(1, Mathf.CeilToInt(ProcessingTimeSeconds * 20f));
            }
        }

        // ── EDITOR VALIDATION ─────────────────────────────────────────────────

        /// <summary>
        /// Called by Unity automatically whenever a field is modified in the
        /// Inspector, or when the asset is saved. Converts the designer-friendly
        /// <see cref="RecipeIdentifier"/> string into the runtime-efficient
        /// <see cref="RecipeIDHash"/> integer.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Why <c>Animator.StringToHash</c>?</b>
        /// </para>
        /// <para>
        /// Unity's Animator system uses the exact same hashing algorithm for
        /// parameter and state name lookups, making it a well-tested, stable,
        /// and deterministic hash function. The resulting hash is a signed
        /// 32-bit integer, consistent across platforms and Unity versions.
        /// </para>
        /// <para>
        /// This method runs ONLY in the Editor (never at runtime in a build),
        /// so its use of string operations has zero impact on runtime performance.
        /// </para>
        /// </remarks>
        private void OnValidate()
        {
            // Guard: Only hash if the identifier is not null or empty.
            // An empty hash would resolve to 0, which is a valid but ambiguous value.
            if (!string.IsNullOrEmpty(RecipeIdentifier))
            {
                // Convert the human-readable string to a stable 32-bit integer hash.
                // This hash is deterministic: the same string always produces the same int.
                // The RecipeIDHash field is then serialized into the .asset file so it
                // is immediately available at runtime without any string processing.
                RecipeIDHash = Animator.StringToHash(RecipeIdentifier);
            }

            // Clamp ProcessingTimeSeconds to its minimum in code as well, mirroring the
            // [Min(0.05f)] attribute. This handles programmatic (non-Inspector) modifications.
            if (ProcessingTimeSeconds < 0.05f)
            {
                ProcessingTimeSeconds = 0.05f;
            }
        }
    }
}
