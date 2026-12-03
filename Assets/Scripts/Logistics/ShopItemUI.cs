// =============================================================================
// ShopItemUI.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — IronOS Supplies Shop
// =============================================================================
//
// PURPOSE:
//   Presenter / controller for a single raw-material tile in the IronOS shop
//   grid (Supplies panel).  Exposes the item's name, unit price, available
//   stock, and the quantity the player has staged for purchase.
//
//   Designed as a plain C# class (NOT a MonoBehaviour) so it can be pooled and
//   reused without incurring Unity's managed-object overhead.  The owning
//   MonoBehaviour (ShopGridController or similar) is responsible for pooling
//   instances and binding them to UI elements.
//
// ZERO-ALLOCATION / NO-UPDATE DESIGN:
//   • No MonoBehaviour.Update() polling.  All state changes are event-driven:
//     the owning MonoBehaviour calls Increment() / Decrement() / Reset() in
//     response to button presses.
//   • Events (OnSelectionChanged, OnAddToCart) carry value-type payloads; no
//     heap allocations on the hot path.
//   • All display strings are formatted into a pre-allocated char buffer via
//     the non-allocating FastFormat helpers (see FormatPrice / FormatQuantity).
//
// QUANTITY MODEL (Phase 3.7 — Add to Cart separation):
//   _selectionQuantity  : What the player has dialled in via +/- on the card.
//                         Range [1, MaxStock]. Resets to 1 after every Add.
//                         DOES NOT affect the cart or any global totals.
//   StagedQuantity      : The accumulated total already committed to the cart
//                         via SubmitToCart() calls.  Only changes on Add or
//                         Reset/window-close.  This is what the presenter sums
//                         for cart total and purchase dispatch.
//
// INTEGRATION PATTERN:
//   1. ShopGridController spawns / pools N ShopItemUI instances for each item
//      in the catalogue.
//   2. It calls Bind(item, stock, unitPrice) once per frame that the grid is
//      populated.
//   3. Increment / Decrement are called by +/- button click callbacks.
//      They change _selectionQuantity ONLY — no cart side-effects.
//   4. The card's quantity label subscribes to OnSelectionChanged to refresh.
//   5. SubmitToCart() is called by the "Add to Cart" button.  It commits the
//      current _selectionQuantity to StagedQuantity, fires OnAddToCart so the
//      presenter recalculates the cart total, and resets selection to 1.
//   6. The cart system subscribes to OnAddToCart to recalculate totals.
//
// =============================================================================

using System;

namespace IronLegacy.Logistics
{
    // ── Cart Event Payload ────────────────────────────────────────────────────

    /// <summary>
    /// Blittable event payload emitted by <see cref="ShopItemUI.OnAddToCart"/>.
    /// Carries a zero-allocation snapshot of the cart-add intent.
    /// </summary>
    public readonly struct CartAddRequest
    {
        /// <summary>Hash ID of the item being added (<see cref="ItemSO.ItemHash"/>).</summary>
        public readonly int ItemHash;

        /// <summary>Number of units added in this single Add-to-Cart action.</summary>
        public readonly int Quantity;

        /// <summary>Total cost of this line item (UnitPrice × Quantity).</summary>
        public readonly int TotalCost;

        /// <summary>Running total of all units committed to the cart so far for this item.</summary>
        public readonly int StagedQuantity;

        /// <param name="itemHash">Pre-computed hash from <see cref="ItemSO.ItemHash"/>.</param>
        /// <param name="quantity">Units added in this action.</param>
        /// <param name="unitPrice">Cost per unit in game currency.</param>
        /// <param name="stagedQuantity">Running staged total after this add.</param>
        public CartAddRequest(int itemHash, int quantity, int unitPrice, int stagedQuantity)
        {
            ItemHash       = itemHash;
            Quantity       = quantity;
            TotalCost      = unitPrice * quantity;
            StagedQuantity = stagedQuantity;
        }
    }

    // ── ShopItemUI ────────────────────────────────────────────────────────────

