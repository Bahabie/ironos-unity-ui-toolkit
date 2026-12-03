// =============================================================================
// TerminalUI.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 — PC Terminal & Order System
// =============================================================================
//
// PURPOSE:
//   Event-driven UI panel for the PC terminal. Reacts to static events fired by
//   TerminalInteractable — it never polls in Update(). All text updates use
//   TextMeshProUGUI.SetText() overloads that bypass string allocation.
//
// LAPSED LISTENER RULE:
//   All static event subscriptions are made in OnEnable (using the
//   remove-then-add guard to prevent double-subscription) and torn down
//   in OnDisable. This mirrors MachineUI.cs and MachineVisuals.cs patterns.
//
// ZERO-GC TEXT:
//   PopulateOrderData() writes item name via SetText(string), quantity via
//   SetText("{0}", int), and reward via SetText("{0}", int). No string
//   concatenation or string.Format calls exist in the runtime display path.
//
// =============================================================================

using UnityEngine;
using TMPro;
using IronLegacy.Logistics;

namespace IronLegacy.Visuals
{
    /// <summary>
    /// Event-driven UI component that renders the active <see cref="OrderSO"/>
    /// on the PC terminal panel. Subscribes to
    /// <see cref="TerminalInteractable.OnTerminalOpened"/> and
    /// <see cref="TerminalInteractable.OnTerminalClosed"/> to manage its own
    /// visibility, following the Lapsed Listener safe pattern.
    /// </summary>
    public class TerminalUI : MonoBehaviour
    {
        // ── Inspector — Panel Root ────────────────────────────────────────────

        [Header("Panel Root")]
        [Tooltip("Root GameObject of the entire terminal UI panel. " +
                 "Activated on open, deactivated on close. " +
                 "Should be the same object assigned to TerminalManager._terminalUIRoot.")]
        [SerializeField] private GameObject _panelRoot;

        // ── Inspector — Order Display ─────────────────────────────────────────

        [Header("Order Display")]
        [Tooltip("Displays the item name from OrderSO.Item.ItemName.")]
        [SerializeField] private TextMeshProUGUI _itemNameText;

        [Tooltip("Displays the required quantity from OrderSO.RequiredQuantity.")]
        [SerializeField] private TextMeshProUGUI _quantityText;

        [Tooltip("Displays the cash reward from OrderSO.RewardMoney.")]
        [SerializeField] private TextMeshProUGUI _rewardText;

        [Header("Active Order")]
        [Tooltip("The order currently loaded into the terminal. " +
                 "Assign in the Inspector for a static order, or set at runtime " +
                 "via SetOrder() when an OrderManager pushes a new order.")]
        [SerializeField] private OrderSO _currentOrder;

        // ── Pre-cached format tokens ──────────────────────────────────────────
        // SetText(string, int) requires a literal format string. Storing them
        // as const avoids any runtime string construction.

        private const string k_QuantityFormat = "Qty: {0}";
        private const string k_RewardFormat   = "Reward: ${0}";
        private const string k_NoOrder        = "— No active order —";

        // ── Lapsed Listener: OnEnable ─────────────────────────────────────────

        private void OnEnable()
        {
            // Remove-then-add guard: prevents duplicate subscriptions if
            // OnEnable fires more than once without an intervening OnDisable
            // (e.g., script recompile in Play Mode).
            TerminalInteractable.OnTerminalOpened -= HandleTerminalOpened;
            TerminalInteractable.OnTerminalOpened += HandleTerminalOpened;

            TerminalInteractable.OnTerminalClosed -= HandleTerminalClosed;
            TerminalInteractable.OnTerminalClosed += HandleTerminalClosed;
        }

        // ── Lapsed Listener: OnDisable ────────────────────────────────────────

        private void OnDisable()
        {
            TerminalInteractable.OnTerminalOpened -= HandleTerminalOpened;
            TerminalInteractable.OnTerminalClosed -= HandleTerminalClosed;
        }

        // ── Event Handlers ────────────────────────────────────────────────────

        /// <summary>
        /// Fired by <see cref="TerminalInteractable.OnTerminalOpened"/>.
        /// Shows the panel and renders the current order data.
        /// </summary>
        private void HandleTerminalOpened()
        {
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(true);
            }

            // Populate order data immediately so the player sees fresh data
            // the instant the terminal opens, not one frame later.
            PopulateOrderData(_currentOrder);
        }

