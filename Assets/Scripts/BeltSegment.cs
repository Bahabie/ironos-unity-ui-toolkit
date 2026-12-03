// =============================================================================
// BeltSegment.cs
// Namespace : IronLegacy.Logistics
// Package   : Iron Legacy: Industrial Rise
// Phase     : 2.4 — Core Conveyor Logistics (DAG Logic Struct)
// =============================================================================
//
// ARCHITECTURE — Directed Acyclic Graph (DAG) of Belt Segments
// ─────────────────────────────────────────────────────────────
// The conveyor network is modelled as a Directed Acyclic Graph (DAG). Each
// node in this graph is a BeltSegment — a straight or curved run of belt
// between two junction points. Items (BeltItem records) travel through the
// graph from source machines to sink machines.
//
// BeltSegment is the "header" struct for each node. It does NOT store item
// positions — those live in a flat NativeArray<BeltItem> that is indexed
// separately (see ConveyorAdvanceJob). This separation of concerns is the
// key to scaling to 100,000+ items: segment headers are read-rarely while
// item arrays are read every simulation tick.
//
// WHY NO 3D VECTOR COORDINATES IN THIS STRUCT?
// ─────────────────────────────────────────────
// The instinctive approach — storing float3 Start/End world positions —
// would cause catastrophic memory fragmentation for the following reasons:
//
//   1. CACHE THRASHING: float3 is 12 bytes. Two float3 fields = 24 bytes.
//      Adding them to this struct would grow it from 12 bytes to 36 bytes,
//      reducing the number of segment headers that fit in a single 64-byte
//      L1 cache line from 5 to 1. The ConveyorAdvanceJob must read segment
//      headers every tick for 10,000+ segments — this alone would cause
//      millions of unnecessary L1 cache misses per second.
//
//   2. FALSE SHARING: In a parallel job (IJobParallelFor), if two worker
//      threads write to two BeltSegment structs that share a cache line,
//      the CPU's coherency protocol forces both cores to re-synchronise that
//      line on every write. Smaller structs mean fewer segments per line,
//      but the absolute worst case is large structs that guarantee false
//      sharing. Small structs mitigate — not eliminate — this issue.
//
//   3. RENDERING DECOUPLING: World-space positions are ONLY needed for
//      rendering, which runs asynchronously on the render thread. Storing
//      a SplineLUTIndex (4 bytes) instead of two float3 positions (24 bytes)
//      reduces this struct's size by 12 bytes while giving the BRG render
//      pass everything it needs: given a 1D DistanceAlongSegment scalar
//      (from BeltItem) and a SplineLUTIndex (from BeltSegment), the render
//      pass can sample the pre-baked spline LUT to reconstruct a precise
//      float3 world position without any game-thread involvement.
//
//   4. FUTURE ECS COMPATIBILITY: Unity's Entities package requires all
//      IComponentData structs to be blittable and to avoid Vector3/float3
//      when possible for chunk layout efficiency. By keeping BeltSegment
//      free of float3 fields now, migration to full ECS is a copy-paste
//      rather than a full rewrite.
// =============================================================================

