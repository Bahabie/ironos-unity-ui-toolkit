// ============================================================================
// FILE: IItemReceiver.cs
// NAMESPACE: IronLegacy.Logistics
// PURPOSE: Defines the contract for any machine or container that can ACCEPT
//          items from an external logistics system (e.g., conveyor belts,
//          robotic arms, player drop actions).
//
// ─── CRITICAL ARCHITECTURAL NOTE: GC BOXING & IL DEVIRTUALIZATION ────────────
//
// The .NET CLR and Mono runtimes perform GC BOXING whenever a VALUE TYPE (struct)
// is assigned to a reference-typed slot such as an interface variable:
//
//   IItemReceiver receiver = myBufferStruct; // ← BOXING: heap allocation occurs!
//
// In a game running at 60 FPS with 20 Hz simulation ticks and potentially
// thousands of machines, even a single boxing allocation per tick per machine
// would generate megabytes of garbage per second, triggering the Garbage
// Collector mid-frame and causing catastrophic frame-time spikes (hitches).
//
// THE SOLUTION — IL CONSTRAINED CALL (devirtualization):
// When a generic method uses a constraint of the form:
//
//   public void Transfer<T>(ref T receiver) where T : struct, IItemReceiver
//
// The JIT compiler emits a `constrained.` IL prefix opcode before the
// interface call. This tells the CLR that T is a concrete struct type
// resolved at JIT time, allowing it to:
//   1. Call the method DIRECTLY on the struct (static dispatch).
//   2. Avoid allocating any heap memory whatsoever (zero allocation).
//   3. Enable further inlining and Burst compilation opportunities.
//
// RULE: Any method that consumes IItemReceiver MUST use generic constraints.
//       Never store IItemReceiver in a plain variable or field.
// ─────────────────────────────────────────────────────────────────────────────
// ============================================================================

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Defines the contract for any entity that can receive items from the
    /// logistics network (e.g., a machine's input buffer, a storage chest).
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
    /// Any method in the codebase that calls <see cref="CanAcceptItem"/> or
    /// <see cref="ReceiveItem"/> on a generic parameter <b>MUST</b> declare
    /// that parameter with a <c>struct</c> and <c>IItemReceiver</c> constraint:
    /// </para>
    /// <code>
    /// // ✅ CORRECT — Zero allocation. The JIT emits a `constrained.` opcode,
    /// //             bypassing the virtual dispatch table entirely.
    /// public void PushItemTo&lt;T&gt;(ref T receiver, int itemID, int amount)
    ///     where T : struct, IItemReceiver
    /// {
    ///     if (receiver.CanAcceptItem(itemID, amount))
    ///         receiver.ReceiveItem(itemID, amount);
    /// }
    ///
    /// // ❌ WRONG — Causes GC boxing! The struct is copied to the heap.
    /// //           This will create garbage and may stall the Burst compiler.
    /// public void PushItemTo(IItemReceiver receiver, int itemID, int amount)
    /// {
    ///     if (receiver.CanAcceptItem(itemID, amount))  // Boxed call!
    ///         receiver.ReceiveItem(itemID, amount);    // Boxed call!
    /// }
    /// </code>
    /// <para>
    /// Also note: use <c>ref T receiver</c> to pass the struct by reference
    /// and avoid defensive copying by the compiler.
    /// </para>
    /// </remarks>
    public interface IItemReceiver
    {
        /// <summary>
        /// Queries whether this receiver currently has enough capacity to
        /// accept a specific quantity of a given item.
        /// </summary>
        /// <param name="itemID">
        /// The integer identifier of the item. This is a pre-hashed value
        /// (via <c>Animator.StringToHash</c>) to avoid string allocations
        /// and enable O(1) flat-array indexing in <c>MachineBuffer</c>.
        /// </param>
        /// <param name="amount">The quantity to check capacity for.</param>
        /// <returns>
        /// <c>true</c> if the receiver can accept <paramref name="amount"/>
        /// units of <paramref name="itemID"/>; <c>false</c> otherwise.
        /// </returns>
        /// <remarks>
        /// This method is a pure read-only query. It must NOT mutate state.
        /// Implementing it as a side-effect-free check enables safe parallel
        /// reads from Burst-compiled jobs.
        /// </remarks>
        bool CanAcceptItem(int itemID, int amount);

        /// <summary>
        /// Transfers the specified amount of an item INTO this receiver's
        /// internal buffer. This method is the write counterpart to
        /// <see cref="CanAcceptItem"/> and MUST only be called after a
        /// successful capacity check.
        /// </summary>
        /// <param name="itemID">
        /// The integer identifier of the item (pre-hashed, O(1) indexable).
        /// </param>
        /// <param name="amount">The quantity to deposit.</param>
        /// <remarks>
        /// <b>Caller's responsibility:</b> Always call <see cref="CanAcceptItem"/>
        /// before calling this method. Calling <c>ReceiveItem</c> without a
        /// prior capacity check may result in buffer overflow and undefined
        /// simulation state.
        /// </remarks>
        void ReceiveItem(int itemID, int amount);
    }
}
