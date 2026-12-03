// =============================================================================
// MachineState.cs
// Iron Legacy: Industrial Rise
// Phase 2.3 — Deterministic FSM and Event-Driven Visuals
// =============================================================================
//
// PURPOSE:
//   Defines every possible logical state a factory machine can occupy inside
//   the deterministic simulation. This enum is the "language" of the FSM —
//   every state transition in BaseMachineCore is expressed in terms of these
//   values.
//
// WHY : byte INSTEAD OF THE DEFAULT int?
//
//   By default, a C# enum's underlying type is System.Int32 (4 bytes).
//   In a factory game with potentially thousands of machine instances, we care
//   deeply about the memory footprint of each machine's struct/class layout.
//
//   DOTS DATA LAYOUT ANALYSIS:
//     - An int-backed enum occupies 4 bytes in a struct.
//     - A byte-backed enum occupies 1 byte in a struct.
//     - If we later migrate BaseMachineCore's state into a NativeArray<MachineState>
//       for Burst processing, byte packing means 4x more states fit per CPU
//       cache line (64 bytes → 64 states vs. 16 states with int).
//
//   CACHE-LINE ARITHMETIC (64-byte cache line):
//     int  MachineState: 16 states per cache line load.
//     byte MachineState: 64 states per cache line load.
//
//   This 4x improvement in data density directly reduces L1/L2 cache miss
//   rates when the SimulationManager iterates through all registered machines,
//   leading to measurable throughput gains at scale (1000+ machines).
//
// WHY ONLY 3 STATES?
//   Keeping the FSM minimal is a deliberate DOTS-philosophy design decision.
//   Each additional state adds branches to every Tick() switch statement, which:
//     1. Increases instruction cache (I-cache) pressure.
//     2. May inhibit the branch predictor (modern CPUs predict 2-way branches
//        very well; more branches = more mispredictions = pipeline stalls).
//   The three states below cover 100% of a machine's lifecycle without
//   requiring any additional branching complexity.
//
// =============================================================================

namespace IronLegacy.Simulation
{
    /// <summary>
    /// Represents the complete set of logical states for a factory machine in
    /// the deterministic simulation. Declared as <c>byte</c> for a 4x reduction
    /// in memory footprint compared to the default <c>int</c> backing type,
    /// maximizing CPU cache utilization when iterating large machine arrays.
    /// </summary>
    public enum MachineState : byte
    {
        // ── STATE 0: Idle ─────────────────────────────────────────────────────
        //
        // The machine is waiting for valid inputs to be available.
        // This is the default state (value = 0) for all machines, which aligns
        // with C#'s default(MachineState) and NativeArray zero-initialization.
        //
        // TRANSITION TRIGGER: Input buffer satisfies all recipe requirements.
        // NEXT STATE: Working
        //
        /// <summary>
        /// The machine has no active job. It is monitoring its input buffer
        /// each tick, waiting for all recipe input requirements to be fulfilled.
        /// This is the zero-initialized default state.
        /// </summary>
        Idle = 0,

        // ── STATE 1: Working ──────────────────────────────────────────────────
        //
        // The machine has consumed its inputs and is counting down integer ticks
        // to completion. No float arithmetic — only a decrement of an int counter.
        //
        // WHY INTEGER TICKS INSTEAD OF A FLOAT TIMER?
        //   If we stored elapsed time as a float and compared:
        //     elapsedSeconds += tickDelta;
        //     if (elapsedSeconds >= recipe.ProcessingTimeSeconds) { ... }
        //   Then accumulated floating-point rounding errors (catastrophic
        //   cancellation) would cause machines to complete at fractionally
        //   different ticks on different hardware or with different compiler
        //   optimizations — breaking determinism for replay and networking.
        //
        //   Integer decrement (_currentProcessingTicks--) is EXACT. Two machines
        //   given the same recipe will ALWAYS complete on the identical tick,
        //   regardless of platform, CPU, or floating-point mode.
        //
        // TRANSITION TRIGGER: _currentProcessingTicks reaches 0.
        // NEXT STATE: Blocked (if output is full) or Idle (if output accepted).
        //
        /// <summary>
        /// The machine has consumed its inputs and is actively processing.
        /// Each simulation tick decrements an integer counter (no float math).
        /// When the counter reaches zero, output is attempted.
        /// </summary>
        Working = 1,

        // ── STATE 2: Blocked ──────────────────────────────────────────────────
        //
        // Processing is complete, but the output buffer is full and cannot
        // accept the finished product. The machine waits without consuming
        // further inputs (deadlock prevention: we never silently discard output).
        //
        // This state is critical for backpressure propagation in factory chains:
        // a blocked machine signals to upstream conveyors that flow must stop.
        //
        // TRANSITION TRIGGER: Output buffer accepts the completed item.
        // NEXT STATE: Idle
        //
        /// <summary>
        /// The machine has finished processing, but its output buffer is at
        /// capacity. It holds the completed item in-memory and retries pushing
        /// to the output buffer every tick until space is available.
        /// This implements factory backpressure — no items are ever silently lost.
        /// </summary>
        Blocked = 2,
    }
}
