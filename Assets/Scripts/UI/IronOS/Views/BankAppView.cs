// =============================================================================
// BankAppView.cs
// Iron Legacy: Industrial Rise
// BANK.app — Corporate Credit & Debt Management Console
// =============================================================================
//
// PURPOSE:
//   Passive View for the BANK.app corporate credit and loan repayment window.
//   Owns no business logic. Queries all VisualElement references ONCE during
//   BindUIElements() and exposes an imperative API driven by BankAppPresenter.
//
// UI TOOLKIT COMPLIANCE:
//   LAW 1: Operates on cloned VisualElement subtree; retains UIDocument ScreenSpaceOverlay.
//   LAW 2: 100% literal hex colors in USS, zero CSS variables.
//   LAW 3: Verifies child count > 0 after CloneTree.
//   LAW 4: BankAppPresenter owns event lifecycle and clean disposal.
//   Zero-GC: Zero runtime allocations in event callbacks or element queries.
//
// =============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.Economy;
using IronLegacy.UI.IronOS.Core;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Subsystem tabs in BANK.app.
    /// </summary>
    public enum BankTabId : byte
    {
        Loans    = 0,
        Payments = 1
    }

    /// <summary>
    /// Passive View for the IronOS Corporate Bank window.
    /// </summary>
    public sealed class BankAppView : IView, IDisposable
    {
        // ── Constants ────────────────────────────────────────────────────────
        public const string TabBtnActiveClass  = "bank-tab-btn--active";
        public const string LoanBtnTakenClass  = "bank-loan-btn--taken";
        public const string PanelHiddenClass   = "bank-panel--hidden";
        public const int    k_LoanPackageCount = 3;

        // ── Root Container ───────────────────────────────────────────────────
        public VisualElement Root { get; private set; }

        // ── Chrome & Navigation ──────────────────────────────────────────────
        private Button        _btnClose;
        private Button        _tabBtnLoans;
        private Button        _tabBtnPayments;
        private Label         _playerBalanceDisplay;

        // ── Containers ───────────────────────────────────────────────────────
        private VisualElement _gridLoans;
        private VisualElement _panelPayments;

        // ── Container A: Loan Offer Buttons ──────────────────────────────────
        private readonly Button[] _btnTakeLoans = new Button[k_LoanPackageCount];

        // ── Container B: Payment & Amortization Elements ─────────────────────
        private Label         _summaryTotalDebt;
        private Label         _summaryDailyDue;
        private Label         _summaryDebtRating;
        private VisualElement _paymentsEmptyState;
        private VisualElement _paymentsListContainer;
        private Button        _btnViewLoans;

        private readonly VisualElement[] _paymentRows          = new VisualElement[k_LoanPackageCount];
        private readonly Label[]         _paymentRemainingLabels = new Label[k_LoanPackageCount];
        private readonly Label[]         _paymentDailyLabels   = new Label[k_LoanPackageCount];
        private readonly Label[]         _paymentDaysLabels    = new Label[k_LoanPackageCount];
        private readonly VisualElement[] _paymentProgressFills = new VisualElement[k_LoanPackageCount];
        private readonly Button[]        _btnPayInstallments   = new Button[k_LoanPackageCount];
        private readonly Button[]        _btnPayOffTotals      = new Button[k_LoanPackageCount];

        // ── Event Delegates & Subscriptions ──────────────────────────────────
        private EventRegistry _eventRegistry;

        public event Action<int>       OnTakeLoanClicked;
        public event Action<BankTabId> OnTabSelected;
        public event Action<int>       OnPayInstallmentClicked;
        public event Action<int>       OnPayOffTotalClicked;
        public event Action            OnCloseClicked;

        // ── Constructors ─────────────────────────────────────────────────────

        /// <summary>
        /// Constructs a <see cref="BankAppView"/> wrapping an existing VisualElement root.
        /// </summary>
        public BankAppView(VisualElement root)
        {
            if (root == null)
            {
                Debug.LogError("[BankAppView] Root VisualElement is null. LAW 3 violation.");
                return;
            }

            Root = root;
            BindUIElements(root);
        }

        /// <summary>
        /// Constructs a <see cref="BankAppView"/> by cloning a <see cref="VisualTreeAsset"/> into <paramref name="parent"/>.
        /// </summary>
        public BankAppView(VisualElement parent, VisualTreeAsset template)
        {
            if (template == null)
            {
                Debug.LogError("[BankAppView] VisualTreeAsset template is null. LAW 3 violation.");
                return;
            }

            VisualElement container = template.CloneTree();
            if (container.childCount == 0)
            {
                Debug.LogError("[BankAppView] CloneTree produced empty visual tree. LAW 3 violation.");
                return;
            }

            Root = container;
            if (parent != null)
            {
                container.style.flexGrow = 1f;
                container.style.width    = Length.Percent(100);
                container.style.height   = Length.Percent(100);
                parent.Add(container);
            }

            BindUIElements(Root);
        }

        // ── Element Binding ──────────────────────────────────────────────────

        /// <summary>
        /// Queries all named elements once and registers Zero-GC input callbacks.
        /// </summary>
        public void BindUIElements(VisualElement root)
        {
            if (root == null) return;

            _eventRegistry?.Dispose();
            _eventRegistry = new EventRegistry();

            // Window Chrome
            _btnClose             = root.Q<Button>("WindowCloseBtn");
            _tabBtnLoans          = root.Q<Button>("TabBtn_Loans");
            _tabBtnPayments       = root.Q<Button>("TabBtn_Payments");
            _playerBalanceDisplay = root.Q<Label>("PlayerBalanceDisplay");

            // Main Content Containers
            _gridLoans     = root.Q<VisualElement>("Grid_Loans");
            _panelPayments = root.Q<VisualElement>("Panel_Payments");

            // Loan Offer Buttons (Packages 0, 1, 2)
            _btnTakeLoans[0] = root.Q<Button>("BtnTakeLoan_1");
            _btnTakeLoans[1] = root.Q<Button>("BtnTakeLoan_2");
            _btnTakeLoans[2] = root.Q<Button>("BtnTakeLoan_3");

            // Payments Summary & List
            _summaryTotalDebt      = root.Q<Label>("SummaryTotalDebt");
            _summaryDailyDue       = root.Q<Label>("SummaryDailyDue");
            _summaryDebtRating     = root.Q<Label>("SummaryDebtRating");
            _paymentsEmptyState    = root.Q<VisualElement>("PaymentsEmptyState");
            _paymentsListContainer = root.Q<VisualElement>("PaymentsListContainer");
            _btnViewLoans          = root.Q<Button>("BtnViewLoans");

            // Per-Package Payment Row Elements
            for (int i = 0; i < k_LoanPackageCount; i++)
            {
                int num = i + 1;
                _paymentRows[i]            = root.Q<VisualElement>($"PaymentRow_{num}");
                _paymentRemainingLabels[i] = root.Q<Label>($"PaymentRemaining_{num}");
                _paymentDailyLabels[i]     = root.Q<Label>($"PaymentDaily_{num}");
                _paymentDaysLabels[i]      = root.Q<Label>($"PaymentDays_{num}");
                _paymentProgressFills[i]   = root.Q<VisualElement>($"PaymentProgressFill_{num}");
                _btnPayInstallments[i]     = root.Q<Button>($"BtnPayInstallment_{num}");
                _btnPayOffTotals[i]        = root.Q<Button>($"BtnPayOff_{num}");
            }

            // ── Register Zero-GC Event Callbacks ─────────────────────────────
            if (_btnClose != null)
            {
                _eventRegistry.Register<ClickEvent>(_btnClose, _ => OnCloseClicked?.Invoke());
            }

            if (_tabBtnLoans != null)
            {
                _eventRegistry.Register<ClickEvent>(_tabBtnLoans, _ => OnTabSelected?.Invoke(BankTabId.Loans));
            }

            if (_tabBtnPayments != null)
            {
                _eventRegistry.Register<ClickEvent>(_tabBtnPayments, _ => OnTabSelected?.Invoke(BankTabId.Payments));
            }

            if (_btnViewLoans != null)
            {
                _eventRegistry.Register<ClickEvent>(_btnViewLoans, _ => OnTabSelected?.Invoke(BankTabId.Loans));
            }

            for (int i = 0; i < k_LoanPackageCount; i++)
            {
                int index = i;
                if (_btnTakeLoans[i] != null)
                {
                    _eventRegistry.Register<ClickEvent>(_btnTakeLoans[i], _ => OnTakeLoanClicked?.Invoke(index));
                }

                if (_btnPayInstallments[i] != null)
                {
                    _eventRegistry.Register<ClickEvent>(_btnPayInstallments[i], _ => OnPayInstallmentClicked?.Invoke(index));
                }

                if (_btnPayOffTotals[i] != null)
                {
                    _eventRegistry.Register<ClickEvent>(_btnPayOffTotals[i], _ => OnPayOffTotalClicked?.Invoke(index));
                }
            }
        }

        // ── Public Imperative API ────────────────────────────────────────────

        /// <summary>
        /// Swaps active tab styling and container visibility with zero heap allocation.
        /// </summary>
        public void ShowTab(BankTabId tab)
        {
            if (_tabBtnLoans == null || _tabBtnPayments == null) return;

            if (tab == BankTabId.Loans)
            {
                _tabBtnLoans.AddToClassList(TabBtnActiveClass);
                _tabBtnPayments.RemoveFromClassList(TabBtnActiveClass);

                if (_gridLoans != null) _gridLoans.RemoveFromClassList(PanelHiddenClass);
                if (_panelPayments != null) _panelPayments.AddToClassList(PanelHiddenClass);
            }
            else
            {
                _tabBtnPayments.AddToClassList(TabBtnActiveClass);
                _tabBtnLoans.RemoveFromClassList(TabBtnActiveClass);

                if (_gridLoans != null) _gridLoans.AddToClassList(PanelHiddenClass);
                if (_panelPayments != null) _panelPayments.RemoveFromClassList(PanelHiddenClass);
            }
        }

        /// <summary>
        /// Updates the visual availability and CTA button state of a loan package card.
        /// </summary>
        public void UpdateLoanStatus(int packageIndex, bool isTaken)
        {
            if (packageIndex < 0 || packageIndex >= k_LoanPackageCount) return;

            Button btn = _btnTakeLoans[packageIndex];
            if (btn == null) return;

            if (isTaken)
            {
                btn.SetEnabled(false);
                btn.AddToClassList(LoanBtnTakenClass);
                btn.text = "LOAN ACTIVE";
            }
            else
            {
                btn.SetEnabled(true);
                btn.RemoveFromClassList(LoanBtnTakenClass);
                btn.text = "TAKE LOAN";
            }
        }

        /// <summary>
        /// Updates the top right treasury balance readout using ZeroAllocCurrencyFormatter.
        /// </summary>
        public void UpdateBalance(int balance)
        {
            if (_playerBalanceDisplay != null)
            {
                ZeroAllocCurrencyFormatter.FormatSingle(_playerBalanceDisplay, balance);
            }
        }

        /// <summary>
        /// Synchronizes the Payments panel with active loan debt, amortization schedule, and empty state.
        /// </summary>
        public void UpdatePaymentsPanel(IReadOnlyList<BankLoanRecord> activeLoans, int totalDebt, int nextInstallment)
        {
            // Update Summary Card
            if (_summaryTotalDebt != null)
            {
                ZeroAllocCurrencyFormatter.FormatCurrency(_summaryTotalDebt, totalDebt);
            }

            if (_summaryDailyDue != null)
            {
                ZeroAllocCurrencyFormatter.FormatDailyRate(_summaryDailyDue, nextInstallment);
            }

            if (_summaryDebtRating != null)
            {
                if (totalDebt == 0)
                {
                    _summaryDebtRating.text = "AAA PRIME RATED";
                    _summaryDebtRating.RemoveFromClassList("bank-summary-tile__val--warning");
                    _summaryDebtRating.AddToClassList("bank-summary-tile__val--prime");
                }
                else
                {
                    _summaryDebtRating.text = "ACTIVE GOOD STANDING";
                    _summaryDebtRating.RemoveFromClassList("bank-summary-tile__val--prime");
                    _summaryDebtRating.AddToClassList("bank-summary-tile__val--warning");
                }
            }

            // Toggle Empty State vs List
            bool hasLoans = activeLoans != null && activeLoans.Count > 0;
            if (_paymentsEmptyState != null)
            {
                _paymentsEmptyState.style.display = hasLoans ? DisplayStyle.None : DisplayStyle.Flex;
            }

            // Update individual package payment rows
            for (int i = 0; i < k_LoanPackageCount; i++)
            {
                VisualElement row = _paymentRows[i];
                if (row == null) continue;

                BankLoanRecord activeLoan = default;
                bool found = false;

                if (activeLoans != null)
                {
                    int count = activeLoans.Count;
                    for (int j = 0; j < count; j++)
                    {
                        if (activeLoans[j].PackageIndex == i)
                        {
                            activeLoan = activeLoans[j];
                            found = true;
                            break;
                        }
                    }
                }

                if (found)
                {
                    row.style.display = DisplayStyle.Flex;

                    if (_paymentRemainingLabels[i] != null)
                    {
                        ZeroAllocCurrencyFormatter.FormatCurrency(_paymentRemainingLabels[i], activeLoan.RemainingBalance);
                    }

                    if (_paymentDailyLabels[i] != null)
                    {
                        ZeroAllocCurrencyFormatter.FormatDailyRate(_paymentDailyLabels[i], activeLoan.DailyPayment);
                    }

                    if (_paymentDaysLabels[i] != null)
                    {
                        _paymentDaysLabels[i].text = $"{activeLoan.RemainingDays} Days Left";
                    }

                    if (_paymentProgressFills[i] != null)
                    {
                        float pct = activeLoan.TotalDays > 0
                            ? Mathf.Clamp01((float)(activeLoan.TotalDays - activeLoan.RemainingDays) / activeLoan.TotalDays) * 100f
                            : 0f;
                        _paymentProgressFills[i].style.width = Length.Percent(pct);
                    }

                    if (_btnPayInstallments[i] != null)
                    {
                        _btnPayInstallments[i].SetEnabled(true);
                        ZeroAllocCurrencyFormatter.FormatInstallmentButton(_btnPayInstallments[i], activeLoan.DailyPayment);
                    }

                    if (_btnPayOffTotals[i] != null)
                    {
                        _btnPayOffTotals[i].SetEnabled(true);
                        ZeroAllocCurrencyFormatter.FormatPayOffButton(_btnPayOffTotals[i], activeLoan.RemainingBalance);
                    }
                }
                else
                {
                    row.style.display = DisplayStyle.None;
                }
            }
        }

        // ── IDisposable ──────────────────────────────────────────────────────

        public void Dispose()
        {
            _eventRegistry?.Dispose();
            _eventRegistry = null;

            OnTakeLoanClicked       = null;
            OnTabSelected           = null;
            OnPayInstallmentClicked = null;
            OnPayOffTotalClicked    = null;
            OnCloseClicked          = null;
        }
    }
}
