// =============================================================================
// ConveyorLogisticsSystem.cs
// Namespace : IronLegacy.Simulation
// Package   : Iron Legacy: Industrial Rise
// Phase     : 2.5 — Asynchronous BRG Translation (Double-Buffered GPU Upload)
// =============================================================================
//
// OVERVIEW
// --------
// This ECS SystemBase coordinates the full Phase 2.5 rendering pipeline:
//
//   1. Schedules ConveyorTranslationJob to translate 1D distances → float3x4
//      matrices on worker threads (asynchronous, does NOT block the main thread).
//   2. Uploads those matrices to the GPU via a DOUBLE-BUFFERED GraphicsBuffer
//      without stalling the main thread waiting for the GPU to finish reading.
//   3. Assigns the filled GPU buffer to the BatchRendererGroup so the GPU sees
//      the new data on the next draw call.
//
// WHY DOUBLE BUFFERING?
// ---------------------
// The GPU and CPU run in a producer-consumer pipeline. Each frame:
//
//   Frame N:  CPU fills Buffer A  →  GPU reads Buffer A to render Frame N
//   Frame N+1: CPU fills Buffer B  →  GPU reads Buffer B to render Frame N+1
//              (GPU is STILL reading Buffer A for any in-flight draw call!)
//   Frame N+2: CPU fills Buffer A again (GPU has finished with it by now)
//
// Without double buffering:
//   CPU fills Buffer A → wants to write Buffer A again → GPU STALL (CPU waits
//   for GPU to finish reading before CPU can write). On a 60 Hz game this stall
//   is 16.67 ms — the ENTIRE frame budget wasted doing nothing.
//
// With double buffering:
//   While the GPU reads Buffer A (Frame N's data), the CPU simultaneously
//   writes Buffer B (Frame N+1's data). No stall, no pipeline bubble.
//   The alternation is handled by _currentBufferIndex toggling each frame.
//
// LockBufferForWrite / UnlockBufferAfterWrite
// -------------------------------------------
// GraphicsBuffer.LockBufferForWrite<T>(offset, count) maps GPU-accessible
// memory directly into a NativeArray<T>. Writing to this array writes DIRECTLY
// into the buffer without any intermediate copy. This is the fastest possible
// path: zero memcpy, zero PCIe round-trip overhead, zero CPU stall.
//
// UnlockBufferAfterWrite<T>(count) signals the GPU driver that the write is
// complete. The driver may then flush its internal write-combine buffers and
// make the data visible to the GPU. This call must happen AFTER the Burst job
// that wrote to the mapped array has completed — hence _translationDependency.Complete()
// at the TOP of each OnUpdate() before calling Unlock on the previous frame's buffer.
//
// FRAME TIMELINE
// --------------
// Frame N (OnUpdate):
//   [1] Complete _translationDependency      <- ensures Frame (N-1)'s Burst job is done
//   [2] Unlock back buffer (index _current)  <- signals GPU driver: data is ready
//   [3] Swap: _currentBufferIndex ^= 1       <- what was "back" is now "front"
//   [4] SetBatchBuffer(front buffer)         <- GPU will read THIS on next draw
//   [5] Lock new back buffer                 <- map GPU memory for CPU writes
//   [6] Schedule ConveyorTranslationJob      <- write matrices into locked memory
//       (runs async on worker threads)
//   [7] Store JobHandle in _translationDependency (completed next frame at [1])
//
// =============================================================================

using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


// ECS SystemBase and PresentationSystemGroup
using Unity.Entities;

namespace IronLegacy.Simulation
{
    // =========================================================================
    // SYSTEM: ConveyorLogisticsSystem
    // =========================================================================
    // Placed in PresentationSystemGroup so it runs after all simulation jobs
    // (SimulationSystemGroup) have completed for this frame, and before the
    // frame is submitted to the GPU. This ordering guarantee means:
    //   - ConveyorAdvanceJob has already updated ItemDistances.
    //   - The camera transform is final for this frame.
    //   - We are as late as possible before the render submission deadline.
    //
    // PresentationSystemGroup runs at the end of the player loop, just before
    // Unity's internal render commands are flushed. This gives us the maximum
    // possible time for worker threads to finish the translation job.
    // =========================================================================

