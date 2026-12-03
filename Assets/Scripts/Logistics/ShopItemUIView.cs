using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace IronLegacy.Logistics
{
    public class ShopItemUIView : MonoBehaviour
    {
        [Header("UI References (Text)")]
        [SerializeField] private TextMeshProUGUI _itemNameText;
        [SerializeField] private TextMeshProUGUI _priceText;
        [SerializeField] private TextMeshProUGUI _quantityText;
        [SerializeField] private TextMeshProUGUI _totalCostText;

        [Header("UI References (Buttons)")]
        [SerializeField] private Button _incrementButton;
        [SerializeField] private Button _decrementButton;
        [SerializeField] private Button _addToCartButton;

        private ShopItemUI _presenter;

        public void Initialize(ShopItemUI presenter)
        {
            if (_presenter != null && isActiveAndEnabled)
            {
                // Unsubscribe from the old presenter's selection event.
                _presenter.OnSelectionChanged -= HandleSelectionChanged;
            }

            _presenter = presenter;

            if (_presenter != null && _presenter.Item != null)
            {
                _itemNameText.text = _presenter.Item.name;
                _priceText.SetText("${0}", _presenter.UnitPrice);
            }

            if (isActiveAndEnabled && _presenter != null)
            {
                _presenter.OnSelectionChanged += HandleSelectionChanged;
                // Refresh label with current selection quantity (defaults to 1 after Bind).
                HandleSelectionChanged(_presenter.SelectionQuantity);
            }
        }

        private void OnEnable()
        {
            if (_presenter != null)
            {
                _presenter.OnSelectionChanged += HandleSelectionChanged;
                HandleSelectionChanged(_presenter.SelectionQuantity);
            }

            _incrementButton.onClick.AddListener(OnIncrementClicked);
            _decrementButton.onClick.AddListener(OnDecrementClicked);
            _addToCartButton.onClick.AddListener(OnAddToCartClicked);
        }

        private void OnDisable()
        {
            if (_presenter != null)
            {
                _presenter.OnSelectionChanged -= HandleSelectionChanged;
            }

            _incrementButton.onClick.RemoveListener(OnIncrementClicked);
            _decrementButton.onClick.RemoveListener(OnDecrementClicked);
            _addToCartButton.onClick.RemoveListener(OnAddToCartClicked);
        }

        /// <summary>
        /// Updates the quantity label with the current local selection quantity.
        /// This fires on +/- stepper presses only — no cart side-effects.
        /// _totalCostText shows the cost of the current selection (preview), not
        /// the accumulated cart staged total.
        /// </summary>
        private void HandleSelectionChanged(int selectionQuantity)
        {
            _quantityText.SetText("{0}", selectionQuantity);
            _totalCostText.SetText("${0}", _presenter.UnitPrice * selectionQuantity);
        }

        private void OnIncrementClicked() => _presenter?.Increment();
        private void OnDecrementClicked() => _presenter?.Decrement();
        private void OnAddToCartClicked() => _presenter?.SubmitToCart();
    }
}
