// =============================================================================
// SuppliesAppPresenter.cs
// Iron Legacy: Industrial Rise
// Phase 3.6c — App Integration
// =============================================================================
//
// PURPOSE:
//   Concrete Presenter for the Supplies (Market) floating-window app.
//   Wires to ShopItemUI[] presenter array events and drives SuppliesAppView.
//
// LAPSED LISTENER COMPLIANCE (LAW 4):
//   All subscriptions to ShopItemUI.OnAddToCart happen in Initialize().
//   All unsubscriptions happen in OnDispose() which also delegates to
//   SuppliesAppView.UnsubscribeItemHandlers() for per-row OnSelectionChanged cleanup.
//   WindowManagerView.CloseWindow() calls Dispose() before hierarchy removal.
//
// ZERO-GC:
//   Cart total is maintained as a plain int — no allocation.
//   ZeroAllocStringCache used for all integer display strings.
//   OnAddToCart payload is a CartAddRequest readonly struct — stack-allocated.
//
// =============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using IronLegacy.Logistics;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.Economy;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Concrete Presenter for the Supplies floating-window application.
    ///
    /// Owns the cart state as simple <c>int</c> fields — no managed
    /// collections on the hot path. Updates the cart summary via
    /// <see cref="Views.SuppliesAppView.UpdateCartSummary"/> on every
    /// <see cref="ShopItemUI.OnAddToCart"/> or quantity-changed event.
    ///
    /// Implements <see cref="IDisposable"/> via <see cref="BasePresenter"/>:
    /// <see cref="Views.WindowManagerView"/> calls <c>Dispose()</c> on close.
    /// </summary>
    public sealed class SuppliesAppPresenter : BasePresenter
    {
        // ── View back-reference ──────────────────────────────────────────────
        private readonly Views.SuppliesAppView _view;

        // ── ShopItemUI presenter array (owned by ShopGridController) ─────────
        // We receive a reference — NOT a copy. The array is pre-allocated by
        // ShopGridController.Awake() and never reallocated during the session.
        private readonly ShopItemUI[] _items;

        // ── Cart state (zero-allocation plain ints) ───────────────────────────
        // Recalculated on every OnAddToCart / quantity-changed event.
        private int _cartTotalCost;
        private int _cartItemCount;  // distinct items with staged qty > 0

        // ── Per-item add-to-cart handlers stored for clean disposal ──────────
        // Parallel to _items — allocated once in Initialize().
        private Action<CartAddRequest>[] _addToCartHandlers;

        // ── Button delegates stored for clean disposal ────────────────────────
        private readonly Action _onPurchaseClicked;

        // ── String constants ──────────────────────────────────────────────────
        private const string k_LogTag = "[SuppliesAppPresenter]";

        // ── Constructor ───────────────────────────────────────────────────────

        /// <param name="view">The <see cref="Views.SuppliesAppView"/> this presenter drives.</param>
        /// <param name="items">
        ///   The pre-allocated <see cref="ShopItemUI"/> array from <see cref="ShopGridController"/>.
        ///   May be null if the shop grid hasn't been initialised yet (graceful degradation).
        /// </param>
        public SuppliesAppPresenter(Views.SuppliesAppView view, ShopItemUI[] items)
        {
            _view  = view;
            _items = items;

            // Pre-build the purchase delegate — stored for clean removal.
            _onPurchaseClicked = OnPurchaseClicked;
        }

        // ── BasePresenter contract ────────────────────────────────────────────

        /// <inheritdoc/>
        /// <remarks>
        /// Populates the item list, subscribes to per-item events, and wires
        /// the Purchase button. All subscriptions are registered here so that
        /// <see cref="OnDispose"/> can mirror them exactly.
        /// </remarks>
        public override void Initialize()
        {
            base.Initialize();

            if (_items == null || _items.Length == 0)
            {
                Debug.LogWarning(
                    $"{k_LogTag} No ShopItemUI presenters provided — " +
                    "Supplies window will render empty. " +
                    "Assign ShopGridController to WindowManagerView in the Inspector.");
                return;
            }

            // Allocate add-to-cart handler array exactly once — same size as items.
            _addToCartHandlers = new Action<CartAddRequest>[_items.Length];

            // Build per-item handlers and subscribe to OnAddToCart.
            for (int i = 0; i < _items.Length; i++)
            {
                if (_items[i] == null) continue;

                int capturedIndex = i; // closure capture
                _addToCartHandlers[i] = (request) => HandleAddToCart(capturedIndex, request);
                _items[i].OnAddToCart += _addToCartHandlers[i];
            }

            // Ask the view to build all item rows.
            // +/- card steppers → OnSelectionChanged (label-only, no cart).
            // "Add to Cart" → HandleItemRowAddClicked → SubmitToCart().
            // Cart ledger steppers → HandleCartIncrement/Decrement → IncrementStaged/DecrementStaged.
            _view?.PopulateItems(
                _items,
                onAddToCart:       HandleItemRowAddClicked,
                onCartIncrement:   HandleCartIncrement,
                onCartDecrement:   HandleCartDecrement);

            // Wire the Purchase button.
            _view?.SetPurchaseButtonCallback(_onPurchaseClicked);

            // Subscribe to EconomyManager balance updates to refresh affordability
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged += HandleBalanceChanged;
            }

            // Initial cart state — all staged quantities are 0 on window open.
            RecalculateCart();

            Debug.Log($"{k_LogTag} Initialized — {_items.Length} items loaded.");
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Unsubscribes from ALL events: per-item OnAddToCart handlers and the
        /// per-row OnSelectionChanged handlers via SuppliesAppView.
        /// Strict LAW 4 / Lapsed Listener compliance.
        /// </remarks>
        protected override void OnDispose()
        {
            // ── Unsubscribe OnAddToCart from each ShopItemUI ───────────────
            if (_items != null && _addToCartHandlers != null)
            {
                int count = Math.Min(_items.Length, _addToCartHandlers.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_items[i] != null && _addToCartHandlers[i] != null)
                        _items[i].OnAddToCart -= _addToCartHandlers[i];
                }
            }

            // ── Unsubscribe per-row OnSelectionChanged handlers via view ───
            _view?.UnsubscribeItemHandlers(_items);

            // ── Unsubscribe Purchase button ───────────────────────────────
            _view?.ClearPurchaseButtonCallback(_onPurchaseClicked);

            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
            }

            // Reset all staged quantities so the next window open starts clean.
            ResetAllStagedQuantities();

            Debug.Log($"{k_LogTag} Disposed — all ShopItemUI event subscriptions removed.");
        }

        // ── ShopItemUI event handlers ─────────────────────────────────────────

        /// <summary>
        /// Fires when a ShopItemUI presenter dispatches OnAddToCart (via SubmitToCart).
        /// Payload is a zero-allocation <see cref="CartAddRequest"/> struct.
        /// Recalculates cart totals and updates the view.
        /// </summary>
        private void HandleAddToCart(int itemIndex, CartAddRequest request)
        {
            Debug.Log(
                $"{k_LogTag} AddToCart — ItemIndex={itemIndex} " +
                $"ItemHash={request.ItemHash} Qty={request.Quantity} " +
                $"TotalCost={request.TotalCost} StagedTotal={request.StagedQuantity}");

            // StagedQuantity has been updated by SubmitToCart() before this fires.
            // Update this item's ledger row immediately (Zero-GC targeted update).
            if (_items != null && itemIndex >= 0 && itemIndex < _items.Length)
            {
                ShopItemUI item = _items[itemIndex];
                if (item != null)
                    _view?.UpdateCartRow(itemIndex, item.StagedQuantity, item.GetStagedTotalCost());
            }

            // Recalculate global cart total and refresh summary bar.
            RecalculateCart();
        }

        // ── Per-row "Add" button handler ──────────────────────────────────────

        /// <summary>
        /// Fires when the "Add to Cart" button on a shop card is clicked.
        /// Delegates to the corresponding ShopItemUI.SubmitToCart().
        /// </summary>
        private void HandleItemRowAddClicked(int itemIndex)
        {
            if (_items == null || itemIndex < 0 || itemIndex >= _items.Length) return;

            _items[itemIndex]?.SubmitToCart();
        }

        // ── Cart ledger inline stepper handlers (Phase 3.9c) ──────────────────

        /// <summary>
        /// Fires when the cart ledger inline "+" is clicked for a row.
        /// Calls <see cref="ShopItemUI.IncrementStaged"/> and recalculates the cart.
        /// Immediately updates the specific row label — Zero-GC targeted write.
        /// </summary>
        private void HandleCartIncrement(int itemIndex)
        {
            if (_items == null || itemIndex < 0 || itemIndex >= _items.Length) return;

            ShopItemUI item = _items[itemIndex];
            if (item == null) return;

            if (item.IncrementStaged())
            {
                // Targeted row update first — Zero-GC.
                _view?.UpdateCartRow(itemIndex, item.StagedQuantity, item.GetStagedTotalCost());
                RecalculateCart();
            }
        }

        /// <summary>
        /// Fires when the cart ledger inline "−" is clicked for a row.
        /// Calls <see cref="ShopItemUI.DecrementStaged"/> and recalculates the cart.
        /// If StagedQuantity hits 0, RecalculateCart() → UpdateCartRow(0) hides the row.
        /// </summary>
        private void HandleCartDecrement(int itemIndex)
        {
            if (_items == null || itemIndex < 0 || itemIndex >= _items.Length) return;

            ShopItemUI item = _items[itemIndex];
            if (item == null) return;

            if (item.DecrementStaged())
            {
                // Targeted row update — hides row automatically when qty reaches 0.
                _view?.UpdateCartRow(itemIndex, item.StagedQuantity, item.GetStagedTotalCost());
                RecalculateCart();
            }
        }

        // ── Purchase button handler ───────────────────────────────────────────

        /// <summary>
        /// Handles the global Purchase confirmation button.
        /// Dispatches all staged cart items to <see cref="DeliveryManager.SubmitOrder"/>,
        /// resets all staged quantities, and clears the cart display.
        /// </summary>
        private void OnPurchaseClicked()
        {
            if (_items == null || _cartItemCount == 0)
            {
                Debug.Log($"{k_LogTag} Purchase clicked — cart is empty, no-op.");
                return;
            }

            int totalCost = _cartTotalCost;

            // Phase 3.7: Economy authorization check
            if (EconomyManager.Instance != null)
            {
                if (!EconomyManager.Instance.HasFunds(totalCost))
                {
                    Debug.LogWarning(
                        $"{k_LogTag} Purchase blocked — insufficient funds! " +
                        $"Required: ${totalCost}, Treasury: ${EconomyManager.Instance.CurrentBalance}.");
                    _view?.ShowInsufficientFundsFeedback();
                    return;
                }

                bool spent = EconomyManager.Instance.Spend(totalCost, "Supplies Requisition");
                if (!spent)
                {
                    Debug.LogWarning($"{k_LogTag} Purchase failed during spend transaction.");
                    return;
                }
            }

            // Collect staged items into a CartItem delivery order list
            var stagedCartItems = new List<CartItem>(_items.Length);

            for (int i = 0; i < _items.Length; i++)
            {
                ShopItemUI shopItem = _items[i];
                if (shopItem != null && shopItem.StagedQuantity > 0)
                {
                    MaterialType matType = MaterialType.Iron;
                    if (shopItem.Item != null && !string.IsNullOrEmpty(shopItem.Item.ItemName))
                    {
                        if (shopItem.Item.ItemName.IndexOf("Steel", StringComparison.OrdinalIgnoreCase) >= 0)
                            matType = MaterialType.Steel;
                    }

                    stagedCartItems.Add(new CartItem(
                        shopItem.ItemHash,
                        matType,
                        shopItem.StagedQuantity,
                        shopItem.UnitPrice));

                    // Reset staged quantity (does NOT fire OnAddToCart — admin reset).
                    shopItem.Reset();
                }
            }

            Debug.Log(
                $"{k_LogTag} Purchase confirmed — totalCost={totalCost}. " +
                $"Dispatched {stagedCartItems.Count} line items to DeliveryManager.");

            // Dispatch to DeliveryManager singleton
            if (DeliveryManager.Instance != null)
            {
                DeliveryManager.Instance.SubmitOrder(stagedCartItems);
            }
            else
            {
                Debug.LogWarning($"{k_LogTag} DeliveryManager.Instance is null — attempting static submission fallback.");
                DeliveryManager.SubmitOrderStatic(stagedCartItems);
            }

            // Clear the cart ledger rows in the view (Zero-GC: hides all pre-generated rows).
            _view?.ClearAllCartRows();

            // Cart cleared — update view summary to 0 items, $0
            RecalculateCart();
        }

        // ── Private helpers ───────────────────────────────────────────────────

        /// <summary>
        /// Recalculates <see cref="_cartTotalCost"/> and <see cref="_cartItemCount"/>
        /// by iterating the <see cref="ShopItemUI"/> array.
        /// O(n) — n ≤ catalog size (typically &lt;20). No allocations.
        /// Pushes updated summary to the view.
        /// </summary>
        private void RecalculateCart()
        {
            int totalCost  = 0;
            int itemCount  = 0;

            if (_items != null)
            {
                for (int i = 0; i < _items.Length; i++)
                {
                    if (_items[i] == null || _items[i].StagedQuantity <= 0) continue;

                    totalCost += _items[i].GetStagedTotalCost();
                    itemCount++;
                }
            }

            _cartTotalCost = totalCost;
            _cartItemCount = itemCount;

            bool canAfford = EconomyManager.Instance == null
                          || EconomyManager.Instance.HasFunds(totalCost);

            _view?.UpdateCartSummary(itemCount, totalCost, canAfford);

            // Sync every ledger row with its current staged quantity (Zero-GC label writes).
            // Handles the case where RecalculateCart() is called from balance-change or
            // window-open — ensures the ledger reflects ground truth from ShopItemUI.
            if (_items != null)
            {
                for (int i = 0; i < _items.Length; i++)
                {
                    if (_items[i] == null) continue;
                    _view?.UpdateCartRow(i, _items[i].StagedQuantity,
                                           _items[i].GetStagedTotalCost());
                }
            }
        }

        private void HandleBalanceChanged(int newBalance, int delta)
        {
            RecalculateCart();
        }

        /// <summary>
        /// Resets the staged quantity of every item to 0 on window close.
        /// Ensures the next window open begins with a clean state.
        /// </summary>
        private void ResetAllStagedQuantities()
        {
            if (_items == null) return;

            for (int i = 0; i < _items.Length; i++)
                _items[i]?.Reset();
        }
    }
}
