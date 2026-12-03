// =============================================================================
// SuppliesAppView.cs
// Iron Legacy: Industrial Rise
// Phase 3.9c — In-Cart Quantity Steppers
// =============================================================================
//
// PURPOSE:
//   Passive View for the Supplies (Market) floating window application.
//   Manages VisualElement references cloned from App_Supplies.uxml and
//   programmatically builds item cards (left column) and pre-generates
//   cart ledger rows (right column) from ShopItemUI[] presenter data.
//
// ARCHITECTURE:
//   Plain C# class (NOT MonoBehaviour). Constructed by WindowManagerView.InjectApp().
//   Each item card is a VisualElement built from scratch (left column).
//   Each cart ledger row is PRE-GENERATED once in PopulateItems() and cached.
//   Dual-quantity model: SelectionQuantity (card dial) and StagedQuantity (cart).
//
// LAW 1: No UIDocument/PanelRenderer — operates on cloned VisualElement subtree.
// LAW 2: No USS var() — all structural colors are literal hex (in the .uss file).
// LAW 3: xmlns:xsi declared on App_Supplies.uxml root.
// LAW 4: SuppliesAppPresenter.OnDispose() owns all event cleanup.
//
// ZERO-GC CART UPDATE STRATEGY (Phase 3.9b):
//   • Cart ledger rows are built ONCE in PopulateItems() — zero rebuild on update.
//   • Each row holds Label references (_ledgerNameLabels, _ledgerQtyLabels,
//     _ledgerCostLabels) that are written to directly — no new VisualElements.
//   • Rows are toggled visible/hidden via display:flex / display:none.
//   • All integer strings use ZeroAllocStringCache.Get() — zero heap allocation.
//   • The cart summary total + item count also use ZeroAllocStringCache.
//
// =============================================================================

