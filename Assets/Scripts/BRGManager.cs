// =============================================================================
// BRGManager.cs
// Namespace : IronLegacy.Visuals
// Package   : Iron Legacy: Industrial Rise
// Phase     : 2.6 — Spline Baking, BRG Initialization, and GPU Resident Drawer
// =============================================================================
//
// PURPOSE
// -------
// BRGManager is the low-level rendering manager that interfaces directly with
// Unity 6's BatchRendererGroup (BRG) API. Its responsibilities are:
//
//   1. Register a single Mesh + Material pair with the BRG and receive opaque
//      handles (BatchMeshID, BatchMaterialID) for use in draw commands.
//   2. Allocate a GPU-side GraphicsBuffer (Target.Raw) large enough to hold
//      N float3x4 object-to-world matrices (48 bytes each, +1 sentinel slot).
//   3. Provide an OnPerformCulling callback that Unity calls each frame to
//      produce BatchDrawCommand structures. This callback MUST NOT block the
//      main thread — it schedules a Burst IJobParallelFor and returns a
//      JobHandle immediately.
//   4. Clean up all unmanaged resources (BRG, GraphicsBuffer, NativeArrays)
//      via IDisposable.Dispose().
//
// =============================================================================
//
// GPU RESIDENT DRAWER — STRICT PROJECT / URP RULES
// -------------------------------------------------
// <!--
// GPU Resident Drawer (GRD) is Unity 6's enhanced BRG path that automatically
// manages GPU-side instance data uploads. When active, it CONFLICTS with manual
// BRG usage unless the following rules are observed:
//
// RULE 1: DISABLE GRD FOR DYNAMIC INSTANCES (Conveyor Items)
//   Project Settings → Graphics → URP Global Settings →
//     "GPU Resident Drawer" → set to "Disabled" (or "Instanced Only").
//   If left on "Enabled", GRD will attempt to manage ALL MeshRenderers including
//   your static machines. Your manual BRG batch will fight with GRD's own batch
//   for the same GPU memory region, causing Z-fighting and double-draw overhead.
//
// RULE 2: STATIC MACHINES MUST USE MeshRenderer + "Contribute Global Illumination"
//   Static (non-belt) machines are NOT driven by BRG. They must:
//     a) Have a MeshRenderer component (not a BatchRendererGroup handle).
//     b) Have their StaticEditorFlags set to "Contribute GI" and "Batching Static"
//        in the Inspector so SRP Batcher can merge their draw calls.
//     c) NOT be included in any BRG batch — they are separate draw-call lists.
//   Mixing static MeshRenderer objects into a BRG batch bypasses SRP Batcher
//   optimisation and eliminates the baked lightmap UV channel.
//
// RULE 3: URP RENDER PIPELINE ASSET — SRP BATCHER MUST BE ON
//   Edit → Project Settings → Graphics → Scriptable Render Pipeline Settings →
//     UniversalRenderPipelineAsset → "SRP Batcher" → Enabled.
//   The BRG internally uses the SRP Batcher path for matrix uploads. Disabling
//   it forces a slow CPU-side DrawMeshInstanced fallback.
//
// RULE 4: GRAPHICS BUFFER STRIDE MUST BE 48 BYTES (float3x4)
//   Each instance requires a float3x4 object-to-world matrix:
//     3 rows × 4 columns × 4 bytes/float = 48 bytes.
//   Unity 6's BRG reads these in row-major order. If you accidentally allocate
//   a float4x4 buffer (64 bytes/instance), the final column is wasted but the
//   GPU stride is wrong — all instances past the first will be mis-aligned.
//   Always use: sizeof(float) * 12  (== 48) as your stride constant.
//
// RULE 5: THE 0x80000000 isPerInstance BIT IS MANDATORY
//   When creating MetadataValue for unity_ObjectToWorld:
//     MetadataValue { NameID = Shader.PropertyToID("unity_ObjectToWorld"),
//                     Value  = 0x80000000 | byteOffsetIntoBuffer }
//   The high bit (0x80000000) tells BRG that this property is per-instance
//   (read from the GraphicsBuffer at stride * instanceIndex) rather than
//   a constant shared by all instances. Omitting this bit silently makes ALL
//   instances use the data at offset 0 — i.e., they all render at instance 0's
//   position. This is the single most common BRG integration bug.
//
// RULE 6: ZERO-SLOT SENTINEL (OFFSET +1)
//   GraphicsBuffer slot [0] is reserved as a sentinel (see ConveyorTranslationJob.cs).
//   Always allocate (maxInstances + 1) slots and start writing at slot 1.
//   The MetadataValue byte offset must account for this: offset = 48 (1 slot skip).
//   If your per-instance data starts at byte 0, slot 0's garbage data will render
//   as one permanently-stuck ghost instance at world origin.
//
// RULE 7: TempJob ALLOCATOR IN OnPerformCulling — NO Persistent ALLOCATIONS
//   OnPerformCulling is called by Unity's render thread (or main thread in URP).
//   All NativeArrays, BatchCullingOutputDrawCommands, and UnsafeUtility.Malloc
//   calls inside it MUST use Allocator.TempJob. Persistent allocations inside
//   OnPerformCulling will leak every frame (called 60+ times/second).
//   The BRG runtime takes ownership of the pointers in BatchCullingOutput and
//   frees them via UnsafeUtility.Free after GPU submission is complete.
//
// RULE 8: DO NOT Call Complete() ON THE RETURNED JobHandle IN OnPerformCulling
//   The whole point of returning a JobHandle (rather than doing all work inline)
//   is to allow Unity's job system to overlap this job with other render prep
//   work. Calling jobHandle.Complete() inside OnPerformCulling defeats this and
//   stalls the render thread for the full duration of the job.
// -->
//
// =============================================================================

