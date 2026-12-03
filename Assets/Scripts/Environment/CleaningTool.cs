// =============================================================================
// CleaningTool.cs
// Iron Legacy: Industrial Rise
// Phase 3.4 — Workshop Cleaning
// =============================================================================
//
// PURPOSE:
//   A pickupable tool (e.g., a broom or mop) that the player carries to clean
//   the workshop. Implements IInteractable with IsPickupable = true so
//   PlayerInteractor can parent it to the hold position.
//
//   While held (OnHold()), it periodically runs Physics.OverlapSphereNonAlloc
//   against the Debris layer. Any Debris components found in the pre-allocated
//   buffer are cleaned via Debris.Clean().
//
// ZERO-GC GUARANTEE:
//   • OverlapSphereNonAlloc writes into a fixed-size Collider[] allocated once
//     in Awake() — zero per-frame heap allocation.
//   • GetComponent<Debris>() is called only on each collider hit, not every
//     frame. Results are NOT cached between sweeps because Debris objects are
//     destroyed after cleaning, invalidating any cached reference.
//   • The sweep timer uses a float field incremented by Time.deltaTime with no
//     string formatting or boxing on the hot path.
//
// =============================================================================

using UnityEngine;
using UnityEngine.InputSystem;

namespace IronLegacy.Environment
{
    /// <summary>
    /// Pickupable IInteractable cleaning tool. While carried via
    /// <see cref="OnHold"/>, periodically sweeps nearby Debris objects
    /// using <see cref="Physics.OverlapSphereNonAlloc"/> and cleans them.
    /// </summary>
    public class CleaningTool : MonoBehaviour, IInteractable
    {
        // ── Inspector ─────────────────────────────────────────────────────────

        [Header("Animation")]
        [Tooltip("Animator component that drives the sweeping motion clip. " +
                 "Assign via the BroomAnimationBuilder editor tool or manually. " +
                 "Must have a Trigger parameter named 'Sweep'.")]
        [SerializeField] private Animator _animator;

        [Header("Sweep Settings")]
        [Tooltip("Radius of the cleaning sweep sphere (world units).")]
        [SerializeField] private float _sweepRadius = 1.2f;

        [Tooltip("Sweeps per second while the tool is being held.")]
        [Range(0.5f, 10f)]
        [SerializeField] private float _sweepsPerSecond = 2f;

        [Tooltip("Layer mask for Debris physics colliders. " +
                 "Must contain ONLY the Debris layer to avoid false positives.")]
        [SerializeField] private LayerMask _debrisLayer;

        [Tooltip("Maximum number of Debris colliders the buffer can hold per sweep. " +
                 "Increase if sweeping large piles; each extra slot costs one Collider reference.")]
        [SerializeField] private int _bufferSize = 8;

        [Header("Interaction")]
        [Tooltip("Prompt shown in the HUD when the player looks at the tool.")]
        [SerializeField] private string _interactionPrompt = "[ E ]  Pick Up Cleaning Tool";

        // ── Pre-allocated sweep buffer ────────────────────────────────────────
        // Allocated once in Awake — OverlapSphereNonAlloc writes into this
        // array without touching the heap on subsequent calls.
        private Collider[] _hitBuffer;

        // ── Sweep timer ───────────────────────────────────────────────────────
        // Seconds elapsed since the last sweep. Compared against (1/_sweepsPerSecond).
        // Reset when a sweep fires — no coroutine, no allocation.
        private float _sweepTimer;

        // Precomputed interval avoids a per-frame division in OnHold().
        private float _sweepInterval;

        // ── Cached Animator parameter hash ────────────────────────────────────
        // Hashing the parameter name once avoids repeated string→hash lookups
        // inside OnHold(). Animator.StringToHash is O(n) on the string length;
        // this reduces it to a single int comparison at the call site.
        private static readonly int SweepTriggerHash = Animator.StringToHash("Sweep");

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void Awake()
        {
            // Allocate the buffer once. Size is controlled by the designer in the Inspector.
            _hitBuffer    = new Collider[_bufferSize];
            _sweepInterval = 1f / Mathf.Max(_sweepsPerSecond, 0.01f);

            // Cache Animator if not wired in the Inspector (graceful self-fetch).
            if (_animator == null)
                _animator = GetComponent<Animator>();

            // Disable the Animator at startup so it does not continuously evaluate
            // the Idle state and force localEulerAngles to (0,0,0) via Write Defaults.
            // This allows the non-kinematic Rigidbody to fall freely when the tool
            // is lying on the ground. The Animator is re-enabled in OnInteract().
            if (_animator != null)
                _animator.enabled = false;
        }

