# Iron Legacy: Industrial Rise — Optimization Audit & Architecture Backlog

> **Engine**: Unity 6000.5.9f1 | Universal Render Pipeline (URP 17.x) | New Input System 1.20.0  
> **Status**: Script Hot Paths & Interaction Core Stabilized | Active Focus: Physics & Render Pipeline

---

# 1. Executive Optimization Summary

- **Current Architectural Health**:
  Core gameplay script hot paths and input architectures have been fully stabilized. Patch A (`PlayerInteractor.cs`) resolved all legacy input polling, raycast component lookups, carry allocations, and transform dirtying. Architectural wins F20 and F21 solved Animator vs. Rigidbody physics conflicts with native C++ execution.
- **Active Bottleneck Shift**:
  The primary performance risks have transitioned from managed C# CPU execution to **PhysX broadphase pair explosion** (fully-dense collision matrix) and **URP rendering pipeline defaults** (uncapped framerates, 1000-unit far clip plane, and full-resolution SSAO).
- **Top 3 Active Engineering Priorities**:
  1. **F4 — Physics `LayerCollisionMatrix` Sparsity Configuration**: Eliminate $O(n^2)$ broadphase collision evaluations by unchecking non-colliding layer pairs.
  2. **F5 — Camera Far Clip Plane Reduction**: Constrain far clip from 1000 units to 200–300 units, reducing frustum culling volume and improving depth buffer precision.
  3. **F7 / F9 — URP Pipeline & Frame Rate Standardization**: Enable SSAO half-resolution downsampling and enforce VSync / `targetFrameRate` caps across quality tiers.

---

# 2. Active Optimization Backlog (Actionable & Prioritized)

| ID | Title | Category | Severity | Est. Effort | Target Savings |
|---|---|---|---|---|---|
| **F4** | Physics `LayerCollisionMatrix` 100% Dense | CPU / Physics | High | 1–2 hours | 30–60% broadphase reduction |
| **F5** | Camera Far Clip Plane at 1000 Units | GPU / Culling | Medium | 15 min | 5–15% fewer draw calls |
| **F6** | Camera Culling Mask Renders All Layers | GPU / Overdraw | Medium | 15 min | Eliminates invisible layer passes |
| **F7** | SSAO Running at Full Resolution on PC | GPU / Fill Rate | Medium | 5 min | ~0.3–0.8 ms GPU frame time |
| **F9** | VSync Disabled on Both Quality Tiers | Reliability / GPU | Medium | 5 min | 30–70% thermal & battery savings |
| **F14** | Mipmap Streaming Disabled | Memory / VRAM | Medium | 15 min | 30–60% texture VRAM reduction |
| **F8** | Bloom High-Quality Filtering Enabled | GPU / Sampling | Low | 5 min | ~0.1–0.3 ms GPU frame time |
| **F13** | Directional Light Culling Mask at `0xFFFFFFFF` | GPU / Shadow Map | Low | 10 min | Shadow pass culling efficiency |
| **F18** | PC Renderer Deferred Prefiltering Flag | Build / Shaders | Low | 5 min | Strips unused Forward variants |
| **F10** | `Vector3` Allocation in `FirstPersonController.Move` | CPU / Micro | Low | 15 min | Eliminates per-frame struct math |
| **F11** | `FindGameObjectWithTag` in Awake | CPU / Startup | Low | 10 min | O(1) camera serialization |
| **F19** | Unconditional Viewport Raycast Calculation | CPU / Logic | Low | 10 min | Minor per-frame ray budget |

---

### Detailed Action Items

#### F4 — Physics `LayerCollisionMatrix` Is 100% Dense
- **Category**: CPU / Physics Algorithm (High Severity)
- **Root Cause**: `DynamicsManager.asset` has all 32 collision matrix bitmasks set to `ffff...`. Every physics layer evaluates potential collisions against every other layer.
- **Impact**: In scenes with 50+ objects (conveyors, dropped workpieces, debris), PhysX broadphase pair testing scales quadratically $O(n^2)$, degrading physics frame time.
- **Action Plan**: Define dedicated project layers: `Player`, `Environment`, `Interactable`, `Debris`, and `Trigger`. In Physics Settings, disable non-colliding pairs: `UI ↔ Everything`, `Default ↔ Ignore Raycast`, and `Player ↔ Debris`.

