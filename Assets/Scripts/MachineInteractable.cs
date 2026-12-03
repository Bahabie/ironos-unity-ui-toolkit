// =============================================================================
// MachineInteractable.cs
// Iron Legacy: Industrial Rise
// Stage 3.1 — Physical Machines & Interaction UI
// =============================================================================
//
// PURPOSE:
//   Adapter between the PlayerInteractor raycast system and the MachineUI panel.
//   Implements IInteractable so the player can look at a machine and press E
//   to toggle its status panel. The machine itself is NOT pickupable —
//   IsPickupable returns false, preventing PlayerInteractor from parenting
//   the machine to the hold position.
//
// =============================================================================

using UnityEngine;

namespace IronLegacy.Visuals
{
    /// <summary>
    /// Routes PlayerInteractor 'E' press to toggle the <see cref="MachineUI"/>
    /// panel. Placed on a machine's collider GameObject (must be on the
    /// interactableLayer). The machine is non-pickupable — pressing E only
    /// opens/closes the UI.
    /// </summary>
    public class MachineInteractable : MonoBehaviour, IInteractable
    {
        [Header("Machine UI")]
        [Tooltip("The MachineUI panel to toggle when the player interacts.")]
        [SerializeField] private MachineUI _machineUI;

        // Pre-allocated prompt string — no runtime string allocation.
        private const string k_InteractionPrompt = "[ E ]  Open Machine";

        // ── IInteractable Implementation ──────────────────────────────────

        /// <summary>
        /// Machines are fixed objects — they cannot be picked up or carried.
        /// </summary>
        public bool IsPickupable => false;

        /// <summary>
        /// Returns the HUD prompt displayed when the player looks at this machine.
        /// </summary>22
        public string GetInteractionPrompt()
        {
            return k_InteractionPrompt;
        }

        /// <summary>
        /// Called once when the player presses E. Toggles the MachineUI panel.
        /// </summary>
        public void OnInteract()
        {
            if (_machineUI != null)
            {
                _machineUI.Toggle();
            }
        }

        /// <summary>
        /// No-op. Machines cannot be held.
        /// </summary>
        public void OnHold() { }

        /// <summary>
        /// No-op. Machines cannot be dropped.
        /// </summary>
        public void OnDrop() { }
    }
}
