// =============================================================================
// BankManager.cs
// Iron Legacy: Industrial Rise
// BANK.app — Corporate Credit & Debt Authority
// =============================================================================
//
// PURPOSE:
//   Singleton authority tracking corporate loans, daily interest accrual,
//   installment schedules, and debt payoffs.
//   Coordinates directly with EconomyManager for treasury disbursements and deductions.
//
// ZERO-GC CONTRACT:
//   • Fixed-capacity List<BankLoanRecord> with maximum 3 concurrent loans.
//   • Zero-allocation queries and indexed loop iterations.
//   • Pre-cached package data and string descriptors.
//
// =============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;

namespace IronLegacy.Economy
{
    /// <summary>
    /// Singleton authority managing player loan applications, installment amortization, and debt reconciliation.
    /// </summary>
    [DefaultExecutionOrder(-45)]
    public class BankManager : MonoBehaviour
    {
        // ── Singleton ─────────────────────────────────────────────────────────
        private static BankManager s_instance;
        private static bool        s_isQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_instance   = null;
            s_isQuitting = false;
        }

        public static BankManager Instance
        {
            get
            {
                if (s_isQuitting) return null;

                if (s_instance == null)
                {
                    s_instance = FindAnyObjectByType<BankManager>();
                    if (s_instance == null)
                    {
                        var go = new GameObject("BankManager");
                        s_instance = go.AddComponent<BankManager>();
                    }
                }
                return s_instance;
            }
            private set => s_instance = value;
        }

        // ── Loan Packages Definition (Pre-cached) ─────────────────────────────
        public const int k_MaxConcurrentLoans = 3;

        public static readonly BankLoanPackage[] Packages = new BankLoanPackage[3]
        {
            new BankLoanPackage(
                packageIndex: 0,
                title: "BASIC WORKING CAPITAL",
                categoryTag: "TIER 1 CREDIT",
                principalAmount: 1000,
                dailyInterestPercent: 1.0f,
                totalPayback: 1150,
                dailyPayment: 77, // $1,150 / 15 days = $76.66/day
                termDays: 15,
                formattedPrincipal: "$1,000.00",
                formattedTotalPayback: "$1,150.00",
                formattedDailyPayment: "$76.66",
                formattedInterest: "1.0%",
                formattedTerm: "15 Days"
            ),
            new BankLoanPackage(
                packageIndex: 1,
                title: "EQUIPMENT EXPANSION LOAN",
                categoryTag: "TIER 2 EXPANSION",
                principalAmount: 5000,
                dailyInterestPercent: 1.5f,
                totalPayback: 6125,
                dailyPayment: 205, // $6,125 / 30 days = $204.16/day
                termDays: 30,
                formattedPrincipal: "$5,000.00",
                formattedTotalPayback: "$6,125.00",
                formattedDailyPayment: "$204.16",
                formattedInterest: "1.5%",
                formattedTerm: "30 Days"
            ),
            new BankLoanPackage(
                packageIndex: 2,
                title: "INDUSTRIAL SYNDICATE CREDIT",
                categoryTag: "TIER 3 SYNDICATE",
                principalAmount: 20000,
                dailyInterestPercent: 2.0f,
                totalPayback: 26000,
                dailyPayment: 578, // $26,000 / 45 days = $577.77/day
                termDays: 45,
                formattedPrincipal: "$20,000.00",
                formattedTotalPayback: "$26,000.00",
                formattedDailyPayment: "$577.77",
                formattedInterest: "2.0%",
                formattedTerm: "45 Days"
            )
        };

        // ── Events ────────────────────────────────────────────────────────────
        public event Action<BankLoanRecord> OnLoanTaken;
        public event Action<BankLoanRecord> OnLoanRepaid;
        public event Action<BankLoanRecord> OnInstallmentPaid;
        public event Action                 OnLoansUpdated;

        // ── State ─────────────────────────────────────────────────────────────
        private readonly List<BankLoanRecord> _activeLoans = new List<BankLoanRecord>(k_MaxConcurrentLoans);
        private int _nextLoanId = 1;

