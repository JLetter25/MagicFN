using System;
using System.Collections.Generic;

namespace Commander.Core
{
    /// <summary>
    /// Counts without leaving the range of a number. Doubling again and again would otherwise turn a very large number into a negative
    /// one, and whoever has endless life would lose.
    /// </summary>
    internal static class Numbers
    {
        /// <summary>Nothing gets higher than this. A few of them can still be added without care.</summary>
        public const int Highest = 100_000_000;

        public static int Limit(long number) => (int)Math.Max(-Highest, Math.Min(Highest, number));
        public static int Add(int one, int other) => Limit((long)one + other);
        public static int Multiply(int number, int times) => Limit((long)number * times);

        // These two are what "Sum" means everywhere in Core, because a namespace around the code comes before System.Linq. The ones
        // from there throw an exception when the result is too large.

        public static int Sum(this IEnumerable<int> numbers)
        {
            var sum = 0L;
            foreach (var number in numbers) sum += number;
            return Limit(sum);
        }

        public static int Sum<T>(this IEnumerable<T> items, Func<T, int> count)
        {
            var sum = 0L;
            foreach (var item in items) sum += count(item);
            return Limit(sum);
        }
    }
}
