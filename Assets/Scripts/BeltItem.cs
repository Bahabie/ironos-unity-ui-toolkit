// =============================================================================
// BeltItem.cs
// Namespace : IronLegacy.Logistics
// Package   : Iron Legacy: Industrial Rise
// Phase     : 2.4 — Core Conveyor Logistics (Dumb Data 1D Scalar Struct)
// =============================================================================
//
// DESIGN PHILOSOPHY — "Dumb Data" in a DOTS Pipeline
// ─────────────────────────────────────────────────────
// In a Data-Oriented Design (DOD) pipeline, runtime data structs must be
// as small and as flat as possible. This is NOT about premature micro-
// optimisation; it is an architectural guarantee that allows the Burst
// compiler and the CPU's hardware prefetcher to operate at theoretical
// peak throughput.
//
// This struct intentionally holds NO methods, NO properties, NO Unity
// objects, and NO heap-allocated references. It is a Plain-Old-Data (POD)
// record whose only job is to be read and written by Burst jobs.
// =============================================================================

using System.Runtime.InteropServices;
using Unity.Collections;           // NativeArray attribute support

namespace IronLegacy.Logistics
{
    // -------------------------------------------------------------------------
    // CACHE-LINE DENSITY — The Core Justification for 4 Bytes
    // -------------------------------------------------------------------------
    // Modern x86-64 and ARM64 CPUs (Apple Silicon M-series, AMD Zen 4, Intel
    // Raptor Lake) all share a common L1 data-cache line width of exactly
    // 64 bytes. When the Burst-compiled ConveyorAdvanceJob issues a sequential
    // read of a NativeArray<BeltItem>, the CPU's hardware prefetcher loads
    // data in 64-byte chunks. The number of BeltItem records that fit into a
    // single such chunk determines the "cache-line density":
    //
    //   struct size  |  items per 64-byte L1 line  |  cache-miss frequency
    //   ─────────────┼─────────────────────────────┼───────────────────────
    //     4 bytes    │            16                │       LOWEST  ✅
    //     8 bytes    │             8                │       moderate
    //    16 bytes    │             4                │       high
    //    32 bytes    │             2                │       severe
    //    64+ bytes   │            ≤1                │       WORST   ❌
    //
    // By constraining BeltItem to exactly 4 bytes we guarantee 16 items per
    // L1 cache line. A belt segment containing 1,024 items therefore requires
    // only 64 cache-line fetches instead of 1,024 random reads. At 100,000+
    // items factory-wide this difference is the boundary between 60 FPS and
    // a complete performance collapse.
    //
    // Additionally, AVX2 SIMD registers on x86-64 are 256 bits (32 bytes) wide.
    // With 4-byte items we pack 8 BeltItem records into a single AVX2 register
    // and process them in parallel with a single vectorized instruction.
    // On ARM Neon (128-bit / 16 bytes) we pack 4 items per SIMD lane.
    // Loop.ExpectVectorized() in ConveyorAdvanceJob enforces this guarantee at
    // compile time — a silent fallback to scalar code is not acceptable.
    // -------------------------------------------------------------------------

    /// <summary>
    /// Represents a single item travelling along a conveyor belt segment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Memory Layout</b>: This struct is pinned to exactly <b>4 bytes</b>
    /// via <see cref="StructLayoutAttribute"/> with
    /// <see cref="LayoutKind.Sequential"/> and <c>Pack = 1</c>. This is not a
    /// coincidence — it is a hard architectural requirement.
    /// </para>
    /// <para>
    /// <b>L1 Cache-Line Density</b>: A modern CPU cache line is 64 bytes. At
    /// 4 bytes per item, exactly <b>16 BeltItem records fit into one cache
    /// line</b>. When the Burst job iterates backwards through a
    /// <see cref="NativeArray{T}"/> of BeltItems, the hardware prefetcher loads
    /// 16 records per memory transaction instead of one, reducing total cache-
    /// miss pressure by up to 16x. This is the primary reason we can simulate
    /// 100,000+ belt items at 60 FPS without hardware-accelerated physics.
    /// </para>
    /// <para>
    /// <b>SIMD Width Alignment</b>: AVX2 registers (256-bit / 32 bytes) hold
    /// 8 BeltItems simultaneously. Neon registers (128-bit / 16 bytes) hold 4.
    /// <c>Loop.ExpectVectorized()</c> in
    /// <see cref="ConveyorAdvanceJob"/> validates this at compile time.
    /// </para>
    /// <para>
    /// <b>DOTS Compliance</b>: This struct is blittable, contains no managed
    /// references, and is safe to store inside a
    /// <see cref="NativeArray{T}"/> without boxing or GC pressure.
    /// </para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BeltItem
    {
        // ─────────────────────────────────────────────────────────────────────
        // FIELD 1 — ItemID (2 bytes / ushort)
        // ─────────────────────────────────────────────────────────────────────
        // Encodes which logical item type this record represents (e.g., Iron
        // Plate = 1, Copper Wire = 2, Circuit Board = 3 ...). Using ushort
        // gives us 65,535 distinct item type IDs — more than enough for any
        // factory game. Using a full int (4 bytes) would double the struct size
        // and halve cache-line density, an unacceptable trade-off.
        //
        // At runtime, ItemID is resolved against a static lookup table (SO-
        // backed NativeHashMap) in a separate query job, never inside the
        // ConveyorAdvanceJob hot loop. This is intentional: the advance job is
        // ONLY responsible for position arithmetic, nothing else.

        /// <summary>
        /// Logical item type identifier. Maps to a static item definition
        /// table loaded from <c>ItemRegistrySO</c>.
        /// Range: [0, 65535]. Value 0 is reserved as "Empty / No Item".
        /// </summary>
        public ushort ItemID;

        // ─────────────────────────────────────────────────────────────────────
        // FIELD 2 — DistanceAlongSegment (2 bytes / ushort)
        // ─────────────────────────────────────────────────────────────────────
        // The 1D scalar position of the item along its belt segment, expressed
        // in belt-space "distance units" (not world-space metres). A ushort
        // allows distances up to 65,535 units. Belt segments are never longer
        // than ~1,000 units in the current design, leaving ample headroom.
        //
        // WHY 1D SCALAR INSTEAD OF float3?
        // A float3 position would cost 12 bytes per item (three 4-byte floats),
        // tripling the struct size to 14 bytes and catastrophically reducing
        // cache-line density from 16 items/line to ~4 items/line. Even worse,
        // float3 positions would require 3D vector math inside the hot loop,
        // preventing AVX2 vectorisation and causing branch mispredictions.
        //
        // Instead, 3D world positions are reconstructed on-demand by the BRG
        // (Batch Renderer Group) render pass by sampling a pre-baked Spline LUT
        // using this scalar distance. The simulation and rendering concerns are
        // completely separated.

        /// <summary>
        /// 1D position of this item along its parent <see cref="BeltSegment"/>,
        /// expressed in abstract belt-distance units.
        /// Range: [0, TotalSegmentLength]. 0 = segment start (input end),
        /// TotalSegmentLength = segment end (output / delivery end).
        /// </summary>
        /// <remarks>
        /// This is a scalar, <b>not</b> a 3D world-space position. The actual
        /// world position is computed by the BRG rendering pass by sampling
        /// <c>BeltSegment.SplineLUTIndex</c>. Keeping this as a 1D scalar
        /// prevents cache fragmentation and enables full AVX2 auto-vectorization
        /// in <see cref="ConveyorAdvanceJob"/>.
        /// </remarks>
        public ushort DistanceAlongSegment;
    }
}
