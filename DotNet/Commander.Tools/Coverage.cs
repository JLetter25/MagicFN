using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Commander.Core.Cards;

namespace Commander.Tools
{
    /// <summary>How many of the most played cards the engine carries out completely.</summary>
    internal static class Coverage
    {
        public static List<CardCoverage> Of(int count)
        {
            var cards = PopularCards.Get(count);
            var results = new CardCoverage[cards.Count];
            Parallel.For(0, cards.Count, i => results[i] = DeckCoverageReport.Create("", new[] { cards[i] }).Cards[0]);
            return results.ToList();
        }

        public static int Print(List<int> counts)
        {
            var all = Of(counts.Max());
            Console.WriteLine("| Most played Commander cards | Full | Partial | Unimplemented |");
            Console.WriteLine("| --- | --- | --- | --- |");
            foreach (var count in counts)
            {
                var some = all.Take(count).ToList();
                Console.WriteLine($"| First {some.Count:N0} | {some.Count(c => c.Level == CoverageLevel.Full):N0} | {some.Count(c => c.Level == CoverageLevel.Partial):N0} | " +
                    $"{some.Count(c => c.Level == CoverageLevel.Unimplemented):N0} |");
            }
            return 0;
        }

        /// <summary>Every line that does nothing, most played cards first. The number tells how many other lines the card is missing.</summary>
        public static int WriteLines(int count, string path)
        {
            var lines = Of(count).SelectMany((card, i) => card.UnimplementedLines.Select(l => $"{i + 1}\t{card.UnimplementedLines.Count}\t{card.Name}\t{l.Replace("\n", " ")}")).ToList();
            if (path == null) lines.ForEach(Console.WriteLine);
            else File.WriteAllLines(path, lines);
            return 0;
        }
    }
}