    /// <summary>
    /// Presenter / controller for a single shop-grid tile in the IronOS
    /// Supplies panel.  Not a MonoBehaviour — instantiate directly, bind to
    /// a pooled UI element, and dispose when the grid is refreshed.
    /// </summary>
    public sealed class ShopItemUI
    {
        // ── Bound Data ───────────────────────────────────────────────────────

        /// <summary>The item asset this tile represents. Set once in <see cref="Bind"/>.</summary>
        public ItemSO Item { get; private set; }

        /// <summary>Cached item hash for zero-allocation event dispatch.</summary>
        public int ItemHash { get; private set; }

        /// <summary>
        /// Maximum units available to purchase (server or local stock cap).
        /// The player cannot dial in more than this via the steppers.
        /// </summary>
        public int MaxStock { get; private set; }

        /// <summary>Cost per unit in game currency.</summary>
        public int UnitPrice { get; private set; }

        // ── Local Selection Quantity (card-only, never affects cart) ─────────

        /// <summary>
        /// The quantity the player has currently dialled in via the +/- steppers.
        /// Range [1, <see cref="MaxStock"/>].
        /// This is a local card UI state — it does NOT affect the global cart total.
        /// Only <see cref="SubmitToCart"/> commits this value to <see cref="StagedQuantity"/>.
        /// </summary>
        public int SelectionQuantity { get; private set; } = 1;

        // ── Cart-Committed Staged Quantity ───────────────────────────────────

        /// <summary>
        /// The total units committed to the cart via one or more
        /// <see cref="SubmitToCart"/> calls.  Clamped to [0, <see cref="MaxStock"/>].
        /// Read-only externally.  Only modified by <see cref="SubmitToCart"/>
        /// and <see cref="Reset"/>.
        /// The presenter sums this across all items to compute cart totals.
        /// </summary>
        public int StagedQuantity { get; private set; }

        // ── Events ───────────────────────────────────────────────────────────

        /// <summary>
        /// Fired whenever <see cref="SelectionQuantity"/> changes (stepper press).
        /// Payload is the new selection quantity (int).
        /// The card's quantity label subscribes here to refresh display
        /// without polling in Update().
        /// NOTE: This event has no cart side-effects.
        /// </summary>
        public event Action<int> OnSelectionChanged;

        /// <summary>
        /// Fired when the player confirms the selection via "Add to Cart".
        /// Payload is a <see cref="CartAddRequest"/> struct — blittable, zero
        /// heap allocation.
        /// The presenter subscribes here to recalculate the global cart total.
        /// </summary>
        public event Action<CartAddRequest> OnAddToCart;

        // ── Public API ───────────────────────────────────────────────────────

        /// <summary>
        /// Binds this presenter to a specific item and resets all quantity state.
        /// Call once when the shop grid is populated or refreshed.
        /// </summary>
        /// <param name="item">The item asset to display.</param>
        /// <param name="stock">Maximum purchasable units.</param>
        /// <param name="unitPrice">Cost per unit in game currency.</param>
        public void Bind(ItemSO item, int stock, int unitPrice)
        {
            Item           = item;
            ItemHash       = item != null ? item.ItemHash : 0;
            MaxStock       = stock > 0 ? stock : 0;
            UnitPrice      = unitPrice > 0 ? unitPrice : 0;
            StagedQuantity = 0;

            // Selection starts at 1 (minimum meaningful quantity).
            SelectionQuantity = MaxStock > 0 ? 1 : 0;

            // Notify the card label so it shows the initial selection.
            OnSelectionChanged?.Invoke(SelectionQuantity);
        }

        /// <summary>
        /// Increments the local selection quantity by one, capped at
        /// <see cref="MaxStock"/>. Fires <see cref="OnSelectionChanged"/>.
        /// Call from the "+" button click callback — never from Update().
        /// NO cart side-effects.
        /// </summary>
        public void Increment()
        {
            if (SelectionQuantity >= MaxStock) return;

            SelectionQuantity++;
            OnSelectionChanged?.Invoke(SelectionQuantity);
        }