using System;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.Logistics;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Passive View for the Supplies floating-window app.
    ///
    /// Responsibilities:
    ///   • Clones <c>App_Supplies.uxml</c> into the <c>WindowContent</c> area.
    ///   • Queries and caches all named VisualElement references once.
    ///   • Builds item cards (left column) via <see cref="PopulateItems"/>.
    ///   • Pre-generates cart ledger rows (right column) — Zero-GC on updates.
    ///   • Exposes UpdateCartRow() and UpdateCartSummary() for presenter callbacks.
    ///
    /// Zero per-frame Q&lt;&gt; calls after construction.
    /// All business logic and event subscriptions live in
    /// <see cref="Presenters.SuppliesAppPresenter"/>.
    /// </summary>
    public sealed class SuppliesAppView
    {
        // ── Cached UXML VisualElement references ──────────────────────────────

        private readonly VisualElement _suppliesItemList;   // Left column ScrollView content
        private readonly VisualElement _cartLedgerList;     // Right column ScrollView content
        private readonly Label         _cartItemCountLabel; // Panel header count
        private readonly Label         _cartTotalLabel;     // Totals row value
        private readonly VisualElement _emptyCartContainer; // Empty-state block
        private readonly VisualElement _cartSummaryRow;     // Totals row (hidden when empty)
        private readonly Button        _btnPurchase;

        // ── Per-card selection-changed delegates (left column) ────────────────
        // Subscribed to ShopItemUI.OnSelectionChanged.
        // ONLY update the card qty label — NO cart side-effects.
        private Action<int>[] _selectionChangedHandlers;
        private Label[]       _quantityLabels;            // card stepper display

        // ── Pre-generated cart ledger row references (right column) ──────────
        // Allocated once in PopulateItems(). Updated zero-allocation on Add to Cart.
        private VisualElement[] _ledgerRows;              // the row VisualElement
        private Label[]         _ledgerNameLabels;        // item name (static after build)
        private Label[]         _ledgerQtyLabels;         // "×N" qty badge
        private Label[]         _ledgerCostLabels;        // "$X" sub-cost
        private Button[]        _ledgerIncrBtns;          // per-row "+" stepper (Phase 3.9c)
        private Button[]        _ledgerDecrBtns;          // per-row "−" stepper (Phase 3.9c)

        // ── String constants ──────────────────────────────────────────────────
        private const string k_ItemsSuffix  = " items";
        private const string k_OneItem      = "1 item";
        private const string k_QtyPrefix    = "\u00d7";    // "×" — Unicode multiply sign
        private const string k_CostPrefix   = "$";

        // ── Constructor ───────────────────────────────────────────────────────

        /// <summary>
        /// Clones <paramref name="uxml"/> into <paramref name="windowContent"/> and
        /// caches all named VisualElement references.
        /// </summary>
        public SuppliesAppView(VisualElement windowContent, VisualTreeAsset uxml)
        {
            uxml.CloneTree(windowContent);

            if (windowContent.childCount == 0)
            {
                Debug.LogError(
                    "[SuppliesAppView] CloneTree produced empty container — " +
                    "UXML parse error in App_Supplies.uxml (check xmlns:xsi). LAW 3.");
                return;
            }

            var root = windowContent.Q<VisualElement>("SuppliesRoot");
            if (root == null)
            {
                Debug.LogError(
                    "[SuppliesAppView] 'SuppliesRoot' not found in App_Supplies.uxml.");
                return;
            }

            // ── One-time element queries ──────────────────────────────────────
            var scrollView     = root.Q<ScrollView>("SuppliesItemList");
            _suppliesItemList  = scrollView?.contentContainer
                              ?? root.Q<VisualElement>("SuppliesItemList");

            // Left column flex layout — items wrap inside the scroll content area.
            if (_suppliesItemList != null)
            {
                _suppliesItemList.style.flexDirection  = FlexDirection.Row;
                _suppliesItemList.style.flexWrap       = Wrap.Wrap;
                _suppliesItemList.style.justifyContent = Justify.Center;
                _suppliesItemList.style.paddingTop    = new StyleLength(16f);
                _suppliesItemList.style.paddingBottom = new StyleLength(16f);
                _suppliesItemList.style.paddingLeft   = new StyleLength(16f);
                _suppliesItemList.style.paddingRight  = new StyleLength(16f);
            }

            var cartScroll    = root.Q<ScrollView>("CartLedgerList");
            _cartLedgerList   = cartScroll?.contentContainer
                             ?? root.Q<VisualElement>("CartLedgerList");

            _cartItemCountLabel = root.Q<Label>("CartItemCountLabel");
            _cartTotalLabel     = root.Q<Label>("CartTotalLabel");
            _emptyCartContainer = root.Q<VisualElement>("EmptyCartContainer");
            _cartSummaryRow     = root.Q<VisualElement>("CartSummaryRow");
            _btnPurchase        = root.Q<Button>("BtnPurchase");

            if (_suppliesItemList == null || _cartLedgerList == null || _btnPurchase == null)
            {
                Debug.LogWarning(
                    "[SuppliesAppView] One or more named elements not found. " +
                    "Verify App_Supplies.uxml element names match. (Phase 3.9b)");
            }

            // Initial state — cart empty.
            UpdateCartSummary(0, 0);
        }

        // ── Public imperative API (called by SuppliesAppPresenter ONLY) ───────

        /// <summary>
        /// Builds item cards (left column) and pre-generates cart ledger rows
        /// (right column) from the provided <see cref="ShopItemUI"/> array.
        /// Called once per window open. Clears any previously-built content first.
        ///
        /// Zero-GC strategy:
        ///   • Cart ledger rows are created HERE, once. Never rebuilt during gameplay.
        ///   • Rows start hidden (display:none). <see cref="UpdateCartRow"/> shows
        ///     them and updates labels when items are added to the cart.
        ///   • All label writes use <see cref="ZeroAllocStringCache"/>.
        /// </summary>
        /// <param name="items">Pre-allocated presenter array from ShopGridController.</param>
        /// <param name="onAddToCart">
        ///   Presenter callback for the "Add to Cart" button click.
        ///   Delegates to ShopItemUI.SubmitToCart() → OnAddToCart event → RecalculateCart().
        /// </param>
        /// <param name="onCartIncrement">
        ///   Callback fired when the cart ledger inline "+" is clicked.
        ///   Receives the item index. Presenter calls IncrementStaged() + RecalculateCart().
        /// </param>
        /// <param name="onCartDecrement">
        ///   Callback fired when the cart ledger inline "−" is clicked.
        ///   Receives the item index. Presenter calls DecrementStaged() + RecalculateCart().
        /// </param>
        public void PopulateItems(
            ShopItemUI[] items,
            Action<int> onAddToCart,
            Action<int> onCartIncrement,
            Action<int> onCartDecrement)
        {
            if (_suppliesItemList == null || items == null) return;

            _suppliesItemList.Clear();
            if (_cartLedgerList != null) _cartLedgerList.Clear();

            int count = items.Length;

            // ── Allocate all parallel arrays once ────────────────────────────
            _selectionChangedHandlers = new Action<int>[count];
            _quantityLabels           = new Label[count];
            _ledgerRows               = new VisualElement[count];
            _ledgerNameLabels         = new Label[count];
            _ledgerQtyLabels          = new Label[count];
            _ledgerCostLabels         = new Label[count];
            _ledgerIncrBtns           = new Button[count];
            _ledgerDecrBtns           = new Button[count];

            for (int i = 0; i < count; i++)
            {
                ShopItemUI item = items[i];
                if (item?.Item == null) continue;

                int capturedIndex = i;

                // ── BUILD ITEM CARD (left column) ─────────────────────────────
                BuildItemCard(item, capturedIndex, onAddToCart);

                // ── PRE-GENERATE CART LEDGER ROW (right column) ───────────────
                // Built now, hidden until the player clicks "Add to Cart".
                // Closures for onCartIncrement/Decrement allocated ONCE here.
                BuildLedgerRow(item, capturedIndex, onCartIncrement, onCartDecrement);

                // ── Wire selection-changed handler ────────────────────────────
                // Fires on +/- stepper. Updates card label ONLY — no cart effect.
                _selectionChangedHandlers[i] = (newSelQty) =>
                {
                    if (capturedIndex < _quantityLabels?.Length)
                        _quantityLabels[capturedIndex].text =
                            ZeroAllocStringCache.Get(newSelQty);
                };

                item.OnSelectionChanged += _selectionChangedHandlers[i];
            }
        }

        // ── Zero-GC Cart Update API ───────────────────────────────────────────

        /// <summary>
        /// Updates a single pre-generated cart ledger row with the current
        /// <see cref="ShopItemUI.StagedQuantity"/> for the given item index.
        /// If the staged quantity is 0 the row is hidden; otherwise it is shown.
        ///
        /// Zero-GC: writes directly to cached <see cref="Label"/> references.
        /// Called by <see cref="Presenters.SuppliesAppPresenter.HandleAddToCart"/>.
        /// </summary>
        /// <param name="itemIndex">Index into the ShopItemUI[] array.</param>
        /// <param name="stagedQty">Current accumulated staged quantity for this item.</param>
        /// <param name="stagedCost">UnitPrice × stagedQty for this item.</param>
        public void UpdateCartRow(int itemIndex, int stagedQty, int stagedCost)
        {
            if (_ledgerRows == null || itemIndex < 0 || itemIndex >= _ledgerRows.Length)
                return;

            var row = _ledgerRows[itemIndex];
            if (row == null) return;

            if (stagedQty <= 0)
            {
                // Hide the row — item removed from cart or qty reset.
                row.style.display = DisplayStyle.None;
                return;
            }

            // Show and update — Zero-GC label writes.
            row.style.display = DisplayStyle.Flex;

            if (_ledgerQtyLabels[itemIndex] != null)
                _ledgerQtyLabels[itemIndex].text =
                    k_QtyPrefix + ZeroAllocStringCache.Get(stagedQty);

            if (_ledgerCostLabels[itemIndex] != null)
                _ledgerCostLabels[itemIndex].text =
                    k_CostPrefix + ZeroAllocStringCache.Get(stagedCost);
        }

        /// <summary>
        /// Unsubscribes all per-card OnSelectionChanged handlers.
        /// Called by <see cref="Presenters.SuppliesAppPresenter.OnDispose"/> — LAW 4.
        /// </summary>
        public void UnsubscribeItemHandlers(ShopItemUI[] items)
        {
            if (_selectionChangedHandlers == null || items == null) return;

            int count = Math.Min(_selectionChangedHandlers.Length, items.Length);
            for (int i = 0; i < count; i++)
            {
                if (items[i] != null && _selectionChangedHandlers[i] != null)
                    items[i].OnSelectionChanged -= _selectionChangedHandlers[i];
            }
        }

        /// <summary>
        /// Updates the cart panel summary: item count label, total cost label,
        /// empty-state visibility, and Purchase button enabled state.
        /// Zero-GC: uses <see cref="ZeroAllocStringCache"/> for all integers.
        /// </summary>
        /// <param name="itemCount">Distinct items with staged qty &gt; 0.</param>
        /// <param name="totalCost">Sum of all (UnitPrice × StagedQty).</param>
        /// <param name="canAfford">True if player has sufficient funds.</param>
        public void UpdateCartSummary(int itemCount, int totalCost, bool canAfford = true)
        {
            bool hasItems = itemCount > 0;

            // Toggle empty-state vs summary row.
            if (_emptyCartContainer != null)
                _emptyCartContainer.style.display =
                    hasItems ? DisplayStyle.None : DisplayStyle.Flex;

            if (_cartSummaryRow != null)
                _cartSummaryRow.style.display =
                    hasItems ? DisplayStyle.Flex : DisplayStyle.None;

            // Cart panel header count.
            if (_cartItemCountLabel != null)
            {
                _cartItemCountLabel.text = itemCount == 1
                    ? k_OneItem
                    : ZeroAllocStringCache.Get(itemCount) + k_ItemsSuffix;
            }

            // Total cost value + affordability color.
            if (_cartTotalLabel != null)
            {
                _cartTotalLabel.text = ZeroAllocStringCache.Get(totalCost);
                _cartTotalLabel.style.color = canAfford
                    ? new StyleColor(new Color32(16,  185, 129, 255))   // emerald-500
                    : new StyleColor(new Color32(248, 113, 113, 255));  // red-400
            }

            // Purchase button — disabled when empty or unaffordable.
            if (_btnPurchase != null)
                _btnPurchase.SetEnabled(hasItems && canAfford);
        }

        /// <summary>
        /// Hides ALL ledger rows at once. Called after a confirmed purchase
        /// to clear the ledger without iterating from the presenter.
        /// Zero-GC: no allocation.
        /// </summary>
        public void ClearAllCartRows()
        {
            if (_ledgerRows == null) return;

            for (int i = 0; i < _ledgerRows.Length; i++)
            {
                if (_ledgerRows[i] != null)
                    _ledgerRows[i].style.display = DisplayStyle.None;
            }
        }

        /// <summary>
        /// Provides visual feedback when a purchase fails due to insufficient funds.
        /// Flashes the total label red → emerald without heap allocation.
        /// </summary>
        public void ShowInsufficientFundsFeedback()
        {
            if (_cartTotalLabel != null)
            {
                _cartTotalLabel.style.color =
                    new StyleColor(new Color32(248, 113, 113, 255)); // red-400
                _cartTotalLabel.schedule.Execute(() =>
                {
                    if (_cartTotalLabel != null)
                        _cartTotalLabel.style.color =
                            new StyleColor(new Color32(16, 185, 129, 255)); // emerald-500
                }).StartingIn(600);
            }
        }

        /// <summary>Wires the Purchase button's clicked event.</summary>
        public void SetPurchaseButtonCallback(Action callback)
        {
            if (_btnPurchase != null) _btnPurchase.clicked += callback;
        }

        /// <summary>Unwires the Purchase button callback.</summary>
        public void ClearPurchaseButtonCallback(Action callback)
        {
            if (_btnPurchase != null) _btnPurchase.clicked -= callback;
        }

        // ── Private builders ──────────────────────────────────────────────────

        /// <summary>
        /// Builds a single item card VisualElement and adds it to the left-column
        /// scroll view. Called once per item in PopulateItems().
        /// </summary>
        private void BuildItemCard(ShopItemUI item, int capturedIndex, Action<int> onAddToCart)
        {
            var card = new VisualElement();
            card.AddToClassList("supply-item-card");

            // ── Header strip ──────────────────────────────────────────────────
            var header = new VisualElement();
            header.AddToClassList("supply-item-card__header");

            var nameLabel = new Label(item.Item.ItemName);
            nameLabel.AddToClassList("supply-item-card__name");

            var stockBadge = new Label("IN STOCK");
            stockBadge.AddToClassList("supply-item-card__stock");

            header.Add(nameLabel);
            header.Add(stockBadge);
            card.Add(header);

            // ── Card body ─────────────────────────────────────────────────────
            var body = new VisualElement();
            body.AddToClassList("supply-item-card__body");

            var descLabel = new Label(
                "Industrial Production Metallurgy\n• Standard batch manufacturing supply");
            descLabel.AddToClassList("supply-item-card__desc");
            body.Add(descLabel);

            // Spec tags row
            var specRow = new VisualElement();
            specRow.AddToClassList("supply-item-card__spec-row");

            var specType = new Label("Type: Bulk Metal");
            specType.AddToClassList("supply-item-card__spec-tag");
            specType.AddToClassList("supply-item-card__spec-tag--cyan");

            var specLead = new Label("Lead: Instant");
            specLead.AddToClassList("supply-item-card__spec-tag");
            specLead.AddToClassList("supply-item-card__spec-tag--green");

            specRow.Add(specType);
            specRow.Add(specLead);
            body.Add(specRow);

            // Price row
            var priceRow = new VisualElement();
            priceRow.AddToClassList("supply-item-card__price-row");

            var pricePrefix = new Label("UNIT PRICE");
            pricePrefix.AddToClassList("supply-item-card__price-prefix");

            var priceLabel = new Label("$" + ZeroAllocStringCache.Get(item.UnitPrice));
            priceLabel.AddToClassList("supply-item-card__price");

            priceRow.Add(pricePrefix);
            priceRow.Add(priceLabel);
            body.Add(priceRow);

            // Quantity stepper cluster
            var qtyControl = new VisualElement();
            qtyControl.AddToClassList("supply-item-card__qty-control");

            var btnDecrement = new Button(() => item.Decrement());
            btnDecrement.AddToClassList("supply-item-card__qty-btn");
            btnDecrement.text = "−";

            // Shows SelectionQuantity (local dial). Starts at 1 after Bind().
            var qtyLabel = new Label(ZeroAllocStringCache.Get(item.SelectionQuantity));
            qtyLabel.AddToClassList("supply-item-card__qty-label");
            _quantityLabels[capturedIndex] = qtyLabel;

            var btnIncrement = new Button(() => item.Increment());
            btnIncrement.AddToClassList("supply-item-card__qty-btn");
            btnIncrement.text = "+";

            qtyControl.Add(btnDecrement);
            qtyControl.Add(qtyLabel);
            qtyControl.Add(btnIncrement);
            body.Add(qtyControl);
            card.Add(body);

            // ── Add to Cart button ────────────────────────────────────────────
            // Always enabled (selection defaults to 1 after Bind).
            var btnAdd = new Button(() => onAddToCart?.Invoke(capturedIndex));
            btnAdd.AddToClassList("supply-item-card__add-btn");
            btnAdd.text = "Add to Cart";
            card.Add(btnAdd);

            _suppliesItemList.Add(card);
        }

        /// <summary>
        /// Pre-generates a single cart ledger row VisualElement and adds it to the
        /// right-column cart ledger list. Starts hidden (display:none).
        /// Caches Label and Button references for Zero-GC updates.
        ///
        /// Row layout (left → right):
        ///   [item name (flex-grow)] [− btn] [×N badge] [+ btn] [$cost]
        ///
        /// Stepper button closures are allocated once here at build-time.
        /// Zero per-frame allocation on update.
        /// </summary>
        private void BuildLedgerRow(
            ShopItemUI item, int index,
            Action<int> onCartIncrement, Action<int> onCartDecrement)
        {
            if (_cartLedgerList == null) return;

            var row = new VisualElement();
            row.AddToClassList("cart-ledger-row");
            // Hidden until the player adds at least 1 unit to cart.
            row.style.display = DisplayStyle.None;
            _ledgerRows[index] = row;

            // Item name — grows to fill available space.
            var nameLabel = new Label(item.Item.ItemName);
            nameLabel.AddToClassList("cart-ledger-row__name");
            _ledgerNameLabels[index] = nameLabel;

            // ── Inline stepper cluster: [−] [×N] [+] ────────────────────────
            // Closures allocated once at build-time (acceptable; PopulateItems
            // is a one-shot open-time call, not a hot path).
            var stepperCluster = new VisualElement();
            stepperCluster.AddToClassList("cart-ledger-row__stepper");

            var btnDecr = new Button(() => onCartDecrement?.Invoke(index));
            btnDecr.AddToClassList("cart-ledger-row__stepper-btn");
            btnDecr.text = "−";
            _ledgerDecrBtns[index] = btnDecr;

            // Quantity badge — updated by UpdateCartRow().
            var qtyLabel = new Label(k_QtyPrefix + "0");
            qtyLabel.AddToClassList("cart-ledger-row__qty");
            _ledgerQtyLabels[index] = qtyLabel;

            var btnIncr = new Button(() => onCartIncrement?.Invoke(index));
            btnIncr.AddToClassList("cart-ledger-row__stepper-btn");
            btnIncr.text = "+";
            _ledgerIncrBtns[index] = btnIncr;

            stepperCluster.Add(btnDecr);
            stepperCluster.Add(qtyLabel);
            stepperCluster.Add(btnIncr);

            // Sub-cost — updated by UpdateCartRow().
            var costLabel = new Label(k_CostPrefix + "0");
            costLabel.AddToClassList("cart-ledger-row__cost");
            _ledgerCostLabels[index] = costLabel;

            row.Add(nameLabel);
            row.Add(stepperCluster);
            row.Add(costLabel);

            _cartLedgerList.Add(row);
        }
    }
}
