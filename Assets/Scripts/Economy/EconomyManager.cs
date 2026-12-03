// =============================================================================
// EconomyManager.cs
// Iron Legacy: Industrial Rise
// Phase 3.7 — Economy & Finances
// =============================================================================
//
// PURPOSE:
//   Central singleton authority for the player's treasury and financial ledger.
//   Tracks CurrentBalance, logs transaction history, and fires events for UI
//   presenters (Desktop taskbar, Supplies shop, Finances window) without polling.
//
// ZERO-POLLING & ZERO-GC CONTRACT:
//   • ZERO Update() execution. All balance mutations occur via discrete calls:
//     Spend() or Earn().
//   • Fires OnBalanceChanged(newBalance, delta) — subscribers update immediately.
//   • Circular transaction ledger maintains fixed-capacity history with zero
//     per-frame heap reallocation.
//
// =============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;

namespace IronLegacy.Economy
{
    public enum TransactionType : byte
    {
        Income  = 0,
        Expense = 1
    }

    /// <summary>
    /// Immutable record of a financial transaction for the Finances ledger.
    /// </summary>
    public readonly struct TransactionRecord
    {
        public readonly int TransactionId;
        public readonly int Delta;            // Positive for income, negative for expense
        public readonly int BalanceAfter;
        public readonly TransactionType Type;
        public readonly string Description;   // Pre-allocated or const string descriptor

        public TransactionRecord(int id, int delta, int balanceAfter, TransactionType type, string description)
        {
            TransactionId = id;
            Delta         = delta;
            BalanceAfter  = balanceAfter;
            Type          = type;
            Description   = description ?? (type == TransactionType.Income ? "Revenue" : "Expenditure");
        }
    }

    /// <summary>
    /// Singleton authority managing player treasury, spending authorization, and transaction logging.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class EconomyManager : MonoBehaviour
    {
        // ── Singleton ─────────────────────────────────────────────────────────
        private static EconomyManager s_instance;
        private static bool s_isQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_instance   = null;
            s_isQuitting = false;
        }

        public static EconomyManager Instance
        {
            get
            {
                if (s_isQuitting) return null;

                if (s_instance == null)
                {
                    s_instance = FindAnyObjectByType<EconomyManager>();
                }
                return s_instance;
            }
            private set => s_instance = value;
        }

        // ── Events ────────────────────────────────────────────────────────────

        /// <summary>
        /// Fired whenever the balance changes.
        /// Parameters: (int newBalance, int delta).
        /// </summary>
        public event Action<int, int> OnBalanceChanged;

        /// <summary>
        /// Fired whenever a transaction is committed to the ledger.
        /// </summary>
        public event Action<TransactionRecord> OnTransactionRecorded;

        // ── State ─────────────────────────────────────────────────────────────

        [Header("Starting Economy")]
        [Tooltip("Initial cash balance on game start.")]
        [SerializeField] private int _startingBalance = 2500;

        public int CurrentBalance { get; private set; }

        private const int k_MaxLedgerEntries = 64;
        private readonly List<TransactionRecord> _ledgerHistory = new List<TransactionRecord>(k_MaxLedgerEntries);
        private int _nextTransactionId = 1;

        public IReadOnlyList<TransactionRecord> LedgerHistory => _ledgerHistory;

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Debug.LogWarning("[EconomyManager] Duplicate instance detected — destroying newcomer.", this);
                Destroy(gameObject);
                return;
            }

            s_instance     = this;
            s_isQuitting   = false;
            CurrentBalance = _startingBalance;

            // Log initial balance
            RecordTransaction(CurrentBalance, CurrentBalance, TransactionType.Income, "Initial Capital");
        }

        private void OnApplicationQuit()
        {
            s_isQuitting = true;
        }

        private void OnDestroy()
        {
            if (s_instance == this)
            {
                s_instance = null;
            }
        }

        // ── Public Financial API ──────────────────────────────────────────────

        /// <summary>
        /// Checks if the treasury has at least the specified amount.
        /// </summary>
        public bool HasFunds(int amount)
        {
            return amount >= 0 && CurrentBalance >= amount;
        }

        /// <summary>
        /// Attempts to deduct funds from the treasury.
        /// Returns true if transaction succeeded; false if insufficient funds or invalid amount.
        /// </summary>
        public bool Spend(int amount)
        {
            return Spend(amount, "Supplies Purchase");
        }

        /// <summary>
        /// Deducts funds and records the transaction with a custom description.
        /// </summary>
        public bool Spend(int amount, string description)
        {
            if (amount <= 0) return false;
            if (CurrentBalance < amount)
            {
                Debug.LogWarning($"[EconomyManager] Spend blocked — required ${amount}, available ${CurrentBalance}.");
                return false;
            }

            CurrentBalance -= amount;
            var record = RecordTransaction(-amount, CurrentBalance, TransactionType.Expense, description);

            OnBalanceChanged?.Invoke(CurrentBalance, -amount);
            OnTransactionRecorded?.Invoke(record);

            Debug.Log($"[EconomyManager] Spent ${amount} on '{description}'. New balance: ${CurrentBalance}.");
            return true;
        }

        /// <summary>
        /// Adds revenue to the treasury and fires events.
        /// </summary>
        public void Earn(int amount)
        {
            Earn(amount, "Order Payout");
        }

        /// <summary>
        /// Adds revenue with a custom description and fires events.
        /// </summary>
        public void Earn(int amount, string description)
        {
            if (amount <= 0) return;

            CurrentBalance += amount;
            var record = RecordTransaction(amount, CurrentBalance, TransactionType.Income, description);

            OnBalanceChanged?.Invoke(CurrentBalance, amount);
            OnTransactionRecorded?.Invoke(record);

            Debug.Log($"[EconomyManager] Earned ${amount} from '{description}'. New balance: ${CurrentBalance}.");
        }

        // ── Private Helpers ───────────────────────────────────────────────────

        private TransactionRecord RecordTransaction(int delta, int balanceAfter, TransactionType type, string description)
        {
            var record = new TransactionRecord(_nextTransactionId++, delta, balanceAfter, type, description);

            if (_ledgerHistory.Count >= k_MaxLedgerEntries)
            {
                _ledgerHistory.RemoveAt(0); // Circular FIFO eviction
            }
            _ledgerHistory.Add(record);
            return record;
        }
    }
}
