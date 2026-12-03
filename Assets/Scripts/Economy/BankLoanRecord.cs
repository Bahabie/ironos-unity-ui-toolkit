// =============================================================================
// BankLoanRecord.cs
// Iron Legacy: Industrial Rise
// BANK.app — Corporate Credit & Debt Management
// =============================================================================
//
// PURPOSE:
//   Blittable struct models for Bank loan packages and active loan records.
//   Strict Zero-GC runtime compliance. No heap allocations for record tracking.
//
// =============================================================================

using System;

namespace IronLegacy.Economy
{
    /// <summary>
    /// Static definition of an available corporate loan package.
    /// </summary>
    [Serializable]
    public struct BankLoanPackage
    {
        public int PackageIndex;
        public string Title;
        public string CategoryTag;
        public int PrincipalAmount;
        public float DailyInterestPercent;
        public int TotalPayback;
        public int DailyPayment;
        public int TermDays;
        public string FormattedPrincipal;
        public string FormattedTotalPayback;
        public string FormattedDailyPayment;
        public string FormattedInterest;
        public string FormattedTerm;

        public BankLoanPackage(
            int packageIndex,
            string title,
            string categoryTag,
            int principalAmount,
            float dailyInterestPercent,
            int totalPayback,
            int dailyPayment,
            int termDays,
            string formattedPrincipal,
            string formattedTotalPayback,
            string formattedDailyPayment,
            string formattedInterest,
            string formattedTerm)
        {
            PackageIndex           = packageIndex;
            Title                  = title;
            CategoryTag            = categoryTag;
            PrincipalAmount        = principalAmount;
            DailyInterestPercent   = dailyInterestPercent;
            TotalPayback           = totalPayback;
            DailyPayment           = dailyPayment;
            TermDays               = termDays;
            FormattedPrincipal     = formattedPrincipal;
            FormattedTotalPayback  = formattedTotalPayback;
            FormattedDailyPayment  = formattedDailyPayment;
            FormattedInterest      = formattedInterest;
            FormattedTerm          = formattedTerm;
        }
    }

    /// <summary>
    /// Blittable serializable record of an active corporate loan.
    /// Tracks outstanding balance, remaining installment schedule, and daily deduction amount.
    /// </summary>
    [Serializable]
    public struct BankLoanRecord : IEquatable<BankLoanRecord>
    {
        public int  LoanId;
        public int  PackageIndex;
        public int  PrincipalAmount;
        public int  TotalPayback;
        public int  RemainingBalance;
        public int  DailyPayment;
        public int  RemainingDays;
        public int  TotalDays;
        public bool IsActive;

        public BankLoanRecord(
            int loanId,
            int packageIndex,
            int principalAmount,
            int totalPayback,
            int dailyPayment,
            int totalDays)
        {
            LoanId           = loanId;
            PackageIndex     = packageIndex;
            PrincipalAmount  = principalAmount;
            TotalPayback     = totalPayback;
            RemainingBalance = totalPayback;
            DailyPayment     = dailyPayment;
            RemainingDays    = totalDays;
            TotalDays        = totalDays;
            IsActive         = true;
        }

        public bool Equals(BankLoanRecord other) => LoanId == other.LoanId;
        public override bool Equals(object obj) => obj is BankLoanRecord other && Equals(other);
        public override int GetHashCode() => LoanId;
        public static bool operator ==(BankLoanRecord left, BankLoanRecord right) => left.Equals(right);
        public static bool operator !=(BankLoanRecord left, BankLoanRecord right) => !left.Equals(right);
    }
}
