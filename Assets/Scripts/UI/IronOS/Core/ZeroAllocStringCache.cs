using System;

namespace IronLegacy.UI.IronOS.Core
{
    /// <summary>
    /// Bounded Flyweight String Cache to prevent heap allocations during 20Hz UI updates.
    /// Provides pre-allocated string references for positive integers within a defined range.
    /// </summary>
    public static class ZeroAllocStringCache
    {
        public const int MaxCachedValue = 9999;
        private static readonly string[] _numberCache;

        static ZeroAllocStringCache()
        {
            // Pre-allocate the string array once during application startup.
            // This incurs a one-time allocation cost but guarantees Zero-GC during gameplay.
            _numberCache = new string[MaxCachedValue + 1];
            for (int i = 0; i <= MaxCachedValue; i++)
            {
                _numberCache[i] = i.ToString();
            }
        }

        /// <summary>
        /// Retrieves the pre-allocated string representation of an integer.
        /// </summary>
        /// <param name="value">The integer to format.</param>
        /// <returns>A pre-allocated string if within bounds [0, MaxCachedValue]; otherwise, allocates a new string as a fallback.</returns>
        public static string Get(int value)
        {
            if (value >= 0 && value <= MaxCachedValue)
            {
                // Zero allocation: return existing reference
                return _numberCache[value];
            }

            // Fallback allocation for out-of-bounds values
            // In an industrial factory game, values exceeding the cache should ideally use
            // custom formatting (e.g., "10K") which should also be pre-allocated if possible.
            return value.ToString();
        }
    }
}
