using System;
using IronLegacy.UI.IronOS.Views;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Presenter for an individual ShopItemCardView within the IronOS Kiosk Market.
    /// Manages quantity steppers and purchase requests with zero GC allocations.
    /// </summary>
    public sealed class ShopItemCardPresenter : BasePresenter
    {
        private readonly ShopItemCardView _view;
        private readonly string _itemId;
        private readonly string _itemName;
        private readonly string _specs;
        private readonly int _unitPrice;

        private int _quantity = 1;
        private const int k_MinQuantity = 1;
        private const int k_MaxQuantity = 99;

        public event Action<string, int, int> OnOrderRequested; // (itemId, quantity, totalCost)

        public string ItemId => _itemId;
        public int Quantity => _quantity;
        public int TotalCost => _quantity * _unitPrice;

        public ShopItemCardPresenter(ShopItemCardView view, string itemId, string itemName, string specs, int unitPrice)
        {
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _itemId = itemId;
            _itemName = itemName;
            _specs = specs;
            _unitPrice = unitPrice;
        }

        public override void Initialize()
        {
            base.Initialize();

            _view.SetItemData(_itemName, _specs, _unitPrice);
            _view.SetQuantity(_quantity);
            _view.SetStockStatus(true);

            _view.OnIncrementClicked += HandleIncrement;
            _view.OnDecrementClicked += HandleDecrement;
            _view.OnBuyClicked       += HandleBuy;
        }

        private void HandleIncrement()
        {
            if (_quantity < k_MaxQuantity)
            {
                _quantity++;
                _view.SetQuantity(_quantity);
            }
        }

        private void HandleDecrement()
        {
            if (_quantity > k_MinQuantity)
            {
                _quantity--;
                _view.SetQuantity(_quantity);
            }
        }

        private void HandleBuy()
        {
            OnOrderRequested?.Invoke(_itemId, _quantity, TotalCost);
            _quantity = 1;
            _view.SetQuantity(_quantity);
        }

        protected override void OnDispose()
        {
            _view.OnIncrementClicked -= HandleIncrement;
            _view.OnDecrementClicked -= HandleDecrement;
            _view.OnBuyClicked       -= HandleBuy;
        }
    }
}