#### F5 — Camera Far Clip Plane at 1000 Units
- **Category**: GPU / Frustum Culling (Medium Severity)
- **Root Cause**: `SampleScene.unity` camera far clip plane defaults to 1000 units.
- **Impact**: Forces frustum culling to evaluate a massive volume for an interior industrial environment where geometry beyond 200m is never visible. Dilutes shadow cascade distribution and degrades Z-buffer depth precision.
- **Action Plan**: Reduce far clip plane to 200–300 units; configure light volumetric or distance fog to soften the boundary.

#### F6 — Camera Culling Mask Renders All Layers (`0xFFFFFFFF`)
- **Category**: GPU / Overdraw Prevention (Medium Severity)
- **Root Cause**: `SampleScene.unity` camera culling mask has all 32 bits enabled (`m_Bits: 4294967295`).
- **Impact**: The main camera evaluates and renders debug volumes, world-space UI layers, and trigger colliders.
- **Action Plan**: Concurrently with F4, configure the camera culling mask to exclude UI, trigger volumes, and non-visual helper layers.

#### F7 — SSAO Running at Full Resolution on PC
- **Category**: GPU / Fill Rate (Medium Severity)
- **Root Cause**: `PC_Renderer.asset` specifies `Downsample: 0` (full resolution) with `Samples: 1` (low sample count).
- **Impact**: Full-screen ambient occlusion shader executes per-pixel at native display resolution (1080p/1440p/4K), causing high fill-rate overhead.
- **Action Plan**: Set `Downsample: 1` (half resolution) and increase `Samples` to 2 (Medium = 8 samples). Delivers cleaner AO contact shadows at ~25% of the original fill-rate cost.

#### F9 — VSync Disabled on Both Quality Tiers
- **Category**: Reliability / Power / GPU Thermals (Medium Severity)
- **Root Cause**: `QualitySettings.asset` declares `vSyncCount: 0` on both PC and Mobile tiers without an explicit `Application.targetFrameRate`.
- **Impact**: The engine renders at uncapped frame rates, causing screen tearing on PC and unnecessary GPU thermal throttling and battery drain on mobile.
- **Action Plan**: Set `vSyncCount: 1` in Quality Settings and initialize `Application.targetFrameRate = 60` (mobile) / `144` (PC).

#### F14 — Mipmap Streaming Disabled on Quality Tiers
- **Category**: Memory / VRAM (Medium Severity)
- **Root Cause**: `QualitySettings.asset` sets `streamingMipmapsActive: 0` across quality presets.
- **Impact**: Loads maximum mipmap resolutions into GPU memory for all textured assets regardless of distance from the camera, consuming 2–4× more VRAM than necessary.
- **Action Plan**: Set `streamingMipmapsActive: 1` with a 256 MB memory budget on mobile and 512 MB on PC.

#### F8 — Bloom High-Quality Filtering Enabled
- **Category**: GPU / Texture Sampling (Low Severity)
- **Root Cause**: `SampleSceneProfile.asset` enables `highQualityFiltering: 1` with conservative bloom parameters (`intensity: 0.25`, `threshold: 1.0`).
- **Impact**: HQ filtering doubles texture sampling operations using bicubic filtering across all bloom downsample passes with negligible visual difference.
- **Action Plan**: Disable `highQualityFiltering: 0` (utilize bilinear filtering).

#### F13 — Directional Light Culling Mask at `0xFFFFFFFF`
- **Category**: GPU / Shadow Map Fill Rate (Low Severity)
- **Root Cause**: `SampleScene.unity` directional light shadow caster culling mask renders all layers.
- **Impact**: Shadow passes evaluate and render objects that do not cast meaningful visual shadows (debris, triggers, particles).
- **Action Plan**: Mask shadow casters to solid structure and machinery layers only.

#### F18 — PC Renderer Deferred Prefiltering Disabled
- **Category**: Build Size / Shader Variants (Low Severity)
- **Root Cause**: `PC_RPAsset.asset` has `m_PrefilteringModeDeferredRendering: 0` despite `PC_Renderer.asset` using Deferred rendering mode (`2`).
- **Impact**: Build pipeline fails to strip unneeded Forward shader variants, inflating shader cache and build size.
- **Action Plan**: Enable `m_PrefilteringModeDeferredRendering: 1` in `PC_RPAsset.asset`.

#### F10 — Struct Allocation in Hot Path (`FirstPersonController.Move`)
- **Category**: CPU / Micro-Optimization (Low Severity)
- **Root Cause**: `FirstPersonController.cs` instantiates `new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude` every frame.
- **Action Plan**: Refactor to `sqrMagnitude` comparison against squared threshold speed.