        public IReadOnlyList<BankLoanRecord> ActiveLoans => _activeLoans;

        public int TotalActiveDebt
        {
            get
            {
                int total = 0;
                int count = _activeLoans.Count;
                for (int i = 0; i < count; i++)
                {
                    total += _activeLoans[i].RemainingBalance;
                }
                return total;
            }
        }

        public int NextScheduledInstallmentTotal
        {
            get
            {
                int total = 0;
                int count = _activeLoans.Count;
                for (int i = 0; i < count; i++)
                {
                    total += _activeLoans[i].DailyPayment;
                }
                return total;
            }
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────
        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance   = this;
            s_isQuitting = false;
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

        // ── Public Loan Operations ───────────────────────────────────────────

        /// <summary>
        /// Checks whether a loan package is currently available to be taken.
        /// </summary>
        public bool CanTakeLoan(int packageIndex)
        {
            if (packageIndex < 0 || packageIndex >= Packages.Length) return false;
            if (_activeLoans.Count >= k_MaxConcurrentLoans) return false;
            return !IsPackageActive(packageIndex);
        }

        /// <summary>
        /// Issues a corporate loan package, depositing the principal into the player treasury.
        /// </summary>
        public bool TakeLoan(int packageIndex)
        {
            if (!CanTakeLoan(packageIndex))
            {
                Debug.LogWarning($"[BankManager] TakeLoan blocked for package {packageIndex}. Already active or invalid.");
                return false;
            }

            BankLoanPackage pkg = Packages[packageIndex];
            var record = new BankLoanRecord(
                loanId: _nextLoanId++,
                packageIndex: packageIndex,
                principalAmount: pkg.PrincipalAmount,
                totalPayback: pkg.TotalPayback,
                dailyPayment: pkg.DailyPayment,
                totalDays: pkg.TermDays
            );

            _activeLoans.Add(record);

            // Deposit principal funds into player treasury
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.Earn(pkg.PrincipalAmount, $"Bank Loan: {pkg.Title}");
            }

            OnLoanTaken?.Invoke(record);
            OnLoansUpdated?.Invoke();

            Debug.Log($"[BankManager] Loan #{record.LoanId} taken ({pkg.Title}). Disbursed: ${pkg.PrincipalAmount}, Total due: ${pkg.TotalPayback}.");
            return true;
        }

        /// <summary>
        /// Pays one daily installment for the specified loan.
        /// </summary>
        public bool PayDailyInstallment(int loanId)
        {
            int index = FindLoanIndex(loanId);
            if (index < 0)
            {
                Debug.LogWarning($"[BankManager] PayDailyInstallment: Loan #{loanId} not found.");
                return false;
            }

            BankLoanRecord loan = _activeLoans[index];
            int paymentAmount = Mathf.Min(loan.DailyPayment, loan.RemainingBalance);

            if (EconomyManager.Instance != null && !EconomyManager.Instance.Spend(paymentAmount, $"Loan Installment #{loanId}"))
            {
                Debug.LogWarning($"[BankManager] Insufficient treasury funds to pay installment of ${paymentAmount} on loan #{loanId}.");
                return false;
            }

            loan.RemainingBalance -= paymentAmount;
            loan.RemainingDays    = Mathf.Max(0, loan.RemainingDays - 1);

            if (loan.RemainingBalance <= 0 || loan.RemainingDays <= 0)
            {
                _activeLoans.RemoveAt(index);
                OnLoanRepaid?.Invoke(loan);
                Debug.Log($"[BankManager] Loan #{loanId} fully repaid and closed!");
            }
            else
            {
                _activeLoans[index] = loan;
                OnInstallmentPaid?.Invoke(loan);
                Debug.Log($"[BankManager] Paid installment ${paymentAmount} on loan #{loanId}. Remaining balance: ${loan.RemainingBalance}.");
            }

            OnLoansUpdated?.Invoke();
            return true;
        }

