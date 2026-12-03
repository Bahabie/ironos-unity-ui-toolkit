// =============================================================================
// ZeroAllocCurrencyFormatter.cs
// Iron Legacy: Industrial Rise
// Phase 3.7 — Economy & Zero-GC UI Integration
// =============================================================================
//
// PURPOSE:
//   Zero-allocation currency formatting utility for UI Toolkit.
//   Bypasses the managed string allocation inherent to Label.text by providing:
//     1. PaddedNumberCache: 1,000 pre-allocated 3-digit strings ("000" to "999")
//        costing ~40 KB of heap.
//     2. CurrencyLabelGroup: Segmented visual component (Thousands + Comma + Hundreds)
//        that renders numbers $0 to $9,999,999 with thousand separators and
//        ABSOLUTELY ZERO runtime GC allocation.
//     3. Direct single-label formatting with bounded ring cache for out-of-bounds values.
//
// =============================================================================

using System;
using UnityEngine.UIElements;

namespace IronLegacy.UI.IronOS.Core
{
    /// <summary>
    /// Bounded flyweight cache for 3-digit zero-padded numbers ("000" to "999").
    /// Incurs a one-time ~40 KB heap footprint at static init.
    /// </summary>
    public static class PaddedNumberCache
    {
        private static readonly string[] s_paddedThreeDigits = new string[1000];

        static PaddedNumberCache()
        {
            for (int i = 0; i < 1000; i++)
            {
                s_paddedThreeDigits[i] = i.ToString("D3");
            }
        }

        /// <summary>
        /// Returns the pre-allocated 3-digit string for an integer in [0, 999].
        /// O(1) direct lookup, zero runtime allocation.
        /// </summary>
        public static string Get3Digit(int value)
        {
            if (value >= 0 && value < 1000)
                return s_paddedThreeDigits[value];
            return "000";
        }
    }

    /// <summary>
    /// Zero-GC visual currency controller binding three visual elements:
    /// High (thousands), Comma (separator), and Low (hundreds padded).
    /// Eliminates all string allocations for amounts between $0 and $9,999,999.
    /// </summary>
    public readonly struct CurrencyLabelGroup
    {
        private readonly Label _highLabel;
        private readonly Label _commaLabel;
        private readonly Label _lowLabel;

        public CurrencyLabelGroup(Label highLabel, Label commaLabel, Label lowLabel)
        {
            _highLabel  = highLabel;
            _commaLabel = commaLabel;
            _lowLabel   = lowLabel;
        }

        public bool IsValid => _highLabel != null;

        /// <summary>
        /// Sets the displayed currency value with zero heap allocation.
        /// Formats automatically: &lt; 1000 hides comma and low digits;
        /// &gt;= 1000 shows thousands with comma separator and 3-digit padded remainder.
        /// </summary>
        public void SetAmount(int amount)
        {
            if (amount < 0) amount = 0;

            if (amount < 1000)
            {
                if (_highLabel != null)
                {
                    _highLabel.text = ZeroAllocStringCache.Get(amount);
                    _highLabel.style.display = DisplayStyle.Flex;
                }
                if (_commaLabel != null) _commaLabel.style.display = DisplayStyle.None;
                if (_lowLabel != null)   _lowLabel.style.display   = DisplayStyle.None;
            }
            else
            {
                int thousands = amount / 1000;
                int remainder = amount % 1000;

                if (_highLabel != null)
                {
                    _highLabel.text = ZeroAllocStringCache.Get(thousands);
                    _highLabel.style.display = DisplayStyle.Flex;
                }
                if (_commaLabel != null)
                {
                    _commaLabel.style.display = DisplayStyle.Flex;
                }
                if (_lowLabel != null)
                {
                    _lowLabel.text = PaddedNumberCache.Get3Digit(remainder);
                    _lowLabel.style.display = DisplayStyle.Flex;
                }
            }
        }
    }

