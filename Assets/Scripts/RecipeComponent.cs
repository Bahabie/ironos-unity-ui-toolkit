// ============================================================================
// FILE: RecipeComponent.cs
// NAMESPACE: IronLegacy.Production
// PURPOSE: A minimal, blittable struct representing a single ingredient slot
//          in a recipe — either an INPUT requirement or an OUTPUT product.
//
// ─── WHY BLITTABLE? (Cache Locality & DOTS Compatibility) ───────────────────
//
// A "blittable" type is one whose in-memory layout is identical in both managed
// (.NET heap) and unmanaged (C/native) memory. It contains NO reference types
// (no strings, no arrays, no classes). This property is required to store data
// inside NativeArray<T>, NativeList<T>, or any other Unity DOTS collection that
// operates on unmanaged memory outside of the GC's control.
//
// CACHE LINE CONSIDERATIONS:
// A modern CPU L1 cache line is 64 bytes wide. Loading one RecipeComponent
// from memory automatically loads the surrounding bytes into the cache line.
//
// RecipeComponent layout in memory (2 fields × 4 bytes each = 8 bytes total):
//   [ItemID: 4 bytes][Quantity: 4 bytes]
//
// This means 8 RecipeComponents fit inside a SINGLE 64-byte cache line:
//   64 bytes / 8 bytes per component = 8 components per cache line.
//
// When HasRequiredInputs() iterates a NativeArray<RecipeComponent>, each cache
// fetch brings 8 recipe slots into the CPU registers simultaneously. This is
// the foundation of Data-Oriented Design's performance advantage over OOP
// patterns like Dictionary<string, RecipeData> which scatter data across the heap.
//
// ─────────────────────────────────────────────────────────────────────────────
// ============================================================================

using System;

namespace IronLegacy.Production
{
    /// <summary>
    /// Represents a single item slot in a recipe definition — either a required
    /// input ingredient or an expected output product.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This struct is intentionally minimal (8 bytes) to maximize CPU cache
    /// efficiency. A full 64-byte L1 cache line can hold 8 instances of this
    /// struct simultaneously, making sequential iteration over recipe arrays
    /// extremely fast due to hardware prefetching.
    /// </para>
    /// <para>
    /// The struct is <b>blittable</b> (contains only unmanaged primitive types),
    /// making it directly compatible with <c>NativeArray&lt;RecipeComponent&gt;</c>
    /// for use in Burst-compiled jobs without requiring an unsafe context.
    /// </para>
    /// </remarks>
    [Serializable] // Enables Unity's Inspector serialization for RecipeSO arrays.
    public struct RecipeComponent
    {
        // ── FIELD: ItemID ─────────────────────────────────────────────────────
        // Stores the pre-hashed integer ID of the item (generated via
        // Animator.StringToHash). Using int instead of string means:
        //   - No heap allocation for string storage or comparison.
        //   - O(1) direct indexing into MachineBuffer.Inventory flat arrays.
        //   - The field is exactly 4 bytes, naturally aligned on a 4-byte
        //     boundary, which avoids CPU alignment penalty reads.
        /// <summary>
        /// The pre-hashed integer identifier of the item (generated from its
        /// designer-friendly string name via <c>Animator.StringToHash</c>).
        /// Used as a direct O(1) index into <c>MachineBuffer.Inventory</c>.
        /// </summary>
        public int ItemID;

        // ── FIELD: Quantity ───────────────────────────────────────────────────
        // The required or produced amount. Stored as an int (4 bytes) for
        // natural alignment and compatibility with the NativeArray<int>
        // inventory in MachineBuffer, avoiding any cast overhead at runtime.
        /// <summary>
        /// The number of units of <see cref="ItemID"/> required (for inputs)
        /// or produced (for outputs) by this recipe slot.
        /// </summary>
        public int Quantity;

        // ── CONSTRUCTOR ───────────────────────────────────────────────────────
        /// <summary>
        /// Initializes a new <see cref="RecipeComponent"/> with a specific
        /// item ID and quantity.
        /// </summary>
        /// <param name="itemID">
        /// The pre-hashed integer ID of the item. Use
        /// <c>Animator.StringToHash("ItemName")</c> to generate this value.
        /// </param>
        /// <param name="quantity">
        /// The number of units. Must be greater than zero.
        /// </param>
        public RecipeComponent(int itemID, int quantity)
        {
            ItemID   = itemID;
            Quantity = quantity;
        }
    }
}
