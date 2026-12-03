// ============================================================================
// FILE: MachineBuffer.cs
// NAMESPACE: IronLegacy.Production
// PURPOSE: A struct-based, cache-friendly item inventory buffer for machines.
//          Replaces Dictionary<int,int> and List<T> with flat NativeArray<int>
//          for deterministic O(1) access and full Burst compiler compatibility.
//
// ─── WHY NOT Dictionary<int, int>? ──────────────────────────────────────────
//
// Dictionary<TKey, TValue> in C# uses a hash table with chained buckets stored
// as managed heap objects. This causes several performance problems in our
// simulation:
//
// 1. HEAP ALLOCATION: Every Dictionary is a GC-managed object. Creating or
//    resizing one causes heap allocations that trigger the Garbage Collector.
//
// 2. CACHE MISSES (L1/L2): Dictionary bucket arrays and linked-list nodes are
//    scattered across the heap. Traversing them causes CPU cache misses because
//    the data is not contiguous in memory. Each cache miss costs ~100-300 CPU
//    cycles (vs. ~4 cycles for an L1 hit), which is catastrophic at scale.
//
// 3. NO BURST COMPATIBILITY: Dictionary is a managed reference type. Burst-
//    compiled jobs cannot access managed types. This prevents the inventory
//    system from ever running on worker threads.
//
// ─── THE SOLUTION: FLAT ARRAY INDEXING ───────────────────────────────────────
//
// We treat ItemID directly as the array index:
//   Inventory[itemID] = amount
//
// Lookup:   O(1)  — single array index, one cache line load.
// Write:    O(1)  — single array write, CPU write-combine friendly.
// Iteration: O(N) — perfectly sequential memory access, maximum prefetch hits.
//
// The tradeoff is that ItemIDs must be small, bounded integers (which they are,
// since we define them via Animator.StringToHash and a lookup table). The array
// size is fixed at initialization time (typically 256 or 1024 slots).
//
// ─── WHY NOT LINQ or foreach? ────────────────────────────────────────────────
//
// - `foreach` on NativeArray<T> boxes the NativeArray.Enumerator struct onto
//   the heap in pre-IL2CPP builds and creates a hidden IEnumerator allocation.
// - LINQ (`.Any()`, `.All()`, `.Where()`) uses delegates (heap-allocated
//   closures), iterator state machines (heap-allocated), and deferred execution
//   chains — none of which Burst can compile or optimize.
// - A plain `for` loop with an explicit integer index is the ONLY construct
//   that Burst can auto-vectorize using SIMD instructions (SSE/AVX/NEON).
//
// ─────────────────────────────────────────────────────────────────────────────
// ============================================================================

using Unity.Collections;

namespace IronLegacy.Production
{
    /// <summary>
    /// A cache-friendly, O(1)-access item inventory buffer implemented as a
    /// flat <see cref="NativeArray{T}"/> where the array <b>index IS the ItemID</b>
    /// and the stored <b>value IS the quantity</b>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This struct is the core inventory primitive for all machine types.
    /// It is intentionally a value type (struct) so that it can be stored
    /// inside other structs or passed to Burst-compiled jobs without GC pressure.
    /// </para>
    /// <para>
    /// <b>Memory layout:</b> <c>NativeArray&lt;int&gt;</c> allocates its data
    /// in unmanaged memory (outside the GC heap). All elements are contiguous,
    /// meaning the entire inventory of N items occupies exactly N × 4 bytes
    /// of contiguous physical RAM — maximizing L1 cache hit rates during
    /// sequential recipe validation loops.
    /// </para>
    /// <para>
    /// <b>Lifecycle:</b> Because <c>NativeArray</c> uses unmanaged memory,
    /// the owner of this struct is responsible for calling <see cref="Dispose"/>
    /// to release the memory. Failure to do so will cause a native memory leak
    /// (detected by Unity's leak detection in the Editor).
    /// </para>
    /// </remarks>
    public struct MachineBuffer
    {
        // ── FIELD: Inventory ──────────────────────────────────────────────────
        // A flat, contiguous integer array stored in UNMANAGED memory.
        //
        // INDEXING CONTRACT:
        //   Index = ItemID (pre-hashed via Animator.StringToHash, mapped to a
        //           bounded small integer via a static ItemRegistry lookup table).
        //   Value = Current quantity of that item in this buffer.
        //
        // MEMORY: For 256 item types: 256 × 4 bytes = 1 KB per MachineBuffer.
        // This fits entirely within a modern L1 data cache (typically 32–64 KB),
        // meaning ALL inventory reads for a single machine are cache-hot.
        /// <summary>
        /// The flat inventory array where <c>Inventory[itemID]</c> returns the
        /// current quantity of the item identified by <c>itemID</c>.
        /// Allocated in unmanaged memory; must be disposed via <see cref="Dispose"/>.
        /// </summary>
        public NativeArray<int> Inventory;

        // ── CONSTRUCTOR ───────────────────────────────────────────────────────

        /// <summary>
        /// Allocates a new inventory buffer with the specified capacity.
        /// </summary>
        /// <param name="itemTypeCount">
        /// The total number of distinct item types in the game. This determines
        /// the array size. All slots are initialized to zero (no items).
        /// </param>
        /// <param name="allocator">
        /// The memory allocator to use. Use <c>Allocator.Persistent</c> for
        /// machine inventories that live for the scene lifetime, or
        /// <c>Allocator.TempJob</c> for short-lived job buffers.
        /// </param>
        public MachineBuffer(int itemTypeCount, Allocator allocator)
        {
            // NativeArray is initialized to zero by default (all counts = 0).
            // ClearMemory=true (default) ensures no stale data from prior allocations.
            Inventory = new NativeArray<int>(itemTypeCount, allocator);
        }

