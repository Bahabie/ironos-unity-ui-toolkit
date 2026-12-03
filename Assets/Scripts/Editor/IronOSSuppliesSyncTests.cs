// =============================================================================
// IronOSSuppliesSyncTests.cs
// Iron Legacy: Industrial Rise
// Phase 4.8 — SUPPLIES.app Balance Synchronization & Theming Regression Tests
// =============================================================================

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using IronLegacy.Economy;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.UI.IronOS.Presenters;

namespace IronLegacy.Editor
{
    [TestFixture]
    public class IronOSSuppliesSyncTests
    {
        private GameObject _ecoGO;
        private EconomyManager _ecoManager;
        private GameObject _bankGO;
        private BankManager _bankManager;

        [SetUp]
        public void SetUp()
        {
            _ecoGO = new GameObject("Test_EconomyManager");
            _ecoManager = _ecoGO.AddComponent<EconomyManager>();

            _bankGO = new GameObject("Test_BankManager");
            _bankManager = _bankGO.AddComponent<BankManager>();
            _bankManager.ResetState();
        }

        [TearDown]
        public void TearDown()
        {
            if (_bankManager != null)
            {
                _bankManager.ResetState();
            }

            if (_bankGO != null)
            {
                Object.DestroyImmediate(_bankGO);
            }

            if (_ecoGO != null)
            {
                Object.DestroyImmediate(_ecoGO);
            }
        }

        // =========================================================================
        // UXML Structure Verification
        // =========================================================================

        [Test]
        public void SuppliesUXML_LoadsAndClonesSuccessfully()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskMarket.uxml");
            Assert.IsNotNull(template, "IronOS_KioskMarket.uxml must exist in project.");

            var root = template.CloneTree();
            Assert.Greater(root.childCount, 0, "IronOS_KioskMarket.uxml must produce children (LAW 3).");

            var closeBtn = root.Q<Button>("WindowCloseBtn");
            Assert.IsNotNull(closeBtn, "WindowCloseBtn must exist.");

            var balanceContainer = root.Q<VisualElement>("PlayerBalanceContainer");
            Assert.IsNotNull(balanceContainer, "PlayerBalanceContainer must exist.");

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.IsNotNull(balanceDisplay, "PlayerBalanceDisplay must exist.");
            Assert.AreEqual("2,500.00", balanceDisplay.text, "Default fallback balance should be 2,500.00.");

            var grid = root.Q<VisualElement>("MarketGridContainer");
            Assert.IsNotNull(grid, "MarketGridContainer must exist.");

            var cartPill = root.Q<Button>("FloatingCartBtn");
            Assert.IsNotNull(cartPill, "FloatingCartBtn must exist.");

            var cartDrawer = root.Q<VisualElement>("MarketCartDrawer");
            Assert.IsNotNull(cartDrawer, "MarketCartDrawer must exist.");

            var buyBtn = root.Q<Button>("BuyOrderBtn");
            Assert.IsNotNull(buyBtn, "BuyOrderBtn must exist.");
        }

        [Test]
        public void SupplyItemCardUXML_LoadsAndClonesSuccessfully()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/SupplyItemCard.uxml");
            Assert.IsNotNull(template, "SupplyItemCard.uxml must exist.");

            var root = template.CloneTree();
            Assert.Greater(root.childCount, 0, "SupplyItemCard.uxml must produce children.");

            var card = root.Q<VisualElement>(className: "sim-card");
            Assert.IsNotNull(card, ".sim-card root element must exist.");

            var header = root.Q<VisualElement>(className: "sim-card__header");
            Assert.IsNotNull(header, ".sim-card__header must exist.");

            var body = root.Q<VisualElement>(className: "sim-card__body");
            Assert.IsNotNull(body, ".sim-card__body must exist.");

            var leftCol = root.Q<VisualElement>(className: "sim-card__col-left");
            Assert.IsNotNull(leftCol, ".sim-card__col-left must exist.");

            var rightCol = root.Q<VisualElement>(className: "sim-card__col-right");
            Assert.IsNotNull(rightCol, ".sim-card__col-right must exist.");

