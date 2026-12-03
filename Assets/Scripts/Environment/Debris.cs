// =============================================================================
// Debris.cs
// Iron Legacy: Industrial Rise
// Phase 3.4 — Workshop Cleaning
// =============================================================================
//
// PURPOSE:
//   Represents a single piece of dirt, scrap, or clutter in the workshop.
//   When Clean() is called (by CleaningTool's OverlapSphereNonAlloc scan),
//   it contributes CleanValue points to WorkshopManager and removes itself
//   from the scene. No FindObjectOfType, no string lookup.
//
// ZERO-GC:
//   Clean() is called via a cached Debris reference obtained from the
//   pre-allocated Collider[] buffer in CleaningTool — GetComponent is only
//   called once per collider entry, not every frame.
//
// =============================================================================

using UnityEngine;

namespace IronLegacy.Environment
{
    /// <summary>
    /// A piece of workshop debris that can be cleaned by a
    /// <see cref="CleaningTool"/>. Contributes <see cref="CleanValue"/> points
    /// to <see cref="WorkshopManager.CleanlinessScore"/> when cleaned.
    /// </summary>
    public class Debris : MonoBehaviour
    {
        // ── Inspector ─────────────────────────────────────────────────────────

        [Header("Cleanliness Value")]
        [Tooltip("Cleanliness points granted to WorkshopManager when this debris is cleaned.")]
        [Min(1)]
        [SerializeField] private int _cleanValue = 10;

        /// <summary>Points contributed to cleanliness when this debris is cleaned.</summary>
        public int CleanValue => _cleanValue;

        // ── State guard ───────────────────────────────────────────────────────

        // Prevents Clean() from being invoked twice if two simultaneous
        // OverlapSphere calls (unlikely but possible) both find this collider.
        private bool _isCleaned;

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Cleans this debris: notifies <see cref="WorkshopManager"/> and
        /// destroys this GameObject. Safe to call from any context — guarded
        /// against double-invocation by <see cref="_isCleaned"/>.
        /// </summary>
        public void Clean()
        {
            if (_isCleaned) return;
            _isCleaned = true;

            // Contribute cleanliness score before destroying so the manager
            // event fires while the object is still alive (avoids null refs
            // in subscribers that might query the Debris position for VFX).
            if (WorkshopManager.Instance != null)
            {
                WorkshopManager.Instance.AddCleanliness(_cleanValue);
            }
            else
            {
                Debug.LogWarning(
                    "[Debris] WorkshopManager.Instance is null — cleanliness not recorded.", this);
            }

            // Destroy last so any completion VFX spawned in the WorkshopManager
            // event can still sample this object's world position.
            Destroy(gameObject);
        }
    }
}
