// =============================================================================
// BankAppPresenter.cs
// Iron Legacy: Industrial Rise
// BANK.app — Corporate Credit & Debt Management Presenter
// =============================================================================
//
// PURPOSE:
//   Presenter driving the BANK.app corporate credit and debt management console.
//   Coordinates loan disbursements, installment schedules, early debt payoffs,
//   sub-view tab swapping, and live treasury synchronization.
//
// LAPSED LISTENER COMPLIANCE (LAW 4):
//   Subscribes in Initialize() to EconomyManager.Instance.OnBalanceChanged,
//   BankManager.Instance.OnLoansUpdated, and view callbacks.
//   Unsubscribes cleanly in OnDispose().
//
// ZERO-GC CONTRACT:
//   Zero runtime allocations in event callbacks. Uses pre-allocated structures
//   and ZeroAllocCurrencyFormatter.
//
// =============================================================================

using System;
using UnityEngine;
using IronLegacy.Economy;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.UI.IronOS.Views;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Presenter driving the BANK.app window.
    /// </summary>
    public sealed class BankAppPresenter : BasePresenter
    {
        // ── View & Model References ──────────────────────────────────────────
        private readonly BankAppView _view;
        private readonly BankManager _bankManager;

        public BankTabId CurrentTab { get; private set; } = BankTabId.Loans;

        // ── Public Events ────────────────────────────────────────────────────
        public event Action            OnCloseRequested;
        public event Action<BankTabId> OnTabChanged;

        // ── Constructor ──────────────────────────────────────────────────────
        public BankAppPresenter(BankAppView view, BankManager bankManager = null)
        {
            _view        = view;
            _bankManager = bankManager ?? BankManager.Instance;
        }

        // ── BasePresenter Lifecycle ──────────────────────────────────────────

        public override void Initialize()
        {
            base.Initialize();

            if (_view == null) return;

            // Wire View Callbacks
            _view.OnTabSelected           += HandleTabSelected;
            _view.OnTakeLoanClicked       += HandleTakeLoanClicked;
            _view.OnPayInstallmentClicked += HandlePayInstallmentClicked;
            _view.OnPayOffTotalClicked    += HandlePayOffTotalClicked;
            _view.OnCloseClicked          += HandleCloseClicked;

            // Wire Model Events
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged += HandleBalanceChanged;
            }

            var bm = _bankManager ?? BankManager.Instance;
            if (bm != null)
            {
                bm.OnLoansUpdated += RefreshAll;
            }

            // Set initial tab
            SetTab(BankTabId.Loans);

            // Populate initial state
            RefreshAll();
        }

        protected override void OnDispose()
        {
            if (_view != null)
            {
                _view.OnTabSelected           -= HandleTabSelected;
                _view.OnTakeLoanClicked       -= HandleTakeLoanClicked;
                _view.OnPayInstallmentClicked -= HandlePayInstallmentClicked;
                _view.OnPayOffTotalClicked    -= HandlePayOffTotalClicked;
                _view.OnCloseClicked          -= HandleCloseClicked;
                _view.Dispose();
            }

            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
            }

            var bm = _bankManager ?? BankManager.Instance;
            if (bm != null)
            {
                bm.OnLoansUpdated -= RefreshAll;
            }

            OnCloseRequested = null;
            OnTabChanged     = null;
        }

        // ── Public API ───────────────────────────────────────────────────────

        /// <summary>
        /// Selects and displays the specified bank tab.
        /// </summary>
        public void SetTab(BankTabId tab)
        {
            CurrentTab = tab;
            _view?.ShowTab(tab);
            OnTabChanged?.Invoke(tab);
        }

        /// <summary>
        /// Refreshes all UI readouts from the model state without allocations.
        /// </summary>
        public void RefreshAll()
        {
            if (_view == null) return;

            // Sync Treasury Balance Readout
            int balance = EconomyManager.Instance != null
                ? EconomyManager.Instance.CurrentBalance
                : 12450;
            _view.UpdateBalance(balance);

            // Sync Loan Offer Cards Availability
            var bm = _bankManager ?? BankManager.Instance;
            for (int i = 0; i < BankAppView.k_LoanPackageCount; i++)
            {
                bool isTaken = bm != null && bm.IsPackageActive(i);
                _view.UpdateLoanStatus(i, isTaken);
            }

            // Sync Payments Sub-View
            if (bm != null)
            {
                _view.UpdatePaymentsPanel(bm.ActiveLoans, bm.TotalActiveDebt, bm.NextScheduledInstallmentTotal);
            }
            else
            {
                _view.UpdatePaymentsPanel(null, 0, 0);
            }
        }

        // ── Event Handlers ───────────────────────────────────────────────────

        private void HandleTabSelected(BankTabId tab)
        {
            SetTab(tab);
        }

        private void HandleTakeLoanClicked(int packageIndex)
        {
            var bm = _bankManager ?? BankManager.Instance;
            if (bm == null) return;

            if (bm.TakeLoan(packageIndex))
            {
                RefreshAll();
            }
        }

        private void HandlePayInstallmentClicked(int packageIndex)
        {
            var bm = _bankManager ?? BankManager.Instance;
            if (bm == null) return;

            BankLoanRecord loan = bm.GetLoanByPackage(packageIndex);
            if (loan.LoanId > 0)
            {
                bm.PayDailyInstallment(loan.LoanId);
                RefreshAll();
            }
        }

        private void HandlePayOffTotalClicked(int packageIndex)
        {
            var bm = _bankManager ?? BankManager.Instance;
            if (bm == null) return;

            BankLoanRecord loan = bm.GetLoanByPackage(packageIndex);
            if (loan.LoanId > 0)
            {
                bm.PayOffEarly(loan.LoanId);
                RefreshAll();
            }
        }

        private void HandleBalanceChanged(int newBalance, int delta)
        {
            _view?.UpdateBalance(newBalance);
        }

        private void HandleCloseClicked()
        {
            OnCloseRequested?.Invoke();
        }
    }
}