        /// <summary>
        /// Decrements the local selection quantity by one, floored at 1.
        /// Fires <see cref="OnSelectionChanged"/>.
        /// Call from the "−" button click callback — never from Update().
        /// NO cart side-effects.
        /// </summary>
        public void Decrement()
        {
            if (SelectionQuantity <= 1) return;

            SelectionQuantity--;
            OnSelectionChanged?.Invoke(SelectionQuantity);
        }

        /// <summary>
        /// Resets both <see cref="StagedQuantity"/> and <see cref="SelectionQuantity"/>
        /// to their initial state (staged = 0, selection = 1).
        /// Call on window close or after a confirmed purchase.
        /// Does NOT fire <see cref="OnAddToCart"/> — this is an administrative reset.
        /// </summary>
        public void Reset()
        {
            StagedQuantity    = 0;
            SelectionQuantity = MaxStock > 0 ? 1 : 0;

            // Notify the card label to reflect the reset selection.
            OnSelectionChanged?.Invoke(SelectionQuantity);
        }

        /// <summary>
        /// Commits the current <see cref="SelectionQuantity"/> to the cart:
        /// accumulates it into <see cref="StagedQuantity"/>, fires
        /// <see cref="OnAddToCart"/> so the presenter recalculates cart totals,
        /// then resets <see cref="SelectionQuantity"/> back to 1.
        ///
        /// No-op if <see cref="SelectionQuantity"/> is 0 or if no item is bound.
        /// Caps the staged total at <see cref="MaxStock"/>.
        /// </summary>
        /// <remarks>
        /// Called exclusively by the "Add to Cart" button click — never from Update().
        /// </remarks>
        public void SubmitToCart()
        {
            if (SelectionQuantity <= 0 || Item == null) return;

            // Cap staged total at MaxStock to prevent over-ordering.
            int toAdd = System.Math.Min(SelectionQuantity, MaxStock - StagedQuantity);
            if (toAdd <= 0) return;

            StagedQuantity += toAdd;

            // CartAddRequest is a readonly struct — stack-allocated, zero GC.
            var request = new CartAddRequest(ItemHash, toAdd, UnitPrice, StagedQuantity);
            OnAddToCart?.Invoke(request);

            // Reset the selection dial to 1 so the card is ready for another add.
            SelectionQuantity = MaxStock > StagedQuantity ? 1 : 0;
            OnSelectionChanged?.Invoke(SelectionQuantity);
        }

        /// <summary>
        /// Computes the total cost for the currently cart-committed staged quantity.
        /// Pure arithmetic — no allocation.
        /// </summary>
        public int GetStagedTotalCost() => UnitPrice * StagedQuantity;

        /// <summary>
        /// Increments <see cref="StagedQuantity"/> by one, capped at <see cref="MaxStock"/>.
        /// Called by the cart ledger inline "+" stepper (Phase 3.9c).
        /// Does NOT fire <see cref="OnAddToCart"/> — this is a direct cart adjustment.
        /// The presenter calls RecalculateCart() after this to refresh the cart summary.
        /// </summary>
        /// <returns>True if the quantity actually changed.</returns>
        public bool IncrementStaged()
        {
            if (StagedQuantity >= MaxStock) return false;

            StagedQuantity++;
            return true;
        }

        /// <summary>
        /// Decrements <see cref="StagedQuantity"/> by one, floored at 0.
        /// Called by the cart ledger inline "−" stepper (Phase 3.9c).
        /// Does NOT fire <see cref="OnAddToCart"/> — this is a direct cart adjustment.
        /// When the result hits 0 the presenter calls RecalculateCart() which hides the row.
        /// </summary>
        /// <returns>True if the quantity actually changed.</returns>
        public bool DecrementStaged()
        {
            if (StagedQuantity <= 0) return false;

            StagedQuantity--;
            return true;
        }
    }
}
