using System.Collections.Generic;

namespace Commander.Core.State
{
    /// <summary>
    /// A SplitMix64 random generator. System.Random is not used because its sequence for a given seed may
    /// differ between .NET versions, and a seed must always replay the same game.
    /// </summary>
    internal sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(int seed)
        {
            _state = unchecked((ulong)seed);
        }

        /// <summary>A number from 0 up to but not including <paramref name="limit"/>.</summary>
        public int Next(int limit)
        {
            // Values from the incomplete last range are redrawn, so that every result is equally likely.
            var range = (ulong)limit;
            var unbiased = ulong.MaxValue - ulong.MaxValue % range;
            ulong value;
            do value = NextValue(); while (value >= unbiased);
            return (int)(value % range);
        }

        public void Shuffle<T>(IList<T> items)
        {
            for (var i = items.Count - 1; i > 0; i--)
            {
                var j = Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }

        private ulong NextValue()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                var z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