        /// <summary>
        /// Pays off the full remaining balance of an active loan early.
        /// </summary>
        public bool PayOffEarly(int loanId)
        {
            int index = FindLoanIndex(loanId);
            if (index < 0)
            {
                Debug.LogWarning($"[BankManager] PayOffEarly: Loan #{loanId} not found.");
                return false;
            }

            BankLoanRecord loan = _activeLoans[index];
            int payoffAmount = loan.RemainingBalance;

            if (EconomyManager.Instance != null && !EconomyManager.Instance.Spend(payoffAmount, $"Early Loan Payoff #{loanId}"))
            {
                Debug.LogWarning($"[BankManager] Insufficient treasury funds for early payoff of ${payoffAmount} on loan #{loanId}.");
                return false;
            }

            loan.RemainingBalance = 0;
            loan.RemainingDays    = 0;
            _activeLoans.RemoveAt(index);

            OnLoanRepaid?.Invoke(loan);
            OnLoansUpdated?.Invoke();

            Debug.Log($"[BankManager] Loan #{loanId} paid off early in full (${payoffAmount})!");
            return true;
        }

        /// <summary>
        /// Checks whether a loan package has an active loan.
        /// </summary>
        public bool IsPackageActive(int packageIndex)
        {
            int count = _activeLoans.Count;
            for (int i = 0; i < count; i++)
            {
                if (_activeLoans[i].PackageIndex == packageIndex) return true;
            }
            return false;
        }

        /// <summary>
        /// Retrieves the active loan record for a given package index, or default if none.
        /// </summary>
        public BankLoanRecord GetLoanByPackage(int packageIndex)
        {
            int count = _activeLoans.Count;
            for (int i = 0; i < count; i++)
            {
                if (_activeLoans[i].PackageIndex == packageIndex) return _activeLoans[i];
            }
            return default;
        }

        /// <summary>
        /// Retrieves an active loan record by its unique loan ID, or default if none.
        /// </summary>
        public BankLoanRecord GetLoanById(int loanId)
        {
            int count = _activeLoans.Count;
            for (int i = 0; i < count; i++)
            {
                if (_activeLoans[i].LoanId == loanId) return _activeLoans[i];
            }
            return default;
        }

        /// <summary>
        /// Day transition hook: automatically deducts daily payments on game day change.
        /// </summary>
        public void TriggerDayTransition()
        {
            for (int i = _activeLoans.Count - 1; i >= 0; i--)
            {
                BankLoanRecord loan = _activeLoans[i];
                int paymentAmount = Mathf.Min(loan.DailyPayment, loan.RemainingBalance);

                bool paid = false;
                if (EconomyManager.Instance != null)
                {
                    paid = EconomyManager.Instance.Spend(paymentAmount, $"Daily Amortization #{loan.LoanId}");
                }
                else
                {
                    paid = true;
                }

                if (paid)
                {
                    loan.RemainingBalance -= paymentAmount;
                    loan.RemainingDays    = Mathf.Max(0, loan.RemainingDays - 1);

                    if (loan.RemainingBalance <= 0 || loan.RemainingDays <= 0)
                    {
                        _activeLoans.RemoveAt(i);
                        OnLoanRepaid?.Invoke(loan);
                    }
                    else
                    {
                        _activeLoans[i] = loan;
                        OnInstallmentPaid?.Invoke(loan);
                    }
                }
                else
                {
                    Debug.LogWarning($"[BankManager] Overdue payment on loan #{loan.LoanId} — insufficient funds on day transition.");
                }
            }

            OnLoansUpdated?.Invoke();
        }

        /// <summary>
        /// Resets all loan records (primarily for testing and domain reload).
        /// </summary>
        public void ResetState()
        {
            _activeLoans.Clear();
            _nextLoanId = 1;
            OnLoansUpdated?.Invoke();
        }

        // ── Helper ────────────────────────────────────────────────────────────
        private int FindLoanIndex(int loanId)
        {
            int count = _activeLoans.Count;
            for (int i = 0; i < count; i++)
            {
                if (_activeLoans[i].LoanId == loanId) return i;
            }
            return -1;
        }
    }
}