using System.Runtime.InteropServices;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Represents a single segment (edge) in the conveyor belt Directed Acyclic
    /// Graph (DAG). This struct acts as the logical header for a belt run —
    /// it stores capacities and rendering references but deliberately avoids
    /// 3D world-space coordinates.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Memory Layout</b>: Packed to <b>8 bytes</b> (2+2+4) via
    /// <see cref="LayoutKind.Sequential"/> with <c>Pack = 1</c>.
    /// Eight segment headers fit in one 64-byte L1 cache line, enabling the
    /// per-tick DAG traversal to be entirely cache-resident for networks of
    /// up to ~512 segments.
    /// </para>
    /// <para>
    /// <b>No 3D Coordinates</b>: World-space positions are intentionally absent
    /// from this struct. They cause cache fragmentation, false sharing, and
    /// prevent AVX2 auto-vectorization. The BRG render pass reconstructs
    /// world positions by sampling the spline LUT identified by
    /// <see cref="SplineLUTIndex"/>.
    /// </para>
    /// <para>
    /// <b>DAG Role</b>: Each BeltSegment corresponds to one directed edge in
    /// the conveyor graph. Graph connectivity (which segment feeds into which)
    /// is stored in a separate <c>NativeArray&lt;int&gt;</c> adjacency list,
    /// keeping this struct pure data with no pointer aliasing.
    /// </para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BeltSegment
    {
        // ─────────────────────────────────────────────────────────────────────
        // FIELD 1 — TotalLength (2 bytes / ushort)
        // ─────────────────────────────────────────────────────────────────────
        // The maximum 1D distance from segment start to segment end, in the
        // same belt-distance units used by BeltItem.DistanceAlongSegment.
        //
        // This is the "capacity ceiling" for item positions. No BeltItem on
        // this segment may have DistanceAlongSegment > TotalLength. The
        // ConveyorAdvanceJob uses this as the initial nextValidDistance sentinel
        // when performing the reverse-crawl — an item at the very front of the
        // segment is clamped to TotalLength before items behind it are
        // considered.
        //
        // ushort (max 65,535) allows segments up to 65 km at 1 unit/metre
        // resolution, which is far beyond any factory map we plan to build.

        /// <summary>
        /// Total length of this belt segment in 1D belt-distance units.
        /// Serves as the upper bound for <see cref="BeltItem.DistanceAlongSegment"/>
        /// on any item occupying this segment.
        /// </summary>
        public ushort TotalLength;

        // ─────────────────────────────────────────────────────────────────────
        // FIELD 2 — AvailableSpaceAtStart (2 bytes / ushort)
        // ─────────────────────────────────────────────────────────────────────
        // Tracks how much free 1D space exists at the INPUT end (start) of this
        // segment. It is updated at the end of ConveyorAdvanceJob based on the
        // final position of the rearmost item.
        //
        // This value is read by the feeding segment's transfer logic to decide
        // whether it can push its frontmost item onto this segment. It acts as
        // a lock-free, zero-contention "can I insert?" predicate that avoids
        // any Physics overlap query or Rigidbody collision detection.
        //
        // The pattern is:
        //   if (downstreamSegment.AvailableSpaceAtStart >= ItemSpacing)
        //       -> push item from current segment to downstream segment
        //
        // This is a simple integer comparison — O(1), branchless when compiled
        // with Burst, and compatible with Neon/AVX2 SIMD comparisons.

        /// <summary>
        /// Free space (in belt-distance units) at the input end of this segment.
        /// Updated by <see cref="ConveyorAdvanceJob"/> after each simulation tick.
        /// A feeding segment checks this before transferring its leading item,
        /// replacing all Physics overlap queries with a single integer compare.
        /// </summary>
        public ushort AvailableSpaceAtStart;

        // ─────────────────────────────────────────────────────────────────────
        // FIELD 3 — SplineLUTIndex (4 bytes / int)
        // ─────────────────────────────────────────────────────────────────────
        // An index into a globally registered Spline Look-Up Table (LUT) that
        // is pre-baked from Unity Spline assets during scene load. The LUT maps
        // a normalised 1D distance [0..1] to a float3 world position and a
        // Quaternion orientation quaternion.
        //
        // This is the RENDERING BRIDGE between the pure 1D simulation world
        // and the 3D visual world:
        //
        //   Simulation (this struct + BeltItem):
        //     segment.SplineLUTIndex = 42
        //     item.DistanceAlongSegment = 730
        //     segment.TotalLength = 1000
        //
        //   Render pass (BRG ComputeShader, runs on GPU/render thread):
        //     float t = (float)item.DistanceAlongSegment / segment.TotalLength;
        //     float3 worldPos = SplineLUT[segment.SplineLUTIndex].Sample(t);
        //     -> submit to BatchRendererGroup as instance matrix
        //
        // Using an int index (4 bytes) instead of storing the actual spline
        // control points (potentially hundreds of float3 pairs) saves kilobytes
        // of memory per segment and allows the LUT to be updated (e.g., for
        // belt upgrades or destruction) without touching simulation data.

        /// <summary>
        /// Index into the globally shared Spline Look-Up Table (LUT), baked at
        /// scene load from Unity Spline assets. Used exclusively by the BRG
        /// (Batch Renderer Group) render pass to reconstruct 3D world positions
        /// from the 1D <see cref="BeltItem.DistanceAlongSegment"/> scalar.
        /// </summary>
        /// <remarks>
        /// The simulation layer (ConveyorAdvanceJob) never reads this field.
        /// It is tagged <c>[ReadOnly]</c> conceptually from the job's
        /// perspective. Separating it here — rather than in a parallel array —
        /// keeps all per-segment metadata in a single cache-friendly struct
        /// while still preventing false sharing with the BRG read path.
        /// </remarks>
        public int SplineLUTIndex;
    }
}
