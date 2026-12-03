// =============================================================================
// FinancesAppView.cs
// Iron Legacy: Industrial Rise
// Phase 3.7 — Economy & Finances
// =============================================================================
//
// PURPOSE:
//   Concrete Passive View for the Finances & Treasury floating-window app.
//   Owns no business logic. Clones App_Finances.uxml into WindowContent.
//   Queries all VisualElement references ONCE in constructor (Zero-GC hot path).
//
// ZERO-GC:
//   Balance uses CurrencyLabelGroup with PaddedNumberCache — Zero-GC.
//
// =============================================================================

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.Economy;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Passive View for the Finances &amp; Treasury window.
    /// Plain C# class — NOT a MonoBehaviour.
    /// </summary>
    public sealed class FinancesAppView
    {
        // ── Root container ───────────────────────────────────────────────────
        public VisualElement Root { get; }

        // ── Queried VisualElement references ─────────────────────────────────
        private readonly CurrencyLabelGroup _currencyGroup;
        private readonly ScrollView         _ledgerScroll;
        private readonly VisualElement      _emptyState;
        private readonly Label              _statusBadge;

        // ── Pre-allocated string constants (Zero-GC) ─────────────────────────
        private const string k_StatusSolvent   = "SOLVENT";
        private const string k_StatusDeficit   = "DEFICIT";
        private const string k_BadgeComplete   = "app-orders-status-badge--complete";
        private const string k_BadgeIdle       = "app-orders-status-badge--idle";
        private const string k_RowClass        = "app-finances-row";
        private const string k_RowIncomeClass  = "app-finances-row--income";
        private const string k_RowExpenseClass = "app-finances-row--expense";
        private const string k_PlusSign        = "+$";
        private const string k_MinusSign       = "-$";

        public FinancesAppView(VisualElement parent, VisualTreeAsset template)
        {
            if (template == null)
            {
                Debug.LogError("[FinancesAppView] Template is null. LAW 3 violation.");
                return;
            }

            var container = new VisualElement();
            template.CloneTree(container);

            if (container.childCount == 0)
            {
                Debug.LogError("[FinancesAppView] Template produced empty visual tree. LAW 3.");
                return;
            }

            Root = container[0];
            container.Remove(Root);
            parent.Add(Root);

            // Query elements once
            var high  = Root.Q<Label>("FinancesBalanceHigh");
            var comma = Root.Q<Label>("FinancesBalanceComma");
            var low   = Root.Q<Label>("FinancesBalanceLow");
            _currencyGroup = new CurrencyLabelGroup(high, comma, low);

            _ledgerScroll = Root.Q<ScrollView>("LedgerScrollView");
            _emptyState   = Root.Q<VisualElement>("EmptyLedgerLabel");
            _statusBadge  = Root.Q<Label>("AccountStatusBadge");
        }

        /// <summary>
        /// Updates the hero balance display with zero heap allocation.
        /// </summary>
        public void UpdateBalance(int balance)
        {
            _currencyGroup.SetAmount(balance);
            SetSolventStatus(balance >= 0);
        }

        /// <summary>
        /// Renders the transaction history ledger.
        /// </summary>
        public void RenderLedger(IReadOnlyList<TransactionRecord> history)
        {
            if (_ledgerScroll == null) return;
            _ledgerScroll.Clear();

            if (history == null || history.Count == 0)
            {
                if (_emptyState != null) _emptyState.style.display = DisplayStyle.Flex;
                return;
            }

            if (_emptyState != null) _emptyState.style.display = DisplayStyle.None;

            // Render from newest to oldest
            for (int i = history.Count - 1; i >= 0; i--)
            {
                TransactionRecord record = history[i];

                var row = new VisualElement();
                row.AddToClassList(k_RowClass);

                var catLabel = new Label(record.Type == TransactionType.Income ? "INCOME" : "EXPENSE");
                catLabel.style.width = 100;
                catLabel.style.fontSize = 11;
                catLabel.style.color = new StyleColor(new Color32(148, 163, 184, 255)); // slate-400

                var descLabel = new Label(record.Description);
                descLabel.AddToClassList("flex-1");
                descLabel.style.fontSize = 12;
                descLabel.style.color = new StyleColor(new Color32(226, 232, 240, 255)); // slate-200

                bool isIncome = record.Delta >= 0;
                int absDelta  = Mathf.Abs(record.Delta);
                string amountStr = (isIncome ? k_PlusSign : k_MinusSign) + ZeroAllocStringCache.Get(absDelta);

                var amtLabel = new Label(amountStr);
                amtLabel.style.width = 90;
                amtLabel.style.unityTextAlign = TextAnchor.MiddleRight;
                amtLabel.AddToClassList(isIncome ? k_RowIncomeClass : k_RowExpenseClass);

                row.Add(catLabel);
                row.Add(descLabel);
                row.Add(amtLabel);

                _ledgerScroll.Add(row);
            }
        }

        private void SetSolventStatus(bool isSolvent)
        {
            if (_statusBadge == null) return;
            _statusBadge.text = isSolvent ? k_StatusSolvent : k_StatusDeficit;
            _statusBadge.RemoveFromClassList(isSolvent ? k_BadgeIdle : k_BadgeComplete);
            _statusBadge.AddToClassList(isSolvent ? k_BadgeComplete : k_BadgeIdle);
        }
    }
}
