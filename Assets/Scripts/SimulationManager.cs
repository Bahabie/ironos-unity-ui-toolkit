// =============================================================================
// SimulationManager.cs
// Iron Legacy: Industrial Rise
// Phase 2.1 — Central Simulation Manager (Tick System & Interpolation Dispatch)
// =============================================================================
//
// ARCHITECTURE OVERVIEW
// ---------------------
//  ┌─────────────────────────────────────────────────────────────────────┐
//  │  Unity Player Loop (Variable Rate — 30..144+ Hz)                   │
//  │                                                                      │
//  │  Update() ──► Accumulate double-precision delta                     │
//  │               │                                                      │
//  │               ▼  while (accumulator >= TickRate)                    │
//  │               Copy current → previous state buffers                 │
//  │               Tick all IMachineCore machines (20 Hz fixed)          │
//  │               Subtract TickRate from accumulator                    │
//  │               │                                                      │
//  │               ▼  after tick loop                                    │
//  │               alpha = (float)(accumulator / TickRate)               │
//  │               Dispatch ConveyorInterpolationJob (Burst, parallel)   │
//  │               Upload interpolated matrices → GraphicsBuffer → GPU   │
//  └─────────────────────────────────────────────────────────────────────┘
//
// KEY DESIGN DECISIONS
// --------------------
//
//  1. DOUBLE-PRECISION TIME ACCUMULATOR
//     Unity's Time.time is a 32-bit float. After ~3 hours of play, float
//     precision at values like 10800.0f drops to ~1ms resolution (IEEE 754
//     catastrophic cancellation). We use Time.timeAsDouble (64-bit) and
//     store _accumulator and _lastTime as double to completely eliminate
//     this problem. The alpha value cast back to float is safe because it
//     is always in [0, 1].
//
//  2. SPIRAL OF DEATH PROTECTION
//     If the CPU stalls (GC spike, shader compilation, scene load) the
//     accumulated delta can grow unbounded. Without a clamp, the tick loop
//     would run hundreds of iterations per frame, making the stall worse —
//     a positive feedback loop called the "Spiral of Death".
//     We clamp delta to MaxFrameDelta (0.25 s) and cap iterations at
//     MaxTicksPerFrame (5). Machines effectively "time travel" forward
//     in the worst case, which is far preferable to a hang.
//
//  3. ZERO-ALLOCATION MACHINE DISPATCH
//     Machines are stored in a pre-allocated List<IMachineCore>. We iterate
//     with a plain indexed for-loop. 'foreach' on a List<T> is allocation-
//     free in modern .NET/IL2CPP, but using a for-loop makes the zero-
//     allocation guarantee explicit and auditable by any junior engineer.
//
//  4. NATIVE MEMORY FOR STATE BUFFERS
//     _previousDistances and _currentDistances are NativeArray<float> —
//     unmanaged memory outside the GC heap. This means:
//       a) No GC pressure, no Gen-0 collections.
//       b) Burst jobs can read/write them directly (blittable constraint).
//       c) Unity's safety system (AtomicSafetyHandle) catches data races
//          in the Editor automatically.
//
//  5. BatchRendererGroup (BRG) MATRIX FORMAT
//     BRG expects object-to-world matrices as column-major float3x4 (48 bytes
//     each), intentionally dropping the bottom row [0,0,0,1] that is always
//     implied for affine transforms. This saves 16 bytes * N objects of PCIe
//     bandwidth per frame — significant at factory scale (thousands of items).
//
//  6. GraphicsBuffer ASYNC GPU UPLOAD
//     GraphicsBuffer.Target.Raw lets us DMA the matrix data to the GPU without
//     a CPU stall. The stride is sizeof(float)*12 = 48 bytes (one float3x4).
//
// =============================================================================