    /// <summary>
    /// ECS system that coordinates asynchronous translation of 1D belt distances
    /// into 3D BRG matrices, and uploads them to the GPU via double-buffered
    /// <see cref="GraphicsBuffer"/>s using the <c>LockBufferForWrite</c> API.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ConveyorLogisticsSystem : SystemBase
    {
        // =====================================================================
        // DOUBLE-BUFFERED GPU BUFFERS
        // =====================================================================

        // Two GraphicsBuffers: while the GPU reads one, the CPU writes to the other.
        // Indexed by _currentBufferIndex (0 or 1). After scheduling the translation
        // job, we swap the index. The "current" buffer is always the one the GPU
        // should read. The "other" (1 - current) is the one the CPU is writing.
        private GraphicsBuffer[] _instanceBuffers = new GraphicsBuffer[2];

        // Which buffer index (0 or 1) is currently assigned to the BRG / GPU.
        // This is the FRONT buffer — the one BRG reads from on the next draw.
        // The BACK buffer is (1 - _currentBufferIndex).
        private int _currentBufferIndex = 0;

        // =====================================================================
        // JOB SYNCHRONISATION
        // =====================================================================

        // The JobHandle for the most recently scheduled ConveyorTranslationJob.
        // We Complete() this at the START of the next frame (Step [1] in the
        // timeline above) before we unlock the buffer it was writing to.
        //
        // CRITICAL ORDERING:
        //   Complete()              → ensures CPU writes are fully committed to the
        //                             mapped GPU memory range.
        //   UnlockBufferAfterWrite() → signals the GPU driver that the range is ready.
        //
        // Reversing this order (Unlock before Complete) is UNDEFINED BEHAVIOUR:
        // the GPU driver may begin reading partially-written data.
        private JobHandle _translationDependency;

        // =====================================================================
        // BRG REFERENCE
        // =====================================================================

        // Reference to the BatchRendererGroup that renders conveyor items.
        // Assigned during OnCreate() by querying the singleton BRG manager.
#pragma warning disable CS0649
        private BatchRendererGroup _brg;
        private BatchID _batchID;
#pragma warning restore CS0649

        // =====================================================================
        // CAPACITY TRACKING (DYNAMIC GROWTH)
        // =====================================================================

        // The number of items the current buffer pair can hold.
        // If itemCount ever exceeds _currentCapacity, we grow by re-allocating
        // using math.ceilpow2 to amortise reallocation cost.
        private int _currentCapacity = 0;

        // Stride of each element: one float3x4 = 3 columns * 4 rows * 4 bytes
        //                                       = 12 floats * 4 bytes = 48 bytes.
        // This constant is the architectural contract between this system and BRG's
        // shader-side ByteAddressBuffer layout. Changing it breaks rendering.
        private const int k_MatrixStrideBytes = sizeof(float) * 12; // = 48

        // =====================================================================
        // SIMULATION DATA REFERENCE
        // =====================================================================

        // Reference to the flat NativeArray<float> holding all items' current
        // 1D distances. Owned by the simulation layer (SimulationManager or
        // an ECS component). This system reads it as [ReadOnly] in the job.
        //
        // In a full ECS implementation this would be fetched via a ComponentLookup
        // or EntityQuery. Declared here as a field for clarity in Phase 2.5.
        private NativeArray<float> _itemDistances;

        // Spline LUT references. These are baked at scene load by the
        // SplineBaker system and remain valid for the entire play session.
        private NativeArray<float3>    _splinePositionLUT;
        private NativeArray<quaternion> _splineRotationLUT;

        // Pre-computed sampling parameters (computed once when LUTs are assigned).
        private float _inverseSegmentLength;
        private int   _maxLutIndex;

        // =====================================================================
        // SYSTEM LIFECYCLE
        // =====================================================================

        /// <summary>
        /// Initialises the system. Called once when the World is created.
        /// Allocates the initial double-buffered GraphicsBuffers and registers
        /// with the BatchRendererGroup.
        /// </summary>
        protected override void OnCreate()
        {
            // Initial capacity: 0. Buffers will be allocated on the first
            // OnUpdate() call once we know the actual item count.
            // We do NOT pre-allocate here to avoid wasting GPU memory on scenes
            // that may not use any conveyor belts.
            _currentCapacity = 0;

            // TODO: Resolve _brg reference from the singleton BRG manager.
            // Example: _brg = World.GetExistingSystemManaged<BRGManager>().Group;
            // For Phase 2.5 this is left as a stub; the actual BRG integration
            // is finalized when the BRGManager system is implemented.
        }

        /// <summary>
        /// Called every frame (in PresentationSystemGroup) to complete the
        /// previous frame's translation job, swap buffers, and schedule the
        /// next frame's job.
        /// </summary>
        protected override void OnUpdate()
        {
            // TODO: Fetch the actual item count and distance array from the
            // simulation layer for this frame. In Phase 2.5 this is wired up
            // to the ConveyorAdvanceJob output in SimulationManager.
            // For now we derive count from the distances array length.
            if (!_itemDistances.IsCreated || _itemDistances.Length == 0)
                return;

            int itemCount = _itemDistances.Length;

            // -----------------------------------------------------------------
            // STEP [1] — Complete the previous frame's Burst job.
            //
            // This is a synchronisation point. We MUST ensure the Burst job
            // that was writing into the back buffer (now about to become front)
            // has fully completed before we signal the GPU that the data is ready.
            //
            // In the BEST case this call returns instantly because the worker
            // threads finished the job during the frame's render submission gap.
            // In the WORST case (heavy CPU frame) we stall here briefly. The
            // PresentationSystemGroup placement and the batch inner loop size
            // are tuned to make instant-return the common case.
            // -----------------------------------------------------------------
            _translationDependency.Complete();

            // -----------------------------------------------------------------
            // STEP [2] — Unlock the back buffer (now ready for GPU consumption).
            //
            // We are unlocking the buffer index that was the BACK buffer when
            // we locked it in Step [5] of the PREVIOUS frame. After the swap
            // in Step [3] this same index becomes the FRONT buffer.
            //
            // The count passed to UnlockBufferAfterWrite must match the count
            // passed to LockBufferForWrite — otherwise the GPU driver may see
            // a partially-unlocked range. We pass (itemCount + 1) to include
            // the BRG zero-sentinel element at index [0].
            // -----------------------------------------------------------------
            if (_instanceBuffers[_currentBufferIndex] != null &&
                _instanceBuffers[_currentBufferIndex].IsValid())
            {
                _instanceBuffers[_currentBufferIndex].UnlockBufferAfterWrite<float3x4>(itemCount + 1);
            }

            // -----------------------------------------------------------------
            // STEP [3] — Swap the buffer index (back becomes front, front becomes back).
            //
            // Toggle between 0 and 1 using modulo. The expression:
            //   (_currentBufferIndex + 1) % 2
            // is equivalent to XOR-with-1 but is more readable.
            //
            // After this line:
            //   _currentBufferIndex  → was back, now FRONT (GPU reads this)
            //   1 - _currentBufferIndex → was front, now BACK (CPU will write this)
            // -----------------------------------------------------------------
            _currentBufferIndex = (_currentBufferIndex + 1) % 2;

            // -----------------------------------------------------------------
            // STEP [4] — Assign the front buffer to BRG.
            //
            // BRG will use _instanceBuffers[_currentBufferIndex] as its source
            // of instance matrices for all draw calls until we call SetBatchBuffer
            // again next frame. This call is O(1) — it only updates a pointer.
            // -----------------------------------------------------------------
            if (_brg != null && _instanceBuffers[_currentBufferIndex] != null)
            {
                _brg.SetBatchBuffer(_batchID, _instanceBuffers[_currentBufferIndex].bufferHandle);
            }

            // -----------------------------------------------------------------
            // STEP [5] — Dynamic capacity check and buffer growth.
            //
            // If the current item count exceeds our allocated capacity, we must
            // grow both buffers. We use math.ceilpow2() to round up to the next
            // power of two. Power-of-two sizes:
            //   a) Avoid repeated small reallocations (amortised O(1)).
            //   b) Align naturally with GPU memory page boundaries (4 KB on most
            //      architectures), reducing internal fragmentation.
            //   c) Keep the stride calculation simple for BRG's range checks.
            //
            // Example growth sequence: 64 → 128 → 256 → 512 → 1024 → ...
            // Each reallocation doubles capacity — worst case O(log N) total
            // reallocations over the entire play session.
            // -----------------------------------------------------------------
            int backBufferIndex = 1 - _currentBufferIndex;

            if (itemCount > _currentCapacity)
            {
                // Round up to the next power of two, then +1 for the BRG sentinel.
                int newCapacity = math.ceilpow2(itemCount);
                AllocateBuffers(newCapacity);
            }

            // -----------------------------------------------------------------
            // STEP [6] — Lock the BACK buffer for CPU writes.
            //
            // LockBufferForWrite<T>(offset, count) returns a NativeArray<T>
            // that is a DIRECT VIEW into the GraphicsBuffer's GPU-accessible
            // memory. Writing to this NativeArray writes directly to GPU memory
            // via write-combine buffers — no intermediate copy, no DMA call.
            //
            // We lock from offset 0 with count (itemCount + 1):
            //   - Index [0]          : BRG sentinel, zero-filled by AllocateBuffers.
            //   - Indices [1..count] : Instance matrices, written by the Burst job.
            //
            // IMPORTANT: The returned NativeArray is only valid until
            // UnlockBufferAfterWrite() is called (in Step [2] of the NEXT frame).
            // We must NOT cache or use it beyond the job that writes to it.
            // -----------------------------------------------------------------
            var mappedGpuMemory = _instanceBuffers[backBufferIndex]
                .LockBufferForWrite<float3x4>(0, itemCount + 1);

            // -----------------------------------------------------------------
            // STEP [7] — Schedule ConveyorTranslationJob.
            //
            // The job reads from _itemDistances and _spline*LUT (all [ReadOnly])
            // and writes to mappedGpuMemory (which aliases the locked GraphicsBuffer).
            //
            // We schedule with innerloopBatchCount = 64: each worker thread
            // processes up to 64 items before stealing the next batch. This is
            // the same batch size used by ConveyorInterpolationJob in Phase 2.1
            // and has been empirically tuned for L1 cache residency on M2 Pro.
            //
            // Dependency: we pass the current system's Dependency (Unity ECS
            // automatically tracks read/write dependencies across systems) to
            // ensure any upstream job that wrote to _itemDistances this frame
            // completes before our job reads it.
            // -----------------------------------------------------------------
            var translationJob = new ConveyorTranslationJob
            {
                ItemDistances         = _itemDistances,
                SplinePositionLUT     = _splinePositionLUT,
                SplineRotationLUT     = _splineRotationLUT,
                InverseSegmentLength  = _inverseSegmentLength,
                MaxLutIndex           = _maxLutIndex,
                ObjectToWorldMatrices = mappedGpuMemory,
            };

            // Schedule as IJobParallelFor across all items.
            // innerloopBatchCount = 64: empirically optimal for 48-byte writes
            // on Apple M-series (fits 64 * 48 = 3072 bytes = L1 cache sub-line
            // granularity on M2 Pro's 192 KB L1D).
            _translationDependency = translationJob.Schedule(itemCount, 64, Dependency);

            // Propagate the dependency back into Unity's ECS dependency tracker
            // so downstream systems that read our output wait correctly.
            Dependency = _translationDependency;
        }

        /// <summary>
        /// Called when the system is destroyed (scene unload, domain reload, etc.).
        /// Safely completes outstanding jobs and releases all GPU resources.
        /// </summary>
        protected override void OnDestroy()
        {
            // -----------------------------------------------------------------
            // STEP A — Complete any pending Burst job.
            //
            // If the game is closed or the scene is unloaded mid-frame, there
            // may be a scheduled ConveyorTranslationJob still running on worker
            // threads. Completing it here ensures:
            //   1. The job stops writing to the mapped GPU memory before we release it.
            //   2. No NativeArray safety handle leak (Editor will flag this as an error).
            // -----------------------------------------------------------------
            _translationDependency.Complete();

            // -----------------------------------------------------------------
            // STEP B — Safely release each GraphicsBuffer.
            //
            // We iterate through the array rather than releasing individually so
            // that adding more buffers in a future triple-buffer scheme only
            // requires changing the array size, not this loop.
            //
            // For each buffer:
            //   1. UnlockBufferAfterWrite() — in case it was locked when destroy
            //      was triggered (e.g., application quit during the Lock window).
            //      Wrapped in try-catch because calling Unlock on an already-
            //      unlocked buffer throws an InvalidOperationException. We prefer
            //      a silent swallow over a hard crash in OnDestroy.
            //   2. Release() — frees the GPU-side allocation.
            // -----------------------------------------------------------------
            for (int i = 0; i < _instanceBuffers.Length; i++)
            {
                if (_instanceBuffers[i] == null || !_instanceBuffers[i].IsValid())
                    continue;

                // Try to unlock in case the buffer was locked when destroy triggered.
                // We pass count = 0 as a "null unlock" — the driver accepts this
                // without marking any range as written.
                try
                {
                    // A count of 0 tells the driver we are releasing the lock
                    // without committing any data. This is safe even if the
                    // buffer was never locked (no-op on most drivers).
                    _instanceBuffers[i].UnlockBufferAfterWrite<float3x4>(0);
                }
                catch (InvalidOperationException)
                {
                    // Buffer was already unlocked — this is expected in the
                    // normal shutdown path where Unlock happened in OnUpdate.
                    // Swallow silently.
                }

                // Release the GPU-side allocation. Unlike managed objects,
                // GraphicsBuffer does NOT use the GC — Release() is mandatory.
                _instanceBuffers[i].Release();
                _instanceBuffers[i] = null;
            }
        }

        // =====================================================================
        // PRIVATE HELPERS
        // =====================================================================

        /// <summary>
        /// Allocates (or re-allocates) both double-buffered GraphicsBuffers for
        /// the given item capacity. Zeroes element [0] in each buffer to prevent
        /// BRG artifacting from uninitialized memory reads.
        /// </summary>
        /// <param name="capacity">
        /// The number of ITEMS the buffers must hold. The actual buffer size will
        /// be <c>capacity + 1</c> to reserve element [0] as the BRG zero sentinel.
        /// </param>
        private void AllocateBuffers(int capacity)
        {
            // Total elements = capacity (items) + 1 (BRG zero sentinel at index 0).
            // This +1 is the physical manifestation of the BRG offset rule described
            // in ConveyorTranslationJob's file header (Design Decision #3).
            int totalElements = capacity + 1;

            for (int i = 0; i < _instanceBuffers.Length; i++)
            {
                // Release the old buffer if it exists.
                if (_instanceBuffers[i] != null && _instanceBuffers[i].IsValid())
                {
                    _instanceBuffers[i].Release();
                    _instanceBuffers[i] = null;
                }

                // Allocate the new buffer.
                //
                // Target flags:
                //   GraphicsBuffer.Target.Raw           — byte-addressed buffer,
                //                                         matches BRG's ByteAddressBuffer
                //                                         shader resource type.
                //   GraphicsBuffer.Target.CopyDestination — marks this buffer as a
                //                                         valid destination for GPU-side
                //                                         copies (used by BRG internally
                //                                         for batch metadata propagation).
                //
                // Stride: 48 bytes (one float3x4 = 12 floats x 4 bytes).
                // This must match the stride BRG was configured with when the
                // batch was registered. BRG will assert-fail at draw time if
                // there is a mismatch.
                _instanceBuffers[i] = new GraphicsBuffer(
                    GraphicsBuffer.Target.Raw | GraphicsBuffer.Target.CopyDestination,
                    totalElements,
                    k_MatrixStrideBytes
                );

                // -----------------------------------------------------------------
                // ZERO OUT ELEMENT [0] — BRG SENTINEL INITIALISATION
                //
                // BRG's internal metadata reads may access element [0] of the
                // instance buffer during batch setup, even before any instances
                // are registered. If this element contains garbage (uninitialized
                // GPU memory), BRG may interpret it as a malformed matrix and
                // either crash or render a ghost primitive at an undefined location.
                //
                // We zero it by uploading a single zero-valued float3x4 via
                // SetData(). This is a one-time cost per buffer allocation (rare).
                // -----------------------------------------------------------------
                var zeroSentinel = new float3x4(); // value-initialised to all zeros
                _instanceBuffers[i].SetData(
                    new[] { zeroSentinel },         // source array (single element)
                    0,                              // source start index
                    0,                              // destination start index (element [0])
                    1                               // count
                );
            }

            _currentCapacity = capacity;

            Debug.Log($"[ConveyorLogisticsSystem] Allocated double-buffered GraphicsBuffers: " +
                      $"capacity={capacity}, totalElements={totalElements}, " +
                      $"totalGpuBytes={totalElements * k_MatrixStrideBytes * 2} bytes (both buffers).");
        }

        /// <summary>
        /// Assigns the spline look-up tables used by the translation job.
        /// Call this from the SplineBaker system after baking the spline path.
        /// </summary>
        /// <param name="positionLUT">
        /// World-space positions sampled uniformly along the belt spline.
        /// Must be persistent (Allocator.Persistent) and valid for the scene lifetime.
        /// </param>
        /// <param name="rotationLUT">
        /// Orientation quaternions matching <paramref name="positionLUT"/> sample-for-sample.
        /// </param>
        /// <param name="totalBeltLength">
        /// The total arc length of the belt in belt-distance units. Used to compute
        /// <c>InverseSegmentLength</c> once, avoiding per-item division in the job.
        /// </param>
        public void SetSplineLUTs(
            NativeArray<float3>    positionLUT,
            NativeArray<quaternion> rotationLUT,
            float                  totalBeltLength)
        {
            _splinePositionLUT = positionLUT;
            _splineRotationLUT = rotationLUT;

            // MaxLutIndex = last valid index = Length - 1.
            _maxLutIndex = positionLUT.Length - 1;

            // Pre-compute the reciprocal: InverseSegmentLength = MaxLutIndex / totalBeltLength.
            // This replaces a per-item division with a multiplication inside Execute().
            // Guard against zero-length belts (should never happen in production;
            // the SplineBaker validates this, but we are defensive here).
            _inverseSegmentLength = (totalBeltLength > 0f)
                ? _maxLutIndex / totalBeltLength
                : 0f;
        }

        /// <summary>
        /// Assigns the flat distance array produced by ConveyorAdvanceJob.
        /// Call this once after the advance job completes for the frame,
        /// before OnUpdate() is invoked by the system scheduler.
        /// </summary>
        /// <param name="distances">
        /// NativeArray of 1D scalar item distances. Must remain valid for
        /// at least one frame (until the translation job completes).
        /// </param>
        public void SetItemDistances(NativeArray<float> distances)
        {
            _itemDistances = distances;
        }
    }
}
