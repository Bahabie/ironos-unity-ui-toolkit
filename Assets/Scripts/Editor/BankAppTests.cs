// =============================================================================
// BankAppTests.cs
// Iron Legacy: Industrial Rise
// Phase 4.7 — BANK.app Corporate Credit & Debt Management Unit Tests
// =============================================================================

using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using IronLegacy.Economy;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.UI.IronOS.Presenters;

namespace IronLegacy.Editor
{
    [TestFixture]
    public class BankAppTests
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
        public void BankUXML_LoadsAndClonesSuccessfully()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml");
            Assert.IsNotNull(template, "IronOS_KioskBank.uxml must exist in project.");

            var root = template.CloneTree();
            Assert.Greater(root.childCount, 0, "IronOS_KioskBank.uxml must produce children (LAW 3).");

            // Header Elements
            var closeBtn = root.Q<Button>("WindowCloseBtn");
            Assert.IsNotNull(closeBtn, "WindowCloseBtn must exist.");

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.IsNotNull(balanceDisplay, "PlayerBalanceDisplay must exist.");

            // Tab Navigation
            var tabLoans = root.Q<Button>("TabBtn_Loans");
            Assert.IsNotNull(tabLoans, "TabBtn_Loans must exist.");

            var tabPayments = root.Q<Button>("TabBtn_Payments");
            Assert.IsNotNull(tabPayments, "TabBtn_Payments must exist.");

            // Container A: Loans Grid
            var gridLoans = root.Q<VisualElement>("Grid_Loans");
            Assert.IsNotNull(gridLoans, "Grid_Loans container must exist.");

            var card1 = root.Q<VisualElement>("LoanCard_1");
            var card2 = root.Q<VisualElement>("LoanCard_2");
            var card3 = root.Q<VisualElement>("LoanCard_3");
            Assert.IsNotNull(card1, "LoanCard_1 must exist.");
            Assert.IsNotNull(card2, "LoanCard_2 must exist.");
            Assert.IsNotNull(card3, "LoanCard_3 must exist.");

            var btnTake1 = root.Q<Button>("BtnTakeLoan_1");
            var btnTake2 = root.Q<Button>("BtnTakeLoan_2");
            var btnTake3 = root.Q<Button>("BtnTakeLoan_3");
            Assert.IsNotNull(btnTake1, "BtnTakeLoan_1 must exist.");
            Assert.IsNotNull(btnTake2, "BtnTakeLoan_2 must exist.");
            Assert.IsNotNull(btnTake3, "BtnTakeLoan_3 must exist.");

            // Container B: Payments Panel
            var panelPayments = root.Q<VisualElement>("Panel_Payments");
            Assert.IsNotNull(panelPayments, "Panel_Payments container must exist.");

            var summaryDebt = root.Q<Label>("SummaryTotalDebt");
            var summaryDue = root.Q<Label>("SummaryDailyDue");
            var summaryRating = root.Q<Label>("SummaryDebtRating");
            Assert.IsNotNull(summaryDebt, "SummaryTotalDebt must exist.");
            Assert.IsNotNull(summaryDue, "SummaryDailyDue must exist.");
            Assert.IsNotNull(summaryRating, "SummaryDebtRating must exist.");

            var emptyState = root.Q<VisualElement>("PaymentsEmptyState");
            Assert.IsNotNull(emptyState, "PaymentsEmptyState must exist.");

            var paymentsList = root.Q<VisualElement>("PaymentsListContainer");
            Assert.IsNotNull(paymentsList, "PaymentsListContainer must exist.");

            // Header Title & Subtitle (No '//' slashes)
            var title = root.Q<Label>(className: "sim-window__title");
            Assert.IsNotNull(title, "sim-window__title must exist.");
            Assert.AreEqual("BANK", title.text);

            var subtitle = root.Q<Label>(className: "bank-header-subtitle");
            Assert.IsNotNull(subtitle, "bank-header-subtitle must exist.");
            Assert.AreEqual("CORPORATE CREDIT & FINANCES", subtitle.text);

            // Verify hero boxes and tier pill/name structure
            var heroBoxes = root.Query<VisualElement>(className: "bank-card__hero-box").ToList();
            Assert.AreEqual(3, heroBoxes.Count, "All 3 loan cards must have a hero amount box.");