        // ── IInteractable ─────────────────────────────────────────────────────

        /// <summary>
        /// The cleaning tool can be picked up and carried by the player.
        /// </summary>
        public bool IsPickupable => true;

        /// <summary>
        /// Returns the HUD interaction prompt for this tool.
        /// </summary>
        public string GetInteractionPrompt() => _interactionPrompt;

        /// <summary>
        /// Called by PlayerInteractor when the player presses E on the tool.
        /// Enables the Animator so the sweep trigger can fire while the tool
        /// is held. Pickup parenting is handled by PlayerInteractor after this returns.
        /// </summary>
        public void OnInteract()
        {
            // Re-enable the Animator now that the object is about to be carried.
            // The Animator is safe to run here because the Rigidbody will be set
            // kinematic by PlayerInteractor immediately after this call returns,
            // removing any Animator vs. physics conflict for the duration of the hold.
            if (_animator != null)
                _animator.enabled = true;
        }

        /// <summary>
        /// Called every frame by PlayerInteractor while the tool is carried.
        /// Runs a timed <see cref="Physics.OverlapSphereNonAlloc"/> sweep and
        /// cleans any <see cref="Debris"/> found within range.
        /// </summary>
        public void OnHold()
        {
            if (Mouse.current == null) return;

            // ── Sweep Animation Trigger (one-shot, zero-allocation) ────────────
            // Detected on WasPressedThisFrame so the trigger fires once per click,
            // not every frame. SetTrigger(int) uses the pre-hashed int to avoid
            // string allocation. The Animator state machine drives all subsequent
            // transform motion — no C# lerp, no per-frame TransformChangeDispatch.
            if (Mouse.current.leftButton.wasPressedThisFrame && _animator != null)
            {
                _animator.SetTrigger(SweepTriggerHash);
            }

            // ── Debris Cleaning (only while button is held) ────────────────────
            // Cleaning logic still requires the button to be held so the player
            // must actively keep sweeping to collect debris.
            if (!Mouse.current.leftButton.isPressed) return;

            _sweepTimer += Time.deltaTime;

            if (_sweepTimer < _sweepInterval) return;

            // Reset before the sweep so frame-time drift doesn't accumulate.
            _sweepTimer = 0f;

            PerformSweep();
        }

        /// <summary>
        /// Called by PlayerInteractor when the player drops the tool.
        /// Disables the Animator so Write Defaults can no longer force
        /// localEulerAngles to (0,0,0), releasing full control to the
        /// non-kinematic Rigidbody so the broom falls naturally with gravity.
        /// Also resets the sweep timer and clears any pending Sweep trigger.
        /// </summary>
        public void OnDrop()
        {
            _sweepTimer = 0f;

            if (_animator != null)
            {
                // Reset any pending Sweep trigger so it doesn't fire immediately
                // on the next pickup if the player drops mid-animation.
                _animator.ResetTrigger(SweepTriggerHash);

                // Disabling the Animator releases its grip on the transform.
                // The Rigidbody (now non-kinematic, set by PlayerInteractor)
                // will take over immediately and apply gravity correctly.
                _animator.enabled = false;
            }
        }

        // ── Private: Sweep Logic ──────────────────────────────────────────────

        /// <summary>
        /// Performs a single Non-Alloc sphere overlap at the tool's current
        /// world position. For each collider hit, retrieves the
        /// <see cref="Debris"/> component and calls <see cref="Debris.Clean"/>.
        /// </summary>
        private void PerformSweep()
        {
            // OverlapSphereNonAlloc writes results into _hitBuffer and returns
            // the count of colliders found (capped at _hitBuffer.Length).
            // Zero heap allocation — same buffer is reused every sweep.
            int hitCount = Physics.OverlapSphereNonAlloc(
                transform.position, _sweepRadius, _hitBuffer, _debrisLayer);

            for (int i = 0; i < hitCount; i++)
            {
                // GetComponent is called once per hit, not every frame.
                // The result is NOT cached because Debris.Clean() destroys the
                // GameObject, invalidating any cached Debris reference.
                Debris debris = _hitBuffer[i].GetComponent<Debris>();

                if (debris != null)
                {
                    debris.Clean();
                }

                // Null the buffer slot after use to release the Collider
                // reference, preventing the GC from keeping the destroyed
                // GameObject alive through the array entry.
                _hitBuffer[i] = null;
            }
        }

#if UNITY_EDITOR
        // ── Editor Visualization ──────────────────────────────────────────────

        /// <summary>
        /// Draws the sweep radius as a wire sphere in the Scene view for easy
        /// tuning. Editor-only — stripped from builds.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, _sweepRadius);
        }
#endif
    }
}
