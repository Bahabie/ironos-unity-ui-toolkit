// ============================================================================
// FILE: IItemProvider.cs
// NAMESPACE: IronLegacy.Logistics
// PURPOSE: Defines the contract for any machine or container that can SUPPLY
//          items to the logistics network (e.g., a machine's output buffer,
//          a resource node, a storage chest acting as a source).
//
// ─── CRITICAL ARCHITECTURAL NOTE: GC BOXING & IL DEVIRTUALIZATION ────────────
//
// This interface shares the same zero-allocation constraints as IItemReceiver.
// See IItemReceiver.cs for the full technical explanation of GC boxing and
// the IL `constrained.` devirtualization mechanism.
//
// SUMMARY OF THE RULE:
//   Any method that READS from an IItemProvider MUST use generic constraints:
//
//   ✅ CORRECT (zero-alloc, direct dispatch):
//   public void PullItemFrom<T>(ref T provider, int itemID, int amount)
//       where T : struct, IItemProvider { ... }
//
//   ❌ WRONG (boxes the struct, causes GC pressure):
//   public void PullItemFrom(IItemProvider provider, int itemID, int amount) { ... }
//
// ─────────────────────────────────────────────────────────────────────────────
// ============================================================================

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Defines the contract for any entity that can supply items to the
    /// logistics network (e.g., a machine's output buffer, a resource extractor).
    /// </summary>
    ///
    /// <remarks>
    /// <para>
    /// <b>⚠️ ZERO-ALLOCATION CONTRACT — READ BEFORE IMPLEMENTING ⚠️</b>
    /// </para>
    /// <para>
    /// Implementors of this interface <b>MUST be structs</b>, not classes.
    /// This is because the entire logistics pipeline is designed to be
    /// allocation-free and Burst-compiler compatible.
    /// </para>
    /// <para>
    /// Any method in the codebase that calls <see cref="HasItem"/> or
    /// <see cref="ExtractItem"/> on a generic parameter <b>MUST</b> declare
    /// that parameter with a <c>struct</c> and <c>IItemProvider</c> constraint:
    /// </para>
    /// <code>
    /// // ✅ CORRECT — Zero allocation. The JIT emits a `constrained.` opcode.
    /// //             The struct's concrete method is called via static dispatch.
    /// public void PullItemFrom&lt;T&gt;(ref T provider, int itemID, int amount)
    ///     where T : struct, IItemProvider
    /// {
    ///     if (provider.HasItem(itemID, amount))
    ///         provider.ExtractItem(itemID, amount);
    /// }
    ///
    /// // ❌ WRONG — GC boxing occurs. Struct is copied to heap. Avoid entirely.
    /// public void PullItemFrom(IItemProvider provider, int itemID, int amount)
    /// {
    ///     if (provider.HasItem(itemID, amount))    // Boxed virtual call!
    ///         provider.ExtractItem(itemID, amount); // Boxed virtual call!
    /// }
    /// </code>
    /// <para>
    /// Additionally, always pass the struct via <c>ref T provider</c> to prevent
    /// the compiler from creating defensive copies of the value type on the stack,
    /// which would silently discard any mutations made inside the method.
    /// </para>
    /// </remarks>
    public interface IItemProvider
    {
        /// <summary>
        /// Queries whether this provider currently holds at least a specified
        /// quantity of a given item, ready to be extracted.
        /// </summary>
        /// <param name="itemID">
        /// The integer identifier of the item. This is a pre-hashed value
        /// (via <c>Animator.StringToHash</c>) to avoid string allocations
        /// and enable O(1) flat-array indexing in <c>MachineBuffer</c>.
        /// </param>
        /// <param name="amount">The minimum quantity to check for.</param>
        /// <returns>
        /// <c>true</c> if the provider has at least <paramref name="amount"/>
        /// units of <paramref name="itemID"/> available; <c>false</c> otherwise.
        /// </returns>
        /// <remarks>
        /// This is a pure read-only query. It must NOT mutate state.
        /// Safe for concurrent reads in parallel Burst jobs when combined
        /// with <c>[ReadOnly]</c> NativeArray attributes.
        /// </remarks>
        bool HasItem(int itemID, int amount);

        /// <summary>
        /// Removes the specified amount of an item FROM this provider's
        /// internal buffer, making it available for downstream consumers.
        /// This is the write counterpart to <see cref="HasItem"/> and MUST
        /// only be called after a successful availability check.
        /// </summary>
        /// <param name="itemID">
        /// The integer identifier of the item (pre-hashed, O(1) indexable).
        /// </param>
        /// <param name="amount">The quantity to remove.</param>
        /// <remarks>
        /// <b>Caller's responsibility:</b> Always call <see cref="HasItem"/>
        /// before calling this method. Calling <c>ExtractItem</c> without a
        /// prior check may result in negative inventory counts and undefined
        /// simulation state (potentially causing underflow on unsigned types
        /// in future DOTS-native implementations).
        /// </remarks>
        void ExtractItem(int itemID, int amount);
    }
}
