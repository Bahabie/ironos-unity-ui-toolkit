using System;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Core;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Passive View for an individual shop item card in the IronOS Kiosk Market.
    /// Operates on a cloned <see cref="VisualElement"/> instance of IronOS_KioskShopCard.uxml.
    /// </summary>
    public sealed class ShopItemCardView
    {
        private readonly VisualElement _root;
        private readonly Label _nameLabel;
        private readonly Label _stockTagLabel;
        private readonly Label _priceLabel;
        private readonly Label _specsLabel;
        private readonly Label _quantityLabel;
        private readonly Button _btnDecrement;
        private readonly Button _btnIncrement;
        private readonly Button _btnBuy;

        public VisualElement Root => _root;

        public event Action OnIncrementClicked;
        public event Action OnDecrementClicked;
        public event Action OnBuyClicked;

        public ShopItemCardView(VisualElement root)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));

            _nameLabel       = _root.Q<Label>("CardItemName");
            _stockTagLabel   = _root.Q<Label>("CardStockTag");
            _priceLabel      = _root.Q<Label>("CardItemPrice");
            _specsLabel      = _root.Q<Label>("CardItemSpecs");
            _quantityLabel   = _root.Q<Label>("CardItemQuantity");
            _btnDecrement    = _root.Q<Button>("CardBtnDecrement");
            _btnIncrement    = _root.Q<Button>("CardBtnIncrement");
            _btnBuy          = _root.Q<Button>("CardBtnBuy");

            if (_btnIncrement != null) _btnIncrement.clicked += () => OnIncrementClicked?.Invoke();
            if (_btnDecrement != null) _btnDecrement.clicked += () => OnDecrementClicked?.Invoke();
            if (_btnBuy != null)       _btnBuy.clicked       += () => OnBuyClicked?.Invoke();
        }

        public void SetItemData(string name, string specs, int price)
        {
            if (_nameLabel != null)  _nameLabel.text  = name;
            if (_specsLabel != null) _specsLabel.text = specs;
            if (_priceLabel != null) _priceLabel.text = ZeroAllocStringCache.Get(price);
        }

        public void SetQuantity(int quantity)
        {
            if (_quantityLabel != null)
            {
                _quantityLabel.text = ZeroAllocStringCache.Get(quantity);
            }
        }

        public void SetStockStatus(bool inStock)
        {
            if (_stockTagLabel != null)
            {
                _stockTagLabel.text = inStock ? "IN STOCK" : "DEPLETED";
                if (inStock)
                {
                    _stockTagLabel.AddToClassList("iron-tag--nominal");
                }
                else
                {
                    _stockTagLabel.RemoveFromClassList("iron-tag--nominal");
                }
            }

            if (_btnBuy != null)
            {
                _btnBuy.SetEnabled(inStock);
            }
        }
    }
}