            Assert.IsNotNull(root.Q<Label>("ItemName"), "ItemName must exist.");
            Assert.IsNotNull(root.Q<Label>("UnitPriceLabel"), "UnitPriceLabel must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnMinus"), "BtnMinus must exist.");
            Assert.IsNotNull(root.Q<TextField>("CardQtyInput"), "CardQtyInput must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnPlus"), "BtnPlus must exist.");
            Assert.IsNotNull(root.Q<Label>("LineTotalLabel"), "LineTotalLabel must exist.");
            Assert.IsNotNull(root.Q<Button>("AddToCartBtn"), "AddToCartBtn must exist.");
        }

        [Test]
        public void CartItemUXML_LoadsAndClonesSuccessfully()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/CartItem.uxml");
            Assert.IsNotNull(template, "CartItem.uxml must exist.");

            var root = template.CloneTree();
            Assert.Greater(root.childCount, 0, "CartItem.uxml must produce children.");

            Assert.IsNotNull(root.Q<Label>("CartItemName"), "CartItemName must exist.");
            Assert.IsNotNull(root.Q<Label>("CartItemSubtotal"), "CartItemSubtotal must exist.");
            Assert.IsNotNull(root.Q<Label>("CartItemUnitPrice"), "CartItemUnitPrice must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnCartMinus"), "BtnCartMinus must exist.");
            Assert.IsNotNull(root.Q<TextField>("CartQtyInput"), "CartQtyInput must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnCartPlus"), "BtnCartPlus must exist.");
        }

        // =========================================================================
        // Formatter Unit Tests
        // =========================================================================

        [Test]
        public void ZeroAllocCurrencyFormatter_FormatAmount_OutputsFormattedValue()
        {
            var label = new Label();
            ZeroAllocCurrencyFormatter.FormatAmount(label, 3500);
            Assert.AreEqual("3,500.00", label.text);

            ZeroAllocCurrencyFormatter.FormatAmount(label, 0);
            Assert.AreEqual("0.00", label.text);

            ZeroAllocCurrencyFormatter.FormatAmount(label, 2500);
            Assert.AreEqual("2,500.00", label.text);

            Assert.AreEqual("3,500.00", ZeroAllocCurrencyFormatter.GetFormattedAmount(3500));
            Assert.AreEqual("0.00", ZeroAllocCurrencyFormatter.GetFormattedAmount(0));
        }

        // =========================================================================
        // Supplies Balance Sync with EconomyManager
        // =========================================================================

        [Test]
        public void SuppliesPresenter_InitializesWithEconomyManagerCurrentBalance()
        {
            var kioskTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_Kiosk.uxml");
            var marketTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskMarket.uxml");
            var cardTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/SupplyItemCard.uxml");

            var root = kioskTemplate.CloneTree();
            var templates = new Dictionary<string, VisualTreeAsset>
            {
                { IronOSKioskPresenter.ViewIdMarket, marketTemplate }
            };

            var presenter = new IronOSKioskPresenter(root, templates, cardTemplate);
            presenter.Initialize();

            // Open market view
            presenter.SwitchActiveView(IronOSKioskPresenter.ViewIdMarket);

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.IsNotNull(balanceDisplay);
            Assert.AreEqual("2,500.00", balanceDisplay.text, "Market balance display should reflect initial $2,500.00");

            presenter.Dispose();
        }

        [Test]
        public void SuppliesPresenter_UpdatesLiveWhenEconomyBalanceChanges()
        {
            var kioskTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_Kiosk.uxml");
            var marketTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskMarket.uxml");
            var cardTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/SupplyItemCard.uxml");

            var root = kioskTemplate.CloneTree();
            var templates = new Dictionary<string, VisualTreeAsset>
            {
                { IronOSKioskPresenter.ViewIdMarket, marketTemplate }
            };

            var presenter = new IronOSKioskPresenter(root, templates, cardTemplate);
            presenter.Initialize();
            presenter.SwitchActiveView(IronOSKioskPresenter.ViewIdMarket);

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.AreEqual("2,500.00", balanceDisplay.text);

            // Simulating Bank Loan (+1000)
            EconomyManager.Instance.Earn(1000, "Bank Loan");
            Assert.AreEqual(3500, EconomyManager.Instance.CurrentBalance);

            // Supplies display must update immediately without reloading
            Assert.AreEqual("3,500.00", balanceDisplay.text,
                "Supplies balance display must synchronize with EconomyManager after loan.");

            // Simulating Bank Loan Repayment (-500)
            EconomyManager.Instance.Spend(500, "Loan Payment");
            Assert.AreEqual(3000, EconomyManager.Instance.CurrentBalance);
            Assert.AreEqual("3,000.00", balanceDisplay.text,
                "Supplies balance display must synchronize with EconomyManager after payment.");

            presenter.Dispose();
        }

        [Test]
        public void SuppliesPresenter_TakingBankLoan_DirectlySynchronizesSupplies()
        {
            var kioskTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_Kiosk.uxml");
            var marketTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskMarket.uxml");
            var cardTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/SupplyItemCard.uxml");

            var root = kioskTemplate.CloneTree();
            var templates = new Dictionary<string, VisualTreeAsset>
            {
                { IronOSKioskPresenter.ViewIdMarket, marketTemplate }
            };

            var presenter = new IronOSKioskPresenter(root, templates, cardTemplate);
            presenter.Initialize();
            presenter.SwitchActiveView(IronOSKioskPresenter.ViewIdMarket);

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.AreEqual("2,500.00", balanceDisplay.text);

            // Take tier 0 loan ($1,000) via BankManager
            bool loanSuccess = _bankManager.TakeLoan(0);
            Assert.IsTrue(loanSuccess, "Loan 0 should be successfully taken.");
            Assert.AreEqual(3500, EconomyManager.Instance.CurrentBalance);

            // Verify supplies screen updated to $3,500.00
            Assert.AreEqual("3,500.00", balanceDisplay.text,
                "Supplies balance display must match $3,500.00 immediately when loan is taken in BANK.app.");

            presenter.Dispose();
        }

        [Test]
        public void SuppliesPresenter_UnsubscribesOnDispose_LapsedListenerCompliance()
        {
            var kioskTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_Kiosk.uxml");
            var marketTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskMarket.uxml");
            var cardTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/SupplyItemCard.uxml");

            var root = kioskTemplate.CloneTree();
            var templates = new Dictionary<string, VisualTreeAsset>
            {
                { IronOSKioskPresenter.ViewIdMarket, marketTemplate }
            };

            var presenter = new IronOSKioskPresenter(root, templates, cardTemplate);
            presenter.Initialize();
            presenter.SwitchActiveView(IronOSKioskPresenter.ViewIdMarket);

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.AreEqual("2,500.00", balanceDisplay.text);

            // Dispose presenter
            presenter.Dispose();

            // Mutating economy should not cause null reference exceptions or errors
            Assert.DoesNotThrow(() =>
            {
                EconomyManager.Instance.Earn(500, "Post Dispose Earn");
            });
        }
    }
}