using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


namespace IronLegacy.Visuals
{
    /// <summary>
    /// Low-level BRG rendering manager for conveyor belt items.
    /// Registers a mesh/material pair, manages the GPU matrix buffer, and
    /// produces asynchronous draw commands via <see cref="OnPerformCulling"/>.
    /// Must be disposed via <see cref="Dispose"/> when no longer needed.
    /// </summary>
    public sealed class BRGManager : IDisposable
    {
        // ─────────────────────────────────────────────────────────────────────
        // Constants
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Size in bytes of one float3x4 object-to-world matrix.
        /// float3x4 = 3 rows × 4 columns × 4 bytes/float = 48 bytes.
        /// This is the BRG-required packed format. float4x4 (64 bytes) would waste
        /// 16 bytes per instance and misalign GPU reads beyond instance 0.
        /// </summary>
        private const int k_BytesPerMatrix = 48; // sizeof(float) * 12

        /// <summary>
        /// Shader property ID for unity_ObjectToWorld.
        /// Cached at class-init time to avoid repeated Shader.PropertyToID calls
        /// (which involve a dictionary lookup each time).
        /// </summary>
        private static readonly int k_ObjectToWorldID =
            Shader.PropertyToID("unity_ObjectToWorld");

        // ─────────────────────────────────────────────────────────────────────
        // Private State
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>The BRG instance. Owns the batch registration and culling callback.</summary>
        private BatchRendererGroup m_BRG;

        /// <summary>
        /// The GPU buffer that holds all float3x4 matrices.
        /// Layout: [0] = sentinel (never written), [1..maxInstances] = live matrices.
        /// Target.Raw = unstructured byte buffer; Unity lets BRG read raw bytes at stride.
        /// </summary>
        private GraphicsBuffer m_MatrixBuffer;

        /// <summary>Opaque BRG handle for the registered mesh.</summary>
        private BatchMeshID m_MeshID;

        /// <summary>Opaque BRG handle for the registered material.</summary>
        private BatchMaterialID m_MaterialID;

        /// <summary>Opaque BRG handle for the registered batch.</summary>
        private BatchID m_BatchID;

        /// <summary>Maximum number of instances this BRGManager can render per frame.</summary>
        private readonly int m_MaxInstances;

        /// <summary>Guard: prevents double-dispose.</summary>
        private bool m_Disposed = false;

