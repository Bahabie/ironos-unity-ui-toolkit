// =============================================================================
// TerminalInteractable.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 — PC Terminal & Order System
// Phase 3.9e — Workshop cleanliness requirement removed (gameplay flow improvement)
// =============================================================================
//
// PURPOSE:
//   IInteractable adapter placed on the PC terminal's collider GameObject.
//   When the player looks at the monitor and presses E, OnInteract() fires
//   OnTerminalOpened unconditionally — no cleanliness gate.
//
// PLACEMENT:
//   Attach to the child collider GameObject of the PC terminal prop.
//   The GameObject must be on the interactableLayer mask used by PlayerInteractor.
//
// =============================================================================

using UnityEngine;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Routes the PlayerInteractor 'E' press to open the PC terminal UI.
    /// The terminal is non-pickupable — interaction only toggles the UI.
    /// Raises <see cref="OnTerminalOpened"/> unconditionally so
    /// <see cref="TerminalManager"/> can switch input maps and unlock the cursor.
    /// </summary>
    public class TerminalInteractable : MonoBehaviour, IInteractable
    {
        // ── Events ───────────────────────────────────────────────────────────

        /// <summary>
        /// Fired once when the player successfully interacts with this terminal.
        /// TerminalManager subscribes to this to handle input-map switching and
        /// cursor management. Using a static event avoids a direct scene reference.
        /// </summary>
        public static event System.Action OnTerminalOpened;

        /// <summary>
        /// Fired when the terminal UI requests to be closed (e.g., ESC pressed).
        /// TerminalManager subscribes to revert input and cursor state.
        /// Declared here so that terminal UI components (buttons, ESC handler)
        /// have a single authoritative place to raise the close event.
        /// </summary>
        public static event System.Action OnTerminalClosed;

        // OnTerminalBlocked removed — Phase 3.9e: cleanliness gate shelved.

        // ── Prompts ──────────────────────────────────────────────────────────

        // Pre-allocated prompt string — zero runtime string allocation.
        private const string k_InteractionPrompt = "[ E ]  Access Terminal";

        // ── IInteractable ────────────────────────────────────────────────────

        /// <summary>
        /// The PC terminal is a fixed prop — it cannot be picked up or carried.
        /// </summary>
        public bool IsPickupable => false;

        /// <summary>
        /// Returns the HUD prompt shown when the player looks at the terminal.
        /// </summary>
        public string GetInteractionPrompt() => k_InteractionPrompt;

        /// <summary>
        /// Called once when the player presses E on the terminal.
        /// Opens the terminal unconditionally.
        /// </summary>
        public void OnInteract() => OnTerminalOpened?.Invoke();

        /// <summary>
        /// No-op: the terminal cannot be held.
        /// </summary>
        public void OnHold() { }

        /// <summary>
        /// No-op: the terminal cannot be dropped.
        /// </summary>
        public void OnDrop() { }

        // ── Public API for UI close buttons / ESC handler ────────────────────

        /// <summary>
        /// Call this from UI scripts (e.g., a "Close" button or ESC InputAction)
        /// to notify TerminalManager that the terminal should be dismissed.
        /// </summary>
        public static void RaiseTerminalClosed()
        {
            OnTerminalClosed?.Invoke();
        }
    }
}