    /// <summary>
    /// Static currency formatting utilities for single or composite labels.
    /// </summary>
    public static class ZeroAllocCurrencyFormatter
    {
        private const int k_RingSize = 64;
        private static readonly int[]    s_cachedValues  = new int[k_RingSize];
        private static readonly string[] s_cachedStrings = new string[k_RingSize];
        private static int s_ringPointer = 0;

        private static readonly int[]    s_cachedCurrencyValues  = new int[k_RingSize];
        private static readonly string[] s_cachedCurrencyStrings = new string[k_RingSize];
        private static int s_ringCurrencyPointer = 0;

        private static readonly int[]    s_cachedDailyRateValues  = new int[k_RingSize];
        private static readonly string[] s_cachedDailyRateStrings = new string[k_RingSize];
        private static int s_ringDailyRatePointer = 0;

        private static readonly int[]    s_cachedInstallmentValues  = new int[k_RingSize];
        private static readonly string[] s_cachedInstallmentStrings = new string[k_RingSize];
        private static int s_ringInstallmentPointer = 0;

        private static readonly int[]    s_cachedPayOffValues  = new int[k_RingSize];
        private static readonly string[] s_cachedPayOffStrings = new string[k_RingSize];
        private static int s_ringPayOffPointer = 0;

        private static readonly int[]    s_cachedAmountValues  = new int[k_RingSize];
        private static readonly string[] s_cachedAmountStrings = new string[k_RingSize];
        private static int s_ringAmountPointer = 0;

        static ZeroAllocCurrencyFormatter()
        {
            for (int i = 0; i < k_RingSize; i++)
            {
                s_cachedValues[i]            = -1;
                s_cachedCurrencyValues[i]    = -1;
                s_cachedDailyRateValues[i]   = -1;
                s_cachedInstallmentValues[i] = -1;
                s_cachedPayOffValues[i]      = -1;
                s_cachedAmountValues[i]      = -1;
            }
        }

        /// <summary>
        /// Formats an amount to a single label with fallback caching to reduce GC churn
        /// for values exceeding <see cref="ZeroAllocStringCache.MaxCachedValue"/>.
        /// </summary>
        public static void FormatSingle(Label label, int amount)
        {
            if (label == null) return;

            if (amount >= 0 && amount <= ZeroAllocStringCache.MaxCachedValue)
            {
                label.text = ZeroAllocStringCache.Get(amount);
                return;
            }

            // Check small ring buffer for recently seen large values
            for (int i = 0; i < k_RingSize; i++)
            {
                if (s_cachedValues[i] == amount)
                {
                    label.text = s_cachedStrings[i];
                    return;
                }
            }

            // Cache miss for large number: allocate once into ring
            string formatted = amount.ToString();
            s_cachedValues[s_ringPointer]  = amount;
            s_cachedStrings[s_ringPointer] = formatted;
            s_ringPointer = (s_ringPointer + 1) % k_RingSize;

            label.text = formatted;
        }

        /// <summary>
        /// Formats an amount with two decimal places (e.g., "3,500.00") without currency prefix.
        /// Uses bounded ring caching to prevent runtime GC allocations.
        /// </summary>
        public static void FormatAmount(Label label, int amount)
        {
            if (label == null) return;

            if (amount == 0)
            {
                label.text = "0.00";
                return;
            }

            for (int i = 0; i < k_RingSize; i++)
            {
                if (s_cachedAmountValues[i] == amount && s_cachedAmountStrings[i] != null)
                {
                    label.text = s_cachedAmountStrings[i];
                    return;
                }
            }

            string formatted = amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture);
            s_cachedAmountValues[s_ringAmountPointer]  = amount;
            s_cachedAmountStrings[s_ringAmountPointer] = formatted;
            s_ringAmountPointer = (s_ringAmountPointer + 1) % k_RingSize;

            label.text = formatted;
        }