        // ─────────────────────────────────────────────────────────────────────
        // Constructor
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Initialises the BRG, registers the mesh and material, allocates the
        /// GPU matrix buffer, and adds the batch with correct per-instance metadata.
        /// </summary>
        /// <param name="mesh">The mesh to render for all conveyor item instances.</param>
        /// <param name="material">
        ///   The material to use. Must include a BRG-compatible shader
        ///   (e.g. URP/Lit with GPU Instancing enabled, or a custom Shader Graph
        ///   with "Enable GPU Instancing" checked in the material inspector).
        /// </param>
        /// <param name="maxInstances">
        ///   Maximum number of instances this manager will render simultaneously.
        ///   Determines GPU buffer allocation. Cannot be changed after construction.
        /// </param>
        public BRGManager(Mesh mesh, Material material, int maxInstances)
        {
            if (mesh == null)     throw new ArgumentNullException(nameof(mesh));
            if (material == null) throw new ArgumentNullException(nameof(material));
            if (maxInstances <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxInstances),
                    "[BRGManager] maxInstances must be > 0.");

            m_MaxInstances = maxInstances;

            // ── Step 1: Create the BatchRendererGroup ──────────────────────
            // The second argument is a user-data IntPtr passed to OnPerformCulling.
            // We pass IntPtr.Zero here; extend this if you need to pass per-BRG context.
            m_BRG = new BatchRendererGroup(OnPerformCulling, IntPtr.Zero);

            // ── Step 2: Register Mesh and Material with the BRG ───────────
            // RegisterMesh / RegisterMaterial return opaque handles (BatchMeshID /
            // BatchMaterialID) that are ONLY valid for use with THIS BRG instance.
            // They survive until UnregisterMesh/UnregisterMaterial or BRG.Dispose().
            m_MeshID      = m_BRG.RegisterMesh(mesh);
            m_MaterialID  = m_BRG.RegisterMaterial(material);

            // ── Step 3: Allocate GPU Matrix Buffer ────────────────────────
            // We allocate (maxInstances + 1) slots:
            //   Slot [0]     = sentinel (kept zero, never written by jobs).
            //   Slot [1..N]  = live float3x4 matrices, one per belt item.
            // See "BRG ZERO-OFFSET RULE" comment in ConveyorTranslationJob.cs.
            //
            // GraphicsBuffer.Target.Raw: unstructured raw byte buffer.
            //   BRG does not need vertex/index semantics — it treats the buffer as
            //   a plain array of bytes and reads matrices at stride offsets.
            // stride = 4 (bytes per element in a Raw buffer, always 4).
            // count  = total bytes / 4. We need (maxInstances+1) × 48 bytes.
            int totalElements = (m_MaxInstances + 1) * (k_BytesPerMatrix / 4);
            m_MatrixBuffer = new GraphicsBuffer(
                GraphicsBuffer.Target.Raw,
                totalElements,
                sizeof(float)); // stride = 4 bytes (raw element size)

            // ── Step 4: Build Metadata ─────────────────────────────────────
            // BRG requires per-instance metadata to tell the GPU where to read each
            // shader property inside the GraphicsBuffer.
            //
            // MetadataValue.Value encoding:
            //   Bits [30:0]  = byte offset of this property's data in the buffer.
            //   Bit  [31]    = isPerInstance flag (0x80000000).
            //
            // We set the byte offset to k_BytesPerMatrix (== 48) because slot [0]
            // is the sentinel and live data starts at slot [1]. The GPU computes:
            //   address = bufferBase + byteOffset + instanceIndex * stride
            // So instance 0 reads at offset 48 (slot 1), instance 1 at offset 96
            // (slot 2), etc. — correctly skipping the sentinel.
            //
            // 0x80000000 is the isPerInstance bit. Without it, ALL instances would
            // read from the same byte offset (offset 48 / slot 1 only), resulting in
            // every item rendering at the exact same world position.
            var metadata = new NativeArray<MetadataValue>(1, Allocator.Temp);
            metadata[0] = new MetadataValue
            {
                NameID = k_ObjectToWorldID,
                Value  = (uint)(0x80000000 | k_BytesPerMatrix)
                // 0x80000000 = isPerInstance bit (REQUIRED, see Rule 5 in header comment)
                // k_BytesPerMatrix = 48 = byte offset to skip sentinel slot [0]
            };