using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace IronLegacy.Simulation
{
    /// <summary>
    /// Singleton manager that drives all <see cref="IMachineCore"/> machines at
    /// a deterministic fixed rate (default 20 Hz), independent of the render
    /// frame rate, and dispatches Burst-compiled interpolation jobs each frame
    /// to feed smoothly interpolated matrices to the BatchRendererGroup.
    /// </summary>
    public sealed class SimulationManager : MonoBehaviour
    {
        // =====================================================================
        // CONFIGURATION
        // =====================================================================

        /// <summary>
        /// Fixed simulation step in seconds (1 / 20 Hz = 0.05 s).
        /// Exposed in the Inspector so designers can experiment, but changing
        /// at runtime after Awake() is not supported.
        /// </summary>
        [Tooltip("Fixed simulation timestep in seconds. Default = 0.05 (20 Hz).")]
        [SerializeField] private float _tickRate = 0.05f;

        /// <summary>
        /// Maximum real-world seconds consumed per frame before we clamp.
        /// Prevents the "Spiral of Death" during CPU stalls (e.g. GC spikes,
        /// shader compilation hitches).
        /// </summary>
        [Tooltip("Max frame delta before Spiral-of-Death clamping kicks in.")]
        [SerializeField] private float _maxFrameDelta = 0.25f;

        /// <summary>
        /// Hard cap on simulation ticks processed in a single frame.
        /// Works in tandem with _maxFrameDelta for belt-and-suspenders safety.
        /// </summary>
        [Tooltip("Hard maximum tick iterations per rendered frame.")]
        [SerializeField] private int _maxTicksPerFrame = 5;

        /// <summary>
        /// Number of conveyor items (slots) the system is pre-allocated for.
        /// Must match the maximum item count spawnable in the scene.
        /// Resize requires calling ReallocateBuffers() — cannot shrink at runtime.
        /// </summary>
        [Tooltip("Pre-allocated item/slot count for state buffers and BRG matrices.")]
        [SerializeField] private int _maxItems = 1024;

        // =====================================================================
        // SINGLETON
        // =====================================================================

        /// <summary>Global access point. Set in Awake(), cleared in OnDestroy().</summary>
        public static SimulationManager Instance { get; private set; }

        // =====================================================================
        // PUBLIC READ-ONLY PROPERTIES
        // =====================================================================

        /// <summary>Active fixed timestep (seconds). Read-only after Awake().</summary>
        public float TickRate => _tickRate;

        // =====================================================================
        // MACHINE REGISTRY
        // =====================================================================

        // Pre-allocated capacity avoids List<T> resizing GC churn during play.
        // We pick 256 as a reasonable starting capacity for a factory scene.
        private readonly List<IMachineCore> _machines = new List<IMachineCore>(256);

        // =====================================================================
        // DOUBLE-PRECISION TIME STATE
        // =====================================================================

        // Using double here is CRITICAL.
        // At playtime T = 10800 s (3 hours), float ULP ≈ 1ms.
        // Subtraction (T_now - T_last) would lose sub-millisecond precision,
        // making deltaTime jitter by ±1 ms even when the hardware delivers
        // a rock-steady 16.67ms frame. Over thousands of ticks this compounds.
        // double has sufficient precision (ULP < 1 ns) for any realistic session.
        private double _accumulator = 0.0;
        private double _lastTime    = 0.0;

        // =====================================================================
        // STATE BUFFERS (UNMANAGED — OUTSIDE GC HEAP)
        // =====================================================================

        // Each conveyor item has a 1-D distance-along-belt scalar.
        // Storing two snapshots (previous tick, current tick) allows us to
        // lerp smoothly between them at render time without running physics twice.

        /// <summary>
        /// Distance values from the tick BEFORE the last one.
        /// Read by ConveyorInterpolationJob as the interpolation start point.
        /// </summary>
        private NativeArray<float> _previousDistances;

        /// <summary>
        /// Distance values after the most recent simulation tick.
        /// Read by ConveyorInterpolationJob as the interpolation end point.
        /// </summary>
        private NativeArray<float> _currentDistances;

        // =====================================================================
        // BRG OUTPUT BUFFER (UNMANAGED)
        // =====================================================================

        // float3x4 == 3 rows × 4 columns of float == 48 bytes.
        // Unity's BatchRendererGroup consumes this format directly —
        // it implicitly appends the [0,0,0,1] bottom row at the shader level.
        // Skipping that row saves 16 bytes × N per upload call.
        /// <summary>
        /// Per-item object-to-world matrices in BRG's column-major float3x4 format.
        /// Written by ConveyorInterpolationJob; uploaded to GPU via _graphicsBuffer.
        /// </summary>
        private NativeArray<float3x4> _brgObjectToWorldMatrices;

        // =====================================================================
        // GPU UPLOAD BUFFER
        // =====================================================================

        // GraphicsBuffer.Target.Raw + stride 48 bytes:
        //   • Raw target: arbitrary byte-addressed buffer, no shader type
        //     assumptions — matches BRG's expected raw ByteAddressBuffer.
        //   • Stride 48 = sizeof(float) * 12 = one float3x4.
        //   • SetData() with a NativeArray<float3x4> is a DMA copy; the CPU
        //     does NOT stall waiting for the GPU to consume the previous frame.
        private GraphicsBuffer _graphicsBuffer;

        // The stride, in bytes, of one BRG matrix entry.
        // Defined as a constant so the "magic number" 48 is never hard-coded.
        private const int k_BrgMatrixStrideBytes = sizeof(float) * 12; // = 48

        // =====================================================================
        // JOB HANDLE TRACKING
        // =====================================================================

        // We keep the handle so we can Complete() it before scheduling the next
        // frame's job, and before reading/writing the NativeArrays in OnDestroy.
        private JobHandle _interpolationJobHandle;

        // =====================================================================
        // UNITY LIFECYCLE
        // =====================================================================

        private void Awake()
        {
            // --- Singleton enforcement ---
            if (Instance != null && Instance != this)
            {
                Debug.LogError("[SimulationManager] Duplicate instance detected. Destroying extra.");
                Destroy(gameObject);
                return;
            }
            Instance = this;

            EnsureBuffersAllocated();
            _lastTime = Time.timeAsDouble;
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
            EnsureBuffersAllocated();
            _lastTime = Time.timeAsDouble;

#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= HandleBeforeAssemblyReload;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += HandleBeforeAssemblyReload;
#endif
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= HandleBeforeAssemblyReload;
#endif
            DisposeBuffers();
        }

        private void Update()
        {
            EnsureBuffersAllocated();

            // -----------------------------------------------------------------
            // STEP 1 — Complete previous frame's interpolation job.
            // We must guarantee the job has finished before we touch any
            // NativeArray that the job was reading/writing.
            // -----------------------------------------------------------------
            _interpolationJobHandle.Complete();

            // -----------------------------------------------------------------
            // STEP 2 — Compute elapsed wall-clock time since last frame.
            //          All arithmetic in double to avoid float precision loss.
            // -----------------------------------------------------------------
            double currentTime = Time.timeAsDouble;
            double rawDelta    = currentTime - _lastTime;
            _lastTime          = currentTime;

            // Clamp: If the CPU was frozen (GC, streaming, alt-tab), rawDelta
            // could be several seconds. Cap it to avoid the Spiral of Death.
            double clampedDelta = rawDelta < _maxFrameDelta ? rawDelta : _maxFrameDelta;
            _accumulator += clampedDelta;

            // -----------------------------------------------------------------
            // STEP 3 — Fixed-Rate Simulation Tick Loop
            // -----------------------------------------------------------------
            int ticksThisFrame = 0;

            while (_accumulator >= _tickRate && ticksThisFrame < _maxTicksPerFrame)
            {
                // Copy current → previous BEFORE advancing the simulation.
                // This gives the interpolation job a clean "previous" snapshot.
                // NativeArray.CopyTo is a fast memcpy with no heap allocation.
                if (_currentDistances.IsCreated && _previousDistances.IsCreated)
                {
                    _currentDistances.CopyTo(_previousDistances);
                }

                // Drive all registered machines forward by exactly one tick.
                // Plain indexed for-loop: no enumerator allocation, no boxing.
                int machineCount = _machines.Count;
                for (int i = 0; i < machineCount; i++)
                {
                    _machines[i].Tick(_tickRate);
                }

                _accumulator    -= _tickRate;
                ticksThisFrame++;
            }

            // -----------------------------------------------------------------
            // STEP 4 — Calculate interpolation alpha for this render frame.
            //
            //   alpha = how far we are between the last tick and the next tick.
            //   alpha = 0.0f → render exactly the previous tick state.
            //   alpha = 1.0f → render exactly the current tick state.
            // -----------------------------------------------------------------
            float alpha = (float)(_accumulator / _tickRate);

            // -----------------------------------------------------------------
            // STEP 5 — Dispatch Burst-compiled interpolation job.
            // -----------------------------------------------------------------
            if (_previousDistances.IsCreated && _currentDistances.IsCreated && _brgObjectToWorldMatrices.IsCreated)
            {
                var interpolationJob = new ConveyorInterpolationJob
                {
                    PreviousDistances       = _previousDistances,
                    CurrentDistances        = _currentDistances,
                    BrgMatrices             = _brgObjectToWorldMatrices,
                    Alpha                   = alpha,
                };

                // Schedule as IJobParallelFor across all items.
                _interpolationJobHandle = interpolationJob.Schedule(_maxItems, 64);

                // -----------------------------------------------------------------
                // STEP 6 — Upload matrices to GPU.
                // -----------------------------------------------------------------
                _interpolationJobHandle.Complete();

                if (_graphicsBuffer != null && _graphicsBuffer.IsValid())
                {
                    _graphicsBuffer.SetData(_brgObjectToWorldMatrices);
                }
            }
        }

        // =====================================================================
        // PUBLIC API — MACHINE REGISTRATION
        // =====================================================================

        /// <summary>
        /// Registers a machine to receive fixed-rate Tick() calls.
        /// Call this from the machine's OnEnable() or Start().
        /// </summary>
        /// <param name="machine">The machine to register. Must not be null.</param>
        public void Register(IMachineCore machine)
        {
            if (machine == null)
            {
                Debug.LogError("[SimulationManager] Attempted to register a null IMachineCore.");
                return;
            }
            if (!_machines.Contains(machine))
            {
                _machines.Add(machine);
            }
        }

        /// <summary>
        /// Unregisters a machine. Call from the machine's OnDisable() or OnDestroy().
        /// Uses List.Remove() (O(n) linear scan) — acceptable because registration
        /// events are infrequent compared to the tick rate.
        /// </summary>
        /// <param name="machine">The machine to remove.</param>
        public void Unregister(IMachineCore machine)
        {
            _machines.Remove(machine);
        }

        // =====================================================================
        // MEMORY MANAGEMENT
        // =====================================================================

        /// <summary>
        /// Ensures all native state buffers and GraphicsBuffer are allocated and valid.
        /// Automatically heals uninitialized buffers after Unity domain reloads.
        /// </summary>
        private void EnsureBuffersAllocated()
        {
            if (!_previousDistances.IsCreated ||
                !_currentDistances.IsCreated ||
                !_brgObjectToWorldMatrices.IsCreated ||
                _graphicsBuffer == null ||
                !_graphicsBuffer.IsValid())
            {
                DisposeBuffers();
                AllocateBuffers(_maxItems);
            }
        }

        /// <summary>
        /// Allocates all unmanaged buffers for the given item capacity.
        /// </summary>
        private void AllocateBuffers(int capacity)
        {
            _previousDistances        = new NativeArray<float>(capacity, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            _currentDistances         = new NativeArray<float>(capacity, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            _brgObjectToWorldMatrices = new NativeArray<float3x4>(capacity, Allocator.Persistent, NativeArrayOptions.ClearMemory);

            _graphicsBuffer = new GraphicsBuffer(
                GraphicsBuffer.Target.Raw,
                capacity,
                k_BrgMatrixStrideBytes
            );
        }

        /// <summary>
        /// Safely disposes all unmanaged buffers and completes in-flight jobs.
        /// </summary>
        private void DisposeBuffers()
        {
            _interpolationJobHandle.Complete();

            if (_previousDistances.IsCreated)        _previousDistances.Dispose();
            if (_currentDistances.IsCreated)         _currentDistances.Dispose();
            if (_brgObjectToWorldMatrices.IsCreated) _brgObjectToWorldMatrices.Dispose();

            _previousDistances        = default;
            _currentDistances         = default;
            _brgObjectToWorldMatrices = default;

            if (_graphicsBuffer != null && _graphicsBuffer.IsValid())
            {
                _graphicsBuffer.Release();
            }
            _graphicsBuffer = null;
        }

#if UNITY_EDITOR
        private void HandleBeforeAssemblyReload()
        {
            DisposeBuffers();
        }
#endif

        private void OnDestroy()
        {
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= HandleBeforeAssemblyReload;
#endif
            DisposeBuffers();

            // Clear singleton reference.
            if (Instance == this) Instance = null;
        }
    }
}