#### F11 — `GameObject.FindGameObjectWithTag` in Awake
- **Category**: CPU / Startup Overhead (Low Severity)
- **Root Cause**: `FirstPersonController.cs` uses tag search on scene awake.
- **Action Plan**: Replace tag search with serialized camera reference or cached `Camera.main`.

#### F19 — Viewport Point to Ray Evaluated Unconditionally
- **Category**: CPU / Raycast Frequency (Low Severity)
- **Root Cause**: `PlayerInteractor.cs` computes `ViewportPointToRay` every frame while empty-handed.
- **Resolution Status**: Retained by design to support dynamic HUD prompt updates ("Press E to Pick Up"). Per-frame lookup overhead is neutralized by F2 collider instance ID caching.

---

# 3. Resolved Optimizations & Architectural Wins Archive

All core script hot paths, input pipelines, and interaction physics have been audited, refactored, and permanently verified:

| ID | Title | Resolved Date | Architectural Resolution Summary |
|---|---|---|---|
| **F1** | Legacy Input API Coexistence | 2026-09-01 | Replaced legacy `Input.GetKeyDown(KeyCode.E)` with `InputActionReference.action.WasPressedThisFrame()` wired to the New Input System with clean `OnEnable`/`OnDisable` lifecycle handling. |
| **F2** | Per-Frame `GetComponent<IInteractable>` Lookup | 2026-09-01 | Implemented collider instance ID cache (`_lastHitInstanceId`). `GetComponent<IInteractable>()` executes only when target collider changes, eliminating 60–144 redundant lookups per second. |
| **F3** | Redundant `GetComponent<Rigidbody>` on Pickup/Drop | 2026-09-01 | Cached `Rigidbody` and `Collider` on pickup. Carried collider disabled while held to eliminate CharacterController prop-surfing; `Rigidbody.WakeUp()` invoked on drop to prevent kinematic sleep bugs. |
| **F12** | Per-Frame Transform Position/Rotation Writes | 2026-09-01 | Replaced per-frame coordinate writes with `SetParent(holdPosition)` on pickup and `SetParent(null)` on drop. Transform updates execute natively in C++ hierarchy passes with zero C# writes. |
| **F20** | Native C++ Animator Replaces C# Update Lerp | 2026-09-10 | Delegated prop animations (broom sweep) to Unity's native C++ `Animator` and `BroomSweep.anim`. C# triggers state changes once via pre-hashed `Animator.StringToHash` integers, avoiding managed Transform dirtying. |
| **F21** | Animator vs Rigidbody State Conflict | 2026-09-10 | Resolved Animator Idle state overriding gravity by synchronizing `Animator.enabled` with `IInteractable` lifecycle (`Awake`: disabled, `OnInteract`: enabled, `OnDrop`: reset and disabled). |

---

# 4. Profiling & Verification Protocol

When validating active optimization items or benchmarking future production stages, execute this standardized protocol:

### Baseline Measurement Checklist
1. **CPU PlayerLoop Baseline**: Record a 60-second capture using the Unity Profiler. Log averages for:
   - `PlayerLoop` total time (ms)
   - `PlayerInteractor.Update` (ms)
   - `SimulationManager.Update` / `Tick` (ms)
   - `Physics.Processing` / broadphase execution time (ms)
   - Managed GC Allocations per frame (target: **0 B in steady state**)
2. **GPU & Draw Call Baseline**:
   - Total SetPass calls and Draw calls via Game View Statistics
   - Frame render time via Unity Frame Debugger
   - Shadow pass caster counts and SSAO compute time
3. **VRAM & Texture Allocations**:
   - Total texture memory via Unity Memory Profiler (before and after F14 Mipmap streaming).

### Testing Verification Matrix

| Validation Phase | Primary Target | Verification Tool | Success Criteria |
|---|---|---|---|
| **Physics Sparsity (F4)** | Broadphase pair reduction | Unity Profiler (`Physics.Processing`) | ≥30% decrease in physics processing time with 50+ rigidbodies. |
| **Frustum Culling (F5, F6)** | Draw call & shadow culling | Unity Frame Debugger | Excludes geometry beyond 250m; debug/UI layers omitted from main camera. |
| **SSAO Half-Res (F7)** | Render pass fill rate | Frame Debugger / Profiler (GPU) | SSAO pass executes at 50% target dimensions; frame savings ~0.5 ms. |
| **Frame Rate Cap (F9)** | Thermal & frame pacing | Hardware monitor / Profiler | Framerate locked to refresh rate / target FPS; zero screen tearing. |
| **Interaction Hot Path (F1-F3)** | Raycast & carry stability | Console / Memory Profiler | Zero GC allocations during continuous look-at and pick-up/drop cycles. |
