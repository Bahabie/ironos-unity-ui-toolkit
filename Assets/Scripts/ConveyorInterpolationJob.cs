// =============================================================================
// ConveyorInterpolationJob.cs
// Iron Legacy: Industrial Rise
// Phase 2.1 — Burst-Compiled Conveyor Visual Interpolation Job
// =============================================================================
//
// PURPOSE
// -------
// This IJobParallelFor calculates the VISUAL position of every conveyor item
// for the CURRENT RENDER FRAME by linearly interpolating between two
// simulation snapshots:
//
//   P_visual = P_prev + (P_cur - P_prev) * Alpha
//
// where Alpha ∈ [0, 1) represents "how far into the current simulation step
// we are at this render frame".
//
// WHY A JOB INSTEAD OF A MonoBehaviour UPDATE?
// ---------------------------------------------
//  • Burst compiles this to native machine code with SIMD vectorisation
//    (SSE4.2 on x64, NEON on ARM/Apple Silicon). Each Execute() call processes
//    one item, but the scheduler batches them across CPU cores automatically.
//  • The job runs on worker threads, overlapping with Unity's render thread
//    preparation — effectively FREE in terms of frame time.
//  • No GC allocations whatsoever: all data lives in NativeArrays (unmanaged).
//
// BURST COMPILATION FLAGS
// -----------------------
//  CompileSynchronously = true  — Force ahead-of-time compilation in the Editor
//                                 so we catch errors immediately instead of at
//                                 runtime. In a shipping build, Burst always
//                                 compiles AOT.
//  FloatMode = FloatMode.Fast   — Allow Burst to reassociate FP operations and
//                                 use fused multiply-add (FMA) instructions.
//                                 Acceptable here: we don't need strict IEEE 754
//                                 ordering for visual interpolation.
//  FloatPrecision = FloatPrecision.Standard — Use IEEE 754 single precision
//                                 (not reduced-precision "half" mode). We need
//                                 reliable sub-pixel accuracy for the matrix.
//
// MEMORY ALIASING GUARANTEES ([NoAlias])
// ----------------------------------------
// The C# compiler cannot prove to Burst that two NativeArray parameters do not
// overlap in memory (they could, in theory, point to the same allocation).
// [NoAlias] is our explicit promise to Burst that these arrays are DISJOINT.
// With this guarantee, Burst can:
//   a) Auto-vectorise: load multiple floats at once (128/256-bit SIMD registers)
//      without inserting runtime alias checks after every vector load.
//   b) Reorder loads/stores freely across loop iterations.
// Violating [NoAlias] (passing aliased arrays) is undefined behaviour — only
// annotate with [NoAlias] when you are certain the arrays cannot overlap.
//
// float3x4 — BRG MATRIX FORMAT
// -----------------------------
// Unity's BatchRendererGroup (BRG) expects object-to-world matrices in a
// 48-byte, column-major, 3-row × 4-column layout:
//
//   | c0.x  c1.x  c2.x  c3.x |   (row 0 — X components)
//   | c0.y  c1.y  c2.y  c3.y |   (row 1 — Y components)
//   | c0.z  c1.z  c2.z  c3.z |   (row 2 — Z components)
//   (bottom row [0,0,0,1] is implicit — not stored)
//
// We generate a full float4x4 via math.float4x4.TRS(), then manually
// extract the top 3 rows into a float3x4. This saves 16 bytes × N items
// of PCIe bandwidth per frame vs. uploading full 4x4 matrices.
//
// =============================================================================