        /// <summary>
        /// Returns a pre-allocated or ring-cached string representation of <paramref name="amount"/> with 2 decimals (e.g., "3,500.00").
        /// </summary>
        public static string GetFormattedAmount(int amount)
        {
            if (amount == 0) return "0.00";

            for (int i = 0; i < k_RingSize; i++)
            {
                if (s_cachedAmountValues[i] == amount && s_cachedAmountStrings[i] != null)
                {
                    return s_cachedAmountStrings[i];
                }
            }

            string formatted = amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture);
            s_cachedAmountValues[s_ringAmountPointer]  = amount;
            s_cachedAmountStrings[s_ringAmountPointer] = formatted;
            s_ringAmountPointer = (s_ringAmountPointer + 1) % k_RingSize;

            return formatted;
        }

        /// <summary>
        /// Formats an amount as currency with two decimal places (e.g., "$1,150.00").
        /// Uses bounded ring caching to prevent runtime GC allocations.
        /// </summary>
        public static void FormatCurrency(Label label, int amount)
        {
            if (label == null) return;

            if (amount == 0)
            {
                label.text = "$0.00";
                return;
            }

            for (int i = 0; i < k_RingSize; i++)
            {
                if (s_cachedCurrencyValues[i] == amount)
                {
                    label.text = s_cachedCurrencyStrings[i];
                    return;
                }
            }

            string formatted = $"${amount:N2}";
            s_cachedCurrencyValues[s_ringCurrencyPointer]  = amount;
            s_cachedCurrencyStrings[s_ringCurrencyPointer] = formatted;
            s_ringCurrencyPointer = (s_ringCurrencyPointer + 1) % k_RingSize;

            label.text = formatted;
        }

        /// <summary>
        /// Formats a daily installment rate as currency with rate suffix (e.g., "$77.00 / DAY").
        /// Uses bounded ring caching to prevent runtime GC allocations.
        /// </summary>
        public static void FormatDailyRate(Label label, int amount)
        {
            if (label == null) return;

            if (amount == 0)
            {
                label.text = "$0.00 / DAY";
                return;
            }

            for (int i = 0; i < k_RingSize; i++)
            {
                if (s_cachedDailyRateValues[i] == amount)
                {
                    label.text = s_cachedDailyRateStrings[i];
                    return;
                }
            }

            string formatted = $"${amount:N2} / DAY";
            s_cachedDailyRateValues[s_ringDailyRatePointer]  = amount;
            s_cachedDailyRateStrings[s_ringDailyRatePointer] = formatted;
            s_ringDailyRatePointer = (s_ringDailyRatePointer + 1) % k_RingSize;

            label.text = formatted;
        }

        /// <summary>
        /// Formats an installment payment button label (e.g., "PAY INSTALLMENT ($77.00)").
        /// Uses bounded ring caching to prevent runtime GC allocations.
        /// </summary>
        public static void FormatInstallmentButton(Button button, int installment)
        {
            if (button == null) return;

            for (int i = 0; i < k_RingSize; i++)
            {
                if (s_cachedInstallmentValues[i] == installment)
                {
                    button.text = s_cachedInstallmentStrings[i];
                    return;
                }
            }

            string formatted = $"PAY INSTALLMENT (${installment:N2})";
            s_cachedInstallmentValues[s_ringInstallmentPointer]  = installment;
            s_cachedInstallmentStrings[s_ringInstallmentPointer] = formatted;
            s_ringInstallmentPointer = (s_ringInstallmentPointer + 1) % k_RingSize;

            button.text = formatted;
        }

        /// <summary>
        /// Formats a payoff button label (e.g., "SETTLE FULL BALANCE ($1,150.00)").
        /// Uses bounded ring caching to prevent runtime GC allocations.
        /// </summary>
        public static void FormatPayOffButton(Button button, int balance)
        {
            if (button == null) return;

            for (int i = 0; i < k_RingSize; i++)
            {
                if (s_cachedPayOffValues[i] == balance)
                {
                    button.text = s_cachedPayOffStrings[i];
                    return;
                }
            }

            string formatted = $"SETTLE FULL BALANCE (${balance:N2})";
            s_cachedPayOffValues[s_ringPayOffPointer]  = balance;
            s_cachedPayOffStrings[s_ringPayOffPointer] = formatted;
            s_ringPayOffPointer = (s_ringPayOffPointer + 1) % k_RingSize;

            button.text = formatted;
        }
    }
}