        /// <summary>
        /// Fired by <see cref="TerminalInteractable.OnTerminalClosed"/>.
        /// Hides the panel — no teardown of order data needed.
        /// </summary>
        private void HandleTerminalClosed()
        {
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }
        }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Loads a new order into the terminal. Call this from an OrderManager
        /// when a new order is assigned. Immediately refreshes displayed text
        /// if the terminal is currently open.
        /// </summary>
        /// <param name="order">The order to display; may be null to clear.</param>
        public void SetOrder(OrderSO order)
        {
            _currentOrder = order;

            // Only repaint if the panel is currently visible.
            if (_panelRoot != null && _panelRoot.activeSelf)
            {
                PopulateOrderData(_currentOrder);
            }
        }

        /// <summary>
        /// Called by the UI "Close" button (wire via UnityEvent in the Inspector).
        /// Raises <see cref="TerminalInteractable.OnTerminalClosed"/> so that both
        /// <see cref="TerminalManager"/> and this <see cref="TerminalUI"/> react
        /// symmetrically through the event bus — no direct cross-component calls.
        /// </summary>
        public void OnCloseButtonClicked()
        {
            TerminalInteractable.RaiseTerminalClosed();
        }

        /// <summary>
        /// Called when the player clicks the "Accept" button for the displayed order.
        /// Guards against accepting a new order while one is already active, then
        /// delegates to <see cref="OrderManager.Instance"/> which owns all economy
        /// state — TerminalUI never mutates order data directly.
        /// </summary>
        /// <param name="order">The order the player is accepting.</param>
        public void OnAcceptOrderClicked(OrderSO order)
        {
            if (order == null)
            {
                Debug.LogWarning("[TerminalUI] OnAcceptOrderClicked called with null order.");
                return;
            }

            // Guard: prevent accepting a new order while one is still active.
            // OrderManager.ActiveOrder is null only when the manager is idle.
            if (OrderManager.Instance != null && OrderManager.Instance.ActiveOrder != null)
            {
                Debug.LogWarning(
                    "[TerminalUI] Cannot accept a new order — current order still active. " +
                    $"(ActiveOrder ItemHash={OrderManager.Instance.ActiveOrder.ItemHash})");
                return;
            }

            // Forward to the economy authority — no local state mutation here.
            if (OrderManager.Instance != null)
            {
                OrderManager.Instance.AcceptOrder(order);
            }
            else
            {
                Debug.LogError(
                    "[TerminalUI] OrderManager.Instance is null. " +
                    "Ensure an OrderManager exists in the scene.");
            }
        }

        // ── Private: Zero-GC Text Population ─────────────────────────────────

        /// <summary>
        /// Writes all order fields to their TMP labels using allocation-free
        /// <see cref="TextMeshProUGUI.SetText"/> overloads.
        /// <para>
        /// <b>Zero-GC guarantee</b>: <c>SetText(string, int)</c> uses TMP's
        /// internal int-to-char conversion, bypassing <c>int.ToString()</c> and
        /// avoiding any heap allocation. The item name is a field read from the
        /// ScriptableObject — no concatenation occurs.
        /// </para>
        /// </summary>
        /// <param name="order">The order to render; passing null clears all fields.</param>
        private void PopulateOrderData(OrderSO order)
        {
            if (order == null || order.Item == null)
            {
                // Clear all labels to a safe empty-state string.
                if (_itemNameText != null) _itemNameText.SetText(k_NoOrder);
                if (_quantityText  != null) _quantityText.SetText(string.Empty);
                if (_rewardText    != null) _rewardText.SetText(string.Empty);
                return;
            }

            // Item name — direct string field read, no allocation beyond the
            // ScriptableObject's own managed string field.
            if (_itemNameText != null)
            {
                _itemNameText.SetText(order.Item.ItemName);
            }

            // Required quantity — SetText(string, int) uses TMP's zero-alloc
            // integer formatter; k_QuantityFormat is a compile-time const.
            if (_quantityText != null)
            {
                _quantityText.SetText(k_QuantityFormat, order.RequiredQuantity);
            }

            // Reward money — same zero-alloc path as quantity.
            if (_rewardText != null)
            {
                _rewardText.SetText(k_RewardFormat, order.RewardMoney);
            }
        }
    }
}
