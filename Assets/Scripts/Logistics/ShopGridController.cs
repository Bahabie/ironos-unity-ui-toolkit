// =============================================================================
// ShopGridController.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — IronOS Supplies Shop (Controller Layer)
// =============================================================================
//
// PURPOSE:
//   Instantiates and manages the grid of ShopItemUIView prefabs. 
//   Maps the static ItemSO catalog to the pure C# ShopItemUI presenters.
//   Acts as the central listener for AddToCart events from all grid items.
//
// ZERO-ALLOCATION / POOLING DESIGN:
//   - Reads a fixed array of ItemSOs.
//   - Allocates the exact number of presenters and view prefabs in Awake().
//   - No destruction or reallocation occurs during the terminal session.
//
// LAPSED LISTENER COMPLIANCE:
//   - Subscribes to the OnAddToCart event of every presenter inside OnEnable.
//   - Unsubscribes in OnDisable.
//
// =============================================================================

using UnityEngine;

namespace IronLegacy.Logistics
{
    public class ShopGridController : MonoBehaviour
    {
        [Header("UI & Prefabs")]
        [Tooltip("The ShopItemUIView prefab with a LayoutElement to be spawned into the grid.")]
        [SerializeField] private ShopItemUIView _itemPrefab;
        
        [Tooltip("The parent transform containing a GridLayoutGroup.")]
        [SerializeField] private Transform _gridContainer;

        [Header("Catalog")]
        [Tooltip("List of items available to purchase in the shop.")]
        [SerializeField] private ItemSO[] _availableItems;

        // Fixed-size arrays to prevent per-frame allocations
        private ShopItemUI[] _presenters;
        private ShopItemUIView[] _views;

        private void Awake()
        {
            if (_availableItems == null || _availableItems.Length == 0) return;

            int count = _availableItems.Length;
            
            // Allocate arrays exactly once
            _presenters = new ShopItemUI[count];
            _views = new ShopItemUIView[count];

            for (int i = 0; i < count; i++)
            {
                // 1. Create the pure C# presenter
                _presenters[i] = new ShopItemUI();
                
                // 2. Bind data. (Using dummy stock 99 and price 15 for now; 
                //    will be linked to economy balancing later).
                _presenters[i].Bind(_availableItems[i], 99, 15);

                // 3. Spawn the View prefab and assign its parent (if legacy UGUI is wired)
                if (_itemPrefab != null && _gridContainer != null)
                {
                    _views[i] = Instantiate(_itemPrefab, _gridContainer);
                    
                    // 4. Connect the View to the Presenter
                    _views[i].Initialize(_presenters[i]);
                }
            }
        }

        private void OnEnable()
        {
            if (_presenters == null) return;

            // Subscribe to cart events from all items
            for (int i = 0; i < _presenters.Length; i++)
            {
                if (_presenters[i] != null)
                {
                    _presenters[i].OnAddToCart += HandleAddToCart;
                }
            }
        }

        private void OnDisable()
        {
            if (_presenters == null) return;

            // Strict Lapsed Listener compliance: Unsubscribe when UI is hidden
            for (int i = 0; i < _presenters.Length; i++)
            {
                if (_presenters[i] != null)
                {
                    _presenters[i].OnAddToCart -= HandleAddToCart;
                }
            }
        }

        /// <summary>
        /// Returns the pre-allocated <see cref="ShopItemUI"/> presenter array.
        /// Called by <see cref="IronLegacy.UI.IronOS.Presenters.WindowManagerPresenter"/>
        /// to forward the array to <see cref="IronLegacy.UI.IronOS.Presenters.SuppliesAppPresenter"/>
        /// when the Supplies floating window is opened.
        ///
        /// Returns null if <see cref="Awake"/> has not yet run or the catalog is empty.
        /// Zero-allocation: returns the existing array reference, not a copy.
        /// </summary>
        public ShopItemUI[] GetPresenters() => _presenters;

        private void HandleAddToCart(CartAddRequest request)
        {
            // Zero-GC confirmation log. 
            // In Phase 3.4, this will route to a CartManager/EconomyManager.
            Debug.Log($"[ShopGridController] Added to cart: ItemHash={request.ItemHash}, Qty={request.Quantity}, TotalCost={request.TotalCost}");
        }
    }
}