            // ── Step 5: Add the Batch ──────────────────────────────────────
            // AddBatch returns a BatchID handle used in draw commands.
            // We pass the GraphicsBuffer directly; BRG internally wraps it for the GPU.
            m_BatchID = m_BRG.AddBatch(metadata, m_MatrixBuffer.bufferHandle);
            metadata.Dispose(); // Temp array — no longer needed after AddBatch.

            Debug.Log($"[BRGManager] Initialized: maxInstances={maxInstances}, " +
                      $"buffer size={totalElements * 4 / 1024f:F1} KB.");
        }

        // ─────────────────────────────────────────────────────────────────────
        // Public Properties
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// The GPU matrix buffer. Use GraphicsBuffer.LockBufferForWrite / UnlockBufferAfterWrite
        /// (via ConveyorLogisticsSystem) to upload float3x4 matrices to slots [1..N].
        /// </summary>
        public GraphicsBuffer MatrixBuffer => m_MatrixBuffer;

        /// <summary>Maximum instances this BRGManager was constructed with.</summary>
        public int MaxInstances => m_MaxInstances;

        // ─────────────────────────────────────────────────────────────────────
        // BRG Culling Callback
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Called by Unity's render pipeline each frame (or per-camera) to produce
        /// the list of visible instances and the draw commands that describe how to
        /// render them.
        ///
        /// CRITICAL RULES (see header comment for full explanation):
        ///  • This method MUST NOT block the main thread. Return a JobHandle.
        ///  • All allocations inside MUST use <see cref="Allocator.TempJob"/>.
        ///  • The BRG runtime owns the memory pointed to by BatchCullingOutput
        ///    after this method returns; it will free them via UnsafeUtility.Free.
        ///  • Do NOT call jobHandle.Complete() here.
        /// </summary>
        public unsafe JobHandle OnPerformCulling(
            BatchRendererGroup      rendererGroup,
            BatchCullingContext     cullingContext,
            BatchCullingOutput      cullingOutput,
            IntPtr                  userContext)
        {
            // ── Validate: nothing to render ────────────────────────────────
            if (m_MaxInstances == 0)
                return default; // Empty JobHandle — Unity interprets as "draw nothing".

            // ── Allocate BatchCullingOutputDrawCommands ────────────────────
            // This struct is the root object returned to Unity. It contains pointer
            // arrays for draw commands, draw ranges, and visible instance IDs.
            //
            // WHY UnsafeUtility.Malloc AND NOT new / NativeArray?
            //   • BatchCullingOutput.drawCommands is a pointer (BatchCullingOutputDrawCommands*).
            //     Unity's render pipeline frees this pointer after GPU submission.
            //   • NativeArray's internal pointer is managed by the safety handle system
            //     and must NOT be freed by external code. Using Malloc gives us a raw
            //     pointer that Unity CAN safely free.
            //   • Allocator.TempJob: valid for the duration of the job chain (up to 4 frames).
            //     NEVER use Allocator.Persistent here — it would leak 60+ times per second.
            BatchCullingOutputDrawCommands* drawCommands =
                (BatchCullingOutputDrawCommands*)UnsafeUtility.Malloc(
                    sizeof(BatchCullingOutputDrawCommands),
                    UnsafeUtility.AlignOf<BatchCullingOutputDrawCommands>(),
                    Allocator.TempJob);

            // Zero-initialise: ensures any fields we don't explicitly set are null/0,
            // preventing undefined behaviour if Unity reads them.
            UnsafeUtility.MemClear(drawCommands, sizeof(BatchCullingOutputDrawCommands));

            // ── Allocate BatchDrawRange array ──────────────────────────────
            // A DrawRange groups a contiguous set of DrawCommands that share
            // the same LOD settings and filtering behaviour. We use one range
            // that covers our single DrawCommand.
            drawCommands->drawRanges = (BatchDrawRange*)UnsafeUtility.Malloc(
                sizeof(BatchDrawRange),
                UnsafeUtility.AlignOf<BatchDrawRange>(),
                Allocator.TempJob);
            drawCommands->drawRangeCount = 1;

            // ── Allocate BatchDrawCommand array ───────────────────────────
            // A DrawCommand is one GPU draw call: mesh + material + instance range.
            // We issue one DrawCommand for all m_MaxInstances items (no LOD splits).
            drawCommands->drawCommands = (BatchDrawCommand*)UnsafeUtility.Malloc(
                sizeof(BatchDrawCommand),
                UnsafeUtility.AlignOf<BatchDrawCommand>(),
                Allocator.TempJob);
            drawCommands->drawCommandCount = 1;

            // ── Allocate visibleInstances array ───────────────────────────
            // This is the flat array of instance indices that should be rendered.
            // The GPU uses these indices to look up matrices in the GraphicsBuffer:
            //   matrix address = bufferBase + byteOffset + visibleInstances[i] * stride
            // Our PopulateVisibleInstancesJob fills this with [0, 1, 2, ..., N-1].
            drawCommands->visibleInstances = (int*)UnsafeUtility.Malloc(
                sizeof(int) * m_MaxInstances,
                UnsafeUtility.AlignOf<int>(),
                Allocator.TempJob);
            drawCommands->visibleInstanceCount = m_MaxInstances;

            // ── Configure DrawRange ────────────────────────────────────────
            drawCommands->drawRanges[0] = new BatchDrawRange
            {
                drawCommandsBegin = 0,    // Index of first DrawCommand in this range.
                drawCommandsCount = 1,    // Number of DrawCommands in this range.
                filterSettings    = new BatchFilterSettings
                {
                    // RenderingLayerMask: 0xFFFFFFFF = visible on ALL rendering layers.
                    // Narrow this to restrict belt items from appearing in e.g. shadow
                    // passes on layers that shouldn't cast shadows.
                    renderingLayerMask = 0xFFFFFFFF,

                    // RendererPriority: 0 = default sorting layer.
                    rendererPriority   = 0,

                    // motionMode: Camera = camera-only motion vector generation.
                    motionMode         = MotionVectorGenerationMode.Camera,

                    // shadowCastingMode: On = belt items cast shadows.
                    // Change to ShadowsOnly to render shadow-only (invisible) helpers.
                    shadowCastingMode  = ShadowCastingMode.On,

                    // receiveShadows: belt items do receive shadows from machines above.
                    receiveShadows     = true,

                    // staticShadowCaster: false = items are dynamic, shadow map re-baked
                    // every frame. Set true ONLY for objects that never move (machines).
                    staticShadowCaster = false,
                }
            };

            // ── Configure DrawCommand ─────────────────────────────────────
            drawCommands->drawCommands[0] = new BatchDrawCommand
            {
                meshID          = m_MeshID,
                materialID      = m_MaterialID,
                batchID         = m_BatchID,

                // splitVisibilityMask: 0xFF = visible in all camera splits (default).
                splitVisibilityMask = 0xFF,

                // flags: None = no special draw flags.
                flags           = BatchDrawCommandFlags.None,

                // visibleOffset: starting index within the visibleInstances array.
                visibleOffset   = 0,

                // visibleCount: number of instances drawn by this command.
                visibleCount    = (uint)m_MaxInstances,

                // lightmapIndex: 0xFFFF = no lightmap. Belt items are dynamic; they
                // cannot have baked lightmaps. Static machines use MeshRenderer + baked
                // lightmaps separately (see RULE 2 in header comment).
                lightmapIndex   = 0xFFFF,
            };

            // ── Write back the struct to BatchCullingOutput ───────────────
            // In Unity 6, cullingOutput.drawCommands is a NativeArray<BatchCullingOutputDrawCommands> of length 1.
            // We assign our allocated struct data to index [0].
            cullingOutput.drawCommands[0] = *drawCommands;

            // Free the outer wrapper (the inner arrays are still referenced by Unity).
            UnsafeUtility.Free(drawCommands, Allocator.TempJob);

            // ── Schedule PopulateVisibleInstancesJob ──────────────────────
            // This job fills visibleInstances[i] = i for all i in [0, maxInstances).
            // In a production system this would be replaced with a frustum-culling job
            // that only adds instances inside the camera frustum, reducing GPU work.
            //
            // IMPORTANT: We return the JobHandle WITHOUT calling .Complete().
            // Unity's render system will Complete() it before consuming the output.
            var job = new PopulateVisibleInstancesJob
            {
                VisibleInstances = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<int>(
                    cullingOutput.drawCommands[0].visibleInstances,
                    m_MaxInstances,
                    Allocator.None) // Allocator.None = we own the memory (Malloc'd above)
            };

            // innerloopBatchCount = 64: process 64 instances per job chunk.
            // Tune this for cache-line efficiency on your target platform.
            JobHandle handle = job.Schedule(m_MaxInstances, 64);

            return handle;
            // Unity completes this handle before reading cullingOutput.drawCommands.
        }