using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace IronLegacy.Simulation
{
    /// <summary>
    /// Burst-compiled parallel job that lerps conveyor item distances between
    /// two simulation snapshots and outputs BRG-format float3x4 world matrices.
    /// </summary>
    [BurstCompile(
        CompileSynchronously = true,
        FloatMode            = FloatMode.Fast,
        FloatPrecision       = FloatPrecision.Standard)]
    public struct ConveyorInterpolationJob : IJobParallelFor
    {
        // =====================================================================
        // INPUT ARRAYS (READ-ONLY, NO ALIAS)
        // =====================================================================

        // [ReadOnly]  — Burst will not emit store-to-load forwarding barriers;
        //               multiple worker threads may read simultaneously.
        // [NoAlias]   — Guarantees these arrays do not overlap _currentDistances
        //               or _brgMatrices in memory → enables SIMD vectorisation.

        /// <summary>
        /// Per-item distances as of the PREVIOUS simulation tick.
        /// This is the interpolation START point (alpha = 0).
        /// </summary>
        [ReadOnly, NoAlias]
        public NativeArray<float> PreviousDistances;

        /// <summary>
        /// Per-item distances as of the MOST RECENT simulation tick.
        /// This is the interpolation END point (alpha = 1).
        /// </summary>
        [ReadOnly, NoAlias]
        public NativeArray<float> CurrentDistances;

        // =====================================================================
        // OUTPUT ARRAY (WRITE-ONLY, NO ALIAS)
        // =====================================================================

        // [WriteOnly] — Burst can skip loading before storing (no read-modify-
        //               write cycle); the array is treated as write-only memory.
        //               This allows stronger dead-code elimination and fewer
        //               cache-line invalidations.

        /// <summary>
        /// Per-item column-major 3×4 world matrices for upload to
        /// the BatchRendererGroup GPU buffer.
        /// Written by this job; read by the GPU via GraphicsBuffer.
        /// </summary>
        [WriteOnly, NoAlias]
        public NativeArray<float3x4> BrgMatrices;

        // =====================================================================
        // PARAMETERS
        // =====================================================================

        /// <summary>
        /// Interpolation factor in [0, 1). 0 = fully previous tick;
        /// 1 = fully current tick. Calculated as:
        ///   alpha = (float)(accumulator / TickRate)
        /// in SimulationManager.Update().
        /// </summary>
        public float Alpha;

        // =====================================================================
        // EXECUTE — CALLED ONCE PER ITEM ON A WORKER THREAD
        // =====================================================================

        /// <summary>
        /// Interpolates a single item's visual position and builds its BRG matrix.
        /// </summary>
        /// <param name="index">Item index within the NativeArrays.</param>
        public void Execute(int index)
        {
            // -----------------------------------------------------------------
            // 1. LERP — Visual Distance Along Belt
            //
            //    We use the explicit formula:
            //      P_visual = P_prev + (P_cur - P_prev) * Alpha
            //    instead of math.lerp() for clarity. math.lerp() is identical
            //    in implementation; use whichever your team prefers.
            //
            //    Note: math.lerp clamps Alpha to [0,1] by default in Burst;
            //    since SimulationManager already guarantees Alpha ∈ [0,1), the
            //    clamp is a no-op but does not harm performance.
            // -----------------------------------------------------------------
            float pPrev   = PreviousDistances[index];
            float pCur    = CurrentDistances[index];
            float pVisual = pPrev + (pCur - pPrev) * Alpha;

            // -----------------------------------------------------------------
            // 2. CONVERT 1D DISTANCE → 3D POSITION
            //
            //    Assumption (Phase 2.1): Items move along the WORLD X-AXIS.
            //    Later phases will replace this with spline sampling once the
            //    belt path system is implemented.
            // -----------------------------------------------------------------
            float3 position = new float3(pVisual, 0f, 0f);

            // -----------------------------------------------------------------
            // 3. BUILD TRS MATRIX (FLOAT4X4)
            //
            //    math.float4x4.TRS(translation, rotation, scale):
            //      • translation — visual position computed above
            //      • rotation    — quaternion.identity (no rotation for items
            //                      on a straight belt; spline tangent will be
            //                      used in future phases)
            //      • scale       — uniform 1,1,1
            //
            //    Result is a standard column-major 4×4 homogeneous matrix.
            //    We use Unity.Mathematics types throughout — NO Vector3 or
            //    Matrix4x4 (those are managed types that Burst cannot optimise
            //    as aggressively and do not auto-vectorise cleanly on ARM NEON).
            // -----------------------------------------------------------------
            float4x4 trs = float4x4.TRS(
                position,
                quaternion.identity,
                new float3(1f, 1f, 1f)
            );

            // -----------------------------------------------------------------
            // 4. PACK INTO float3x4 (BRG COLUMN-MAJOR FORMAT)
            //
            //    BRG expects:  [c0.xyz | c1.xyz | c2.xyz | c3.xyz]
            //    (each column contributes its x, y, z components; w is dropped)
            //
            //    float3x4 in Unity.Mathematics is laid out as 4 column vectors
            //    of type float3. We manually extract each column from the full
            //    float4x4 and discard the w component (bottom row).
            //
            //    Memory layout of the packed matrix (48 bytes):
            //      Bytes  0-11: c0 (float3) — right vector X
            //      Bytes 12-23: c1 (float3) — up vector Y
            //      Bytes 24-35: c2 (float3) — forward vector Z
            //      Bytes 36-47: c3 (float3) — position / translation
            //
            //    This matches the GPU ByteAddressBuffer layout that BRG's
            //    shader-side helpers (unity_ObjectToWorld) expect.
            // -----------------------------------------------------------------
            BrgMatrices[index] = new float3x4(
                trs.c0.xyz,   // column 0: local X-axis (right)
                trs.c1.xyz,   // column 1: local Y-axis (up)
                trs.c2.xyz,   // column 2: local Z-axis (forward)
                trs.c3.xyz    // column 3: translation (position)
            );
        }
    }
}