        // ── CORE METHOD: HasRequiredInputs ────────────────────────────────────

        /// <summary>
        /// Checks whether this buffer currently contains enough of every item
        /// required by the given recipe inputs.
        /// </summary>
        /// <param name="recipeInputs">
        /// A reference to the <see cref="NativeArray{T}"/> of
        /// <see cref="RecipeComponent"/> entries representing the recipe's input
        /// requirements. Passed by <c>ref</c> to avoid copying the NativeArray
        /// header struct (which contains a pointer, length, and safety handle).
        /// </param>
        /// <returns>
        /// <c>true</c> if <c>Inventory[input.ItemID] &gt;= input.Quantity</c>
        /// for every input in the recipe; <c>false</c> if any single input
        /// requirement is not met (early-exit on first failure).
        /// </returns>
        /// <remarks>
        /// <para>
        /// <b>Complexity:</b> O(N) where N = number of input components in the
        /// recipe. In practice N is tiny (2–8 inputs), making this effectively O(1).
        /// Each Inventory[i] access is a direct array element fetch — no hashing,
        /// no linked-list traversal, no heap pointer chasing.
        /// </para>
        /// <para>
        /// <b>STRICT IMPLEMENTATION RULES (enforced below):</b>
        /// <list type="bullet">
        ///   <item>NO LINQ — no <c>.Any()</c>, <c>.All()</c>, or <c>.Where()</c>.
        ///         LINQ creates delegate closures and iterator allocations that
        ///         the Burst compiler cannot process.</item>
        ///   <item>NO <c>foreach</c> — the hidden <c>IEnumerator</c> allocation
        ///         defeats the purpose of using <c>NativeArray</c>.</item>
        ///   <item>Plain <c>for</c> loop ONLY — this is the pattern Burst
        ///         can auto-vectorize with SIMD (processing multiple comparisons
        ///         per CPU cycle on NEON/SSE4 hardware).</item>
        /// </list>
        /// </para>
        /// </remarks>
        public bool HasRequiredInputs(ref NativeArray<RecipeComponent> recipeInputs)
        {
            // Cache the length to avoid repeated property dereferences in the loop.
            // On NativeArray, .Length is a property backed by a field read — caching
            // it here signals intent to the JIT/Burst that it is loop-invariant.
            int inputCount = recipeInputs.Length;

            // ── PLAIN for LOOP — No LINQ, No foreach ──────────────────────────
            // Rule: We iterate with a standard integer-indexed for loop.
            // The Burst compiler can unroll and vectorize this pattern.
            // Each Inventory[recipeInputs[i].ItemID] is a direct memory read at
            // a computed offset — exactly one multiply-add and one array-bounds check
            // (elided by Burst in release builds with [BurstCompile(DisableSafetyChecks=true)]).
            for (int i = 0; i < inputCount; i++)
            {
                // Fetch the recipe requirement for this slot.
                // NativeArray[i] is a direct unmanaged memory read (no boxing, no alloc).
                RecipeComponent input = recipeInputs[i];

                // Direct O(1) inventory check: index into the flat array using ItemID.
                // If ANY input is insufficient, we early-exit immediately (fail-fast).
                // This avoids redundant checks when the first requirement isn't met.
                if (Inventory[input.ItemID] < input.Quantity)
                {
                    return false; // Early exit: this input requirement is not satisfied.
                }
            }

            // All input requirements were satisfied.
            return true;
        }

        // ── UTILITY METHOD: AddItem ───────────────────────────────────────────

        /// <summary>
        /// Deposits a quantity of an item into this buffer.
        /// </summary>
        /// <param name="itemID">The item's integer ID (direct array index).</param>
        /// <param name="amount">The number of units to add. Must be &gt; 0.</param>
        public void AddItem(int itemID, int amount)
        {
            // Direct array write: O(1), no allocations, cache-write-friendly.
            Inventory[itemID] += amount;
        }

        // ── UTILITY METHOD: RemoveItem ────────────────────────────────────────

        /// <summary>
        /// Withdraws a quantity of an item from this buffer.
        /// </summary>
        /// <param name="itemID">The item's integer ID (direct array index).</param>
        /// <param name="amount">
        /// The number of units to remove. Caller is responsible for ensuring
        /// sufficient stock exists (call <c>Inventory[itemID] &gt;= amount</c>
        /// check before calling this method to avoid underflow).
        /// </param>
        public void RemoveItem(int itemID, int amount)
        {
            // Direct array write: O(1), no allocations.
            // Note: No bounds-check on the amount here by design — the caller
            // (HasRequiredInputs) must have validated stock before extraction.
            Inventory[itemID] -= amount;
        }

        // ── LIFECYCLE METHOD: Dispose ─────────────────────────────────────────

        /// <summary>
        /// Releases the unmanaged memory held by <see cref="Inventory"/>.
        /// Must be called when this buffer is no longer needed (e.g., in the
        /// owning MonoBehaviour's <c>OnDestroy</c> method).
        /// </summary>
        /// <remarks>
        /// Failure to call <c>Dispose</c> will result in a native memory leak.
        /// Unity's Editor leak detection will flag this as an error in the Console.
        /// </remarks>
        public void Dispose()
        {
            // Guard: Only dispose if the NativeArray has been allocated.
            // Calling Dispose() on a default (unallocated) NativeArray throws.
            if (Inventory.IsCreated)
            {
                Inventory.Dispose();
            }
        }
    }
}