        // ─────────────────────────────────────────────────────────────────────
        // IDisposable
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Releases all BRG and GPU resources. Must be called when the conveyor
        /// system is torn down (e.g., scene unload, application quit).
        /// Calling Dispose more than once is safe (guarded by m_Disposed flag).
        /// </summary>
        public void Dispose()
        {
            if (m_Disposed) return;
            m_Disposed = true;

            // Dispose order matters:
            //   1. Remove the batch FIRST so BRG stops issuing draw calls against
            //      handles that are about to become invalid.
            //   2. Unregister mesh and material (releases BRG's reference counts).
            //   3. Dispose the BRG itself (frees GPU-side batch data).
            //   4. Release the GraphicsBuffer (frees VRAM).
            if (m_BRG != null)
            {
                m_BRG.RemoveBatch(m_BatchID);
                m_BRG.UnregisterMesh(m_MeshID);
                m_BRG.UnregisterMaterial(m_MaterialID);
                m_BRG.Dispose();
                m_BRG = null;
            }

            m_MatrixBuffer?.Release();
            m_MatrixBuffer = null;

            Debug.Log("[BRGManager] Disposed. GPU buffer and BRG released.");
        }
    }

    // =========================================================================
    // PopulateVisibleInstancesJob
    // =========================================================================
    //
    // A minimal IJobParallelFor that writes the visible instance index array.
    // In this initial implementation every instance is treated as visible (no
    // frustum culling). A production version would test each instance's AABB
    // against the culling planes provided in BatchCullingContext.
    //
    // ALLOCATOR NOTE:
    //   VisibleInstances uses Allocator.None because the underlying memory was
    //   allocated via UnsafeUtility.Malloc in OnPerformCulling. We wrap it in a
    //   NativeArray using ConvertExistingDataToNativeArray only so the Job Safety
    //   system can track read/write access. The BRG runtime owns the pointer and
    //   will free it; we must not Dispose the NativeArray ourselves.
    // =========================================================================
    [Unity.Burst.BurstCompile]
    internal struct PopulateVisibleInstancesJob : IJobParallelFor
    {
        /// <summary>
        /// The flat array of instance indices to fill.
        /// visibleInstances[i] = i means "render instance i from the GPU buffer."
        /// Unity maps this to:  matrixAddress = bufferBase + metadataOffset + i * 48
        /// </summary>
        [Unity.Collections.WriteOnly]
        public NativeArray<int> VisibleInstances;

        /// <summary>
        /// Execute is called once per instance index by the job system.
        /// Simply writes the identity mapping: instance slot i → visible index i.
        /// </summary>
        public void Execute(int index)
        {
            // Identity mapping: visible slot 'index' renders GPU buffer slot 'index'.
            // This makes all instances visible. Replace with a frustum check here
            // when implementing proper per-camera culling.
            VisibleInstances[index] = index;
        }
    }
}
