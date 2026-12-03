// =============================================================================
// FinancesAppPresenter.cs
// Iron Legacy: Industrial Rise
// Phase 3.7 — Economy & Finances
// =============================================================================
//
// PURPOSE:
//   Concrete Presenter for the Finances & Treasury floating-window app.
//   Binds EconomyManager events to FinancesAppView.
//
// LAPSED LISTENER COMPLIANCE (LAW 4):
//   Subscribes in Initialize() to EconomyManager.OnBalanceChanged and
//   OnTransactionRecorded. Unsubscribes in OnDispose() when window closes.
//
// =============================================================================

using System;
using UnityEngine;
using IronLegacy.Economy;
using IronLegacy.UI.IronOS.Views;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Concrete Presenter driving the Finances floating window.
    /// Implements <see cref="IDisposable"/> via <see cref="BasePresenter"/>.
    /// </summary>
    public sealed class FinancesAppPresenter : BasePresenter
    {
        private readonly FinancesAppView _view;
        private const string k_LogTag = "[FinancesAppPresenter]";

        public FinancesAppPresenter(FinancesAppView view)
        {
            _view = view;
        }

        public override void Initialize()
        {
            base.Initialize();

            if (EconomyManager.Instance != null)
            {
                _view.UpdateBalance(EconomyManager.Instance.CurrentBalance);
                _view.RenderLedger(EconomyManager.Instance.LedgerHistory);

                // LAW 4: subscribe in Initialize
                EconomyManager.Instance.OnBalanceChanged      += HandleBalanceChanged;
                EconomyManager.Instance.OnTransactionRecorded += HandleTransactionRecorded;
            }
            else
            {
                Debug.LogWarning($"{k_LogTag} EconomyManager.Instance is null — showing default empty balance.");
                _view.UpdateBalance(0);
                _view.RenderLedger(null);
            }

            Debug.Log($"{k_LogTag} Initialized successfully.");
        }

        protected override void OnDispose()
        {
            // LAW 4: mirror subscriptions in OnDispose
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged      -= HandleBalanceChanged;
                EconomyManager.Instance.OnTransactionRecorded -= HandleTransactionRecorded;
            }

            Debug.Log($"{k_LogTag} Disposed — all EconomyManager subscriptions removed.");
        }

        private void HandleBalanceChanged(int newBalance, int delta)
        {
            _view.UpdateBalance(newBalance);
        }

        private void HandleTransactionRecorded(TransactionRecord record)
        {
            if (EconomyManager.Instance != null)
            {
                _view.RenderLedger(EconomyManager.Instance.LedgerHistory);
            }
        }
    }
}
