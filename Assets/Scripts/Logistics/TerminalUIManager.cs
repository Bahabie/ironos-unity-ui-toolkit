// =============================================================================
// TerminalUIManager.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — IronOS Terminal UI Layer
// =============================================================================
//
// PURPOSE:
//   Visual / UI controller for the IronOS 2D canvas.  While TerminalManager
//   (Phase 3.2) handles session state (input maps, cursor, canvas root), this
//   class is responsible for:
//     • Listening to TerminalInteractable.OnTerminalOpened / OnTerminalClosed.
//     • Showing/hiding individual app panels (Orders, Supplies, Upgrades) inside
//       the IronOS sidebar navigation.
//     • Listening for the ESC InputAction and calling
//       TerminalInteractable.RaiseTerminalClosed() — the single authoritative
//       close pathway.
//     • Resetting UI state (active app, scroll positions) on open/close.
//
// LAPSED LISTENER COMPLIANCE:
//   ALL event subscriptions are registered in OnEnable and deregistered in
//   OnDisable.  No subscription is ever made in Start(), Awake(), or
//   one-shot methods.  This prevents the Lapsed Listener memory-leak pattern
//   where a destroyed subscriber keeps a static event alive.
//
// ZERO-ALLOCATION RULE:
//   No string allocations, no LINQ, no Dictionaries in hot paths.
//   Panel switching uses a pre-allocated array of GameObjects indexed by the
//   AppPanel enum (byte cast).  App tab buttons are wired once in
//   BuildPanelArray().
//
// SETUP (Inspector):
//   1. Assign each app panel root (ordersPanel, suppliesPanel, upgradesPanel).
//   2. Assign the ESC InputActionReference from the UI action map.
//   3. Place this component on the terminal canvas root or a child manager object.
//   4. Wire sidebar tab button OnClick events to ShowOrders / ShowSupplies /
//      ShowUpgrades via the Inspector.
//
// =============================================================================

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IronLegacy.Logistics
{
    // ── App Panel Enum ────────────────────────────────────────────────────────
    //
    // Byte-sized enum keeps the panel index array cache-line-friendly.
    // The int cast in SwitchToPanel() is the only cast in the hot path.
    //
    /// <summary>
    /// Enumerates the sidebar applications available in IronOS.
    /// The integer value maps 1-to-1 to the <see cref="TerminalUIManager._panels"/>
    /// array so panel switching is an O(1) array read — no Dictionary lookup.
    /// </summary>
    public enum AppPanel : byte
    {
        Orders   = 0,
        Supplies = 1,
        Upgrades = 2,
    }

    /// <summary>
    /// UI-layer controller for the IronOS 2D canvas.
    /// Subscribes to <see cref="TerminalInteractable.OnTerminalOpened"/> and
    /// <see cref="TerminalInteractable.OnTerminalClosed"/> to show/hide panels
    /// and handles the ESC close shortcut via the New Input System.
    /// </summary>
    public class TerminalUIManager : MonoBehaviour
    {
        // ── Inspector References — App Panels ────────────────────────────────

        [Header("App Panels")]
        [Tooltip("Root GameObject for the Orders app panel.")]
        [SerializeField] private GameObject _ordersPanel;

        [Tooltip("Root GameObject for the Supplies / Shop panel.")]
        [SerializeField] private GameObject _suppliesPanel;

        [Tooltip("Root GameObject for the Upgrades panel.")]
        [SerializeField] private GameObject _upgradesPanel;

        // ── Inspector References — Input ─────────────────────────────────────

        [Header("Input")]
        [Tooltip("InputActionReference bound to the ESC / Cancel action in the UI map. " +
                 "Assign from the project's .inputactions asset.")]
        [SerializeField] private InputActionReference _closeAction;

        // ── Internal State ───────────────────────────────────────────────────

        /// <summary>
        /// Flat array of panel roots indexed by <see cref="AppPanel"/> cast to int.
        /// Populated once in <see cref="BuildPanelArray"/> — zero per-frame allocation.
        /// </summary>
        private GameObject[] _panels;

        /// <summary>Currently active panel. Initialised to Orders on each open.</summary>
        private AppPanel _activePanel;

        private bool _isOpen;

        // ── Events ───────────────────────────────────────────────────────────

        /// <summary>
        /// Fired when the active IronOS app tab changes.
        /// Payload is the newly activated <see cref="AppPanel"/>.
        /// Tab button visuals subscribe here to update their highlight state.
        /// </summary>
        public event Action<AppPanel> OnAppPanelChanged;

        // ── Lifecycle ────────────────────────────────────────────────────────

        private void Awake()
        {
            BuildPanelArray();
        }

        /// <summary>
        /// Registers all event subscriptions.
        /// Called by Unity whenever this component is enabled.
        /// LAPSED LISTENER RULE: all subscriptions live here — never in Start().
        /// </summary>
        private void OnEnable()
        {
            TerminalInteractable.OnTerminalOpened += HandleTerminalOpened;
            TerminalInteractable.OnTerminalClosed += HandleTerminalClosed;

            // Subscribe to the ESC / Cancel input action so the player can
            // dismiss the terminal without a dedicated close button.
            if (_closeAction != null && _closeAction.action != null)
            {
                _closeAction.action.performed += HandleClosePerformed;
                _closeAction.action.Enable();
            }
        }

        /// <summary>
        /// Removes all event subscriptions.
        /// Called by Unity whenever this component is disabled or destroyed.
        /// LAPSED LISTENER RULE: mirrors OnEnable exactly — one subscribe per
        /// unsubscribe, same delegate instance.
        /// </summary>
        private void OnDisable()
        {
            TerminalInteractable.OnTerminalOpened -= HandleTerminalOpened;
            TerminalInteractable.OnTerminalClosed -= HandleTerminalClosed;

            if (_closeAction != null && _closeAction.action != null)
            {
                _closeAction.action.performed -= HandleClosePerformed;
            }
        }

        // ── Event Handlers ───────────────────────────────────────────────────

        /// <summary>
        /// Responds to <see cref="TerminalInteractable.OnTerminalOpened"/>.
        /// Resets the UI state and reveals the default app panel (Orders).
        /// </summary>
        private void HandleTerminalOpened()
        {
            if (_isOpen) return;
            _isOpen = true;

            // Always land on the Orders panel when the terminal is opened.
            SwitchToPanel(AppPanel.Orders);

            Debug.Log("[TerminalUIManager] Terminal opened — showing Orders panel.");
        }

        /// <summary>
        /// Responds to <see cref="TerminalInteractable.OnTerminalClosed"/>.
        /// Hides all panels and marks the terminal as closed.
        /// </summary>
        private void HandleTerminalClosed()
        {
            if (!_isOpen) return;
            _isOpen = false;

            // Deactivate all panels so none is visible in the background.
            HideAllPanels();

            Debug.Log("[TerminalUIManager] Terminal closed — all panels hidden.");
        }

        /// <summary>
        /// Responds to the ESC / Cancel InputAction (performed phase).
        /// Raises <see cref="TerminalInteractable.RaiseTerminalClosed"/> which is
        /// the single authoritative close pathway — TerminalManager also reacts to it.
        /// </summary>
        private void HandleClosePerformed(InputAction.CallbackContext context)
        {
            if (!_isOpen) return;

            // Raise the static event so both TerminalManager (session layer)
            // and TerminalUIManager (visual layer) react through their own handlers.
            TerminalInteractable.RaiseTerminalClosed();
        }

        // ── Public API — Sidebar Navigation ─────────────────────────────────

        /// <summary>
        /// Activates <paramref name="panel"/> and deactivates all others.
        /// Wire sidebar tab buttons to call this directly via UnityEvent or
        /// through a thin wrapper that passes the enum value.
        /// </summary>
        /// <param name="panel">The panel to switch to.</param>
        public void SwitchToPanel(AppPanel panel)
        {
            _activePanel = panel;

            int target = (int)panel;

            // O(1) loop over the fixed-size array — no allocations.
            for (int i = 0; i < _panels.Length; i++)
            {
                if (_panels[i] != null)
                {
                    _panels[i].SetActive(i == target);
                }
            }

            OnAppPanelChanged?.Invoke(panel);

            Debug.Log($"[TerminalUIManager] Switched to panel: {panel}");
        }

        // Convenience wrappers for Unity Inspector UnityEvent bindings
        // (UnityEvent cannot serialize enum arguments directly).

        /// <summary>Switch to the Orders app panel. Bind to sidebar tab button OnClick.</summary>
        public void ShowOrders()   => SwitchToPanel(AppPanel.Orders);

        /// <summary>Switch to the Supplies shop panel. Bind to sidebar tab button OnClick.</summary>
        public void ShowSupplies() => SwitchToPanel(AppPanel.Supplies);

        /// <summary>Switch to the Upgrades panel. Bind to sidebar tab button OnClick.</summary>
        public void ShowUpgrades() => SwitchToPanel(AppPanel.Upgrades);

        // ── Helpers ──────────────────────────────────────────────────────────

        /// <summary>
        /// Builds the panel-root array once in <see cref="Awake"/> so panel
        /// switching is an O(1) indexed lookup with zero runtime allocation.
        /// </summary>
        private void BuildPanelArray()
        {
            // Array length must equal the number of AppPanel values.
            // Update this if you add a new panel.
            _panels = new GameObject[3]
            {
                _ordersPanel,    // index 0 → AppPanel.Orders
                _suppliesPanel,  // index 1 → AppPanel.Supplies
                _upgradesPanel,  // index 2 → AppPanel.Upgrades
            };
        }

        /// <summary>
        /// Deactivates all panel roots unconditionally.
        /// Called on terminal close to ensure a clean visual state.
        /// </summary>
        private void HideAllPanels()
        {
            for (int i = 0; i < _panels.Length; i++)
            {
                if (_panels[i] != null)
                {
                    _panels[i].SetActive(false);
                }
            }
        }
    }
}