            var tierPills = root.Query<Label>(className: "bank-card__tier-pill").ToList();
            Assert.GreaterOrEqual(tierPills.Count, 3, "All loan cards must have a tier pill badge.");

            var tierNames = root.Query<Label>(className: "bank-card__tier-name").ToList();
            Assert.GreaterOrEqual(tierNames.Count, 3, "All loan cards must have a tier name label.");

            var sliderBoxes = root.Query<VisualElement>(className: "bank-card__slider-box").ToList();
            Assert.AreEqual(0, sliderBoxes.Count, "Broken slider boxes must be completely purged from UXML.");

            var btnViewLoans = root.Q<Button>("BtnViewLoans");
            Assert.IsNotNull(btnViewLoans, "BtnViewLoans must exist in PaymentsEmptyState.");

            var emptyTitle = root.Q<Label>(className: "bank-empty-state__title");
            Assert.IsNotNull(emptyTitle, "bank-empty-state__title must exist.");
            Assert.AreEqual("ALL FINANCIAL LIABILITIES SETTLED", emptyTitle.text);

            // Repayment rows and progress bar fills
            for (int i = 1; i <= 3; i++)
            {
                var row = root.Q<VisualElement>($"PaymentRow_{i}");
                Assert.IsNotNull(row, $"PaymentRow_{i} must exist.");

                var progressFill = root.Q<VisualElement>($"PaymentProgressFill_{i}");
                Assert.IsNotNull(progressFill, $"PaymentProgressFill_{i} must exist.");

                var btnInstallment = root.Q<Button>($"BtnPayInstallment_{i}");
                Assert.IsNotNull(btnInstallment, $"BtnPayInstallment_{i} must exist.");

                var btnPayOff = root.Q<Button>($"BtnPayOff_{i}");
                Assert.IsNotNull(btnPayOff, $"BtnPayOff_{i} must exist.");
            }
        }

        // =========================================================================
        // Sub-Navigation Tab Swapping Tests
        // =========================================================================

        [Test]
        public void BankAppMVP_TabSelection_SwapsContainersAndRaisesEvent()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml");
            var root = template.CloneTree();

            var view = new BankAppView(root);
            var presenter = new BankAppPresenter(view, _bankManager);
            presenter.Initialize();

            // Default state: Loans tab active
            Assert.AreEqual(BankTabId.Loans, presenter.CurrentTab);

            var tabLoans = root.Q<Button>("TabBtn_Loans");
            var tabPayments = root.Q<Button>("TabBtn_Payments");
            var gridLoans = root.Q<VisualElement>("Grid_Loans");
            var panelPayments = root.Q<VisualElement>("Panel_Payments");

            Assert.IsTrue(tabLoans.ClassListContains(BankAppView.TabBtnActiveClass));
            Assert.IsFalse(tabPayments.ClassListContains(BankAppView.TabBtnActiveClass));
            Assert.IsFalse(gridLoans.ClassListContains(BankAppView.PanelHiddenClass));
            Assert.IsTrue(panelPayments.ClassListContains(BankAppView.PanelHiddenClass));

            // Select Payments tab
            BankTabId switchedTab = BankTabId.Loans;
            presenter.OnTabChanged += t => switchedTab = t;

            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabPayments;
                tabPayments.SendEvent(evt);
            }

            Assert.AreEqual(BankTabId.Payments, presenter.CurrentTab);
            Assert.AreEqual(BankTabId.Payments, switchedTab);
            Assert.IsFalse(tabLoans.ClassListContains(BankAppView.TabBtnActiveClass));
            Assert.IsTrue(tabPayments.ClassListContains(BankAppView.TabBtnActiveClass));
            Assert.IsTrue(gridLoans.ClassListContains(BankAppView.PanelHiddenClass));
            Assert.IsFalse(panelPayments.ClassListContains(BankAppView.PanelHiddenClass));

            // Select Loans tab back
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabLoans;
                tabLoans.SendEvent(evt);
            }

            Assert.AreEqual(BankTabId.Loans, presenter.CurrentTab);
            Assert.IsTrue(tabLoans.ClassListContains(BankAppView.TabBtnActiveClass));
            Assert.IsFalse(gridLoans.ClassListContains(BankAppView.PanelHiddenClass));

            presenter.Dispose();
        }

        // =========================================================================
        // Loan Application & Treasury Disbursement Tests
        // =========================================================================

        [Test]
        public void BankManager_TakeLoan_DisbursesPrincipalAndRegistersLoan()
        {
            int startingBalance = _ecoManager.CurrentBalance;
            int principal = BankManager.Packages[0].PrincipalAmount; // 1000

            Assert.IsTrue(_bankManager.CanTakeLoan(0), "Package 0 must initially be available.");

            bool success = _bankManager.TakeLoan(0);
            Assert.IsTrue(success, "TakeLoan must succeed.");

            // Verify Treasury disbursement
            Assert.AreEqual(startingBalance + principal, _ecoManager.CurrentBalance, "Treasury balance must increase by principal amount.");

            // Verify loan tracking
            Assert.IsTrue(_bankManager.IsPackageActive(0), "Package 0 must be marked active.");
            Assert.AreEqual(1, _bankManager.ActiveLoans.Count, "ActiveLoans count must be 1.");
            Assert.AreEqual(1150, _bankManager.TotalActiveDebt, "Total active debt must match package payback.");

            // Cannot take the same package again
            Assert.IsFalse(_bankManager.CanTakeLoan(0), "Cannot take the same package while active.");
            Assert.IsFalse(_bankManager.TakeLoan(0), "Duplicate TakeLoan attempt must return false.");
        }

        [Test]
        public void BankAppMVP_TakeLoan_UpdatesViewAndDisablesButton()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml");
            var root = template.CloneTree();

            var view = new BankAppView(root);
            var presenter = new BankAppPresenter(view, _bankManager);
            presenter.Initialize();

            var btnTake1 = root.Q<Button>("BtnTakeLoan_1");
            Assert.IsTrue(btnTake1.enabledSelf, "Loan button 1 must initially be enabled.");
            Assert.IsTrue(string.Equals(btnTake1.text, "TAKE LOAN", System.StringComparison.OrdinalIgnoreCase));

            // Click Take Loan 1
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnTake1;
                btnTake1.SendEvent(evt);
            }

            Assert.IsTrue(_bankManager.IsPackageActive(0));
            Assert.IsFalse(btnTake1.enabledSelf, "Loan button 1 must be disabled once taken.");
            Assert.IsTrue(btnTake1.ClassListContains(BankAppView.LoanBtnTakenClass));
            Assert.AreEqual("LOAN ACTIVE", btnTake1.text);

            presenter.Dispose();
        }

        // =========================================================================
        // Amortization & Repayment Tests
        // =========================================================================

        [Test]
        public void BankManager_PayInstallment_DeductsFundsAndReducesDebt()
        {
            _bankManager.TakeLoan(0); // $1,000 principal, $1,150 total, $77 daily payment
            BankLoanRecord loan = _bankManager.GetLoanByPackage(0);
            int balanceBeforePayment = _ecoManager.CurrentBalance;
            int debtBeforePayment = _bankManager.TotalActiveDebt;

            bool success = _bankManager.PayDailyInstallment(loan.LoanId);
            Assert.IsTrue(success);

            // Check fund deduction
            Assert.AreEqual(balanceBeforePayment - loan.DailyPayment, _ecoManager.CurrentBalance);

            // Check debt reduction
            Assert.AreEqual(debtBeforePayment - loan.DailyPayment, _bankManager.TotalActiveDebt);

            BankLoanRecord updatedLoan = _bankManager.GetLoanByPackage(0);
            Assert.AreEqual(loan.RemainingDays - 1, updatedLoan.RemainingDays);
        }

        [Test]
        public void BankManager_PayOffEarly_ClearsDebtAndReactivatesPackage()
        {
            _ecoManager.Earn(50000, "High Capital");
            _bankManager.TakeLoan(1); // $5,000 principal, $6,125 payback

            BankLoanRecord loan = _bankManager.GetLoanByPackage(1);
            Assert.AreEqual(6125, loan.RemainingBalance);

            int balanceBefore = _ecoManager.CurrentBalance;
            bool success = _bankManager.PayOffEarly(loan.LoanId);
            Assert.IsTrue(success);

            // Paid full remaining balance
            Assert.AreEqual(balanceBefore - 6125, _ecoManager.CurrentBalance);
            Assert.AreEqual(0, _bankManager.TotalActiveDebt);
            Assert.IsFalse(_bankManager.IsPackageActive(1));
            Assert.AreEqual(0, _bankManager.ActiveLoans.Count);
            Assert.IsTrue(_bankManager.CanTakeLoan(1), "Package 1 must be available again after full payoff.");
        }

        [Test]
        public void BankAppMVP_PaymentsPanel_ReflectsActiveDebt()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml");
            var root = template.CloneTree();

            var view = new BankAppView(root);
            var presenter = new BankAppPresenter(view, _bankManager);
            presenter.Initialize();

            var emptyState = root.Q<VisualElement>("PaymentsEmptyState");
            var row1 = root.Q<VisualElement>("PaymentRow_1");
            var summaryDebt = root.Q<Label>("SummaryTotalDebt");

            // Empty state initially visible
            Assert.AreEqual(DisplayStyle.Flex, emptyState.style.display.value);
            Assert.AreEqual(DisplayStyle.None, row1.style.display.value);
            Assert.AreEqual("$0.00", summaryDebt.text);

            var summaryDue = root.Q<Label>("SummaryDailyDue");
            Assert.AreEqual("$0.00 / DAY", summaryDue.text);

            var summaryRating = root.Q<Label>("SummaryDebtRating");
            Assert.AreEqual("AAA PRIME RATED", summaryRating.text);
            Assert.IsTrue(summaryRating.ClassListContains("bank-summary-tile__val--prime"));

            // Take Loan 1
            _bankManager.TakeLoan(0);
            presenter.RefreshAll();

            // Row 1 should now be visible and empty state hidden
            Assert.AreEqual(DisplayStyle.None, emptyState.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, row1.style.display.value);
            Assert.AreEqual("$1,150.00", summaryDebt.text);
            Assert.AreEqual("$77.00 / DAY", summaryDue.text);
            Assert.AreEqual("ACTIVE GOOD STANDING", summaryRating.text);
            Assert.IsTrue(summaryRating.ClassListContains("bank-summary-tile__val--warning"));

            // Check repayment row formatted values
            var remainingLabel = root.Q<Label>("PaymentRemaining_1");
            var dailyLabel = root.Q<Label>("PaymentDaily_1");
            var btnInstallment = root.Q<Button>("BtnPayInstallment_1");
            var btnPayOff = root.Q<Button>("BtnPayOff_1");
            Assert.AreEqual("$1,150.00", remainingLabel.text);
            Assert.AreEqual("$77.00 / DAY", dailyLabel.text);
            Assert.AreEqual("PAY INSTALLMENT ($77.00)", btnInstallment.text);
            Assert.AreEqual("SETTLE FULL BALANCE ($1,150.00)", btnPayOff.text);

            presenter.Dispose();
        }

        [Test]
        public void BankAppMVP_LapsedListener_CleanDisposal()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml");
            var root = template.CloneTree();

            var view = new BankAppView(root);
            var presenter = new BankAppPresenter(view, _bankManager);
            presenter.Initialize();

            bool closeInvoked = false;
            presenter.OnCloseRequested += () => closeInvoked = true;

            // Trigger close button
            var closeBtn = root.Q<Button>("WindowCloseBtn");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = closeBtn;
                closeBtn.SendEvent(evt);
            }
            Assert.IsTrue(closeInvoked);

            // Dispose presenter
            presenter.Dispose();

            // After disposal, balance changes should not throw or invoke delegates
            Assert.DoesNotThrow(() =>
            {
                _ecoManager.Earn(100, "After Dispose Earn");
                _bankManager.TakeLoan(2);
            });
        }

        [Test]
        public void BankAppMVP_BtnViewLoans_SwitchesToLoansTab()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml");
            var root = template.CloneTree();

            var view = new BankAppView(root);
            var presenter = new BankAppPresenter(view, _bankManager);
            presenter.Initialize();

            // Switch to payments first
            view.ShowTab(BankTabId.Payments);
            Assert.AreEqual(BankTabId.Payments, presenter.CurrentTab);

            // Click "VIEW AVAILABLE LOANS" empty state button
            var btnViewLoans = root.Q<Button>("BtnViewLoans");
            Assert.IsNotNull(btnViewLoans);

            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnViewLoans;
                btnViewLoans.SendEvent(evt);
            }

            Assert.AreEqual(BankTabId.Loans, presenter.CurrentTab);
            var gridLoans = root.Q<VisualElement>("Grid_Loans");
            Assert.IsFalse(gridLoans.ClassListContains(BankAppView.PanelHiddenClass));

            presenter.Dispose();
        }
    }
}
